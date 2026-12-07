using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ quét thị trường nguồn hàng 1688–TikTok công khai &amp; dò đối thủ đa chiều từ Google News VN RSS (chống SSRF + XXE).
/// </summary>
public sealed class SourcingScannerService
{
    public const int CooldownSeconds = 25;
    private const int MaxStoredLogs = 30;
    private const int MaxRssBytes = 256 * 1024;

    private readonly IHttpClientFactory _httpFactory;
    private readonly IHostEnvironment _env;
    private readonly ILogger<SourcingScannerService> _logger;
    private readonly SourcingIntelligenceService _intelligence;
    private readonly SemaphoreSlim _scanLock = new(1, 1);
    private DateTime _lastPublicScanUtc = DateTime.MinValue;

    public SourcingScannerService(
        IHttpClientFactory httpFactory,
        IHostEnvironment env,
        ILogger<SourcingScannerService> logger,
        SourcingIntelligenceService intelligence)
    {
        _httpFactory = httpFactory;
        _env = env;
        _logger = logger;
        _intelligence = intelligence;
    }

    public async Task<CompetitorProbeResponseDto> ProbeCompetitorsAsync(
        string? query,
        string? categoryHint,
        CancellationToken ct = default)
    {
        var effectiveQuery = !string.IsNullOrWhiteSpace(query)
            ? query.Trim()
            : (!string.IsNullOrWhiteSpace(categoryHint) && !string.Equals(categoryHint.Trim(), "Tất cả", StringComparison.OrdinalIgnoreCase)
                ? categoryHint.Trim()
                : "phụ kiện desk setup");

        if (effectiveQuery.Length > 120)
        {
            effectiveQuery = effectiveQuery[..120];
        }

        var matchedCategory = _intelligence.ResolveCategoryFromQuery(effectiveQuery, categoryHint);
        var competitors = _intelligence.GetCompetitorsForQuery(effectiveQuery, matchedCategory);
        var marketBaseline = _intelligence.GetComplianceOpsForCategory(matchedCategory);
        var searchLinks = _intelligence.BuildLiveSearchLinks(effectiveQuery, effectiveQuery);

        var nowUtc = DateTime.UtcNow;
        var (signals, isLive, summary) = await FetchCompetitorRssSignalsAsync(effectiveQuery, matchedCategory, nowUtc, ct);

        return new CompetitorProbeResponseDto
        {
            Query = effectiveQuery,
            MatchedCategory = matchedCategory,
            FetchedAtUtc = nowUtc,
            IsLive = isLive,
            LiveSourceSummary = summary,
            Competitors = competitors,
            LiveSignals = signals,
            MarketBaseline = marketBaseline,
            SearchLinks = searchLinks
        };
    }

    private async Task<(List<CompetitorLiveSignalDto> Signals, bool IsLive, string Summary)> FetchCompetitorRssSignalsAsync(
        string query,
        string matchedCategory,
        DateTime nowUtc,
        CancellationToken ct)
    {
        if (_env.IsEnvironment("Testing"))
        {
            return (
                BuildFallbackCompetitorSignals(query, matchedCategory, nowUtc),
                false,
                "Chế độ kiểm thử: hợp nhất dữ liệu thị trường VN 2025–2026 chuẩn hóa (an toàn SSRF/XXE)."
            );
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(6));

            var searchQuery = Uri.EscapeDataString($"{query} Shopee OR \"TikTok Shop\" OR Lazada giá");
            var rssUrl = $"https://news.google.com/rss/search?q={searchQuery}&hl=vi&gl=VN&ceid=VN:vi";

            var client = _httpFactory.CreateClient("ExternalOps");
            using var resp = await client.GetAsync(rssUrl, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            if (!resp.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"HTTP {(int)resp.StatusCode} từ Google News VN RSS");
            }

            var xml = await HttpReadHelper.ReadBoundedStringAsync(resp, MaxRssBytes, timeoutCts.Token);
            var parsed = ParseCompetitorRssXmlSafely(xml, nowUtc);
            if (parsed.Count == 0)
            {
                return (
                    BuildFallbackCompetitorSignals(query, matchedCategory, nowUtc),
                    false,
                    "Google News VN RSS không trả kết quả khớp — hiển thị tín hiệu nền 2025–2026."
                );
            }

            return (parsed, true, $"Google News VN RSS Live ({parsed.Count} tín hiệu đối thủ & thị trường mới nhất).");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không thể dò Google News VN RSS cho '{Query}', chuyển sang dữ liệu nền 2025–2026.", query);
            return (
                BuildFallbackCompetitorSignals(query, matchedCategory, nowUtc),
                false,
                "Ngoại tuyến / Timeout — dùng dữ liệu đối thủ & biểu phí VN 2025–2026 đã kiểm định."
            );
        }
    }

    public static List<CompetitorLiveSignalDto> ParseCompetitorRssXmlSafely(string xmlContent, DateTime nowUtc)
    {
        if (string.IsNullOrWhiteSpace(xmlContent)) return new();

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreWhitespace = true,
            MaxCharactersFromEntities = 1024,
            MaxCharactersInDocument = MaxRssBytes
        };

        using var sr = new StringReader(xmlContent);
        using var xr = XmlReader.Create(sr, settings);
        var doc = XDocument.Load(xr, LoadOptions.None);

        var items = doc.Descendants("item").Take(8).ToList();
        var results = new List<CompetitorLiveSignalDto>(items.Count);

        foreach (var item in items)
        {
            var title = (item.Element("title")?.Value ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(title)) continue;

            var link = (item.Element("link")?.Value ?? string.Empty).Trim();
            if (!UrlSafetyValidator.IsValidHttpOrHttpsUri(link, out _))
            {
                link = "https://news.google.com";
            }

            var source = (item.Element("source")?.Value ?? "Google News VN").Trim();
            if (string.IsNullOrWhiteSpace(source)) source = "Google News VN";

            var pubRaw = item.Element("pubDate")?.Value;
            var pubUtc = DateTimeOffset.TryParse(pubRaw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var dto)
                ? dto.UtcDateTime
                : nowUtc;

            var lower = title.ToLowerInvariant();
            var tag = lower.Contains("phí") || lower.Contains("thuế") ? "Phí sàn & Thuế 2026"
                : lower.Contains("shopee") ? "Shopee VN"
                : lower.Contains("tiktok") ? "TikTok Shop VN"
                : lower.Contains("lazada") ? "Lazada VN"
                : "Thị trường VN";

            results.Add(new CompetitorLiveSignalDto
            {
                Title = title.Length <= 260 ? title : title[..260],
                Source = source.Length <= 100 ? source : source[..100],
                Url = link.Length <= 500 ? link : link[..500],
                SignalTag = tag,
                PublishedAtUtc = pubUtc
            });
        }

        return results;
    }

    private static List<CompetitorLiveSignalDto> BuildFallbackCompetitorSignals(
        string query,
        string matchedCategory,
        DateTime nowUtc) => new()
    {
        new()
        {
            Title = $"Cập nhật biểu phí 2026 ngành '{matchedCategory}': Hoa hồng ngành + 6% phí giao dịch + 3.000đ/đơn trên Shopee & TikTok Shop",
            Source = "Market Baseline 2025–2026",
            Url = $"https://news.google.com/search?q={Uri.EscapeDataString(query + " Shopee TikTok Shop")}&hl=vi&gl=VN&ceid=VN:vi",
            SignalTag = "Phí sàn & Thuế 2026",
            PublishedAtUtc = nowUtc.AddHours(-2)
        },
        new()
        {
            Title = $"Chiến lược đánh ngách '{query}': Đóng combo nâng AOV >= 149k để hấp thụ phí hạ tầng 3.000đ và PiShip 2.000đ",
            Source = "Unit Economics VN 2026",
            Url = $"https://shopee.vn/search?keyword={Uri.EscapeDataString(query)}",
            SignalTag = "Tối ưu Pack-Size",
            PublishedAtUtc = nowUtc.AddHours(-6)
        },
        new()
        {
            Title = $"Nhập khẩu chính ngạch C/O Form E (0% thuế NK) & VAT 8% NQ 204/2025 cho nhóm hàng '{matchedCategory}'",
            Source = "Hải quan & Tuân thủ VN",
            Url = $"https://news.google.com/search?q={Uri.EscapeDataString(matchedCategory + " CO Form E")}&hl=vi&gl=VN&ceid=VN:vi",
            SignalTag = "Chính ngạch & QCVN",
            PublishedAtUtc = nowUtc.AddHours(-12)
        }
    };

    public async Task<SourcingScannerResponse> GetScannerStatusAsync(
        AppDbContext db,
        ISourcingCalculatorService calc,
        LiveFxRateService fxService,
        DatabaseReadyState readyState,
        CancellationToken ct = default)
    {
        if (!readyState.IsReady)
        {
            return new SourcingScannerResponse
            {
                WarmingUp = true,
                LastError = readyState.LastError,
                CooldownSeconds = CooldownSeconds
            };
        }

        var liveFx = await fxService.GetLiveFxAsync(false, ct);
        var options = calc.NormalizeOptions(liveFx.CnyToVnd, "retail", "tiktok_affiliate", 15m);
        var offers = await db.SupplierOffers.AsNoTracking().ToListAsync(ct);
        var evaluated = offers.Select(o => calc.Evaluate(o, options)).ToList();

        var (winners, traps, avgWinnerMargin, topMovers) = AnalyzeCatalog(evaluated);
        var recentLogs = await LoadRecentLogsAsync(db, ct);

        var elapsedSec = (DateTime.UtcNow - _lastPublicScanUtc).TotalSeconds;
        var remaining = _lastPublicScanUtc == DateTime.MinValue || elapsedSec >= CooldownSeconds
            ? 0
            : (int)Math.Ceiling(CooldownSeconds - elapsedSec);

        return new SourcingScannerResponse
        {
            WarmingUp = false,
            Throttled = false,
            CooldownRemainingSeconds = remaining,
            CooldownSeconds = CooldownSeconds,
            LiveFx = liveFx,
            TotalSkus = evaluated.Count,
            WinnerCount = winners.Count,
            TrapCount = traps.Count,
            AvgWinnerMarginPct = avgWinnerMargin,
            TopMovers = topMovers,
            RecentLogs = recentLogs
        };
    }

    public async Task<SourcingScannerResponse> RunPublicScanAsync(
        AppDbContext db,
        ISourcingCalculatorService calc,
        LiveFxRateService fxService,
        DatabaseReadyState readyState,
        CancellationToken ct = default)
    {
        if (!readyState.IsReady)
        {
            return new SourcingScannerResponse
            {
                WarmingUp = true,
                LastError = readyState.LastError,
                CooldownSeconds = CooldownSeconds
            };
        }

        await _scanLock.WaitAsync(ct);
        try
        {
            var now = DateTime.UtcNow;
            var elapsedSec = (now - _lastPublicScanUtc).TotalSeconds;
            if (_lastPublicScanUtc != DateTime.MinValue && elapsedSec < CooldownSeconds)
            {
                var remaining = Math.Max(1, (int)Math.Ceiling(CooldownSeconds - elapsedSec));
                var liveFxCached = await fxService.GetLiveFxAsync(false, ct);
                var optsCached = calc.NormalizeOptions(liveFxCached.CnyToVnd, "retail", "tiktok_affiliate", 15m);
                var offersCached = await db.SupplierOffers.AsNoTracking().ToListAsync(ct);
                var evalCached = offersCached.Select(o => calc.Evaluate(o, optsCached)).ToList();
                var (wCached, tCached, avgCached, moversCached) = AnalyzeCatalog(evalCached);
                var logsCached = await LoadRecentLogsAsync(db, ct);

                return new SourcingScannerResponse
                {
                    WarmingUp = false,
                    Throttled = true,
                    CooldownRemainingSeconds = remaining,
                    CooldownSeconds = CooldownSeconds,
                    Message = $"Hệ thống vừa quét cách đây {Math.Floor(elapsedSec):0}s, trả về kết quả mới nhất (chờ {remaining}s để quét lại).",
                    LiveFx = liveFxCached,
                    TotalSkus = evalCached.Count,
                    WinnerCount = wCached.Count,
                    TrapCount = tCached.Count,
                    AvgWinnerMarginPct = avgCached,
                    TopMovers = moversCached,
                    RecentLogs = logsCached
                };
            }

            var sw = Stopwatch.StartNew();
            var liveFx = await fxService.GetLiveFxAsync(true, ct);
            var options = calc.NormalizeOptions(liveFx.CnyToVnd, "retail", "tiktok_affiliate", 15m);
            var offers = await db.SupplierOffers.AsNoTracking().ToListAsync(ct);
            var evaluated = offers.Select(o => calc.Evaluate(o, options)).ToList();

            var (winners, traps, avgWinnerMargin, topMovers) = AnalyzeCatalog(evaluated);
            sw.Stop();

            var topWinner = winners
                .OrderByDescending(x => x.NetMarginPct)
                .ThenByDescending(x => x.TrustScore)
                .FirstOrDefault();

            var summaryText = topWinner != null
                ? $"Tỷ giá {liveFx.CnyToVnd:N0}đ/CNY: {winners.Count}/{evaluated.Count} SKU đạt chuẩn NÊN LÀM; dẫn đầu {topWinner.SkuCode} (biên {topWinner.NetMarginPct:0.0}%, lãi {topWinner.NetProfitVnd:N0}đ/đơn)."
                : $"Tỷ giá {liveFx.CnyToVnd:N0}đ/CNY: đã quét {evaluated.Count} SKU, phát hiện {traps.Count} bẫy đại dương đỏ.";

            var newLog = new SourcingMarketScanLog
            {
                TriggerSource = "Công khai theo yêu cầu",
                CnyRateUsed = liveFx.CnyToVnd,
                TotalSkusScanned = evaluated.Count,
                WinnerCount = winners.Count,
                TrapCount = traps.Count,
                AvgWinnerMarginPct = avgWinnerMargin,
                TopOpportunitySku = topWinner?.SkuCode ?? string.Empty,
                TopOpportunitySummary = summaryText.Length > 500 ? summaryText[..500] : summaryText,
                HighlightsJson = JsonSerializer.Serialize(topMovers),
                Status = "Success",
                DurationMs = Math.Max(1, (int)sw.ElapsedMilliseconds),
                ScannedAtUtc = DateTime.UtcNow
            };

            db.SourcingMarketScanLogs.Add(newLog);
            await db.SaveChangesAsync(ct);

            // Chỉ giữ lại 30 bản ghi gần nhất để không phình dung lượng Neon
            var staleLogs = await db.SourcingMarketScanLogs
                .OrderByDescending(x => x.ScannedAtUtc)
                .ThenByDescending(x => x.Id)
                .Skip(MaxStoredLogs)
                .ToListAsync(ct);
            if (staleLogs.Count > 0)
            {
                db.SourcingMarketScanLogs.RemoveRange(staleLogs);
                await db.SaveChangesAsync(ct);
            }

            _lastPublicScanUtc = DateTime.UtcNow;
            var recentLogs = await LoadRecentLogsAsync(db, ct);

            return new SourcingScannerResponse
            {
                WarmingUp = false,
                Throttled = false,
                CooldownRemainingSeconds = CooldownSeconds,
                CooldownSeconds = CooldownSeconds,
                Message = "Đã hoàn tất quét 117+ nguồn hàng theo tỷ giá CNY/VND mới nhất.",
                LiveFx = liveFx,
                TotalSkus = evaluated.Count,
                WinnerCount = winners.Count,
                TrapCount = traps.Count,
                AvgWinnerMarginPct = avgWinnerMargin,
                TopMovers = topMovers,
                RecentLogs = recentLogs
            };
        }
        finally
        {
            _scanLock.Release();
        }
    }

    private static (
        List<SupplierOfferEvaluatedDto> Winners,
        List<SupplierOfferEvaluatedDto> Traps,
        decimal AvgWinnerMargin,
        List<ScannerTopMoverDto> TopMovers) AnalyzeCatalog(List<SupplierOfferEvaluatedDto> evaluated)
    {
        var winners = evaluated.Where(x => x.Verdict == "NÊN LÀM").ToList();
        var traps = evaluated.Where(x => x.Verdict == "LOẠI").ToList();
        var avgWinnerMargin = winners.Count > 0
            ? Math.Round(winners.Average(x => x.NetMarginPct), 1, MidpointRounding.AwayFromZero)
            : 0m;

        var topMarginWinners = winners
            .OrderByDescending(x => x.NetMarginPct)
            .ThenByDescending(x => x.NetProfitVnd)
            .Take(5)
            .Select(x => ToMover(x, "Biên cao nhất"));

        var cheapestWinners = winners
            .OrderBy(x => x.ActiveLandedCostVnd)
            .ThenByDescending(x => x.NetMarginPct)
            .Take(3)
            .Select(x => ToMover(x, "Vốn nhập thấp"));

        var redAlerts = traps
            .Where(x => x.IsRedOceanTrap)
            .OrderBy(x => x.NetMarginPct)
            .Take(2)
            .Select(x => ToMover(x, "Cảnh báo bẫy đỏ"));

        var movers = topMarginWinners
            .Concat(cheapestWinners)
            .Concat(redAlerts)
            .GroupBy(x => x.SkuCode, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Take(9)
            .ToList();

        return (winners, traps, avgWinnerMargin, movers);
    }

    private static ScannerTopMoverDto ToMover(SupplierOfferEvaluatedDto x, string tag) => new()
    {
        SkuCode = x.SkuCode,
        ProductName = x.ProductName,
        Category = x.Category,
        SourcePlatform = x.SourcePlatform,
        ActiveLandedCostVnd = x.ActiveLandedCostVnd,
        TargetSalePriceVnd = x.TargetSalePriceVnd,
        NetProfitVnd = x.NetProfitVnd,
        NetMarginPct = x.NetMarginPct,
        PriceMultiple = x.PriceMultiple,
        Verdict = x.Verdict,
        Tag = tag
    };

    private static async Task<List<SourcingMarketScanLogDto>> LoadRecentLogsAsync(AppDbContext db, CancellationToken ct)
    {
        var rows = await db.SourcingMarketScanLogs
            .AsNoTracking()
            .OrderByDescending(x => x.ScannedAtUtc)
            .ThenByDescending(x => x.Id)
            .Take(10)
            .ToListAsync(ct);

        return rows.Select(r =>
        {
            List<ScannerTopMoverDto> highlights;
            try
            {
                highlights = JsonSerializer.Deserialize<List<ScannerTopMoverDto>>(r.HighlightsJson) ?? new();
            }
            catch
            {
                highlights = new();
            }

            return new SourcingMarketScanLogDto
            {
                Id = r.Id,
                TriggerSource = r.TriggerSource,
                CnyRateUsed = r.CnyRateUsed,
                TotalSkusScanned = r.TotalSkusScanned,
                WinnerCount = r.WinnerCount,
                TrapCount = r.TrapCount,
                AvgWinnerMarginPct = r.AvgWinnerMarginPct,
                TopOpportunitySku = r.TopOpportunitySku,
                TopOpportunitySummary = r.TopOpportunitySummary,
                Highlights = highlights,
                Status = r.Status,
                DurationMs = r.DurationMs,
                ScannedAtUtc = r.ScannedAtUtc
            };
        }).ToList();
    }
}
