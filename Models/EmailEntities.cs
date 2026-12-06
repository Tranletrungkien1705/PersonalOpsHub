using System.ComponentModel.DataAnnotations;

namespace PersonalOpsHub.Models;

/// <summary>
/// Danh bạ khách hàng phục vụ chiến dịch Email chăm sóc và giữ chân khách hàng.
/// </summary>
public class CustomerContact
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Họ tên khách hàng.</summary>
    [Required, MaxLength(160)]
    public string FullName { get; set; } = string.Empty;

    /// <summary>Địa chỉ email liên hệ.</summary>
    [Required, EmailAddress, MaxLength(200)]
    public string Email { get; set; } = string.Empty;

    /// <summary>Phân khúc: VIP | Khách quay lại | Giỏ hàng bỏ quên | Khách mới.</summary>
    [MaxLength(60)]
    public string Segment { get; set; } = "Khách mới";

    /// <summary>Kênh nguồn: Shopee | TikTok Shop | Website | Zalo.</summary>
    [MaxLength(60)]
    public string SourceChannel { get; set; } = "Website";

    /// <summary>Mã đơn hàng gần nhất.</summary>
    [MaxLength(80)]
    public string LastOrderCode { get; set; } = string.Empty;

    /// <summary>Tổng chi tiêu tích lũy (VND).</summary>
    [Range(0, 10000000000)]
    public decimal TotalSpent { get; set; }

    /// <summary>Nhãn gắn kèm.</summary>
    [MaxLength(200)]
    public string Tags { get; set; } = string.Empty;

    /// <summary>Khách hàng còn đồng ý nhận email hay không.</summary>
    public bool IsSubscribed { get; set; } = true;

    /// <summary>Thời điểm thêm khách hàng (UTC).</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Mẫu Email HTML cá nhân hóa bằng biến {{CustomerName}}, {{OfferCode}}, {{ProductName}}.
/// </summary>
public class EmailTemplate
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Mã mẫu duy nhất.</summary>
    [Required, MaxLength(80)]
    public string Code { get; set; } = string.Empty;

    /// <summary>Tên mẫu Email.</summary>
    [Required, MaxLength(180)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Tiêu đề Email hỗ trợ placeholder.</summary>
    [Required, MaxLength(260)]
    public string Subject { get; set; } = string.Empty;

    /// <summary>Phân loại: Chào mừng | Voucher | Ra mắt | Giỏ hàng.</summary>
    [MaxLength(60)]
    public string Category { get; set; } = "Voucher";

    /// <summary>Nội dung HTML đầy đủ hỗ trợ placeholder.</summary>
    [Required]
    public string HtmlBody { get; set; } = string.Empty;

    /// <summary>Thời điểm chỉnh sửa gần nhất (UTC).</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Nhật ký gửi hoặc chạy thử (Dry-Run) Email chiến dịch.
/// </summary>
public class EmailDeliveryLog
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Tên chiến dịch hoặc Job thực thi.</summary>
    [MaxLength(180)]
    public string CampaignName { get; set; } = string.Empty;

    /// <summary>Mã mẫu Email đã dùng.</summary>
    [MaxLength(80)]
    public string TemplateCode { get; set; } = string.Empty;

    /// <summary>Email người nhận.</summary>
    [MaxLength(200)]
    public string RecipientEmail { get; set; } = string.Empty;

    /// <summary>Tên người nhận.</summary>
    [MaxLength(160)]
    public string RecipientName { get; set; } = string.Empty;

    /// <summary>Nhà cung cấp: DryRun | Brevo | Resend | SMTP.</summary>
    [MaxLength(40)]
    public string Provider { get; set; } = "DryRun";

    /// <summary>Trạng thái gửi: DryRun | Sent | Failed.</summary>
    [MaxLength(32)]
    public string Status { get; set; } = "DryRun";

    /// <summary>Tiêu đề sau khi trộn biến cá nhân hóa.</summary>
    [MaxLength(300)]
    public string RenderedSubject { get; set; } = string.Empty;

    /// <summary>Nội dung HTML xem trước sau khi trộn biến.</summary>
    public string RenderedPreviewHtml { get; set; } = string.Empty;

    /// <summary>Thông báo lỗi nếu gửi thất bại.</summary>
    [MaxLength(500)]
    public string ErrorMessage { get; set; } = string.Empty;

    /// <summary>Thời điểm thực hiện (UTC).</summary>
    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}
