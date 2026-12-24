using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;
using VinaCore.Core.Consent;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Quản lý phiên đăng nhập quản trị PersonalOpsHub bằng Cookie HttpOnly (LocalAdmin + MiniSSO).
/// </summary>
[ApiController]
[Route("api/v1/auth")]
public class AuthController : ControllerBase
{
    private readonly OpsAuthService _authService;
    private readonly VinaConsentStore _consentStore;

    public AuthController(OpsAuthService authService, VinaConsentStore consentStore)
    {
        _authService = authService;
        _consentStore = consentStore;
    }

    [HttpGet("session")]
    [AllowAnonymous]
    public IActionResult GetSession()
    {
        if (User.Identity?.IsAuthenticated != true)
        {
            return Ok(new AuthSessionDto
            {
                Authenticated = false,
                Email = null,
                DisplayName = null,
                Role = null,
                AuthProvider = null
            });
        }

        return Ok(new AuthSessionDto
        {
            Authenticated = true,
            Email = User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue("email"),
            DisplayName = User.FindFirstValue(ClaimTypes.Name) ?? User.FindFirstValue("name") ?? User.Identity?.Name,
            Role = User.FindFirstValue(ClaimTypes.Role) ?? User.FindFirstValue("role") ?? "Admin",
            AuthProvider = User.FindFirstValue("auth_provider") ?? (User.FindFirst("sub") != null ? "MiniSSO" : "Cookie")
        });
    }

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
        {
            return BadRequest(new { message = "Vui lòng nhập đầy đủ email và mật khẩu." });
        }

        if (req.ConsentProfileAndLogin == false)
        {
            return BadRequest(new
            {
                error = "CONSENT_TIER1_REQUIRED",
                message = VinaConsentValidator.RequiredErrorMessage
            });
        }

        var result = await _authService.AuthenticateAsync(req.Email, req.Password, ct);
        if (!result.Success || result.Principal == null || result.Session == null)
        {
            return Unauthorized(new { message = result.ErrorMessage ?? "Email hoặc mật khẩu không đúng." });
        }

        if (req.ConsentProfileAndLogin == true)
        {
            var email = result.Session.Email ?? req.Email.Trim();
            var fullName = string.IsNullOrWhiteSpace(req.FullName)
                ? (result.Session.DisplayName ?? email)
                : req.FullName.Trim();
            var ip = HttpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim()
                     ?? HttpContext.Connection.RemoteIpAddress?.ToString();
            var ua = HttpContext.Request.Headers.UserAgent.ToString();
            await _consentStore.AcceptAsync(
                new AcceptConsentRequest(
                    UserId: email,
                    Email: email,
                    FullName: fullName,
                    Phone: req.Phone,
                    Role: result.Session.Role ?? "Admin",
                    SystemCode: "PersonalOpsHub",
                    ConsentProfileAndLogin: true,
                    ConsentPreferencesAndAiHistory: req.ConsentPreferencesAndAiHistory),
                ip,
                ua,
                ct);
        }

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            result.Principal,
            new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddDays(7),
                AllowRefresh = true
            });

        return Ok(result.Session);
    }

    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest req, CancellationToken ct)
    {
        if (!req.ConsentProfileAndLogin)
        {
            return BadRequest(new
            {
                error = "CONSENT_TIER1_REQUIRED",
                message = VinaConsentValidator.RequiredErrorMessage
            });
        }

        if (string.IsNullOrWhiteSpace(req.FullName) || string.IsNullOrWhiteSpace(req.Email) || string.IsNullOrWhiteSpace(req.Password))
        {
            return BadRequest(new { message = "Vui lòng nhập đầy đủ họ tên, email và mật khẩu." });
        }

        var normalizedEmail = req.Email.Trim().ToLowerInvariant();
        // Email chưa xác minh: không cho đăng ký đè lên người đã đồng thuận bằng tài khoản khác, vì phiên mới sẽ đọc được hồ sơ của họ.
        var known = await _consentStore.GetHistoryAsync(null, normalizedEmail, ct);
        if (known.Any(r => !string.Equals(r.UserId, normalizedEmail, StringComparison.OrdinalIgnoreCase)))
        {
            return Conflict(new { message = "Email này đã có tài khoản VinaCore. Vui lòng đăng nhập bằng MiniSSO." });
        }

        var regResult = await _authService.RegisterLocalUserAsync(
            req.FullName,
            normalizedEmail,
            req.Password,
            req.Phone,
            ct);
        if (!regResult.Success || regResult.Principal is null || regResult.Session is null)
        {
            if (regResult.Conflict)
            {
                return Conflict(new { message = regResult.ErrorMessage ?? "Email này đã được đăng ký." });
            }
            return BadRequest(new { message = regResult.ErrorMessage ?? "Không thể đăng ký tài khoản." });
        }

        var ip = HttpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim()
                 ?? HttpContext.Connection.RemoteIpAddress?.ToString();
        var ua = HttpContext.Request.Headers.UserAgent.ToString();

        var consentRecord = await _consentStore.AcceptAsync(
            new AcceptConsentRequest(
                UserId: normalizedEmail,
                Email: normalizedEmail,
                FullName: req.FullName.Trim(),
                Phone: req.Phone,
                Role: regResult.Session.Role ?? "Member",
                SystemCode: "PersonalOpsHub",
                ConsentProfileAndLogin: true,
                ConsentPreferencesAndAiHistory: req.ConsentPreferencesAndAiHistory,
                PolicyVersion: req.PolicyVersion),
            ip,
            ua,
            ct);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            regResult.Principal,
            new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddDays(7),
                AllowRefresh = true
            });

        return Ok(new
        {
            registered = true,
            consent = consentRecord,
            session = regResult.Session
        });
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Ok(new { ok = true });
    }
}
