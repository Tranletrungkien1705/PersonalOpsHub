using System.ComponentModel.DataAnnotations;

namespace PersonalOpsHub.Models;

/// <summary>DTO tạo hoặc cập nhật ScheduledJob.</summary>
public class UpsertJobRequest
{
    [Required, MaxLength(80)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(64)]
    public string JobType { get; set; } = "PartTimeJobHunter";

    [MaxLength(80)]
    public string Category { get; set; } = "Tự động hóa";

    [MaxLength(120)]
    public string ScheduleCron { get; set; } = "Thủ công";

    [Range(0, 43200)]
    public int IntervalMinutes { get; set; }

    public bool IsEnabled { get; set; } = true;

    public string ConfigJson { get; set; } = "{}";
}

/// <summary>DTO kích hoạt quét việc làm Part-time theo từ khóa.</summary>
public class ScanPartTimeRequest
{
    [MaxLength(300)]
    public string Keywords { get; set; } = ".NET,C#,React,Fullstack,Remote,Part-time";
}

/// <summary>DTO tạo hoặc cập nhật lead việc làm Part-time.</summary>
public class UpsertLeadRequest
{
    [Required, MaxLength(260)]
    public string Title { get; set; } = string.Empty;

    [Required, MaxLength(180)]
    public string Company { get; set; } = string.Empty;

    [MaxLength(160)]
    public string Location { get; set; } = "Remote";

    [MaxLength(140)]
    public string SalaryRate { get; set; } = "Thỏa thuận";

    [MaxLength(300)]
    public string Tags { get; set; } = string.Empty;

    [Range(0, 100)]
    public int MatchScore { get; set; } = 80;

    [Required, MaxLength(500)]
    public string ApplyUrl { get; set; } = string.Empty;

    [MaxLength(40)]
    public string Status { get; set; } = "Mới";

    [MaxLength(1000)]
    public string Notes { get; set; } = string.Empty;
}

/// <summary>DTO cập nhật trạng thái và ghi chú lead việc làm.</summary>
public class UpdateLeadStatusRequest
{
    [Required, MaxLength(40)]
    public string Status { get; set; } = "Quan tâm";

    [MaxLength(1000)]
    public string? Notes { get; set; }
}

/// <summary>DTO tạo hoặc cập nhật EcommerceWorkflow.</summary>
public class UpsertWorkflowRequest
{
    [Required, MaxLength(80)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(60)]
    public string Channel { get; set; } = "Đa kênh";

    [Required, MaxLength(160)]
    public string TriggerName { get; set; } = string.Empty;

    [MaxLength(300)]
    public string ConditionExpression { get; set; } = "Luôn chạy";

    [Required]
    public string StepsJson { get; set; } = "[]";

    public bool IsEnabled { get; set; } = true;

    [MaxLength(600)]
    public string Description { get; set; } = string.Empty;
}

/// <summary>Mô tả một bước trong Workflow TMĐT.</summary>
public class WorkflowStepDefinition
{
    public int Order { get; set; }
    public string Title { get; set; } = string.Empty;
    public string ActionType { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
}

/// <summary>DTO tạo hoặc cập nhật SKU TMĐT.</summary>
public class UpsertProductRequest
{
    [Required, MaxLength(60)]
    public string Sku { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(60)]
    public string Channel { get; set; } = "Shopee";

    [MaxLength(80)]
    public string Category { get; set; } = "Phụ kiện";

    [Range(0, 1000000000)]
    public decimal CostPrice { get; set; }

    [Range(1, 1000000000)]
    public decimal SalePrice { get; set; }

    [Range(0, 80)]
    public decimal PlatformFeePercent { get; set; }

    [Range(0, 10000000)]
    public decimal ShippingFee { get; set; }

    [Range(0, 100000000)]
    public decimal AdsCostPerUnit { get; set; }

    [Range(0, 1000000)]
    public int StockQty { get; set; }

    [Range(0, 100000)]
    public int ReorderPoint { get; set; } = 15;
}

/// <summary>DTO mô phỏng nhanh biên lợi nhuận SKU.</summary>
public class SimulateMarginRequest
{
    [Range(0, 1000000000)]
    public decimal CostPrice { get; set; }

    [Range(1, 1000000000)]
    public decimal SalePrice { get; set; }

    [Range(0, 80)]
    public decimal PlatformFeePercent { get; set; }

    [Range(0, 10000000)]
    public decimal ShippingFee { get; set; }

    [Range(0, 100000000)]
    public decimal AdsCostPerUnit { get; set; }
}

/// <summary>Kết quả tính toán lợi nhuận ròng SKU.</summary>
public class ProfitCalculationResult
{
    public decimal SalePrice { get; set; }
    public decimal CostPrice { get; set; }
    public decimal PlatformFeeAmount { get; set; }
    public decimal ShippingFee { get; set; }
    public decimal AdsCostPerUnit { get; set; }
    public decimal TotalDeductions { get; set; }
    public decimal NetProfit { get; set; }
    public decimal MarginPercent { get; set; }
    public string HealthBadge { get; set; } = "Tốt";
}

/// <summary>DTO tạo đơn hàng TMĐT mới.</summary>
public class CreateOrderRequest
{
    [MaxLength(80)]
    public string? OrderCode { get; set; }

    [Required, MaxLength(60)]
    public string Channel { get; set; } = "Shopee";

    [Required, MaxLength(160)]
    public string CustomerName { get; set; } = string.Empty;

    [MaxLength(180)]
    public string CustomerEmail { get; set; } = string.Empty;

    [Required, MaxLength(60)]
    public string ProductSku { get; set; } = string.Empty;

    [Range(1, 10000)]
    public int Quantity { get; set; } = 1;

    [Range(1, 5)]
    public int? Rating { get; set; }

    [MaxLength(600)]
    public string Notes { get; set; } = string.Empty;
}

/// <summary>DTO cập nhật trạng thái đơn hàng TMĐT.</summary>
public class UpdateOrderStatusRequest
{
    [Required, MaxLength(40)]
    public string Status { get; set; } = "Đang đóng gói";

    [Range(1, 5)]
    public int? Rating { get; set; }

    [MaxLength(600)]
    public string? Notes { get; set; }
}

/// <summary>DTO tạo/cập nhật khách hàng Email Studio.</summary>
public class UpsertCustomerRequest
{
    [Required, MaxLength(160)]
    public string FullName { get; set; } = string.Empty;

    [Required, EmailAddress, MaxLength(200)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(60)]
    public string Segment { get; set; } = "Khách mới";

    [MaxLength(60)]
    public string SourceChannel { get; set; } = "Website";

    [MaxLength(80)]
    public string LastOrderCode { get; set; } = string.Empty;

    [Range(0, 10000000000)]
    public decimal TotalSpent { get; set; }

    [MaxLength(200)]
    public string Tags { get; set; } = string.Empty;

    public bool IsSubscribed { get; set; } = true;
}

/// <summary>DTO tạo/cập nhật mẫu Email HTML.</summary>
public class UpsertTemplateRequest
{
    [Required, MaxLength(80)]
    public string Code { get; set; } = string.Empty;

    [Required, MaxLength(180)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(260)]
    public string Subject { get; set; } = string.Empty;

    [MaxLength(60)]
    public string Category { get; set; } = "Voucher";

    [Required]
    public string HtmlBody { get; set; } = string.Empty;
}

/// <summary>DTO chạy chiến dịch Email (Dry-Run hoặc gửi qua Brevo/Resend/SMTP).</summary>
public class RunEmailCampaignRequest
{
    /// <summary>Nhận câu tiến độ sau mỗi email; chỉ dùng trong máy chủ.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Func<string, Task>? OnProgress { get; set; }

    [Required, MaxLength(80)]
    public string TemplateCode { get; set; } = "TPL_VOUCHER_RETURN";

    [MaxLength(180)]
    public string CampaignName { get; set; } = "Chiến dịch chăm sóc cá nhân";

    [MaxLength(60)]
    public string? SegmentFilter { get; set; }

    [MaxLength(60)]
    public string OfferCode { get; set; } = "VIPOPS5";

    [MaxLength(160)]
    public string ProductName { get; set; } = "Bàn phím cơ Keychron K2 Pro";

    [MaxLength(40)]
    public string Provider { get; set; } = "DryRun";

    public string? ApiKey { get; set; }
    public string? FromEmail { get; set; }
    public string? SmtpHost { get; set; }
    public int? SmtpPort { get; set; }
    public string? SmtpUser { get; set; }
    public string? SmtpPass { get; set; }
}

/// <summary>DTO tạo/cập nhật QuickNote.</summary>
public class UpsertQuickNoteRequest
{
    [Required, MaxLength(180)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(60)]
    public string Category { get; set; } = "Công việc";

    [Required, MaxLength(4000)]
    public string Content { get; set; } = string.Empty;

    public bool IsPinned { get; set; }
}
