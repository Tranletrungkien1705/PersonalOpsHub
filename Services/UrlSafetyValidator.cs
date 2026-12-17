// [Polytail-Compacted]
using System.Net;
using PersonalOpsHub.Interfaces;
using VinaCore.Core.Security;

namespace PersonalOpsHub.Services;

/// <summary>
/// Thin adapter delegating SSRF URL/host validation to VinaCore.Core.Security.VinaUrlSafetyValidator.
/// </summary>
public class UrlSafetyValidator : IUrlSafetyValidator
{
    private readonly ILogger<UrlSafetyValidator> _logger;

    public UrlSafetyValidator(ILogger<UrlSafetyValidator> logger)
    {
        _logger = logger;
    }

    public static bool IsValidHttpOrHttpsUri(string? rawUrl, out Uri? uri) =>
        VinaUrlSafetyValidator.IsValidHttpOrHttpsUri(rawUrl, out uri);

    public Task<(bool IsSafe, string? Reason)> ValidatePublicHttpUrlAsync(string? rawUrl, CancellationToken ct = default) =>
        VinaUrlSafetyValidator.ValidatePublicHttpUrlAsync(rawUrl, _logger, ct);

    public Task<(bool IsSafe, string? Reason)> ValidatePublicHostAsync(string? rawHost, CancellationToken ct = default) =>
        VinaUrlSafetyValidator.ValidatePublicHostAsync(rawHost, _logger, ct);

    public static bool IsPrivateOrReservedIp(IPAddress ip) =>
        VinaUrlSafetyValidator.IsPrivateOrReservedIp(ip);
}
