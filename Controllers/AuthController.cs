using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Quản lý phiên đăng nhập quản trị PersonalOpsHub bằng Cookie HttpOnly (LocalAdmin + MiniSSO).
/// </summary>
[ApiController]
[Route("api/v1/auth")]
public class AuthController : ControllerBase
{
    private readonly OpsAuthService _authService;

    public AuthController(OpsAuthService authService)
    {
        _authService = authService;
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
            Email = User.FindFirstValue(ClaimTypes.Email),
            DisplayName = User.FindFirstValue(ClaimTypes.Name),
            Role = User.FindFirstValue(ClaimTypes.Role) ?? "Admin",
            AuthProvider = User.FindFirstValue("auth_provider") ?? "Cookie"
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

        var result = await _authService.AuthenticateAsync(req.Email, req.Password, ct);
        if (!result.Success || result.Principal == null || result.Session == null)
        {
            return Unauthorized(new { message = result.ErrorMessage ?? "Email hoặc mật khẩu không đúng." });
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

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Ok(new { ok = true });
    }
}
