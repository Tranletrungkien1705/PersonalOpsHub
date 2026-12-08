using System.ComponentModel.DataAnnotations;

namespace PersonalOpsHub.Models;

/// <summary>
/// Bản ghi thu chi &amp; dự phòng thuế đa nguồn cho bộ theo dõi dòng tiền cá nhân.
/// </summary>
public class CashflowEntry
{
    public int Id { get; set; }

    [Required, MaxLength(64)]
    public string EntryCode { get; set; } = string.Empty;

    public DateTime OccurredDate { get; set; } = DateTime.UtcNow;

    /// <summary>Income | Expense | TaxReserve</summary>
    [Required, MaxLength(24)]
    public string EntryType { get; set; } = "Income";

    /// <summary>PartTimeFreelance | DropshipNetProfit | TaxReserve2026 | LivingExpense | AdsAndTools | OtherIncome</summary>
    [Required, MaxLength(48)]
    public string SourceCategory { get; set; } = "PartTimeFreelance";

    [Required, MaxLength(220)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(160)]
    public string Counterparty { get; set; } = string.Empty;

    [MaxLength(12)]
    public string Currency { get; set; } = "VND";

    public decimal OriginalAmount { get; set; }

    public decimal FxRateToVnd { get; set; } = 1m;

    public decimal AmountVnd { get; set; }

    public decimal TaxWithheldVnd { get; set; }

    public bool IsTaxDeductible { get; set; }

    [MaxLength(80)]
    public string LinkedReferenceCode { get; set; } = string.Empty;

    [MaxLength(600)]
    public string Notes { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Hồ sơ phễu ứng tuyển &amp; hợp đồng Freelance (Lead -> Applied -> Interview -> ActiveContract -> Invoiced -> Paid).
/// </summary>
public class FreelanceContractDeal
{
    public int Id { get; set; }

    [Required, MaxLength(64)]
    public string DealCode { get; set; } = string.Empty;

    public int? SourceLeadId { get; set; }

    [Required, MaxLength(240)]
    public string ProjectTitle { get; set; } = string.Empty;

    [Required, MaxLength(180)]
    public string ClientName { get; set; } = string.Empty;

    [MaxLength(80)]
    public string PlatformSource { get; set; } = "Direct";

    /// <summary>Lead | Applied | Interview | ActiveContract | Invoiced | Paid | Cancelled</summary>
    [Required, MaxLength(32)]
    public string PipelineStage { get; set; } = "Lead";

    /// <summary>Hourly | Fixed | Retainer</summary>
    [MaxLength(24)]
    public string BillingModel { get; set; } = "Hourly";

    [MaxLength(12)]
    public string Currency { get; set; } = "USD";

    public decimal HourlyOrFixedRate { get; set; }

    public decimal EstimatedHours { get; set; } = 40m;

    public decimal FxRateToVnd { get; set; } = 25450m;

    public decimal ContractValueVnd { get; set; }

    public decimal InvoicedAmountVnd { get; set; }

    public decimal PaidAmountVnd { get; set; }

    [MaxLength(64)]
    public string InvoiceNumber { get; set; } = string.Empty;

    /// <summary>Dự phòng thuế dịch vụ HKD/TNCN 2026 (7% = 2% GTGT + 5% TNCN).</summary>
    public decimal TaxReserve7PctVnd { get; set; }

    public DateTime StartDateUtc { get; set; } = DateTime.UtcNow;

    public DateTime? DueDateUtc { get; set; }

    public DateTime? PaidAtUtc { get; set; }

    [MaxLength(800)]
    public string Notes { get; set; } = string.Empty;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Quy tắc cảnh báo vận hành tự động (Runway, Chi phí, Lỗi Job, Tỷ giá CNY, Ngưỡng thuế 2026).
/// </summary>
public class OpsAlertRule
{
    public int Id { get; set; }

    [Required, MaxLength(64)]
    public string RuleCode { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string RuleName { get; set; } = string.Empty;

    /// <summary>CashflowRunway | MonthlyExpenseCap | JobFailureRate | FxDriftCny | TaxThresholdYtd2026 | PipelineStaleLeads</summary>
    [Required, MaxLength(48)]
    public string MetricScope { get; set; } = "CashflowRunway";

    /// <summary>LT | LTE | GT | GTE</summary>
    [Required, MaxLength(12)]
    public string Comparator { get; set; } = "LT";

    public decimal ThresholdValue { get; set; }

    /// <summary>Info | Warning | Critical</summary>
    [Required, MaxLength(24)]
    public string Severity { get; set; } = "Warning";

    /// <summary>InApp | EmailDryRun | Webhook</summary>
    [MaxLength(32)]
    public string Channel { get; set; } = "InApp";

    public bool IsEnabled { get; set; } = true;

    public decimal? LastEvalValue { get; set; }

    public DateTime? LastTriggeredAtUtc { get; set; }

    [MaxLength(500)]
    public string Description { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
