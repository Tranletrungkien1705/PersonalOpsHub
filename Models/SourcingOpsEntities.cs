using System.ComponentModel.DataAnnotations;

namespace PersonalOpsHub.Models;

/// <summary>
/// Nhật ký mỗi lần chạy Job quét thị trường 1688–TikTok &amp; tỷ giá CNY/VND công khai.
/// </summary>
public class SourcingMarketScanLog
{
    public int Id { get; set; }

    [Required, MaxLength(80)]
    public string TriggerSource { get; set; } = "Công khai theo yêu cầu";

    public decimal CnyRateUsed { get; set; }
    public int TotalSkusScanned { get; set; }
    public int WinnerCount { get; set; }
    public int TrapCount { get; set; }
    public decimal AvgWinnerMarginPct { get; set; }

    [MaxLength(60)]
    public string TopOpportunitySku { get; set; } = string.Empty;

    [MaxLength(500)]
    public string TopOpportunitySummary { get; set; } = string.Empty;

    public string HighlightsJson { get; set; } = "[]";

    [Required, MaxLength(40)]
    public string Status { get; set; } = "Success";

    public int DurationMs { get; set; }
    public DateTime ScannedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>SKU nổi bật trong đợt quét thị trường (biên cao nhất / vốn rẻ nhất / cảnh báo bẫy đỏ).</summary>
public class ScannerTopMoverDto
{
    public string SkuCode { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string SourcePlatform { get; set; } = string.Empty;
    public decimal ActiveLandedCostVnd { get; set; }
    public decimal TargetSalePriceVnd { get; set; }
    public decimal NetProfitVnd { get; set; }
    public decimal NetMarginPct { get; set; }
    public decimal PriceMultiple { get; set; }
    public string Verdict { get; set; } = string.Empty;
    public string Tag { get; set; } = string.Empty;
}

/// <summary>DTO hiển thị lịch sử chạy Job quét thị trường.</summary>
public class SourcingMarketScanLogDto
{
    public int Id { get; set; }
    public string TriggerSource { get; set; } = string.Empty;
    public decimal CnyRateUsed { get; set; }
    public int TotalSkusScanned { get; set; }
    public int WinnerCount { get; set; }
    public int TrapCount { get; set; }
    public decimal AvgWinnerMarginPct { get; set; }
    public string TopOpportunitySku { get; set; } = string.Empty;
    public string TopOpportunitySummary { get; set; } = string.Empty;
    public List<ScannerTopMoverDto> Highlights { get; set; } = new();
    public string Status { get; set; } = string.Empty;
    public int DurationMs { get; set; }
    public DateTime ScannedAtUtc { get; set; }
}

/// <summary>Phản hồi trạng thái &amp; kết quả Job quét nguồn hàng công khai.</summary>
public class SourcingScannerResponse
{
    public bool WarmingUp { get; set; }
    public string? LastError { get; set; }
    public bool Throttled { get; set; }
    public int CooldownRemainingSeconds { get; set; }
    public string? Message { get; set; }
    public string JobName { get; set; } = "Quét Nguồn Hàng 1688–TikTok & Tỷ giá Live";
    public string ScheduleLabel { get; set; } = "Mỗi 6 giờ + Quét theo yêu cầu";
    public int CooldownSeconds { get; set; } = 25;
    public LiveFxRateDto? LiveFx { get; set; }
    public int TotalSkus { get; set; }
    public int WinnerCount { get; set; }
    public int TrapCount { get; set; }
    public decimal AvgWinnerMarginPct { get; set; }
    public List<ScannerTopMoverDto> TopMovers { get; set; } = new();
    public List<SourcingMarketScanLogDto> RecentLogs { get; set; } = new();
}

/// <summary>Mẫu quy trình vận hành dropshipping / nhập hàng thực chiến.</summary>
public class SourcingWorkflowTemplateDto
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string TargetGoal { get; set; } = string.Empty;
    public string DurationLabel { get; set; } = string.Empty;
    public string BestForMode { get; set; } = string.Empty;
    public string BestForChannel { get; set; } = string.Empty;
    public List<string> KeyKpis { get; set; } = new();
    public List<SourcingWorkflowStepTemplateDto> DefaultSteps { get; set; } = new();
}

/// <summary>Bước chuẩn trong quy trình vận hành nguồn hàng.</summary>
public class SourcingWorkflowStepTemplateDto
{
    public int StepOrder { get; set; }
    public string Title { get; set; } = string.Empty;
    public string OwnerRole { get; set; } = string.Empty;
    public string ActionSummary { get; set; } = string.Empty;
}

/// <summary>Yêu cầu mô phỏng quy trình thực thi cho một SKU cụ thể.</summary>
public class WorkflowSimulateRequest
{
    [Required, MaxLength(40)]
    public string WorkflowCode { get; set; } = "WF-SRC-01";

    [Required, MaxLength(60)]
    public string SkuCode { get; set; } = string.Empty;

    public int MonthlyOrders { get; set; } = 150;
    public string? Mode { get; set; }
    public string? Channel { get; set; }
    public decimal? ReturnRatePct { get; set; }
    public decimal? CnyRate { get; set; }
}

/// <summary>Chi tiết một bước mô phỏng quy trình gắn với số liệu SKU thực tế.</summary>
public class WorkflowSimulatedStepDto
{
    public int StepOrder { get; set; }
    public string Title { get; set; } = string.Empty;
    public string OwnerRole { get; set; } = string.Empty;
    public string ActionSummary { get; set; } = string.Empty;
    public string ComputedMetric { get; set; } = string.Empty;
    public string StatusTag { get; set; } = "Đạt chuẩn";
}

/// <summary>Kết quả mô phỏng quy trình theo SKU.</summary>
public class WorkflowSimulateResponse
{
    public string WorkflowCode { get; set; } = string.Empty;
    public string WorkflowName { get; set; } = string.Empty;
    public string SkuCode { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public int MonthlyOrders { get; set; }
    public string Verdict { get; set; } = string.Empty;
    public decimal EstimatedSampleBudgetVnd { get; set; }
    public decimal MonthlyRevenueVnd { get; set; }
    public decimal MonthlyNetProfitVnd { get; set; }
    public int BreakEvenOrders { get; set; }
    public string RecommendedAction { get; set; } = string.Empty;
    public SourcingEvalOptions OptionsUsed { get; set; } = new();
    public List<WorkflowSimulatedStepDto> Steps { get; set; } = new();
}

/// <summary>Yêu cầu sinh kịch bản video dọc 9:16 + phụ đề SRT + Docker FFmpeg blueprint cho SKU.</summary>
public class VideoScriptRequest
{
    [Required, MaxLength(60)]
    public string SkuCode { get; set; } = string.Empty;

    [MaxLength(40)]
    public string Format { get; set; } = "tiktok_review_30s";

    [MaxLength(40)]
    public string Tone { get; set; } = "honest_deal";

    [MaxLength(200)]
    public string? CustomHook { get; set; }

    public decimal? CnyRate { get; set; }
    public string? Mode { get; set; }
    public string? Channel { get; set; }
}

/// <summary>Một phân cảnh trong kịch bản video 9:16.</summary>
public class VideoSceneDto
{
    public int Index { get; set; }
    public int StartSec { get; set; }
    public int EndSec { get; set; }
    public string Phase { get; set; } = string.Empty;
    public string Headline { get; set; } = string.Empty;
    public string Caption { get; set; } = string.Empty;
    public string VoiceoverVi { get; set; } = string.Empty;
    public string VisualCue { get; set; } = string.Empty;
    public string BadgeText { get; set; } = string.Empty;
    public string AccentHex { get; set; } = "#0f766e";
}

/// <summary>Kết quả kịch bản video, file phụ đề .srt và Docker FFmpeg pipeline.</summary>
public class VideoScriptResponse
{
    public string SkuCode { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Format { get; set; } = string.Empty;
    public string Tone { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int TotalDurationSec { get; set; }
    public string MusicStyle { get; set; } = string.Empty;
    public List<string> Hashtags { get; set; } = new();
    public List<VideoSceneDto> Scenes { get; set; } = new();
    public string SrtContent { get; set; } = string.Empty;
    public string DockerPipelineScript { get; set; } = string.Empty;
}

/// <summary>Yêu cầu tạo Video AI theo yêu cầu (Người dẫn Live AI + Ảnh sản phẩm AI + Kịch bản 5 cảnh).</summary>
public class AiVideoStudioRequest
{
    [MaxLength(800)]
    public string ProductRequest { get; set; } = string.Empty;

    [MaxLength(180)]
    public string? ProductName { get; set; }

    [MaxLength(80)]
    public string? ProductPrice { get; set; }

    [MaxLength(80)]
    public string? PresenterStyle { get; set; }

    [MaxLength(160)]
    public string? TargetAudience { get; set; }

    [MaxLength(40)]
    public string? Format { get; set; }

    [MaxLength(40)]
    public string? Tone { get; set; }
}

/// <summary>Thông tin model AI đã thực thi tạo hình ảnh và kịch bản.</summary>
public class AiVideoStudioModelsDto
{
    public string ImageModel { get; set; } = string.Empty;
    public string ScriptModel { get; set; } = string.Empty;
}

/// <summary>Kết quả AI Video Studio gồm ảnh Người dẫn Live, 2 ảnh sản phẩm AI và kịch bản 5 phân cảnh.</summary>
public class AiVideoStudioResponse
{
    public bool Ok { get; set; } = true;
    public string PresenterImageDataUrl { get; set; } = string.Empty;
    public string ProductHeroDataUrl { get; set; } = string.Empty;
    public string ProductDetailDataUrl { get; set; } = string.Empty;
    public List<VideoSceneDto> Scenes { get; set; } = new();
    public List<string> Hashtags { get; set; } = new();
    public AiVideoStudioModelsDto AiModels { get; set; } = new();
    public string CustomProductName { get; set; } = string.Empty;
    public string CustomPrice { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int TotalDurationSec { get; set; }
    public string MusicStyle { get; set; } = string.Empty;
    public string SrtContent { get; set; } = string.Empty;
    public string PresenterStyleLabel { get; set; } = string.Empty;
    public bool ScriptFromAi { get; set; }
    public int GeneratedImageCount { get; set; }
}
