using System.Text;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Tạo kịch bản video dọc 9:16 chuẩn TikTok/Reels cho từng SKU kèm phụ đề .SRT và Dockerfile + FFmpeg pipeline render tự động.
/// </summary>
public sealed class VideoScriptService
{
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
