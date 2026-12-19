using System.ComponentModel.DataAnnotations;

namespace PersonalOpsHub.Models;

/// <summary>Yêu cầu đăng nhập quản trị PersonalOpsHub.</summary>
public class LoginRequest
{
    [Required(ErrorMessage = "Vui lòng nhập email.")]
    [MaxLength(200)]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu.")]
    [MaxLength(200)]
    public string Password { get; set; } = string.Empty;

    [MaxLength(160)]
    public string? FullName { get; set; }

    [MaxLength(40)]
    public string? Phone { get; set; }

    public bool? ConsentProfileAndLogin { get; set; }
    public bool ConsentPreferencesAndAiHistory { get; set; }
}

/// <summary>Yêu cầu đăng ký tài khoản &amp; xác nhận đồng thuận NĐ 13/2023/NĐ-CP.</summary>
public class RegisterRequest
{
    [Required(ErrorMessage = "Vui lòng nhập họ và tên.")]
    [MaxLength(160)]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vui lòng nhập email.")]
    [MaxLength(200)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(40)]
    public string? Phone { get; set; }

    [MaxLength(100)]
    public string? Role { get; set; }

    [Required(ErrorMessage = "Vui lòng nhập mật khẩu (>= 6 ký tự).")]
    [MinLength(6, ErrorMessage = "Mật khẩu cần ít nhất 6 ký tự.")]
    [MaxLength(200)]
    public string Password { get; set; } = string.Empty;

    public bool ConsentProfileAndLogin { get; set; }
    public bool ConsentPreferencesAndAiHistory { get; set; }
    public string? PolicyVersion { get; set; }
}

/// <summary>Thông tin phiên đăng nhập hiện tại.</summary>
public class AuthSessionDto
{
    public bool Authenticated { get; set; }
    public string? Email { get; set; }
    public string? DisplayName { get; set; }
    public string? Role { get; set; }
    public string? AuthProvider { get; set; }
}

/// <summary>Kết quả xác thực tỷ giá CNY/VND trực tiếp từ nguồn thị trường.</summary>
public class LiveFxRateDto
{
    public decimal CnyToVnd { get; set; }
    public decimal UsdToVnd { get; set; }
    public string Source { get; set; } = string.Empty;
    public DateTime FetchedAtUtc { get; set; }
    public bool IsLive { get; set; }
}

/// <summary>Bản ghi lưu trữ khóa DataProtection XML trong cơ sở dữ liệu (PostgreSQL/SQLite).</summary>
public class DataProtectionKeyRecord
{
    public int Id { get; set; }

    [Required, MaxLength(200)]
    public string FriendlyName { get; set; } = string.Empty;

    [Required]
    public string Xml { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Tài khoản người dùng đăng ký cục bộ trên PersonalOpsHub (mật khẩu lưu dạng PBKDF2-SHA256).</summary>
public class LocalUserAccount
{
    public int Id { get; set; }

    [Required, MaxLength(200)]
    public string Email { get; set; } = string.Empty;

    [Required, MaxLength(160)]
    public string FullName { get; set; } = string.Empty;

    [MaxLength(40)]
    public string? Phone { get; set; }

    [Required, MaxLength(60)]
    public string Role { get; set; } = "Member";

    [Required, MaxLength(300)]
    public string PasswordHash { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
