using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VinaCore.Core.Consent;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Quản lý Đồng thuận Dữ liệu Cá nhân 2 mức tuân thủ Nghị định 13/2023/NĐ-CP cho PersonalOpsHub.
/// </summary>
[ApiController]
[Route("api/v1/consent")]
public sealed class ConsentController : ControllerBase
{
    private static readonly VinaConsentPolicy AppPolicy = new(
        Title: "Chính sách Bảo vệ & Lưu trữ Dữ liệu Cá nhân PersonalOpsHub",
        Tier1Description: "Tôi đồng ý cho PersonalOpsHub lưu trữ và sử dụng thông tin cá nhân (Họ tên, Email, Số điện thoại, Vai trò vận hành và thông tin phiên đăng nhập) để xác thực và phục vụ vận hành nghiệp vụ theo Nghị định 13/2023/NĐ-CP.",
        Tier2Description: "Cho phép ghi nhớ tùy chỉnh giao diện (bộ lọc 117 SKU, tỷ giá CNY, chế độ hiển thị) và lịch sử hội thoại / thao tác trợ lý vận hành theo tài khoản của tôi.",
        DataCollected:
        [
            "Họ và tên, Email, Số điện thoại liên hệ & Vai trò công việc",
            "Nhật ký đồng thuận & phiên đăng nhập (Thời điểm UTC, Địa chỉ IP, User-Agent)",
            "Tùy chỉnh giao diện, bộ lọc và lịch sử hội thoại trợ lý AI (chỉ lưu khi bật Mức 2)"
        ],
        RetentionPeriod: "Trong suốt thời gian tài khoản hoạt động và tối đa 12 tháng sau khi yêu cầu xóa/hủy theo quy định kế toán - thuế Việt Nam.",
        UserRights:
        [
            "Quyền được biết và xem lại lịch sử đồng thuận",
            "Quyền tải xuống bản sao dữ liệu cá nhân (JSON)",
            "Quyền rút lại đồng thuận Mức 2 (tùy chọn) hoặc toàn bộ bất cứ lúc nào",
            "Quyền khiếu nại và yêu cầu chỉnh sửa/xóa dữ liệu theo NĐ 13/2023/NĐ-CP"
        ]);

    private readonly VinaConsentStore _store;

    public ConsentController(VinaConsentStore store)
    {
        _store = store;
    }

    [HttpGet("policy")]
    [AllowAnonymous]
    public IActionResult GetPolicy() => Ok(AppPolicy);

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> GetMyConsent(CancellationToken ct)
    {
        var (resolvedUid, resolvedEmail) = ResolveAuthenticatedIdentity(HttpContext);
        if (string.IsNullOrWhiteSpace(resolvedUid) && string.IsNullOrWhiteSpace(resolvedEmail))
        {
            return Unauthorized(new { error = "IDENTITY_REQUIRED", message = "Không xác định được danh tính tài khoản đã đăng nhập." });
        }

        var status = await _store.GetStatusAsync(resolvedUid, resolvedEmail, ct);
        return Ok(status);
    }

    [HttpPost("accept")]
    [AllowAnonymous]
    public async Task<IActionResult> AcceptConsent([FromBody] AcceptConsentRequest request, CancellationToken ct)
    {
        var check = VinaConsentValidator.ValidateRequest(request);
        if (!check.IsValid)
        {
            return BadRequest(new
            {
                error = check.ErrorCode,
                message = check.Message
            });
        }

        var ip = ExtractClientIp(HttpContext);
        var ua = HttpContext.Request.Headers.UserAgent.ToString();

        // Chưa đăng nhập thì email chưa xác minh: không ghi đè đồng thuận đã có, chỉ trả lại đúng những gì vừa gửi.
        if (HttpContext.User.Identity?.IsAuthenticated != true)
        {
            await _store.AcceptGuestAsync(request, ip, ua, ct);
            return Ok(new
            {
                email = request.Email.Trim().ToLowerInvariant(),
                fullName = request.FullName.Trim(),
                request.ConsentProfileAndLogin,
                request.ConsentPreferencesAndAiHistory
            });
        }

        var (claimUid, claimEmail) = ResolveAuthenticatedIdentity(HttpContext);
        var normalizedReq = request with
        {
            UserId = claimUid ?? claimEmail ?? request.UserId,
            Email = !string.IsNullOrWhiteSpace(claimEmail) ? claimEmail : request.Email
        };
        var saved = await _store.AcceptAsync(normalizedReq, ip, ua, ct);
        return Ok(saved);
    }

    [HttpPost("revoke")]
    [Authorize]
    public async Task<IActionResult> RevokeConsent([FromBody] RevokeConsentRequest request, CancellationToken ct)
    {
        var (resolvedUid, resolvedEmail) = ResolveAuthenticatedIdentity(HttpContext);
        if (string.IsNullOrWhiteSpace(resolvedUid) && string.IsNullOrWhiteSpace(resolvedEmail))
        {
            return Unauthorized(new { error = "IDENTITY_REQUIRED", message = "Không xác định được danh tính tài khoản đã đăng nhập." });
        }

        var effectiveReq = request with { UserId = resolvedUid, Email = resolvedEmail };
        var ip = ExtractClientIp(HttpContext);
        var ua = HttpContext.Request.Headers.UserAgent.ToString();
        var updated = await _store.RevokeAsync(effectiveReq, ip, ua, ct);
        if (updated is null)
        {
            return NotFound(new { error = "NOT_FOUND", message = "Không tìm thấy bản ghi đồng thuận để thu hồi." });
        }
        return Ok(updated);
    }

    [HttpGet("export")]
    [Authorize]
    public async Task<IActionResult> ExportConsent(
        [FromQuery] int? download,
        CancellationToken ct)
    {
        var (resolvedUid, resolvedEmail) = ResolveAuthenticatedIdentity(HttpContext);
        if (string.IsNullOrWhiteSpace(resolvedUid) && string.IsNullOrWhiteSpace(resolvedEmail))
        {
            return Unauthorized(new { error = "IDENTITY_REQUIRED", message = "Không xác định được danh tính tài khoản đã đăng nhập." });
        }

        var package = await _store.ExportAsync(resolvedUid, resolvedEmail, ct);
        if (download == 1)
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(package, new JsonSerializerOptions { WriteIndented = true });
            return File(json, "application/json", "personalopshub-personal-data-consent.json");
        }
        return Ok(package);
    }

    private static (string? userId, string? email) ResolveAuthenticatedIdentity(HttpContext http)
    {
        var claimUid = http.User.FindFirstValue("sub") ?? http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var claimEmail = http.User.FindFirstValue("email") ?? http.User.FindFirstValue(ClaimTypes.Email);

        return (
            string.IsNullOrWhiteSpace(claimUid) ? null : claimUid.Trim(),
            string.IsNullOrWhiteSpace(claimEmail) ? null : claimEmail.Trim()
        );
    }

    private static string? ExtractClientIp(HttpContext http)
    {
        var forwarded = http.Request.Headers["X-Forwarded-For"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            var first = forwarded.Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim();
            if (!string.IsNullOrWhiteSpace(first)) return first;
        }
        return http.Connection.RemoteIpAddress?.ToString();
    }
}
