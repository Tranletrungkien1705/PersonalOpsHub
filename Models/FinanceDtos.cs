using System.ComponentModel.DataAnnotations;

namespace PersonalOpsHub.Models;

public class UpsertCashflowEntryRequest
{
    [MaxLength(64)]
    public string? EntryCode { get; set; }

    public DateTime OccurredDate { get; set; } = DateTime.UtcNow;

    [Required, MaxLength(24)]
    public string EntryType { get; set; } = "Income";

    [Required, MaxLength(48)]
    public string SourceCategory { get; set; } = "PartTimeFreelance";

    [Required, MaxLength(220)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(160)]
    public string Counterparty { get; set; } = string.Empty;

    [MaxLength(12)]
    public string Currency { get; set; } = "VND";

    [Range(0, 100000000000)]
    public decimal OriginalAmount { get; set; }

    [Range(0.01, 1000000)]
    public decimal FxRateToVnd { get; set; } = 1m;

    [Range(0, 100000000000)]
    public decimal TaxWithheldVnd { get; set; }

    public bool IsTaxDeductible { get; set; }

    [MaxLength(80)]
    public string LinkedReferenceCode { get; set; } = string.Empty;

    [MaxLength(600)]
    public string Notes { get; set; } = string.Empty;
}

public class UpsertFreelanceDealRequest
{
    [MaxLength(64)]
    public string? DealCode { get; set; }

    public int? SourceLeadId { get; set; }

    [Required, MaxLength(240)]
    public string ProjectTitle { get; set; } = string.Empty;

    [Required, MaxLength(180)]
    public string ClientName { get; set; } = string.Empty;

    [MaxLength(80)]
    public string PlatformSource { get; set; } = "Direct";

    [Required, MaxLength(32)]
    public string PipelineStage { get; set; } = "Lead";

    [MaxLength(24)]
    public string BillingModel { get; set; } = "Hourly";

    [MaxLength(12)]
    public string Currency { get; set; } = "USD";

    [Range(0, 1000000000)]
    public decimal HourlyOrFixedRate { get; set; }

    [Range(0, 10000)]
    public decimal EstimatedHours { get; set; } = 40m;

    [Range(1, 1000000)]
    public decimal FxRateToVnd { get; set; } = 25450m;

    [Range(0, 100000000000)]
    public decimal? ContractValueVnd { get; set; }

    [Range(0, 100000000000)]
    public decimal InvoicedAmountVnd { get; set; }

    [Range(0, 100000000000)]
    public decimal PaidAmountVnd { get; set; }

    [MaxLength(64)]
    public string InvoiceNumber { get; set; } = string.Empty;

    public DateTime? StartDateUtc { get; set; }

    public DateTime? DueDateUtc { get; set; }

    [MaxLength(800)]
    public string Notes { get; set; } = string.Empty;
}

public class AdvanceDealStageRequest
{
    [Required, MaxLength(32)]
    public string PipelineStage { get; set; } = "Applied";

    [MaxLength(64)]
    public string? InvoiceNumber { get; set; }

    public decimal? PaidAmountVnd { get; set; }

    public bool SyncToCashflow { get; set; } = true;

    [MaxLength(800)]
    public string? Notes { get; set; }
}

public class UpsertAlertRuleRequest
{
    [MaxLength(64)]
    public string? RuleCode { get; set; }

    [Required, MaxLength(200)]
    public string RuleName { get; set; } = string.Empty;

    [Required, MaxLength(48)]
    public string MetricScope { get; set; } = "CashflowRunway";

    [Required, MaxLength(12)]
    public string Comparator { get; set; } = "LT";

    public decimal ThresholdValue { get; set; }

    [Required, MaxLength(24)]
    public string Severity { get; set; } = "Warning";

    [MaxLength(32)]
    public string Channel { get; set; } = "InApp";

    public bool IsEnabled { get; set; } = true;

    [MaxLength(500)]
    public string Description { get; set; } = string.Empty;
}

public sealed class MonthlyCashflowPointDto
{
    public string MonthKey { get; set; } = string.Empty;
    public string MonthLabel { get; set; } = string.Empty;
    public decimal PartTimeIncomeVnd { get; set; }
    public decimal DropshipNetProfitVnd { get; set; }
    public decimal OtherIncomeVnd { get; set; }
    public decimal TotalIncomeVnd { get; set; }
    public decimal TotalExpenseVnd { get; set; }
    public decimal TaxReserveVnd { get; set; }
    public decimal NetSavingsVnd { get; set; }
    public decimal SavingsRatePct { get; set; }
}

public sealed class CashflowBiReportDto
{
    public decimal TotalPartTimeIncomeVnd { get; set; }
    public decimal TotalDropshipNetProfitVnd { get; set; }
    public decimal LiveEcommerceNetProfitVnd { get; set; }
    public decimal LiveFreelancePaidVnd { get; set; }
    public decimal TotalOtherIncomeVnd { get; set; }
    public decimal TotalIncomeVnd { get; set; }
    public decimal TotalLivingAndOpsExpenseVnd { get; set; }
    public decimal TotalTaxReservedVnd { get; set; }
    public decimal EstimatedTax2026DueVnd { get; set; }
    public decimal TaxReserveGapVnd { get; set; }
    public decimal TaxReserveCoveragePct { get; set; }
    public decimal NetCumulativeSavingsVnd { get; set; }
    public decimal AvgMonthlyIncomeVnd { get; set; }
    public decimal AvgMonthlyBurnVnd { get; set; }
    public decimal AvgMonthlyNetSavingsVnd { get; set; }
    public decimal RunwayMonths { get; set; }
    public decimal YtdGrossRevenueVnd { get; set; }
    public decimal TaxThreshold1BnPct { get; set; }
    public string TaxThresholdStatus { get; set; } = "An toàn dưới 1 tỷ/năm";
    public List<MonthlyCashflowPointDto> MonthlySeries { get; set; } = new();
    public List<PipelineStageSummaryDto> PipelineSummary { get; set; } = new();
}

public sealed class PipelineStageSummaryDto
{
    public string Stage { get; set; } = string.Empty;
    public int Count { get; set; }
    public decimal TotalValueVnd { get; set; }
}

public sealed class AlertEvaluationItemDto
{
    public int RuleId { get; set; }
    public string RuleCode { get; set; } = string.Empty;
    public string RuleName { get; set; } = string.Empty;
    public string MetricScope { get; set; } = string.Empty;
    public string Comparator { get; set; } = string.Empty;
    public decimal ThresholdValue { get; set; }
    public decimal CurrentValue { get; set; }
    public bool IsTriggered { get; set; }
    public string Severity { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}
