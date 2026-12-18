using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace PersonalOpsHub.Models;

/// <summary>
/// Chu kỳ gửi báo cáo định kỳ BI Pulse.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum PulseSchedule
{
    Daily = 1,
    Weekly = 2,
    Monthly = 3
}

/// <summary>
/// Đăng ký gửi báo cáo tổng hợp định kỳ (Scheduled BI Pulse).
/// </summary>
public class ReportPulseSubscription
{
    public int Id { get; set; }

    [Required, MaxLength(64)]
    public string PulseCode { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    /// <summary>ExecutiveOverview | CashflowBi | Pipeline | JobsAutomation | HrOps</summary>
    [Required, MaxLength(48)]
    public string ReportScope { get; set; } = "CashflowBi";

    public PulseSchedule Schedule { get; set; } = PulseSchedule.Weekly;

    public int RunHourUtc { get; set; } = 1;

    /// <summary>0-6 (DayOfWeek) cho Weekly hoặc 1-28 cho Monthly.</summary>
    public int DayOfWeekOrMonth { get; set; } = 1;

    /// <summary>InApp | Email | Webhook | Telegram</summary>
    [Required, MaxLength(32)]
    public string Channel { get; set; } = "InApp";

    [MaxLength(500)]
    public string Recipients { get; set; } = "owner@personalopshub.vn";

    public string IncludedMetricsJson { get; set; } = "[]";

    public bool IsEnabled { get; set; } = true;

    public DateTime? LastSentAtUtc { get; set; }

    public DateTime NextRunAtUtc { get; set; } = DateTime.UtcNow.AddDays(1);

    [MaxLength(32)]
    public string LastStatus { get; set; } = "Pending";

    [MaxLength(1000)]
    public string LastDigestSummary { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Quy tắc cảnh báo ngưỡng chỉ số BI (Threshold Alert Rule) chạy nền bởi AlertEvaluationWorker.
/// </summary>
public class ThresholdAlertRule
{
    public int Id { get; set; }

    [Required, MaxLength(64)]
    public string RuleCode { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string RuleName { get; set; } = string.Empty;

    /// <summary>RunwayMonths | YtdGrossRevenueVnd | MonthlyExpenseVnd | JobFailureRatePct | EcomNetProfitVnd | PendingPayoutLocks | NetSavingsRatePct</summary>
    [Required, MaxLength(64)]
    public string MetricKey { get; set; } = "RunwayMonths";

    [MaxLength(80)]
    public string DimensionFilter { get; set; } = string.Empty;

    /// <summary>LT | LTE | GT | GTE | EQ</summary>
    [Required, MaxLength(12)]
    public string Operator { get; set; } = "LT";

    public decimal ThresholdValue { get; set; }

    /// <summary>Info | Warning | Critical</summary>
    [Required, MaxLength(24)]
    public string Severity { get; set; } = "Warning";

    /// <summary>InApp | Email | Webhook | Telegram</summary>
    [Required, MaxLength(32)]
    public string Channel { get; set; } = "InApp";

    [MaxLength(400)]
    public string Recipients { get; set; } = "owner@personalopshub.vn";

    public int CooldownMinutes { get; set; } = 60;

    public bool IsEnabled { get; set; } = true;

    public decimal? LastEvalValue { get; set; }

    public DateTime? LastEvalAtUtc { get; set; }

    public DateTime? LastTriggeredAtUtc { get; set; }

    [MaxLength(500)]
    public string Description { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Nhật ký sự kiện cảnh báo ngưỡng và gửi bản tin Pulse định kỳ.
/// </summary>
public class ThresholdAlertEvent
{
    public int Id { get; set; }

    /// <summary>ThresholdTriggered | PulseDigestSent | PulseTestSent</summary>
    [Required, MaxLength(40)]
    public string EventType { get; set; } = "ThresholdTriggered";

    public int? RuleId { get; set; }

    public int? PulseId { get; set; }

    [MaxLength(64)]
    public string RuleOrPulseCode { get; set; } = string.Empty;

    [Required, MaxLength(240)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(64)]
    public string MetricKey { get; set; } = string.Empty;

    public decimal? ObservedValue { get; set; }

    public decimal? ThresholdValue { get; set; }

    [MaxLength(24)]
    public string Severity { get; set; } = "Info";

    [MaxLength(32)]
    public string Channel { get; set; } = "InApp";

    /// <summary>Delivered | DryRun | Failed</summary>
    [MaxLength(32)]
    public string DeliveryStatus { get; set; } = "Delivered";

    public string PayloadJson { get; set; } = "{}";

    [MaxLength(1000)]
    public string Message { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Ảnh chụp báo cáo BI chỉ đọc được ký HMAC có thời hạn (Expiring Signed Snapshot).
/// </summary>
public class BiReportSnapshot
{
    public int Id { get; set; }

    [Required, MaxLength(64)]
    public string SnapshotCode { get; set; } = string.Empty;

    [Required, MaxLength(240)]
    public string Title { get; set; } = string.Empty;

    [Required, MaxLength(48)]
    public string Scope { get; set; } = "dashboard";

    public string FiltersJson { get; set; } = "{}";

    public string SummaryPayloadJson { get; set; } = "{}";

    [MaxLength(160)]
    public string CreatedBy { get; set; } = "Admin";

    public DateTime ExpiresAtUtc { get; set; } = DateTime.UtcNow.AddHours(24);

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime? RevokedAtUtc { get; set; }
}

public sealed class UpsertPulseSubscriptionRequest
{
    public string PulseCode { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(48)]
    public string ReportScope { get; set; } = "CashflowBi";

    public PulseSchedule Schedule { get; set; } = PulseSchedule.Weekly;

    public int RunHourUtc { get; set; } = 1;

    public int DayOfWeekOrMonth { get; set; } = 1;

    [Required, MaxLength(32)]
    public string Channel { get; set; } = "InApp";

    [MaxLength(500)]
    public string Recipients { get; set; } = "owner@personalopshub.vn";

    public List<string> IncludedMetrics { get; set; } = new();

    public bool IsEnabled { get; set; } = true;
}

public sealed class UpsertThresholdAlertRuleRequest
{
    public string RuleCode { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string RuleName { get; set; } = string.Empty;

    [Required, MaxLength(64)]
    public string MetricKey { get; set; } = "RunwayMonths";

    [MaxLength(80)]
    public string DimensionFilter { get; set; } = string.Empty;

    [Required, MaxLength(12)]
    public string Operator { get; set; } = "LT";

    public decimal ThresholdValue { get; set; }

    [Required, MaxLength(24)]
    public string Severity { get; set; } = "Warning";

    [Required, MaxLength(32)]
    public string Channel { get; set; } = "InApp";

    [MaxLength(400)]
    public string Recipients { get; set; } = "owner@personalopshub.vn";

    public int CooldownMinutes { get; set; } = 60;

    public bool IsEnabled { get; set; } = true;

    [MaxLength(500)]
    public string Description { get; set; } = string.Empty;
}

public sealed class CreateBiSnapshotRequest
{
    [Required, MaxLength(240)]
    public string Title { get; set; } = string.Empty;

    [Required, MaxLength(48)]
    public string Scope { get; set; } = "dashboard";

    public object? Filters { get; set; }

    public object? Payload { get; set; }

    public int ExpiresInHours { get; set; } = 24;
}
