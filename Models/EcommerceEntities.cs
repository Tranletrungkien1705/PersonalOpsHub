using System.ComponentModel.DataAnnotations;

namespace PersonalOpsHub.Models;

/// <summary>
/// Luồng tự động hóa kinh doanh Thương mại điện tử đa bước.
/// </summary>
public class EcommerceWorkflow
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Mã định danh duy nhất của workflow.</summary>
    [Required, MaxLength(80)]
    public string Code { get; set; } = string.Empty;

    /// <summary>Tên workflow nghiệp vụ.</summary>
    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Kênh áp dụng: Đa kênh | Shopee | TikTok Shop | Website | Zalo.</summary>
    [MaxLength(60)]
    public string Channel { get; set; } = "Đa kênh";

    /// <summary>Sự kiện kích hoạt (Trigger).</summary>
    [Required, MaxLength(160)]
    public string TriggerName { get; set; } = string.Empty;

    /// <summary>Biểu thức điều kiện kích hoạt.</summary>
    [MaxLength(300)]
    public string ConditionExpression { get; set; } = "Luôn chạy";

    /// <summary>Danh sách các bước hành động dạng JSON array.</summary>
    public string StepsJson { get; set; } = "[]";

    /// <summary>Trạng thái bật/tắt workflow.</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>Thời điểm thực thi gần nhất (UTC).</summary>
    public DateTime? LastRunAt { get; set; }

    /// <summary>Trạng thái lần chạy gần nhất.</summary>
    [MaxLength(32)]
    public string LastStatus { get; set; } = "Pending";

    /// <summary>Tổng số lần chạy.</summary>
    public int TotalRuns { get; set; }

    /// <summary>Số lần chạy thành công.</summary>
    public int SuccessRuns { get; set; }

    /// <summary>Mô tả mục tiêu nghiệp vụ.</summary>
    [MaxLength(600)]
    public string Description { get; set; } = string.Empty;

    /// <summary>Thời điểm tạo (UTC).</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Nhật ký thực thi từng bước của EcommerceWorkflow.
/// </summary>
public class WorkflowRunLog
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Khóa ngoại tham chiếu tới EcommerceWorkflow.</summary>
    public int WorkflowId { get; set; }

    /// <summary>Tên workflow.</summary>
    [MaxLength(200)]
    public string WorkflowName { get; set; } = string.Empty;

    /// <summary>Nguồn kích hoạt (Thủ công | Tự động | Sự kiện đơn hàng).</summary>
    [MaxLength(60)]
    public string Trigger { get; set; } = "Thủ công";

    /// <summary>Thời điểm bắt đầu (UTC).</summary>
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Thời gian xử lý (ms).</summary>
    public int DurationMs { get; set; }

    /// <summary>Trạng thái: Success | Warning | Failed.</summary>
    [MaxLength(32)]
    public string Status { get; set; } = "Success";

    /// <summary>Tổng số bước trong pipeline.</summary>
    public int StepsTotal { get; set; }

    /// <summary>Số bước hoàn thành thành công.</summary>
    public int StepsSucceeded { get; set; }

    /// <summary>Kết quả chi tiết từng bước dạng JSON.</summary>
    public string StepResultsJson { get; set; } = "[]";

    /// <summary>Tóm tắt tác động dữ liệu của lần chạy.</summary>
    [MaxLength(600)]
    public string Summary { get; set; } = string.Empty;
}

/// <summary>
/// Sản phẩm SKU TMĐT kèm cấu trúc giá vốn, phí sàn, ship, ads và lãi ròng tự tính.
/// </summary>
public class EcommerceProduct
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Mã SKU duy nhất.</summary>
    [Required, MaxLength(60)]
    public string Sku { get; set; } = string.Empty;

    /// <summary>Tên sản phẩm TMĐT.</summary>
    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Kênh bán chính: Shopee | TikTok Shop | Website | Zalo.</summary>
    [MaxLength(60)]
    public string Channel { get; set; } = "Shopee";

    /// <summary>Ngành hàng.</summary>
    [MaxLength(80)]
    public string Category { get; set; } = "Phụ kiện công nghệ";

    /// <summary>Giá vốn nhập hàng (VND).</summary>
    [Range(0, 1000000000)]
    public decimal CostPrice { get; set; }

    /// <summary>Giá bán niêm yết sau khuyến mãi (VND).</summary>
    [Range(1, 1000000000)]
    public decimal SalePrice { get; set; }

    /// <summary>Phần trăm phí sàn / cổng thanh toán (%).</summary>
    [Range(0, 80)]
    public decimal PlatformFeePercent { get; set; }

    /// <summary>Phí vận chuyển / đóng gói bình quân mỗi đơn (VND).</summary>
    [Range(0, 10000000)]
    public decimal ShippingFee { get; set; }

    /// <summary>Chi phí quảng cáo phân bổ mỗi đơn (VND).</summary>
    [Range(0, 100000000)]
    public decimal AdsCostPerUnit { get; set; }

    /// <summary>Tồn kho khả dụng hiện tại.</summary>
    [Range(0, 1000000)]
    public int StockQty { get; set; }

    /// <summary>Ngưỡng cảnh báo tồn kho thấp để tự tạo PO.</summary>
    [Range(0, 100000)]
    public int ReorderPoint { get; set; } = 15;

    /// <summary>Lãi ròng tính trên mỗi đơn vị bán (VND).</summary>
    public decimal NetProfit { get; set; }

    /// <summary>Biên lợi nhuận ròng (%).</summary>
    public decimal MarginPercent { get; set; }

    /// <summary>Thời điểm cập nhật gần nhất (UTC).</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Đơn hàng TMĐT đa kênh dùng cho xử lý workflow và chốt sổ lãi ròng.
/// </summary>
public class EcommerceOrder
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Mã đơn hàng (ví dụ: SP-202612-001).</summary>
    [Required, MaxLength(80)]
    public string OrderCode { get; set; } = string.Empty;

    /// <summary>Kênh phát sinh: Shopee | TikTok Shop | Website | Zalo.</summary>
    [Required, MaxLength(60)]
    public string Channel { get; set; } = "Shopee";

    /// <summary>Tên khách hàng.</summary>
    [Required, MaxLength(160)]
    public string CustomerName { get; set; } = string.Empty;

    /// <summary>Email khách hàng (nếu có).</summary>
    [MaxLength(180)]
    public string CustomerEmail { get; set; } = string.Empty;

    /// <summary>Mã SKU sản phẩm.</summary>
    [Required, MaxLength(60)]
    public string ProductSku { get; set; } = string.Empty;

    /// <summary>Tên sản phẩm tại thời điểm đặt.</summary>
    [MaxLength(200)]
    public string ProductName { get; set; } = string.Empty;

    /// <summary>Số lượng mua.</summary>
    [Range(1, 10000)]
    public int Quantity { get; set; } = 1;

    /// <summary>Đơn giá bán (VND).</summary>
    [Range(0, 1000000000)]
    public decimal UnitPrice { get; set; }

    /// <summary>Tổng phí sàn (VND).</summary>
    public decimal PlatformFee { get; set; }

    /// <summary>Tổng phí ship và đóng gói (VND).</summary>
    public decimal ShippingFee { get; set; }

    /// <summary>Tổng chi phí Ads (VND).</summary>
    public decimal AdsCost { get; set; }

    /// <summary>Tổng giá vốn hàng bán (VND).</summary>
    public decimal CostTotal { get; set; }

    /// <summary>Lãi ròng thực nhận của đơn hàng (VND).</summary>
    public decimal NetProfit { get; set; }

    /// <summary>Trạng thái đơn: Mới | Đang đóng gói | Đang giao | Hoàn tất | Hoàn/Hủy | CSKH.</summary>
    [MaxLength(40)]
    public string Status { get; set; } = "Mới";

    /// <summary>Điểm đánh giá khách hàng (1-5, null nếu chưa đánh giá).</summary>
    [Range(1, 5)]
    public int? Rating { get; set; }

    /// <summary>Ghi chú xử lý đơn / ticket CSKH / phiếu nhập kho.</summary>
    [MaxLength(600)]
    public string Notes { get; set; } = string.Empty;

    /// <summary>Thời điểm tạo đơn (UTC).</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
