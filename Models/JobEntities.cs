using System.ComponentModel.DataAnnotations;

namespace PersonalOpsHub.Models;

/// <summary>
/// Tác vụ tự động hóa cá nhân được lập lịch hoặc kích hoạt thủ công.
/// </summary>
public class ScheduledJob
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Mã định danh duy nhất của Job (ví dụ: JOB_PARTTIME_DOTNET).</summary>
    [Required, MaxLength(80)]
    public string Code { get; set; } = string.Empty;

    /// <summary>Tên hiển thị của Job.</summary>
    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Loại executor: PartTimeJobHunter | CustomerEmailCampaign | MacroEconomyScan | CustomHttpWebhook.</summary>
    [Required, MaxLength(64)]
    public string JobType { get; set; } = "PartTimeJobHunter";

    /// <summary>Nhóm phân loại nghiệp vụ.</summary>
    [MaxLength(80)]
    public string Category { get; set; } = "Tự động hóa";

    /// <summary>Mô tả lịch chạy thân thiện (ví dụ: Mỗi 6 giờ, 08:00 hàng ngày, Thủ công).</summary>
    [MaxLength(120)]
    public string ScheduleCron { get; set; } = "Thủ công";

    /// <summary>Chu kỳ chạy tự động tính bằng phút (0 = chỉ chạy thủ công).</summary>
    [Range(0, 43200)]
    public int IntervalMinutes { get; set; }

    /// <summary>Trạng thái bật/tắt lập lịch tự động.</summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>Cấu hình JSON cho executor (keywords, url, templateCode, provider...).</summary>
    public string ConfigJson { get; set; } = "{}";

    /// <summary>Thời điểm chạy gần nhất (UTC).</summary>
    public DateTime? LastRunAt { get; set; }

    /// <summary>Trạng thái lần chạy gần nhất (Success | Warning | Failed | Pending).</summary>
    [MaxLength(32)]
    public string LastStatus { get; set; } = "Pending";

    /// <summary>Tóm tắt kết quả lần chạy gần nhất.</summary>
    [MaxLength(500)]
    public string LastSummary { get; set; } = "Chưa chạy";

    /// <summary>Tổng số lần đã thực thi.</summary>
    public int TotalRuns { get; set; }

    /// <summary>Thời điểm tạo Job (UTC).</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Nhật ký mỗi lần thực thi của một ScheduledJob.
/// </summary>
public class JobExecutionLog
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Khóa ngoại tham chiếu tới ScheduledJob.</summary>
    public int JobId { get; set; }

    /// <summary>Tên Job tại thời điểm chạy.</summary>
    [MaxLength(200)]
    public string JobName { get; set; } = string.Empty;

    /// <summary>Nguồn kích hoạt: Thủ công hoặc Tự động.</summary>
    [MaxLength(40)]
    public string Trigger { get; set; } = "Thủ công";

    /// <summary>Thời điểm bắt đầu chạy (UTC).</summary>
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Tổng thời gian thực thi (ms).</summary>
    public int DurationMs { get; set; }

    /// <summary>Trạng thái kết thúc: Success | Warning | Failed.</summary>
    [MaxLength(32)]
    public string Status { get; set; } = "Success";

    /// <summary>Số lượng bản ghi/hạng mục đã xử lý.</summary>
    public int ItemsProcessed { get; set; }

    /// <summary>Tóm tắt ngắn gọn kết quả.</summary>
    [MaxLength(600)]
    public string Summary { get; set; } = string.Empty;

    /// <summary>Chi tiết thực thi dạng JSON.</summary>
    public string DetailJson { get; set; } = "{}";
}

/// <summary>
/// Cơ hội việc làm Part-time / Freelance / Remote thu thập được từ radar hoặc nhập tay.
/// </summary>
public class PartTimeJobLead
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Tiêu đề công việc.</summary>
    [Required, MaxLength(260)]
    public string Title { get; set; } = string.Empty;

    /// <summary>Tên công ty hoặc khách hàng tuyển dụng.</summary>
    [Required, MaxLength(180)]
    public string Company { get; set; } = string.Empty;

    /// <summary>Khu vực hoặc hình thức làm việc (Remote VN, Worldwide, Hybrid...).</summary>
    [MaxLength(160)]
    public string Location { get; set; } = "Remote";

    /// <summary>Mức lương hoặc thù lao dự kiến.</summary>
    [MaxLength(140)]
    public string SalaryRate { get; set; } = "Thỏa thuận";

    /// <summary>Danh sách kỹ năng/tags phân tách bởi dấu phẩy.</summary>
    [MaxLength(300)]
    public string Tags { get; set; } = string.Empty;

    /// <summary>Điểm phù hợp với hồ sơ cá nhân (0-100).</summary>
    [Range(0, 100)]
    public int MatchScore { get; set; } = 75;

    /// <summary>Nguồn dữ liệu: Remotive Live | Arbeitnow Live | Curated Fallback | Nhập tay.</summary>
    [MaxLength(80)]
    public string Source { get; set; } = "Curated Fallback";

    /// <summary>Đường dẫn ứng tuyển gốc.</summary>
    [Required, MaxLength(500)]
    public string ApplyUrl { get; set; } = string.Empty;

    /// <summary>Trạng thái theo dõi: Mới | Quan tâm | Đã ứng tuyển | Phỏng vấn | Bỏ qua.</summary>
    [MaxLength(40)]
    public string Status { get; set; } = "Mới";

    /// <summary>Ghi chú cá nhân về công việc.</summary>
    [MaxLength(1000)]
    public string Notes { get; set; } = string.Empty;

    /// <summary>Thời điểm phát hiện/cập nhật (UTC).</summary>
    public DateTime DiscoveredAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Ảnh chụp chỉ số kinh tế vĩ mô từ MacroFlowAtlas / World Bank API.
/// </summary>
public class MacroSnapshot
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Mã chỉ số (ví dụ: NY.GDP.MKTP.KD.ZG, MACRO_ATLAS_STATUS).</summary>
    [Required, MaxLength(100)]
    public string IndicatorCode { get; set; } = string.Empty;

    /// <summary>Mã quốc gia hoặc khu vực (VNM, USA, CHN, GLOBAL).</summary>
    [MaxLength(40)]
    public string CountryCode { get; set; } = "VNM";

    /// <summary>Kỳ báo cáo (ví dụ: 2024, 2025-Q4).</summary>
    [MaxLength(40)]
    public string PeriodLabel { get; set; } = string.Empty;

    /// <summary>Giá trị số đo được.</summary>
    public double Value { get; set; }

    /// <summary>Đơn vị tính (%, USD, điểm).</summary>
    [MaxLength(40)]
    public string Unit { get; set; } = "%";

    /// <summary>Nguồn dữ liệu thực tế.</summary>
    [MaxLength(100)]
    public string Source { get; set; } = "World Bank API";

    /// <summary>Nhận định ngắn gọn cho quyết định kinh doanh/tài chính cá nhân.</summary>
    [MaxLength(600)]
    public string Summary { get; set; } = string.Empty;

    /// <summary>Thời điểm thu thập (UTC).</summary>
    public DateTime CapturedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Ghi chú nhanh cá nhân phục vụ công việc hằng ngày.
/// </summary>
public class QuickNote
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Tiêu đề ghi chú.</summary>
    [Required, MaxLength(180)]
    public string Title { get; set; } = string.Empty;

    /// <summary>Phân loại: Công việc | TMĐT | Tài chính | Checklist.</summary>
    [MaxLength(60)]
    public string Category { get; set; } = "Công việc";

    /// <summary>Nội dung chi tiết ghi chú.</summary>
    [Required, MaxLength(4000)]
    public string Content { get; set; } = string.Empty;

    /// <summary>Ghim lên đầu danh sách.</summary>
    public bool IsPinned { get; set; }

    /// <summary>Thời điểm cập nhật gần nhất (UTC).</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Danh mục dịch vụ và API miễn phí ($0/tháng) dùng cho tự động hóa cá nhân.
/// </summary>
public class FreeApiResource
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Tên dịch vụ hoặc API.</summary>
    [Required, MaxLength(140)]
    public string Name { get; set; } = string.Empty;

    /// <summary>Nhóm: Bản đồ | Việc làm | Vĩ mô | Email | Hạ tầng và DB | Hàng đợi và Edge.</summary>
    [MaxLength(80)]
    public string Category { get; set; } = "Hạ tầng & DB";

    /// <summary>Hạn mức gói miễn phí $0/tháng.</summary>
    [MaxLength(200)]
    public string FreeTierLimit { get; set; } = string.Empty;

    /// <summary>Endpoint API hoặc URL dịch vụ có thể copy nhanh.</summary>
    [Required, MaxLength(400)]
    public string EndpointUrl { get; set; } = string.Empty;

    /// <summary>Liên kết tài liệu hoặc trang đăng ký.</summary>
    [MaxLength(400)]
    public string DocsUrl { get; set; } = string.Empty;

    /// <summary>Có yêu cầu API Key / Token hay không.</summary>
    public bool AuthRequired { get; set; }

    /// <summary>Ghi chú tích hợp thực tế.</summary>
    [MaxLength(500)]
    public string Notes { get; set; } = string.Empty;

    /// <summary>Đánh dấu yêu thích.</summary>
    public bool IsFavorite { get; set; }
}
