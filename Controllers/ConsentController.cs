using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Quản lý Đồng thuận Dữ liệu Cá nhân 2 mức tuân thủ Nghị định 13/2023/NĐ-CP cho PersonalOpsHub.
/// </summary>
[ApiController]
[Route("api/v1/consent")]
public sealed class ConsentController : ControllerBase
{
    private readonly ConsentStoreService _store;

    public ConsentController(ConsentStoreService store)
    {
        _store = store;
    }

    [HttpGet("policy")]
    [AllowAnonymous]
    public IActionResult GetPolicy() => Ok(ConsentPolicyDto.Default);

    [HttpGet("me")]
    [AllowAnonymous]
    public async Task<IActionResult> GetMyConsent(
        [FromQuery] string? userId,
        [FromQuery] string? email,
        CancellationToken ct)
    {
        var (resolvedUid, resolvedEmail) = ResolveIdentity(HttpContext, userId, email);
        var status = await _store.GetStatusAsync(resolvedUid, resolvedEmail, ct);
        return Ok(status);
    }

    [HttpPost("accept")]
    [AllowAnonymous]
    public async Task<IActionResult> AcceptConsent([FromBody] AcceptConsentRequest request, CancellationToken ct)
    {
        var check = ConsentStoreService.ValidateAcceptRequest(request);
        if (!check.IsValid)
        {
            return BadRequest(new
            {
                error = check.ErrorCode,
                message = check.Message
            });
        }

        var (claimUid, claimEmail) = ResolveIdentity(HttpContext, request.UserId, request.Email);
        var normalizedReq = request with
        {
            UserId = claimUid ?? request.UserId,
            Email = string.IsNullOrWhiteSpace(request.Email) ? (claimEmail ?? string.Empty) : request.Email
        };

        var ip = ExtractClientIp(HttpContext);
        var ua = HttpContext.Request.Headers.UserAgent.ToString();
        var saved = await _store.AcceptAsync(normalizedReq, ip, ua, ct);
        return Ok(saved);
    }

    [HttpPost("revoke")]
    [AllowAnonymous]
    public async Task<IActionResult> RevokeConsent([FromBody] RevokeConsentRequest request, CancellationToken ct)
    {
        var (resolvedUid, resolvedEmail) = ResolveIdentity(HttpContext, request.UserId, request.Email);
        if (string.IsNullOrWhiteSpace(resolvedUid) && string.IsNullOrWhiteSpace(resolvedEmail))
        {
            return BadRequest(new { error = "IDENTITY_REQUIRED", message = "Cần userId hoặc email để thu hồi đồng thuận." });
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
    [AllowAnonymous]
    public async Task<IActionResult> ExportConsent(
        [FromQuery] string? userId,
        [FromQuery] string? email,
        [FromQuery] int? download,
        CancellationToken ct)
    {
        var (resolvedUid, resolvedEmail) = ResolveIdentity(HttpContext, userId, email);
        var package = await _store.ExportAsync(resolvedUid, resolvedEmail, ct);
        if (download == 1)
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(package, new JsonSerializerOptions { WriteIndented = true });
            return File(json, "application/json", "personalopshub-personal-data-consent.json");
        }
        return Ok(package);
    }

    private static (string? userId, string? email) ResolveIdentity(HttpContext http, string? explicitUserId, string? explicitEmail)
    {
        var claimUid = http.User.FindFirstValue("sub") ?? http.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var claimEmail = http.User.FindFirstValue("email") ?? http.User.FindFirstValue(ClaimTypes.Email);

        return (
            string.IsNullOrWhiteSpace(explicitUserId) ? claimUid : explicitUserId.Trim(),
            string.IsNullOrWhiteSpace(explicitEmail) ? claimEmail : explicitEmail.Trim()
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
