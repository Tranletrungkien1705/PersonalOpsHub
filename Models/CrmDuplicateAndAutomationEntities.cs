using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PersonalOpsHub.Models;

/// <summary>
/// Nhật ký kiểm toán gộp trùng lặp hồ sơ CRM / B2B Lead nguyên tử.
/// </summary>
[Table("MergeAuditRecords")]
public class MergeAuditRecord
{
    public int Id { get; set; }

    [Required, MaxLength(32)]
    public string EntityType { get; set; } = "Lead";

    public int SurvivorId { get; set; }

    public string MergedIdsJson { get; set; } = "[]";

    public string FieldOverridesJson { get; set; } = "{}";

    public string RelinkedCountsJson { get; set; } = "{}";

    [MaxLength(160)]
    public string MergedBy { get; set; } = "Admin";

    public DateTime MergedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Quy tắc tự động hóa CRM &amp; cảnh báo SLA theo sự kiện hoặc ngưỡng thời gian.
/// </summary>
[Table("AutomationRules")]
public class AutomationRule
{
    public int Id { get; set; }

    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(64)]
    public string TriggerEvent { get; set; } = "LeadIdleSla";

    public string ConditionsJson { get; set; } = "[]";

    public string ActionsJson { get; set; } = "[]";

    public int Priority { get; set; } = 10;

    public bool IsActive { get; set; } = true;

    public int ExecutionCount { get; set; }

    public DateTime? LastRunUtc { get; set; }

    [MaxLength(500)]
    public string Description { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Chính sách leo thang khi vi phạm SLA theo giai đoạn chăm sóc khách hàng B2B.
/// </summary>
[Table("SlaEscalationPolicies")]
public class SlaEscalationPolicy
{
    public int Id { get; set; }

    public int? RuleId { get; set; }

    [Required, MaxLength(200)]
    public string PolicyName { get; set; } = string.Empty;

    [MaxLength(48)]
    public string EntityScope { get; set; } = "B2bLead";

    public int ThresholdHours { get; set; } = 24;

    public int EscalationLevel { get; set; } = 1;

    [MaxLength(80)]
    public string EscalateToRole { get; set; } = "SalesLead";

    [MaxLength(40)]
    public string NotifyChannel { get; set; } = "InApp";

    [MaxLength(40)]
    public string TargetStage { get; set; } = "new";

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Nhật ký thực thi quy tắc tự động hóa và leo thang SLA (hỗ trợ cả Dry-Run và thực thi thật).
/// </summary>
[Table("RuleExecutionLogs")]
public class RuleExecutionLog
{
    public int Id { get; set; }

    public int RuleId { get; set; }

    [MaxLength(200)]
    public string RuleName { get; set; } = string.Empty;

    [MaxLength(64)]
    public string TriggerEvent { get; set; } = string.Empty;

    [MaxLength(40)]
    public string EntityType { get; set; } = "B2bLead";

    public int? EntityId { get; set; }

    [MaxLength(240)]
    public string EntityLabel { get; set; } = string.Empty;

    public bool IsDryRun { get; set; }

    [MaxLength(32)]
    public string Status { get; set; } = "Success";

    public string MatchedConditionsJson { get; set; } = "[]";

    public string ExecutedActionsJson { get; set; } = "[]";

    [MaxLength(600)]
    public string Summary { get; set; } = string.Empty;

    public DateTime ExecutedAtUtc { get; set; } = DateTime.UtcNow;
}

// ── DTOs & Requests ──────────────────────────────────────────────────────────

public sealed class MergeLeadsRequest
{
    [MaxLength(32)]
    public string EntityType { get; set; } = "Lead";

    [Range(1, int.MaxValue)]
    public int SurvivorId { get; set; }

    [Required]
    public List<int> DuplicateIds { get; set; } = new();

    public Dictionary<string, string?>? FieldOverrides { get; set; }
}

public sealed class DuplicateCandidateDto
{
    public int Id { get; set; }
    public string CompanyName { get; set; } = string.Empty;
    public string TaxCode { get; set; } = string.Empty;
    public string Industry { get; set; } = string.Empty;
    public string Province { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Website { get; set; } = string.Empty;
    public string PublicEmail { get; set; } = string.Empty;
    public string PublicHotline { get; set; } = string.Empty;
    public string CompanySize { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public int AiScore { get; set; }
    public string Tier { get; set; } = "Warm";
    public string Stage { get; set; } = "new";
    public decimal EstimatedDealVnd { get; set; }
    public string Notes { get; set; } = string.Empty;
    public bool SyncedToCrm { get; set; }
    public string SyncedCrmTarget { get; set; } = string.Empty;
    public int OutreachCount { get; set; }
    public int DripEnrollmentCount { get; set; }
    public int ContractDealCount { get; set; }
    public DateTime? EnrichedAtUtc { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class DuplicateClusterDto
{
    public string ClusterId { get; set; } = string.Empty;
    public double SimilarityScore { get; set; }
    public List<string> MatchedFields { get; set; } = new();
    public List<string> MatchReasons { get; set; } = new();
    public int SuggestedSurvivorId { get; set; }
    public List<DuplicateCandidateDto> Leads { get; set; } = new();
}

public sealed class MergeLeadsResultDto
{
    public int AuditRecordId { get; set; }
    public string EntityType { get; set; } = "Lead";
    public int SurvivorId { get; set; }
    public List<int> MergedIds { get; set; } = new();
    public Dictionary<string, int> RelinkedCounts { get; set; } = new();
    public B2bLeadDto Survivor { get; set; } = new();
    public string Message { get; set; } = string.Empty;
}

public sealed class EnrichLeadResponseDto
{
    public B2bLeadDto Lead { get; set; } = new();
    public Dictionary<string, object?> Metadata { get; set; } = new();
    public List<string> EnrichedFields { get; set; } = new();
    public string Message { get; set; } = string.Empty;
}

public sealed class RuleConditionItem
{
    [Required, MaxLength(64)]
    public string Field { get; set; } = "tier";

    [Required, MaxLength(24)]
    public string Op { get; set; } = "eq";

    [MaxLength(200)]
    public string Value { get; set; } = string.Empty;
}

public sealed class RuleActionItem
{
    [Required, MaxLength(64)]
    public string Type { get; set; } = "escalate_sla";

    [MaxLength(120)]
    public string Target { get; set; } = string.Empty;

    [MaxLength(400)]
    public string Value { get; set; } = string.Empty;
}

public sealed class UpsertAutomationRuleRequest
{
    [Required, MaxLength(200)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(64)]
    public string TriggerEvent { get; set; } = "LeadIdleSla";

    public List<RuleConditionItem> Conditions { get; set; } = new();

    public List<RuleActionItem> Actions { get; set; } = new();

    [Range(1, 999)]
    public int Priority { get; set; } = 10;

    public bool IsActive { get; set; } = true;

    [MaxLength(500)]
    public string? Description { get; set; }
}

public sealed class UpsertSlaEscalationRequest
{
    public int? RuleId { get; set; }

    [MaxLength(200)]
    public string? PolicyName { get; set; }

    [MaxLength(48)]
    public string? EntityScope { get; set; } = "B2bLead";

    [Range(1, 8760)]
    public int? ThresholdHours { get; set; }

    [Range(1, 10)]
    public int? EscalationLevel { get; set; }

    [MaxLength(80)]
    public string? EscalateToRole { get; set; }

    [MaxLength(40)]
    public string? NotifyChannel { get; set; }

    [MaxLength(40)]
    public string? TargetStage { get; set; }

    public bool? IsActive { get; set; }

    public bool EvaluateNow { get; set; } = true;
}
