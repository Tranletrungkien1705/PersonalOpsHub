using System.Net;
using System.Net.Sockets;
using PersonalOpsHub.Interfaces;

namespace PersonalOpsHub.Services;

/// <summary>
/// Bộ kiểm tra an toàn URL chống SSRF cho CustomHttpWebhook và tích hợp ngoài.
/// </summary>
public class UrlSafetyValidator : IUrlSafetyValidator
{
    private readonly ILogger<UrlSafetyValidator> _logger;

    public UrlSafetyValidator(ILogger<UrlSafetyValidator> logger)
    {
        _logger = logger;
    }

    public async Task<(bool IsSafe, string? Reason)> ValidatePublicHttpUrlAsync(string? rawUrl, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            return (false, "URL không được để trống.");
        }

        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri))
        {
            return (false, "Định dạng URL không hợp lệ.");
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return (false, "Chỉ cho phép giao thức HTTP hoặc HTTPS.");
        }

        var host = uri.Host.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(host) ||
            host == "localhost" ||
            host.EndsWith(".localhost") ||
            host.EndsWith(".local") ||
            host.EndsWith(".internal") ||
            host == "metadata.google.internal")
        {
            return (false, $"Từ chối host nội bộ hoặc metadata: {host}");
        }

        if (IPAddress.TryParse(host, out var directIp))
        {
            return IsPrivateOrReservedIp(directIp)
                ? (false, $"Từ chối địa chỉ IP nội bộ/đặc biệt: {directIp}")
                : (true, null);
        }

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(host, ct);
            if (addresses.Length == 0)
            {
                return (false, $"Không phân giải được DNS cho host: {host}");
            }

            foreach (var addr in addresses)
            {
                if (IsPrivateOrReservedIp(addr))
                {
                    return (false, $"Host {host} phân giải tới IP nội bộ không hợp lệ ({addr}).");
                }
            }

            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không thể phân giải DNS cho URL kiểm tra an toàn: {Host}", host);
            return (false, $"Lỗi phân giải DNS cho host {host}: {ex.Message}");
        }
    }

    private static bool IsPrivateOrReservedIp(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip)) return true;

        if (ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = ip.GetAddressBytes();
            if (bytes[0] == 0) return true; // 0.0.0.0/8
            if (bytes[0] == 10) return true; // 10.0.0.0/8
            if (bytes[0] == 127) return true; // 127.0.0.0/8
            if (bytes[0] == 169 && bytes[1] == 254) return true; // 169.254.0.0/16 (Link-local / Cloud metadata)
            if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) return true; // 172.16.0.0/12
            if (bytes[0] == 192 && bytes[1] == 168) return true; // 192.168.0.0/16
            if (bytes[0] == 100 && bytes[1] >= 64 && bytes[1] <= 127) return true; // 100.64.0.0/10 CGNAT
            if (bytes[0] >= 224) return true; // Multicast / Reserved
            return false;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6Loopback)) return true;
            if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast) return true;
            var b0 = ip.GetAddressBytes()[0];
            if ((b0 & 0xFE) == 0xFC) return true; // fc00::/7 Unique Local
            return false;
        }

        return true;
    }
}
