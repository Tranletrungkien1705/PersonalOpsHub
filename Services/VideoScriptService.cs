using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Tạo kịch bản video dọc 9:16 chuẩn TikTok/Reels cho từng SKU, đồng thời tích hợp AI Edge
/// (Flux-1-Schnell + LLM Chat) để sinh Người dẫn Live AI, ảnh sản phẩm thực tế và kịch bản 5 phân cảnh theo yêu cầu.
/// </summary>
public sealed class VideoScriptService
{
    public const string DefaultEdgeImageUrl = "https://vinacore-edge-gateway.kientlt59.workers.dev/edge/ai/image";
    public const string DefaultEdgeChatUrl = "https://vinacore-edge-gateway.kientlt59.workers.dev/edge/ai/chat";

    private static readonly string[] DefaultSceneAccents =
    [
        "#14b8a6",
        "#f97316",
        "#0ea5e9",
        "#6366f1",
        "#10b981"
    ];

    private static readonly Regex PriceExtractRegex = new(
        @"(?:\d{1,3}(?:[.,]\d{3})+|\d+(?:[.,]\d+)?)\s*(?:đ|₫|vnđ|vnd|k|tr|triệu)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex ThinkBlockRegex = new(
        @"<think>[\s\S]*?</think>",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex UnquotedHashRegex = new(
        @"""(?:[^""\\]|\\.)*""|#(\w+)""?", // quoted strings are matched first so their content is left alone
        RegexOptions.Compiled);

    private readonly IHttpClientFactory? _httpClientFactory;
    private readonly ILogger<VideoScriptService>? _logger;

    public VideoScriptService(
        IHttpClientFactory? httpClientFactory = null,
        ILogger<VideoScriptService>? logger = null)
    {
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<AiVideoStudioResponse> GenerateAiStudioAsync(
        AiVideoStudioRequest req,
        CancellationToken ct = default)
    {
        var rawRequest = (req.ProductRequest ?? string.Empty).Trim();
        var explicitName = (req.ProductName ?? string.Empty).Trim();
        var explicitPrice = (req.ProductPrice ?? string.Empty).Trim();
        var presenterStyleKey = NormalizePresenterStyle(req.PresenterStyle);
        var presenterStyleLabel = GetPresenterStyleLabel(presenterStyleKey);
        var format = NormalizeFormat(req.Format);
        var tone = NormalizeTone(req.Tone);
        var audience = string.IsNullOrWhiteSpace(req.TargetAudience)
            ? "Khách hàng Việt Nam mua sắm trên TikTok Shop & Livestream"
            : req.TargetAudience.Trim();

        var customProductName = !string.IsNullOrWhiteSpace(explicitName)
            ? explicitName
            : ExtractProductNameFromRequest(rawRequest);

        var customPrice = !string.IsNullOrWhiteSpace(explicitPrice)
            ? explicitPrice
            : ExtractPriceFromRequest(rawRequest);

        if (string.IsNullOrWhiteSpace(rawRequest))
        {
            rawRequest = $"{customProductName} giá {customPrice}, chất lượng cao, chốt đơn nhanh trên TikTok Live";
        }

        // Step 1: Call Cloudflare Edge AI Chat to generate Vietnamese 5-scene script + accurate English visual prompts
        var chatResult = await GenerateAiScriptAndVisualsAsync(
            rawRequest,
            customProductName,
            customPrice,
            presenterStyleLabel,
            audience,
            format,
            tone,
            ct);

        if (!string.IsNullOrWhiteSpace(chatResult.CustomProductName))
        {
            customProductName = chatResult.CustomProductName;
        }
        if (!string.IsNullOrWhiteSpace(chatResult.CustomPrice))
        {
            customPrice = chatResult.CustomPrice;
        }

        var scenes = chatResult.Scenes.Count >= 4
            ? chatResult.Scenes
            : BuildCustomFallbackScenes(customProductName, customPrice, rawRequest, presenterStyleLabel);

        var hashtags = chatResult.Hashtags.Count > 0
            ? chatResult.Hashtags
            : BuildCustomHashtags(customProductName, rawRequest);

        var productVisualEn = !string.IsNullOrWhiteSpace(chatResult.ProductVisualEn)
            ? chatResult.ProductVisualEn
            : BuildFallbackEnglishVisual(customProductName, rawRequest);

        var productDetailVisualEn = !string.IsNullOrWhiteSpace(chatResult.ProductDetailVisualEn)
            ? chatResult.ProductDetailVisualEn
            : $"close-up lifestyle usage and premium material details of {productVisualEn}";

        // Step 2: Generate 3 photorealistic studio images in parallel via Cloudflare Flux-1-Schnell
        var presenterPrompt = BuildPresenterPrompt(presenterStyleKey, productVisualEn, rawRequest);
        var heroPrompt =
            $"Commercial studio hero product photography of {productVisualEn}, centered on a sleek minimalist studio podium, softbox rim lighting, subtle reflection, luxury e-commerce advertisement look, razor sharp focus, 8k photorealistic, clean background, no text, no watermark";
        var detailPrompt =
            $"Lifestyle close-up commercial photography showing {productDetailVisualEn}, warm aesthetic studio lighting, shallow depth of field, authentic usage demonstration highlighting craftsmanship, 8k photorealistic DSLR photography, no text, no watermark";

        var presenterTask = GenerateEdgeImageAsync(presenterPrompt, 4, ct);
        var heroTask = GenerateEdgeImageAsync(heroPrompt, 4, ct);
        var detailTask = GenerateEdgeImageAsync(detailPrompt, 4, ct);

        await Task.WhenAll(presenterTask, heroTask, detailTask);

        var presenterImg = presenterTask.Result;
        var heroImg = heroTask.Result;
        var detailImg = detailTask.Result;

        var imageModel = !string.IsNullOrWhiteSpace(presenterImg.Model)
            ? presenterImg.Model
            : !string.IsNullOrWhiteSpace(heroImg.Model)
                ? heroImg.Model
                : !string.IsNullOrWhiteSpace(detailImg.Model)
                    ? detailImg.Model
                    : "@cf/black-forest-labs/flux-1-schnell";

        var generatedCount = 0;
        if (!string.IsNullOrWhiteSpace(presenterImg.DataUrl)) generatedCount++;
        if (!string.IsNullOrWhiteSpace(heroImg.DataUrl)) generatedCount++;
        if (!string.IsNullOrWhiteSpace(detailImg.DataUrl)) generatedCount++;

        var totalDuration = scenes.Count > 0 ? Math.Max(20, scenes[^1].EndSec) : 30;
        var title = !string.IsNullOrWhiteSpace(chatResult.Title)
            ? chatResult.Title
            : $"[AI Live Studio] {customProductName} — {customPrice}";
        var musicStyle = format == "livestream_60s"
            ? "Nhạc nền Livestream Pop Upbeat nhẹ (-24dB) tôn giọng MC AI"
            : "TikTok Trending Upbeat Commerce Beat (112 BPM)";

        return new AiVideoStudioResponse
        {
            Ok = true,
            PresenterImageDataUrl = presenterImg.DataUrl,
            ProductHeroDataUrl = heroImg.DataUrl,
            ProductDetailDataUrl = detailImg.DataUrl,
            Scenes = scenes,
            Hashtags = hashtags,
            AiModels = new AiVideoStudioModelsDto
            {
                ImageModel = imageModel,
                ScriptModel = !string.IsNullOrWhiteSpace(chatResult.ModelVersion)
                    ? chatResult.ModelVersion
                    : "deterministic-fallback"
            },
            CustomProductName = customProductName,
            CustomPrice = customPrice,
            Title = title,
            TotalDurationSec = totalDuration,
            MusicStyle = musicStyle,
            SrtContent = BuildSrt(scenes),
            PresenterStyleLabel = presenterStyleLabel,
            ScriptFromAi = chatResult.FromAi,
            GeneratedImageCount = generatedCount
        };
    }

    private sealed record AiChatScriptResult(
        bool FromAi,
        string ModelVersion,
        string CustomProductName,
        string CustomPrice,
        string Title,
        string ProductVisualEn,
        string ProductDetailVisualEn,
        List<VideoSceneDto> Scenes,
        List<string> Hashtags);

    private sealed record EdgeImageResult(string DataUrl, string Model);

    private HttpClient CreateEdgeHttpClient()
    {
        if (_httpClientFactory != null)
        {
            return _httpClientFactory.CreateClient("AiVideoEdge");
        }
        return new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
    }

    private async Task<EdgeImageResult> GenerateEdgeImageAsync(string prompt, int steps, CancellationToken ct)
    {
        var imageUrl = Environment.GetEnvironmentVariable("AI_EDGE_IMAGE_URL");
        if (string.IsNullOrWhiteSpace(imageUrl))
        {
            imageUrl = DefaultEdgeImageUrl;
        }

        var client = CreateEdgeHttpClient();
        var payload = new { prompt, steps = Math.Clamp(steps, 2, 8) };

        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                using var httpReq = new HttpRequestMessage(HttpMethod.Post, imageUrl)
                {
                    Content = JsonContent.Create(payload)
                };
                httpReq.Headers.TryAddWithoutValidation("X-Vina-System", "PersonalOpsHub");

                using var resp = await client.SendAsync(httpReq, ct);
                var status = (int)resp.StatusCode;
                if (!resp.IsSuccessStatusCode)
                {
                    if (attempt == 0 && (status == 429 || status == 502 || status == 503 || status == 504))
                    {
                        await Task.Delay(500, ct);
                        continue;
                    }
                    _logger?.LogWarning("AI Edge Image trả về HTTP {StatusCode}.", status);
                    return new EdgeImageResult(string.Empty, string.Empty);
                }

                var rawJson = await resp.Content.ReadAsStringAsync(ct);
                using var doc = JsonDocument.Parse(rawJson);
                var root = doc.RootElement;

                var dataUrl = root.TryGetProperty("dataUrl", out var du) && du.ValueKind == JsonValueKind.String
                    ? du.GetString() ?? string.Empty
                    : string.Empty;
                var model = root.TryGetProperty("model", out var mdl) && mdl.ValueKind == JsonValueKind.String
                    ? mdl.GetString() ?? string.Empty
                    : "@cf/black-forest-labs/flux-1-schnell";

                if (!string.IsNullOrWhiteSpace(dataUrl) && dataUrl.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
                {
                    return new EdgeImageResult(dataUrl, model);
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger?.LogWarning(ex, "Lỗi gọi AI Edge Image (lần {Attempt}).", attempt + 1);
                if (attempt == 0)
                {
                    await Task.Delay(400, ct);
                    continue;
                }
            }
        }

        return new EdgeImageResult(string.Empty, string.Empty);
    }

    private async Task<AiChatScriptResult> GenerateAiScriptAndVisualsAsync(
        string productRequest,
        string fallbackProductName,
        string fallbackPrice,
        string presenterStyleLabel,
        string targetAudience,
        string format,
        string tone,
        CancellationToken ct)
    {
        var chatUrl = Environment.GetEnvironmentVariable("AI_EDGE_CHAT_URL");
        if (string.IsNullOrWhiteSpace(chatUrl))
        {
            chatUrl = DefaultEdgeChatUrl;
        }

        var prompt =
            "Bạn là đạo diễn livestream TikTok Shop chuyên nghiệp tại Việt Nam.\n" +
            $"Yêu cầu sản phẩm từ người dùng: \"{productRequest}\"\n" +
            $"Tên sản phẩm gợi ý: \"{fallbackProductName}\"\n" +
            $"Giá gợi ý: \"{fallbackPrice}\"\n" +
            $"Phong cách người dẫn Live AI: \"{presenterStyleLabel}\"\n" +
            $"Khách hàng mục tiêu: \"{targetAudience}\"\n" +
            $"Định dạng: \"{format}\", Tông giọng: \"{tone}\"\n\n" +
            "Hãy trả về DUY NHẤT một JSON object hợp lệ (không giải thích, không markdown) theo đúng cấu trúc sau:\n" +
            "{\n" +
            "  \"customProductName\": \"Tên sản phẩm tiếng Việt ngắn gọn hấp dẫn (tối đa 55 ký tự)\",\n" +
            "  \"customPrice\": \"Giá hiển thị tiếng Việt (vd: 389.000đ)\",\n" +
            "  \"title\": \"Tiêu đề video TikTok tiếng Việt\",\n" +
            "  \"productVisualEn\": \"15-25 word photorealistic English visual description of the exact requested product for Flux image generation (materials, color, form, accessories)\",\n" +
            "  \"productDetailVisualEn\": \"15-25 word photorealistic English close-up lifestyle usage photo description of this exact product in action\",\n" +
            "  \"hashtags\": [\"#Hashtag1\", \"#Hashtag2\", \"#Hashtag3\", \"#Hashtag4\", \"#Hashtag5\"],\n" +
            "  \"scenes\": [\n" +
            "    {\"index\":1,\"startSec\":0,\"endSec\":5,\"phase\":\"Hook\",\"headline\":\"Tiêu đề cực hút 6-10 từ\",\"caption\":\"Nhãn phụ đề ngắn\",\"voiceoverVi\":\"Lời MC dẫn live tự nhiên hấp dẫn khoảng 18-28 từ\",\"visualCue\":\"Chỉ dẫn hình ảnh MC cầm sản phẩm\",\"badgeText\":\"LIVE DEAL\",\"accentHex\":\"#14b8a6\"},\n" +
            "    {\"index\":2,\"startSec\":5,\"endSec\":11,\"phase\":\"Nỗi đau\",\"headline\":\"...\",\"caption\":\"...\",\"voiceoverVi\":\"...\",\"visualCue\":\"...\",\"badgeText\":\"NỖI ĐAU\",\"accentHex\":\"#f97316\"},\n" +
            "    {\"index\":3,\"startSec\":11,\"endSec\":19,\"phase\":\"Demo sản phẩm\",\"headline\":\"...\",\"caption\":\"...\",\"voiceoverVi\":\"...\",\"visualCue\":\"...\",\"badgeText\":\"DEMO THẬT\",\"accentHex\":\"#0ea5e9\"},\n" +
            "    {\"index\":4,\"startSec\":19,\"endSec\":25,\"phase\":\"Bằng chứng & Giá ưu đãi\",\"headline\":\"...\",\"caption\":\"...\",\"voiceoverVi\":\"...\",\"visualCue\":\"...\",\"badgeText\":\"ƯU ĐÃI LIVE\",\"accentHex\":\"#6366f1\"},\n" +
            "    {\"index\":5,\"startSec\":25,\"endSec\":30,\"phase\":\"CTA chốt đơn\",\"headline\":\"...\",\"caption\":\"...\",\"voiceoverVi\":\"...\",\"visualCue\":\"...\",\"badgeText\":\"CHỐT ĐƠN NGAY\",\"accentHex\":\"#10b981\"}\n" +
            "  ]\n" +
            "}";

        var body = new
        {
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new[] { new { text = prompt } }
                }
            },
            generationConfig = new
            {
                temperature = 0.7,
                maxOutputTokens = 1200
            }
        };

        try
        {
            var client = CreateEdgeHttpClient();
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, chatUrl)
            {
                Content = JsonContent.Create(body)
            };
            httpReq.Headers.TryAddWithoutValidation("X-Vina-System", "PersonalOpsHub");

            using var resp = await client.SendAsync(httpReq, ct);
            if (!resp.IsSuccessStatusCode)
            {
                _logger?.LogWarning("AI Edge Chat trả về HTTP {StatusCode}.", (int)resp.StatusCode);
                return EmptyChatResult();
            }

            var rawResp = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(rawResp);
            var root = doc.RootElement;
            var modelVersion = root.TryGetProperty("modelVersion", out var mv) && mv.ValueKind == JsonValueKind.String
                ? mv.GetString() ?? "edge-ai-chat"
                : "edge-ai-chat";

            var textContent = ExtractChatText(root);
            if (string.IsNullOrWhiteSpace(textContent))
            {
                return EmptyChatResult(modelVersion);
            }

            var jsonCandidate = ExtractJsonObject(textContent);
            if (string.IsNullOrWhiteSpace(jsonCandidate))
            {
                return EmptyChatResult(modelVersion);
            }

            using var parsedDoc = ParseAiJson(jsonCandidate);
            var obj = parsedDoc.RootElement;

            var parsedName = GetJsonString(obj, "customProductName");
            var parsedPrice = GetJsonString(obj, "customPrice");
            var parsedTitle = GetJsonString(obj, "title");
            var visualEn = GetJsonString(obj, "productVisualEn");
            var detailEn = GetJsonString(obj, "productDetailVisualEn");

            var hashtags = new List<string>();
            if (obj.TryGetProperty("hashtags", out var tagsEl) && tagsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in tagsEl.EnumerateArray())
                {
                    var t = item.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(t))
                    {
                        hashtags.Add(t.StartsWith('#') ? t : $"#{t}");
                    }
                }
            }

            var scenes = new List<VideoSceneDto>();
            if (obj.TryGetProperty("scenes", out var scenesEl) && scenesEl.ValueKind == JsonValueKind.Array)
            {
                var idx = 0;
                foreach (var scEl in scenesEl.EnumerateArray())
                {
                    if (scEl.ValueKind != JsonValueKind.Object) continue;
                    var defaultStart = idx * 6;
                    var defaultEnd = (idx + 1) * 6;
                    var startSec = GetJsonInt(scEl, "startSec", defaultStart);
                    var endSec = GetJsonInt(scEl, "endSec", defaultEnd);
                    if (endSec <= startSec) endSec = startSec + 5;

                    var headline = GetJsonString(scEl, "headline");
                    var voiceover = GetJsonString(scEl, "voiceoverVi");
                    if (string.IsNullOrWhiteSpace(headline) && string.IsNullOrWhiteSpace(voiceover)) continue;

                    var accentHex = GetJsonString(scEl, "accentHex");
                    if (string.IsNullOrWhiteSpace(accentHex) || !accentHex.StartsWith('#') || accentHex.Length != 7)
                    {
                        accentHex = DefaultSceneAccents[idx % DefaultSceneAccents.Length];
                    }

                    scenes.Add(new VideoSceneDto
                    {
                        Index = idx + 1,
                        StartSec = startSec,
                        EndSec = endSec,
                        Phase = FallbackIfBlank(GetJsonString(scEl, "phase"), $"Cảnh {idx + 1}"),
                        Headline = FallbackIfBlank(headline, fallbackProductName),
                        Caption = FallbackIfBlank(GetJsonString(scEl, "caption"), $"Phân cảnh {idx + 1}"),
                        VoiceoverVi = FallbackIfBlank(voiceover, headline),
                        VisualCue = FallbackIfBlank(GetJsonString(scEl, "visualCue"), "Người dẫn Live AI giới thiệu sản phẩm cận cảnh"),
                        BadgeText = FallbackIfBlank(GetJsonString(scEl, "badgeText"), "AI LIVE"),
                        AccentHex = accentHex
                    });
                    idx++;
                    if (idx >= 5) break;
                }
            }

            return new AiChatScriptResult(
                FromAi: scenes.Count >= 4,
                ModelVersion: modelVersion,
                CustomProductName: parsedName,
                CustomPrice: parsedPrice,
                Title: parsedTitle,
                ProductVisualEn: visualEn,
                ProductDetailVisualEn: detailEn,
                Scenes: scenes,
                Hashtags: hashtags);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            _logger?.LogWarning(ex, "Không thể parse kịch bản từ AI Edge Chat, chuyển sang kịch bản dự phòng theo yêu cầu.");
            return EmptyChatResult();
        }
    }

    private static AiChatScriptResult EmptyChatResult(string modelVersion = "") =>
        new(false, modelVersion, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, new(), new());

    private static string ExtractChatText(JsonElement root)
    {
        if (root.TryGetProperty("candidates", out var cands) &&
            cands.ValueKind == JsonValueKind.Array &&
            cands.GetArrayLength() > 0)
        {
            var first = cands[0];
            if (first.TryGetProperty("content", out var content) &&
                content.TryGetProperty("parts", out var parts) &&
                parts.ValueKind == JsonValueKind.Array)
            {
                var sb = new StringBuilder();
                foreach (var p in parts.EnumerateArray())
                {
                    if (p.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String)
                    {
                        sb.Append(t.GetString());
                    }
                }
                return sb.ToString();
            }
        }
        return string.Empty;
    }

    // The model sometimes forgets the quotes around a hashtag or hex color, which used to discard the whole script.
    private static JsonDocument ParseAiJson(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return JsonDocument.Parse(UnquotedHashRegex.Replace(json, m => m.Groups[1].Success ? $"\"#{m.Groups[1].Value}\"" : m.Value));
        }
    }

    private static string ExtractJsonObject(string raw)
    {
        var cleaned = ThinkBlockRegex.Replace(raw, string.Empty).Trim();
        if (cleaned.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewLine = cleaned.IndexOf('\n');
            if (firstNewLine >= 0) cleaned = cleaned[(firstNewLine + 1)..];
            var lastFence = cleaned.LastIndexOf("```", StringComparison.Ordinal);
            if (lastFence >= 0) cleaned = cleaned[..lastFence];
            cleaned = cleaned.Trim();
        }

        var start = cleaned.IndexOf('{');
        var end = cleaned.LastIndexOf('}');
        if (start >= 0 && end > start)
        {
            return cleaned[start..(end + 1)];
        }
        return string.Empty;
    }

    private static string GetJsonString(JsonElement obj, string prop) =>
        obj.TryGetProperty(prop, out var el) && el.ValueKind == JsonValueKind.String
            ? (el.GetString() ?? string.Empty).Trim()
            : string.Empty;

    private static int GetJsonInt(JsonElement obj, string prop, int fallback)
    {
        if (!obj.TryGetProperty(prop, out var el)) return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var val)) return val;
        if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out var parsed)) return parsed;
        return fallback;
    }

    private static string FallbackIfBlank(string? value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static string NormalizePresenterStyle(string? raw)
    {
        var v = (raw ?? string.Empty).Trim().ToLowerInvariant();
        if (v.Contains("koc") || v.Contains("thanh lịch") || v.Contains("sang trọng") || v.Contains("elegant"))
            return "koc_elegant";
        if (v.Contains("tech") || v.Contains("công nghệ") || v.Contains("chuyên gia") || v.Contains("expert"))
            return "tech_expert";
        return "mc_youthful";
    }

    private static string GetPresenterStyleLabel(string styleKey) => styleKey switch
    {
        "koc_elegant" => "KOC Nữ thanh lịch cao cấp",
        "tech_expert" => "Nữ Chuyên gia Tech năng động",
        _ => "MC Nữ Việt Nam trẻ trung (Studio sáng)"
    };

    private static string BuildPresenterPrompt(string styleKey, string productVisualEn, string rawRequest = "")
    {
        var lowerReq = (rawRequest ?? string.Empty).ToLowerInvariant();
        var isChristmas = lowerReq.Contains("giáng sinh") || lowerReq.Contains("giang sinh") || lowerReq.Contains("noel") || lowerReq.Contains("christmas") || lowerReq.Contains("xmas");
        if (isChristmas)
        {
            return $"Vertical portrait photography of a stunningly beautiful young Vietnamese female livestream host in her early 20s, cheerful radiant smile, glowing natural makeup, wearing a stylish festive red and white Christmas knit outfit with cozy winter fur trim, inside a warm sparkling Christmas livestream studio decorated with a glowing Christmas tree, warm golden fairy lights bokeh, and soft ring light, gracefully holding and presenting {productVisualEn} toward the camera, photorealistic, 8k commercial portrait photography, crisp focus, natural skin texture, no text, no watermark";
        }

        return styleKey switch
        {
            "koc_elegant" =>
                $"Vertical portrait photography of a stunningly beautiful young Vietnamese female KOC livestream host in her mid-20s, radiant warm smile, silky long black hair, wearing a chic cream blazer, inside a luxury sunlit boutique livestream studio with soft ring light and warm bokeh background, gracefully holding and presenting {productVisualEn} toward the camera, photorealistic, 8k commercial studio photography, crisp focus, natural skin texture, no text, no watermark",
            "tech_expert" =>
                $"Vertical portrait photography of a charming, beautiful young Vietnamese female tech reviewer and livestream host in her mid-20s, confident warm smile, stylish modern smart-casual attire, bright clean modern tech review desk studio with subtle teal and warm softbox key lighting, holding and showcasing {productVisualEn} clearly to the camera, photorealistic, 8k commercial DSLR photography, sharp focus, no text, no watermark",
            _ =>
                $"Vertical portrait photography of a gorgeous young Vietnamese female livestream host in her early 20s, cheerful radiant smile, glowing natural makeup, stylish bright pastel outfit, modern TikTok livestream studio with soft ring light and clean aesthetic studio backdrop, holding and enthusiastically introducing {productVisualEn} toward the camera, photorealistic, 8k commercial portrait photography, sharp focus, no text, no watermark"
        };
    }

    private static string ExtractProductNameFromRequest(string rawRequest)
    {
        if (string.IsNullOrWhiteSpace(rawRequest))
        {
            return "Đèn LED màn hình chống chói bảo vệ mắt thế hệ mới";
        }
        var firstPart = rawRequest.Split([',', ';', '\n', '.'], StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault()?.Trim() ?? rawRequest;
        var priceIdx = firstPart.IndexOf("giá", StringComparison.OrdinalIgnoreCase);
        if (priceIdx > 6)
        {
            firstPart = firstPart[..priceIdx].Trim(' ', '-', ':');
        }
        return firstPart.Length > 68 ? firstPart[..68].Trim() : firstPart;
    }

    private static string ExtractPriceFromRequest(string rawRequest)
    {
        if (!string.IsNullOrWhiteSpace(rawRequest))
        {
            var m = PriceExtractRegex.Match(rawRequest);
            if (m.Success)
            {
                return m.Value.Trim();
            }
        }
        return "389.000đ";
    }

    private static string BuildFallbackEnglishVisual(string productName, string rawRequest)
    {
        var text = $"{productName} {rawRequest}".ToLowerInvariant();
        if (text.Contains("bao tay") || text.Contains("găng tay") || text.Contains("gang tay") || text.Contains("glove"))
        {
            var festive = text.Contains("giáng sinh") || text.Contains("giang sinh") || text.Contains("noel") || text.Contains("christmas")
                ? "festive Christmas red and cream snowflake-patterned "
                : "cozy winter ";
            return $"{festive}plush fleece-lined knitted winter gloves with touchscreen fingertips displayed beside a premium holiday gift box, pine sprigs, and warm golden Christmas bokeh lights";
        }
        if (text.Contains("đèn") && (text.Contains("màn hình") || text.Contains("led")))
            return "sleek matte black anti-glare LED computer monitor light bar with anodized aluminum alloy clamp mounted on a modern monitor, warm neutral studio illumination";
        if (text.Contains("tai nghe") || text.Contains("earbud") || text.Contains("headphone"))
            return "modern sleek wireless Bluetooth earbuds in a glossy charging case with metallic accents";
        if (text.Contains("son") || text.Contains("mỹ phẩm") || text.Contains("serum") || text.Contains("kem"))
            return "luxury modern skincare cosmetic serum bottle and lipstick packaging with minimalist glass design";
        if (text.Contains("máy xay") || text.Contains("cà phê") || text.Contains("pha") || text.Contains("bình giữ nhiệt"))
            return "sleek modern portable stainless steel coffee and beverage appliance with minimalist matte finish";
        if (text.Contains("ghế") || text.Contains("bàn") || text.Contains("giá đỡ"))
            return "ergonomic anodized aluminum desk accessory and adjustable stand on a clean modern workspace";
        if (text.Contains("massage") || text.Contains("máy hút"))
            return "compact modern ergonomic cordless home wellness and smart appliance in matte pearl finish";
        return $"modern premium lifestyle consumer product ({productName}) in sleek commercial studio packaging";
    }

    private static List<VideoSceneDto> BuildCustomFallbackScenes(
        string productName,
        string price,
        string rawRequest,
        string presenterStyleLabel)
    {
        var shortReq = rawRequest.Length > 110 ? rawRequest[..110].Trim() + "..." : rawRequest;
        return
        [
            new VideoSceneDto
            {
                Index = 1, StartSec = 0, EndSec = 5, Phase = "Hook",
                Headline = $"{productName} — Deal Live Cực Hời!",
                Caption = $"MC Live AI ({presenterStyleLabel}) mở đầu",
                VoiceoverVi = $"Cả nhà ơi dừng lại 5 giây xem ngay {productName} đang gây bão TikTok Live hôm nay giá chỉ {price}!",
                VisualCue = "Người dẫn Live AI tươi cười giơ sản phẩm chính diện trước ống kính",
                BadgeText = "LIVE DEAL",
                AccentHex = "#14b8a6"
            },
            new VideoSceneDto
            {
                Index = 2, StartSec = 5, EndSec = 11, Phase = "Nỗi đau",
                Headline = "Dùng hàng thường vừa mỏi vừa nhanh hỏng?",
                Caption = "Giải quyết triệt để bất tiện hàng ngày",
                VoiceoverVi = $"Ai hay dùng đồ cũ kém chất lượng chắc chắn từng khó chịu — đổi sang {productName} khác biệt ngay từ lần đầu!",
                VisualCue = "Cận cảnh sản phẩm góc studio kèm MC PiP phân tích nỗi đau",
                BadgeText = "NỖI ĐAU",
                AccentHex = "#f97316"
            },
            new VideoSceneDto
            {
                Index = 3, StartSec = 11, EndSec = 19, Phase = "Demo sản phẩm",
                Headline = "Trải nghiệm thực tế — Hoàn thiện sắc nét",
                Caption = shortReq,
                VoiceoverVi = $"Nhìn độ hoàn thiện chi tiết thực tế của {productName} này cả nhà: chắc tay, thiết kế sang gọn và cực kỳ dễ sử dụng.",
                VisualCue = "Ảnh cận cảnh chi tiết sản phẩm kết hợp MC Live AI hướng dẫn sử dụng",
                BadgeText = "DEMO THẬT",
                AccentHex = "#0ea5e9"
            },
            new VideoSceneDto
            {
                Index = 4, StartSec = 19, EndSec = 25, Phase = "Bằng chứng & Giá ưu đãi",
                Headline = $"Giá độc quyền phiên Live chỉ {price}",
                Caption = "Kiểm hàng trước khi nhận · Bảo hành 1 đổi 1",
                VoiceoverVi = $"Riêng trên phiên Live hôm nay giá chỉ {price}, kèm quà tặng và freeship tận nhà, kiểm tra kỹ rồi mới thanh toán!",
                VisualCue = "Hiển thị thẻ giá ưu đãi nổi bật cùng MC PiP xác nhận bảo hành",
                BadgeText = $"CHỈ {price.ToUpperInvariant()}",
                AccentHex = "#6366f1"
            },
            new VideoSceneDto
            {
                Index = 5, StartSec = 25, EndSec = 30, Phase = "CTA chốt đơn",
                Headline = "Bấm Giỏ Vàng Góc Trái Chốt Đơn Ngay!",
                Caption = "Số lượng ưu đãi có hạn trong phiên Live",
                VoiceoverVi = "Nhấn ngay giỏ hàng màu vàng góc trái màn hình để giữ suất ưu đãi trước khi hết mã freeship nha cả nhà ơi!",
                VisualCue = "Người dẫn Live AI toàn màn hình chỉ tay vào giỏ hàng chốt đơn",
                BadgeText = "CHỐT ĐƠN NGAY",
                AccentHex = "#10b981"
            }
        ];
    }

    private static List<string> BuildCustomHashtags(string productName, string rawRequest = "")
    {
        var tags = new List<string>
        {
            "#TikTokLiveVN",
            "#ReviewChanThat",
            "#SanDealLive",
            "#AIVideoStudio"
        };
        var lower = $"{productName} {rawRequest}".ToLowerInvariant();
        if (lower.Contains("giáng sinh") || lower.Contains("giang sinh") || lower.Contains("noel") || lower.Contains("christmas"))
        {
            tags.Add("#GiangSinh");
            tags.Add("#QuaNoel");
        }
        else if (lower.Contains("đèn") || lower.Contains("led") || lower.Contains("màn hình"))
            tags.Add("#DeskSetupVN");
        else if (lower.Contains("mỹ phẩm") || lower.Contains("son") || lower.Contains("serum"))
            tags.Add("#BeautyReviewVN");
        else
            tags.Add("#TikTokShopVN");
        return tags;
    }

    public VideoScriptResponse GenerateScript(
        VideoScriptRequest req,
        SupplierOffer offer,
        SupplierOfferEvaluatedDto eval)
    {
        var format = NormalizeFormat(req.Format);
        var tone = NormalizeTone(req.Tone);
        var salePrice = eval.TargetSalePriceVnd > 0 ? eval.TargetSalePriceVnd : eval.MarketPriceTikTokVn;
        var customHook = string.IsNullOrWhiteSpace(req.CustomHook) ? null : req.CustomHook.Trim();

        var hookLine = customHook ?? BuildHook(offer, eval, format, tone);
        var scenes = BuildScenes(offer, eval, salePrice, format, tone, hookLine);
        var totalDuration = scenes.Count > 0 ? scenes[^1].EndSec : 30;
        var srt = BuildSrt(scenes);
        var dockerScript = BuildDockerPipelineScript(offer, salePrice, totalDuration);

        var title = format switch
        {
            "before_after_20s" => $"[20s Before/After] {offer.ProductName} — Chuyển đổi góc dùng ngay",
            "compare_trap_30s" => $"[30s Bóc phốt giá] Vì sao {offer.ProductName} hàng xưởng khác hẳn hàng trôi nổi?",
            "livestream_60s" => $"[60s Pitch Live] Chốt deal {offer.ProductName} ({offer.SkuCode}) khung giờ vàng",
            _ => $"[30s Review Thật] {offer.ProductName} giá {salePrice:N0}đ có đáng tiền?"
        };

        var musicStyle = format switch
        {
            "before_after_20s" => "Lo-fi Beat chuyển Drop mạnh ở giây thứ 4 (118 BPM)",
            "compare_trap_30s" => "Ticking Bass kịch tính + Sound effect 'ting' khi chốt sự thật",
            "livestream_60s" => "Nhạc nền Pop Upbeat nhẹ dưới -24dB không lấn giọng MC",
            _ => "TikTok Trending Chill Tech / Lifestyle Beat (105 BPM)"
        };

        var hashtags = BuildHashtags(offer);

        return new VideoScriptResponse
        {
            SkuCode = offer.SkuCode,
            ProductName = offer.ProductName,
            Category = offer.Category,
            Format = format,
            Tone = tone,
            Title = title,
            TotalDurationSec = totalDuration,
            MusicStyle = musicStyle,
            Hashtags = hashtags,
            Scenes = scenes,
            SrtContent = srt,
            DockerPipelineScript = dockerScript
        };
    }

    private static string NormalizeFormat(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "before_after_20s" => "before_after_20s",
        "compare_trap_30s" => "compare_trap_30s",
        "livestream_60s" => "livestream_60s",
        _ => "tiktok_review_30s"
    };

    private static string NormalizeTone(string? raw) => (raw ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "genz_trend" => "genz_trend",
        "expert_review" => "expert_review",
        _ => "honest_deal"
    };

    private static string BuildHook(SupplierOffer offer, SupplierOfferEvaluatedDto eval, string format, string tone)
    {
        if (format == "compare_trap_30s")
        {
            return $"Đừng mua {offer.ProductName} giá rẻ trôi nổi nếu bạn chưa xem 15 giây kiểm chứng này!";
        }
        if (format == "before_after_20s")
        {
            return $"Đây là khác biệt trước và sau 10 giây khi thêm {offer.ProductName} vào góc sinh hoạt của bạn.";
        }
        if (format == "livestream_60s")
        {
            return $"Mọi người ơi dừng lại 5 giây xem deal {offer.ProductName} chuẩn xưởng {offer.BadgeTier} chỉ {eval.TargetSalePriceVnd:N0}đ!";
        }

        return tone switch
        {
            "genz_trend" => $"Tưởng không cần mà dùng rồi mới thấy {offer.ProductName} cứu rỗi thật sự luôn mấy bà ơi!",
            "expert_review" => $"Sau 7 ngày test thực tế {offer.ProductName} ({offer.WeightKg:0.##}kg), đây là 3 điểm mình chốt giữ lại dùng lâu dài.",
            _ => $"Cầm trên tay {offer.ProductName} giá {eval.TargetSalePriceVnd:N0}đ — nói thật ưu nhược điểm sau 1 tuần sử dụng!"
        };
    }

    private static List<VideoSceneDto> BuildScenes(
        SupplierOffer offer,
        SupplierOfferEvaluatedDto eval,
        decimal salePrice,
        string format,
        string tone,
        string hookLine)
    {
        var strengthPoint = eval.Strengths.FirstOrDefault() ?? $"Gọn nhẹ {offer.WeightKg:0.##}kg, độ hoàn thiện xưởng {offer.TrustScore:0.0} sao.";
        var comboText = string.IsNullOrWhiteSpace(offer.ComboIdea)
            ? "Mua kèm combo tiết kiệm thêm phí ship và nhận đủ phụ kiện."
            : offer.ComboIdea;

        if (format == "before_after_20s")
        {
            return new List<VideoSceneDto>
            {
                new()
                {
                    Index = 1, StartSec = 0, EndSec = 4, Phase = "Hook (Before)",
                    Headline = "BEFORE: Bừa bộn & bất tiện",
                    Caption = $"Trước khi có {offer.ProductName}",
                    VoiceoverVi = hookLine,
                    VisualCue = "Quay cận cảnh góc làm việc/nhà cửa đang lộn xộn trong ánh sáng hơi tối (rung nhẹ tạo cảm giác thật).",
                    BadgeText = "BEFORE",
                    AccentHex = "#dc2626"
                },
                new()
                {
                    Index = 2, StartSec = 4, EndSec = 10, Phase = "Transition (After)",
                    Headline = "AFTER: Gọn chỉ trong 3 giây",
                    Caption = "Bật sáng + đặt vào vị trí ngay lập tức",
                    VoiceoverVi = $"Chỉ cần lắp {offer.ProductName} vào là gọn mắt và tiện thao tác hơn hẳn.",
                    VisualCue = "Cắt cảnh theo nhịp drop nhạc, bật đèn keylight, vuốt tay đặt sản phẩm đúng vị trí.",
                    BadgeText = "AFTER 10S",
                    AccentHex = "#0f766e"
                },
                new()
                {
                    Index = 3, StartSec = 10, EndSec = 16, Phase = "Demo / Proof",
                    Headline = $"Trọng lượng {offer.WeightKg:0.##}kg · Hoàn thiện chắc tay",
                    Caption = strengthPoint,
                    VoiceoverVi = $"Điểm ăn tiền là {strengthPoint}",
                    VisualCue = "Quay slow-motion cận chất liệu, thử tải thực tế không cắt ghép.",
                    BadgeText = $"TRUST {offer.TrustScore:0.0}★",
                    AccentHex = "#0284c7"
                },
                new()
                {
                    Index = 4, StartSec = 16, EndSec = 20, Phase = "Offer / CTA",
                    Headline = $"Chốt ngay giỏ vàng {salePrice:N0}đ",
                    Caption = "Freeship + Đổi trả 7 ngày",
                    VoiceoverVi = $"Giá hôm nay chỉ {salePrice:N0}đ ngay giỏ hàng góc trái, bấm xem kẻo hết deal nhé!",
                    VisualCue = "Chỉ tay xuống góc trái màn hình nơi ghim giỏ hàng, hiện tem giá lớn.",
                    BadgeText = $"{salePrice:N0}Đ",
                    AccentHex = "#d97706"
                }
            };
        }

        if (format == "compare_trap_30s")
        {
            return new List<VideoSceneDto>
            {
                new()
                {
                    Index = 1, StartSec = 0, EndSec = 4, Phase = "Hook",
                    Headline = "ĐỪNG HAM RẺ MUA NHẦM!",
                    Caption = $"So sánh {offer.ProductName} hàng xưởng vs hàng mỏng",
                    VoiceoverVi = hookLine,
                    VisualCue = "Cầm 2 sản phẩm trên 2 tay đặt ngang khung hình, zoom nhanh vào chi tiết khác biệt.",
                    BadgeText = "CẢNH BÁO",
                    AccentHex = "#dc2626"
                },
                new()
                {
                    Index = 2, StartSec = 4, EndSec = 11, Phase = "Pain / Trap",
                    Headline = "Hàng rẻ mỏng nhẹ dễ hỏng sau 2 tuần",
                    Caption = "Nhựa giòn, sai lệch kích thước, không bảo hành",
                    VoiceoverVi = "Hàng trôi nổi trên sàn rẻ hơn vài chục nghìn nhưng nhẹ tênh, dùng vài hôm là rơ lỏng hoặc nứt gãy.",
                    VisualCue = "Bóp/gõ thử mẫu kém chất lượng để lộ tiếng rỗng, chèn chữ đỏ gạch chéo.",
                    BadgeText = "HÀNG TRÔI NỔI",
                    AccentHex = "#ea580c"
                },
                new()
                {
                    Index = 3, StartSec = 11, EndSec = 20, Phase = "Demo / Proof",
                    Headline = $"Chuẩn nguồn {offer.BadgeTier} ({offer.TrustScore:0.0}★)",
                    Caption = $"Nặng chuẩn {offer.WeightKg:0.##}kg · Tỷ lệ mua lại {offer.RepeatBuyerRatePct:0}%",
                    VoiceoverVi = $"Bản bên mình chọn lọc từ xưởng {offer.YearsInBusiness} năm kinh nghiệm: {strengthPoint}",
                    VisualCue = "Đặt lên cân tiểu ly quay rõ trọng lượng, test độ chắc và đóng gói hộp chuẩn.",
                    BadgeText = "CHUẨN XƯỞNG",
                    AccentHex = "#0f766e"
                },
                new()
                {
                    Index = 4, StartSec = 20, EndSec = 26, Phase = "Offer",
                    Headline = $"Giá hợp lý {salePrice:N0}đ — Đỡ tốn tiền mua lại",
                    Caption = comboText,
                    VoiceoverVi = $"Đầu tư đúng 1 lần chỉ {salePrice:N0}đ, ngoài ra còn có gợi ý combo cực hời: {comboText}",
                    VisualCue = "Hiển thị bảng giá so sánh và bộ combo đóng gói sẵn.",
                    BadgeText = "GIÁ THẬT",
                    AccentHex = "#0284c7"
                },
                new()
                {
                    Index = 5, StartSec = 26, EndSec = 30, Phase = "CTA",
                    Headline = "Bấm giỏ hàng góc trái — Kiểm hàng trước khi nhận",
                    Caption = $"Mã SKU: {offer.SkuCode}",
                    VoiceoverVi = "Mình ghim sẵn ở giỏ hàng góc trái, nhận hàng được kiểm tra kỹ rồi mới thanh toán nha!",
                    VisualCue = "Cười tươi, chỉ rõ mũi tên vào nút giỏ hàng TikTok.",
                    BadgeText = "CHỐT ĐƠN",
                    AccentHex = "#16a34a"
                }
            };
        }

        if (format == "livestream_60s")
        {
            return new List<VideoSceneDto>
            {
                new()
                {
                    Index = 1, StartSec = 0, EndSec = 8, Phase = "Hook Giờ Vàng",
                    Headline = $"DEAL LIVE: {offer.ProductName}",
                    Caption = "Ở lại 60 giây để lấy mã giảm giá giỏ live",
                    VoiceoverVi = hookLine,
                    VisualCue = "Host giơ sản phẩm ngang mặt, background sáng rõ, bảng giá ghi tay cầm sẵn.",
                    BadgeText = "LIVE DEAL",
                    AccentHex = "#dc2626"
                },
                new()
                {
                    Index = 2, StartSec = 8, EndSec = 22, Phase = "Nỗi Đau Khách Hàng",
                    Headline = $"Ai thuộc nhóm '{offer.Category}' đều gặp cảnh này",
                    Caption = offer.SubNiche,
                    VoiceoverVi = $"Anh chị nào hay làm việc hoặc sử dụng hàng ngày chắc chắn từng bực mình vì thiếu món {offer.SubNiche} gọn gàng như thế này.",
                    VisualCue = "Diễn tả tình huống bất tiện thường gặp rồi đưa sản phẩm vào giải quyết.",
                    BadgeText = offer.Category,
                    AccentHex = "#ea580c"
                },
                new()
                {
                    Index = 3, StartSec = 22, EndSec = 40, Phase = "Test Trực Tiếp Trên Live",
                    Headline = "Test thật không cắt ghép ngay tại bàn live",
                    Caption = strengthPoint,
                    VoiceoverVi = $"Em test trực tiếp luôn cho cả nhà xem nhé: {strengthPoint} Đặc biệt khách mua lại ở xưởng đạt tới {offer.RepeatBuyerRatePct:0}%!",
                    VisualCue = "Zoom camera gần tay host test 2-3 lần, đọc comment trả lời trực tiếp câu hỏi người xem.",
                    BadgeText = "TEST TRỰC TIẾP",
                    AccentHex = "#0f766e"
                },
                new()
                {
                    Index = 4, StartSec = 40, EndSec = 52, Phase = "Báo Giá & Combo",
                    Headline = $"Giá niêm yết {offer.MarketPriceTikTokVn:N0}đ ➔ Giá Live {salePrice:N0}đ",
                    Caption = comboText,
                    VoiceoverVi = $"Bình thường ngoài sàn bán {offer.MarketPriceTikTokVn:N0}đ, riêng phiên live hôm nay chỉ {salePrice:N0}đ. {comboText}",
                    VisualCue = "Gạch giá cũ trên bảng mica, khoanh tròn giá live và giơ thêm quà/combo.",
                    BadgeText = $"CHỈ {salePrice:N0}Đ",
                    AccentHex = "#d97706"
                },
                new()
                {
                    Index = 5, StartSec = 52, EndSec = 60, Phase = "Chốt Số Lượng & CTA",
                    Headline = "Chỉ còn 15 suất freeship trong 5 phút tới!",
                    Caption = $"Ghim số 01 · Mã {offer.SkuCode}",
                    VoiceoverVi = "Em mở đúng 15 suất giá này ở ghim số 01, anh chị bấm Mua ngay kẻo nhảy về giá gốc nhé!",
                    VisualCue = "Đếm ngược 5-4-3-2-1, nhấn vào ghim sản phẩm trên màn hình live.",
                    BadgeText = "GHIM SỐ 01",
                    AccentHex = "#16a34a"
                }
            };
        }

        // Default: tiktok_review_30s
        var outroVoice = tone == "genz_trend"
            ? $"Link mua uy tín mình ghim ở giỏ vàng góc trái chỉ {salePrice:N0}đ, chốt lẹ trước khi hết mã freeship nha!"
            : $"Giá tham khảo chỉ {salePrice:N0}đ ngay giỏ hàng góc trái. Cần mình test thêm món nào trong nhóm {offer.Category} cứ bình luận bên dưới nhé!";

        return new List<VideoSceneDto>
        {
            new()
            {
                Index = 1, StartSec = 0, EndSec = 4, Phase = "Hook (0–4s)",
                Headline = $"{offer.ProductName}",
                Caption = "Review thực tế sau 7 ngày sử dụng",
                VoiceoverVi = hookLine,
                VisualCue = "Cảnh mở hộp nhanh trong 1 giây + cầm sản phẩm quay góc nghiêng 45 độ bắt sáng.",
                BadgeText = "REVIEW THẬT",
                AccentHex = "#0f766e"
            },
            new()
            {
                Index = 2, StartSec = 4, EndSec = 11, Phase = "Pain / Context (4–11s)",
                Headline = $"Giải quyết đúng ngách: {offer.SubNiche}",
                Caption = "Nhỏ gọn nhưng giải quyết gọn vấn đề hàng ngày",
                VoiceoverVi = $"Trước đây loay hoay mãi vì đồ cũ cồng kềnh, từ lúc đổi sang {offer.ProductName} nặng chỉ {offer.WeightKg:0.##}kg thấy tiện hơn hẳn.",
                VisualCue = "Quay cảnh so sánh lúc chưa có và lúc đặt sản phẩm vào dùng thật.",
                BadgeText = $"{offer.WeightKg:0.##} KG",
                AccentHex = "#0284c7"
            },
            new()
            {
                Index = 3, StartSec = 11, EndSec = 20, Phase = "Demo / Proof (11–20s)",
                Headline = "Ưu điểm & Lưu ý thật lòng",
                Caption = strengthPoint,
                VoiceoverVi = $"Điểm ưng nhất là {strengthPoint} Tuy nhiên lưu ý nhỏ là bạn nhớ chọn đúng phân loại phù hợp nhu cầu nhé.",
                VisualCue = "Quay cận cảnh từng khớp nối, nút bấm hoặc chất liệu bề mặt dưới ánh sáng tự nhiên.",
                BadgeText = $"{offer.TrustScore:0.0}★ XƯỞNG",
                AccentHex = "#0d9488"
            },
            new()
            {
                Index = 4, StartSec = 20, EndSec = 26, Phase = "Offer / Combo (20–26s)",
                Headline = $"Giá chốt {salePrice:N0}đ (Thị trường {offer.MarketPriceTikTokVn:N0}đ)",
                Caption = comboText,
                VoiceoverVi = $"Mức giá {salePrice:N0}đ rất ổn áp trong tầm giá. Mẹo nhỏ: {comboText}",
                VisualCue = "Hiển thị thẻ giá so sánh trực quan và gói đóng hàng bọc xốp cẩn thận.",
                BadgeText = $"{salePrice:N0}Đ",
                AccentHex = "#d97706"
            },
            new()
            {
                Index = 5, StartSec = 26, EndSec = 30, Phase = "CTA (26–30s)",
                Headline = "Giỏ vàng góc trái · Giao nhanh 2–3 ngày",
                Caption = $"SKU: {offer.SkuCode}",
                VoiceoverVi = outroVoice,
                VisualCue = "Khép góc quay bằng cảnh dùng hoàn chỉnh, trỏ tay về biểu tượng giỏ hàng.",
                BadgeText = "MUA NGAY",
                AccentHex = "#16a34a"
            }
        };
    }

    private static string BuildSrt(List<VideoSceneDto> scenes)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < scenes.Count; i++)
        {
            var s = scenes[i];
            sb.AppendLine((i + 1).ToString());
            sb.AppendLine($"{FormatSrtTimestamp(s.StartSec)} --> {FormatSrtTimestamp(s.EndSec)}");
            sb.AppendLine(s.VoiceoverVi);
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    private static string FormatSrtTimestamp(int totalSeconds)
    {
        var ts = TimeSpan.FromSeconds(Math.Max(0, totalSeconds));
        return $"{ts.Hours:00}:{ts.Minutes:00}:{ts.Seconds:00},000";
    }

    private static string BuildDockerPipelineScript(SupplierOffer offer, decimal salePrice, int totalDurationSec)
    {
        var safeSku = offer.SkuCode.Replace("\"", "").Replace("'", "");
        var safeTitle = offer.ProductName.Replace("\"", "").Replace("'", "");

        return $@"# === 1. Dockerfile (Headless 9:16 FFmpeg Renderer) ===
FROM alpine:3.20
RUN apk add --no-cache ffmpeg ttf-dejavu fontconfig bash
WORKDIR /render
COPY render_ffmpeg.sh /render/render_ffmpeg.sh
RUN chmod +x /render_ffmpeg.sh
ENTRYPOINT [""/render/render_ffmpeg.sh""]

# === 2. render_ffmpeg.sh (Chạy: docker build -t ops-video . && docker run --rm -v $(pwd)/out:/out ops-video) ===
#!/usr/bin/env bash
set -euo pipefail

SKU=""{safeSku}""
TITLE=""{safeTitle}""
PRICE=""{salePrice:N0} VND""
DURATION=""{totalDurationSec}""

# Đầu vào: /in/broll.mp4 (video quay thô), /in/voice.mp3 (giọng đọc), /in/captions.srt (tải từ tab Kịch bản Video)
mkdir -p /out
ffmpeg -y \
  -i /in/broll.mp4 \
  -i /in/voice.mp3 \
  -t ""$DURATION"" \
  -vf ""scale=1080:1920:force_original_aspect_ratio=increase,crop=1080:1920,subtitles=/in/captions.srt:force_style='FontName=DejaVu Sans,FontSize=15,PrimaryColour=&H00FFFFFF,OutlineColour=&H00000000,BorderStyle=1,Outline=2,Alignment=2,MarginV=110',drawtext=fontfile=/usr/share/fonts/ttf-dejavu/DejaVuSans-Bold.ttf:text='$TITLE | $PRICE':fontcolor=white:fontsize=34:box=1:boxcolor=0x0f766ecc:boxborderw=14:x=(w-text_w)/2:y=96"" \
  -map 0:v:0 -map 1:a:0 \
  -c:v libx264 -preset fast -crf 21 -pix_fmt yuv420p \
  -c:a aac -b:a 160k -movflags +faststart \
  ""/out/${{SKU}}_9x16.mp4""

echo ""Render hoan tat: /out/${{SKU}}_9x16.mp4""";
    }

    private static List<string> BuildHashtags(SupplierOffer offer)
    {
        var tags = new List<string>
        {
            "#ReviewChanThat",
            "#TikTokShopVN",
            "#HangTrungNoiDia",
            "#GiaXuong1688"
        };

        if (offer.Category.Contains("Công nghệ")) tags.Add("#DeskSetupVN");
        else if (offer.Category.Contains("Gia dụng")) tags.Add("#GiaDungThongMinh");
        else if (offer.Category.Contains("Livestream")) tags.Add("#ThietBiLivestream");
        else if (offer.Category.Contains("Ô tô")) tags.Add("#PhuKienOTo");
        else if (offer.Category.Contains("Mẹ & Bé")) tags.Add("#MeVaBe");
        else if (offer.Category.Contains("Decor")) tags.Add("#DecorPhongNgu");
        else tags.Add("#DealHoiMoiNgay");

        return tags;
    }
}
