using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using VinaCore.Core.Security;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ xác thực quản trị PersonalOpsHub:
/// 1) Kiểm tra tài khoản quản trị cấu hình cục bộ (constant-time SHA-256) và danh sách Global Admin (PBKDF2-SHA256).
/// 2) Fallback qua MiniSSO OAuth2 Password Grant (HTTPS an toàn, không ghi log token thô).
/// </summary>
public sealed class OpsAuthService
{
    private const string KienGlobalAdminHash = "$vc-pbkdf2$100000$dmt3FRiboRNLqInIf3DoQA==$9iK5MFY5fVp5ijxPSMGfmzbCkmu4T6NnndvYyV2fAsY=";

    private static readonly VinaGlobalAdminRoster GlobalAdmins = new([
        new VinaGlobalAdminSeed("kientlt59@mmail.com", "Kien Global Admin", "Admin", KienGlobalAdminHash),
        new VinaGlobalAdminSeed("kientlt59@gmail.com", "Kien Admin (Gmail)", "Admin", KienGlobalAdminHash),
        new VinaGlobalAdminSeed("tltkien1705@gmail.com", "Kien TLT Global Admin", "Admin", "$vc-pbkdf2$100000$7f+lIswwrlQSOJ29Z4qb1Q==$F2PooihFUYRrc3FhqMsR3CMWtNHMjmro5KoXe/G3vh4="),
        new VinaGlobalAdminSeed("vun75584@gmail.com", "Vu Global Admin", "Admin", "$vc-pbkdf2$100000$aBaMAZw+zARi86K1UDM4Yg==$qLqtZLSSePYqA6TWGAGtUgmIKKTlfmaZwwY4VpR9W2w=")
    ]);

    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<OpsAuthService> _logger;
    private readonly AppDbContext? _db;

    public OpsAuthService(
        IConfiguration config,
        IHttpClientFactory httpFactory,
        ILogger<OpsAuthService> logger,
        AppDbContext? db = null)
    {
        _config = config;
        _httpFactory = httpFactory;
        _logger = logger;
        _db = db;
    }

    public async Task<(bool Success, bool Conflict, ClaimsPrincipal? Principal, AuthSessionDto? Session, string? ErrorMessage)> RegisterLocalUserAsync(
        string rawFullName,
        string rawEmail,
        string rawPassword,
        string? rawPhone,
        CancellationToken ct = default)
    {
        var fullName = rawFullName.Trim();
        var normalizedEmail = rawEmail.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(fullName) || string.IsNullOrWhiteSpace(normalizedEmail) || string.IsNullOrWhiteSpace(rawPassword))
        {
            return (false, false, null, null, "Vui lòng nhập đầy đủ họ tên, email và mật khẩu.");
        }

        if (rawPassword.Length < 6)
        {
            return (false, false, null, null, "Mật khẩu cần ít nhất 6 ký tự.");
        }

        if (_db is null)
        {
            return (false, false, null, null, "Dịch vụ lưu trữ tài khoản chưa sẵn sàng.");
        }

        var configuredEmail = (Environment.GetEnvironmentVariable("ADMIN_EMAIL") ?? _config["Auth:AdminEmail"])?.Trim().ToLowerInvariant();
        // Mã tài khoản ở app này chính là email, nên không cho tự đăng ký bằng email của quản trị viên.
        if ((!string.IsNullOrWhiteSpace(configuredEmail) && string.Equals(normalizedEmail, configuredEmail, StringComparison.OrdinalIgnoreCase)) ||
            GlobalAdmins.Entries.Any(a => string.Equals(a.Email, normalizedEmail, StringComparison.OrdinalIgnoreCase)))
        {
            return (false, true, null, null, "Email này đã được đăng ký.");
        }

        var exists = await _db.LocalUserAccounts
            .AsNoTracking()
            .AnyAsync(u => u.Email == normalizedEmail, ct);
        if (exists)
        {
            return (false, true, null, null, "Email này đã được đăng ký.");
        }

        var account = new LocalUserAccount
        {
            Email = normalizedEmail,
            FullName = fullName,
            Phone = string.IsNullOrWhiteSpace(rawPhone) ? null : rawPhone.Trim(),
            Role = "Member",
            PasswordHash = VinaPasswordHash.HashPassword(rawPassword),
            IsActive = true,
            CreatedAt = DateTime.UtcNow
        };

        _db.LocalUserAccounts.Add(account);
        await _db.SaveChangesAsync(ct);

        var (principal, session) = BuildAdminPrincipal(
            account.Email,
            account.FullName,
            account.Role,
            "LocalUser");

        return (true, false, principal, session, null);
    }

    public async Task<(bool Success, ClaimsPrincipal? Principal, AuthSessionDto? Session, string? ErrorMessage)> AuthenticateAsync(
        string rawEmail,
        string rawPassword,
        CancellationToken ct = default)
    {
        var email = rawEmail.Trim();
        var password = rawPassword;

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return (false, null, null, "Vui lòng nhập đầy đủ email và mật khẩu.");
        }

        // 1. Kiểm tra thông tin quản trị nội bộ qua env/config (không hardcode mật khẩu production trong mã nguồn)
        var configuredEmail = Environment.GetEnvironmentVariable("ADMIN_EMAIL")
                              ?? _config["Auth:AdminEmail"];
        var configuredPassword = Environment.GetEnvironmentVariable("ADMIN_PASSWORD")
                                 ?? _config["Auth:AdminPassword"];

        if (!string.IsNullOrWhiteSpace(configuredEmail) && !string.IsNullOrEmpty(configuredPassword))
        {
            var emailMatched = FixedTimeSha256Equals(
                email.ToLowerInvariant(),
                configuredEmail.Trim().ToLowerInvariant());
            var passwordMatched = FixedTimeSha256Equals(password, configuredPassword);

            if (emailMatched && passwordMatched)
            {
                var normalizedEmail = configuredEmail.Trim().ToLowerInvariant();
                var (principal, session) = BuildAdminPrincipal(
                    normalizedEmail,
                    "Quản trị viên PersonalOps",
                    "Admin",
                    "LocalAdmin");
                return (true, principal, session, null);
            }
        }

        // 1b. Danh sách Global Admin toàn hệ sinh thái (PBKDF2-SHA256 salted, constant-time)
        var globalAdmin = GlobalAdmins.Authenticate(email, password);
        if (globalAdmin is not null)
        {
            var (principal, session) = BuildAdminPrincipal(
                globalAdmin.Email,
                globalAdmin.FullName,
                globalAdmin.Role,
                "GlobalAdmin");
            return (true, principal, session, null);
        }

        // 1c. Tài khoản người dùng đã đăng ký cục bộ trong DB (PBKDF2-SHA256 salted, constant-time)
        if (_db is not null)
        {
            var normalizedEmail = email.ToLowerInvariant();
            var localUser = await _db.LocalUserAccounts
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Email == normalizedEmail && u.IsActive, ct);
            if (localUser is not null && VinaPasswordHash.VerifyPassword(password, localUser.PasswordHash))
            {
                var (principal, session) = BuildAdminPrincipal(
                    localUser.Email,
                    localUser.FullName,
                    localUser.Role,
                    "LocalUser");
                return (true, principal, session, null);
            }
        }

        // 2. Xác thực qua MiniSSO OAuth2 Password Grant (HTTPS only)
        var ssoResult = await TryAuthenticateMiniSsoAsync(email, password, ct);
        if (ssoResult.Success)
        {
            return ssoResult;
        }

        return (false, null, null, ssoResult.ErrorMessage ?? "Email hoặc mật khẩu không đúng.");
    }

    private async Task<(bool Success, ClaimsPrincipal? Principal, AuthSessionDto? Session, string? ErrorMessage)> TryAuthenticateMiniSsoAsync(
        string email,
        string password,
        CancellationToken ct)
    {
        var authority = (Environment.GetEnvironmentVariable("SSO_AUTHORITY")
                         ?? _config["Auth:SsoAuthority"]
                         ?? "https://minisso-pw2f.onrender.com").Trim().TrimEnd('/');

        if (!Uri.TryCreate($"{authority}/oauth/token", UriKind.Absolute, out var tokenUri) ||
            !string.Equals(tokenUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return (false, null, null, null);
        }

        var clientId = Environment.GetEnvironmentVariable("SSO_CLIENT_ID")
                       ?? _config["Auth:SsoClientId"]
                       ?? "fleet-service";
        var clientSecret = Environment.GetEnvironmentVariable("SSO_CLIENT_SECRET")
                           ?? _config["Auth:SsoClientSecret"]
                           ?? "service-secret-demo";
        var requireAdminRaw = Environment.GetEnvironmentVariable("SSO_REQUIRE_ADMIN_ROLE")
                              ?? _config["Auth:SsoRequireAdminRole"];
        var requireAdminRole = !string.Equals(
            requireAdminRaw?.Trim(),
            "false",
            StringComparison.OrdinalIgnoreCase);

        var formPairs = new List<KeyValuePair<string, string>>
        {
            new("grant_type", "password"),
            new("username", email),
            new("password", password),
            new("client_id", clientId),
            new("scope", "openid profile email roles api")
        };

        if (!string.IsNullOrWhiteSpace(clientSecret))
        {
            formPairs.Add(new("client_secret", clientSecret));
        }

        try
        {
            var client = _httpFactory.CreateClient("MiniSso");
            using var reqMsg = new HttpRequestMessage(HttpMethod.Post, tokenUri)
            {
                Content = new FormUrlEncodedContent(formPairs)
            };
            using var resp = await client.SendAsync(reqMsg, HttpCompletionOption.ResponseHeadersRead, ct);

            if (!resp.IsSuccessStatusCode)
            {
                return (false, null, null, "Email hoặc mật khẩu không đúng.");
            }

            var body = await HttpReadHelper.ReadBoundedStringAsync(resp, 128 * 1024, ct);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            var accessToken = root.TryGetProperty("access_token", out var accTokEl) && accTokEl.ValueKind == JsonValueKind.String
                ? accTokEl.GetString()?.Trim()
                : null;
            var idToken = root.TryGetProperty("id_token", out var idTokEl) && idTokEl.ValueKind == JsonValueKind.String
                ? idTokEl.GetString()?.Trim()
                : null;

            var primaryToken = !string.IsNullOrWhiteSpace(accessToken)
                ? accessToken
                : (!string.IsNullOrWhiteSpace(idToken) ? idToken : null);

            if (!IsThreeSegmentJwt(primaryToken))
            {
                return (false, null, null, "Phản hồi đăng nhập MiniSSO không chứa JWT hợp lệ.");
            }

            var primaryClaims = ParseJwtPayloadSafe(primaryToken);
            if (!primaryClaims.IsValid)
            {
                return (false, null, null, "Token MiniSSO không hợp lệ hoặc bị hỏng.");
            }

            var secondaryToken = string.Equals(primaryToken, accessToken, StringComparison.Ordinal)
                ? idToken
                : accessToken;

            var mergedRoles = new List<string>(primaryClaims.Roles);
            var resolvedEmail = primaryClaims.Email;
            var resolvedName = primaryClaims.DisplayName;

            if (IsThreeSegmentJwt(secondaryToken))
            {
                var secClaims = ParseJwtPayloadSafe(secondaryToken);
                if (secClaims.IsValid)
                {
                    resolvedEmail ??= secClaims.Email;
                    resolvedName ??= secClaims.DisplayName;
                    foreach (var role in secClaims.Roles)
                    {
                        if (!mergedRoles.Contains(role, StringComparer.OrdinalIgnoreCase))
                        {
                            mergedRoles.Add(role);
                        }
                    }
                }
            }

            resolvedEmail ??= email.Trim().ToLowerInvariant();
            resolvedName ??= resolvedEmail;

            var hasAdminRole = mergedRoles.Any(r =>
                string.Equals(r, "Admin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(r, "SuperAdmin", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(r, "Administrator", StringComparison.OrdinalIgnoreCase));

            if (requireAdminRole && !hasAdminRole)
            {
                return (false, null, null, "Tài khoản không có quyền quản trị để thực hiện thao tác này.");
            }

            var (principal, session) = BuildAdminPrincipal(
                resolvedEmail,
                resolvedName,
                hasAdminRole ? "Admin" : "Member",
                "MiniSSO");

            return (true, principal, session, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning("Không thể xác thực qua MiniSSO ({Host}): {Message}", tokenUri.Host, ex.Message);
            return (false, null, null, null);
        }
    }

    private static (ClaimsPrincipal Principal, AuthSessionDto Session) BuildAdminPrincipal(
        string email,
        string displayName,
        string role,
        string provider)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, email),
            new(ClaimTypes.Email, email),
            new(ClaimTypes.Name, displayName),
            new(ClaimTypes.Role, role),
            new("auth_provider", provider)
        };

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);
        var session = new AuthSessionDto
        {
            Authenticated = true,
            Email = email,
            DisplayName = displayName,
            Role = role,
            AuthProvider = provider
        };

        return (principal, session);
    }

    private static bool FixedTimeSha256Equals(string a, string b)
    {
        var hashA = SHA256.HashData(Encoding.UTF8.GetBytes(a));
        var hashB = SHA256.HashData(Encoding.UTF8.GetBytes(b));
        return CryptographicOperations.FixedTimeEquals(hashA, hashB);
    }

    private static bool IsThreeSegmentJwt(string? jwt)
    {
        if (string.IsNullOrWhiteSpace(jwt)) return false;
        var parts = jwt.Split('.');
        return parts.Length == 3 &&
               !string.IsNullOrWhiteSpace(parts[0]) &&
               !string.IsNullOrWhiteSpace(parts[1]) &&
               !string.IsNullOrWhiteSpace(parts[2]);
    }

    private static (bool IsValid, string? Email, string? DisplayName, List<string> Roles) ParseJwtPayloadSafe(string? jwt)
    {
        var roles = new List<string>();
        if (!IsThreeSegmentJwt(jwt))
        {
            return (false, null, null, roles);
        }

        var parts = jwt!.Split('.');

        try
        {
            var payload = parts[1].Replace('-', '+').Replace('_', '/');
            var mod = payload.Length % 4;
            if (mod > 0) payload = payload.PadRight(payload.Length + (4 - mod), '=');

            var bytes = Convert.FromBase64String(payload);
            using var doc = JsonDocument.Parse(bytes);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (false, null, null, roles);
            }

            string? email = null;
            if (root.TryGetProperty("email", out var em) && em.ValueKind == JsonValueKind.String)
                email = em.GetString();
            else if (root.TryGetProperty("sub", out var sub) && sub.ValueKind == JsonValueKind.String && sub.GetString()?.Contains('@') == true)
                email = sub.GetString();

            string? name = null;
            if (root.TryGetProperty("name", out var nm) && nm.ValueKind == JsonValueKind.String)
                name = nm.GetString();

            foreach (var propName in new[] { "role", "roles", "http://schemas.microsoft.com/ws/2008/06/identity/claims/role" })
            {
                if (!root.TryGetProperty(propName, out var roleEl)) continue;
                if (roleEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(roleEl.GetString()))
                {
                    roles.Add(roleEl.GetString()!);
                }
                else if (roleEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in roleEl.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(item.GetString()))
                        {
                            roles.Add(item.GetString()!);
                        }
                    }
                }
            }

            return (true, email, name, roles);
        }
        catch
        {
            return (false, null, null, roles);
        }
    }
}
