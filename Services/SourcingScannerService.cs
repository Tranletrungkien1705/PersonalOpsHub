using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ quét thị trường nguồn hàng 1688–TikTok công khai có bảo vệ cooldown 25s và giới hạn lưu tối đa 30 log gần nhất.
/// </summary>
public sealed class SourcingScannerService
{
    public const int CooldownSeconds = 25;
    private const int MaxStoredLogs = 30;

    private readonly SemaphoreSlim _scanLock = new(1, 1);
    private DateTime _lastPublicScanUtc = DateTime.MinValue;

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
