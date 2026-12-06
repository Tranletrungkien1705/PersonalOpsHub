using System.Text;

namespace PersonalOpsHub.Services;

/// <summary>
/// Tiện ích đọc phản hồi HTTP có giới hạn dung lượng và ẩn query string khỏi URL nhật ký.
/// </summary>
public static class HttpReadHelper
{
    public const int DefaultMaxBodyBytes = 2 * 1024 * 1024; // 2 MB

    public static async Task<string> ReadBoundedStringAsync(
        HttpResponseMessage response,
        int maxBytes = DefaultMaxBodyBytes,
        CancellationToken ct = default)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        var total = 0;

        while (true)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, Math.Min(buffer.Length, maxBytes - total)), ct);
            if (read <= 0) break;
            await ms.WriteAsync(buffer.AsMemory(0, read), ct);
            total += read;
            if (total >= maxBytes) break;
        }

        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    public static string StripQueryString(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl)) return string.Empty;
        var trimmed = rawUrl.Trim();
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return $"{uri.Scheme}://{uri.Authority}{uri.AbsolutePath}";
        }

        var idx = trimmed.IndexOfAny(new[] { '?', '#' });
        return idx >= 0 ? trimmed[..idx] : trimmed;
    }
}
