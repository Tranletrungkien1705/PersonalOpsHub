using System.Text.Json;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ đồng bộ tỷ giá CNY/VND và USD/VND trực tiếp từ open.er-api.com (cache 30 phút, fallback 3550đ).
/// </summary>
public sealed class LiveFxRateService
{
    private const decimal FallbackCnyToVnd = 3550m;
    private const decimal FallbackUsdToVnd = 25450m;
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(30);

    private readonly IHttpClientFactory _httpFactory;
    private readonly IHostEnvironment _env;
    private readonly ILogger<LiveFxRateService> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private volatile LiveFxRateDto? _cached;

    public LiveFxRateService(
        IHttpClientFactory httpFactory,
        IHostEnvironment env,
        ILogger<LiveFxRateService> logger)
    {
        _httpFactory = httpFactory;
        _env = env;
        _logger = logger;
    }

    public async Task<LiveFxRateDto> GetLiveFxAsync(bool forceRefresh = false, CancellationToken ct = default)
    {
        if (!forceRefresh && _cached != null && (DateTime.UtcNow - _cached.FetchedAtUtc) < CacheTtl)
        {
            return _cached;
        }

        await _lock.WaitAsync(ct);
        try
        {
            if (!forceRefresh && _cached != null && (DateTime.UtcNow - _cached.FetchedAtUtc) < CacheTtl)
            {
                return _cached;
            }

            if (_env.IsEnvironment("Testing"))
            {
                _cached = new LiveFxRateDto
                {
                    CnyToVnd = FallbackCnyToVnd,
                    UsdToVnd = FallbackUsdToVnd,
                    Source = "Fallback (Testing)",
                    FetchedAtUtc = DateTime.UtcNow,
                    IsLive = false
                };
                return _cached;
            }

            var client = _httpFactory.CreateClient("ExternalOps");
            using var resp = await client.GetAsync("https://open.er-api.com/v6/latest/CNY", HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"HTTP {(int)resp.StatusCode} từ open.er-api.com");
            }

            var body = await HttpReadHelper.ReadBoundedStringAsync(resp, 128 * 1024, ct);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            if (!root.TryGetProperty("rates", out var rates) ||
                !rates.TryGetProperty("VND", out var vndEl) ||
                !vndEl.TryGetDecimal(out var rawVnd) ||
                rawVnd <= 0)
            {
                throw new InvalidOperationException("Phản hồi open.er-api.com không chứa tỷ giá VND hợp lệ.");
            }

            decimal usdToVnd = FallbackUsdToVnd;
            if (rates.TryGetProperty("USD", out var usdEl) && usdEl.TryGetDecimal(out var rawUsd) && rawUsd > 0)
            {
                usdToVnd = Math.Round(rawVnd / rawUsd, 0, MidpointRounding.AwayFromZero);
            }

            var clampedCnyToVnd = Math.Clamp(
                Math.Round(rawVnd, 0, MidpointRounding.AwayFromZero),
                2500m,
                5000m);

            _cached = new LiveFxRateDto
            {
                CnyToVnd = clampedCnyToVnd,
                UsdToVnd = usdToVnd,
                Source = "open.er-api.com (Live CNY/VND)",
                FetchedAtUtc = DateTime.UtcNow,
                IsLive = true
            };
            return _cached;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không lấy được tỷ giá Live CNY/VND, sử dụng tỷ giá dự phòng.");
            if (_cached != null)
            {
                return new LiveFxRateDto
                {
                    CnyToVnd = _cached.CnyToVnd,
                    UsdToVnd = _cached.UsdToVnd,
                    Source = $"{_cached.Source} (Cache dự phòng)",
                    FetchedAtUtc = _cached.FetchedAtUtc,
                    IsLive = false
                };
            }

            return new LiveFxRateDto
            {
                CnyToVnd = FallbackCnyToVnd,
                UsdToVnd = FallbackUsdToVnd,
                Source = "Fallback (3550đ/CNY)",
                FetchedAtUtc = DateTime.UtcNow,
                IsLive = false
            };
        }
        finally
        {
            _lock.Release();
        }
    }
}
