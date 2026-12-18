using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PersonalOpsHub.Models;

/// <summary>
/// Khách hàng doanh nghiệp B2B tiềm năng cho hệ sinh thái 40 phần mềm VinaCore (dữ liệu danh bạ công khai, tuân thủ NĐ 13/2023).
/// </summary>
[Table("B2bLeads")]
public class B2bLead
{
    public int Id { get; set; }

    [Required, MaxLength(240)]
    public string CompanyName { get; set; } = string.Empty;

    [MaxLength(32)]
    public string TaxCode { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string Industry { get; set; } = "Thương mại & Dịch vụ B2B";

    [MaxLength(80)]
    public string Province { get; set; } = "Hà Nội";

    [MaxLength(360)]
    public string Address { get; set; } = string.Empty;

    [MaxLength(260)]
    public string Website { get; set; } = string.Empty;

    [MaxLength(180)]
    public string PublicEmail { get; set; } = string.Empty;

    [MaxLength(40)]
    public string PublicHotline { get; set; } = string.Empty;

    [MaxLength(40)]
    public string CompanySize { get; set; } = "SME 10-50";

    [MaxLength(80)]
    public string Source { get; set; } = "Danh bạ DN B2B";

    public int AiScore { get; set; }

    [MaxLength(16)]
    public string Tier { get; set; } = "Warm";

    public string DigitalGapsJson { get; set; } = "[]";

    public string RecommendedAppsJson { get; set; } = "[]";

    public decimal EstimatedDealVnd { get; set; }

    [MaxLength(1000)]
    public string PitchAngle { get; set; } = string.Empty;

    [MaxLength(32)]
    public string Stage { get; set; } = "new";

    [MaxLength(1200)]
    public string Notes { get; set; } = string.Empty;

    public bool SyncedToCrm { get; set; }

    [MaxLength(120)]
    public string SyncedCrmTarget { get; set; } = string.Empty;

    public DateTime? LastContactedAt { get; set; }

    public int? MergedIntoLeadId { get; set; }

    public DateTime? EnrichedAtUtc { get; set; }

    public string EnrichmentMetadataJson { get; set; } = "{}";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Nhật ký gửi email tiếp cận B2B (Brevo / Zalo ZNS) và đồng bộ sang CRM hệ sinh thái (MiniCSKH / MiniDMS).
/// </summary>
[Table("B2bOutreachLogs")]
public class B2bOutreachLog
{
    public int Id { get; set; }

    public int LeadId { get; set; }

    [Required, MaxLength(40)]
    public string Channel { get; set; } = "BrevoEmail";

    [MaxLength(300)]
    public string Subject { get; set; } = string.Empty;

    [MaxLength(4000)]
    public string BodyPreview { get; set; } = string.Empty;

    [MaxLength(32)]
    public string Status { get; set; } = "Simulated";

    [MaxLength(240)]
    public string ExternalRef { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// ── DTOs & Request Models ────────────────────────────────────────────────────

public sealed class B2bLeadDto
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
    public string DigitalGapsJson { get; set; } = "[]";
    public List<string> DigitalGaps { get; set; } = new();
    public string RecommendedAppsJson { get; set; } = "[]";
    public List<string> RecommendedApps { get; set; } = new();
    public string PrimaryApp { get; set; } = string.Empty;
    public string PrimaryAppDisplayName { get; set; } = string.Empty;
    public string PrimaryAppLiveUrl { get; set; } = string.Empty;
    public string NetworkCode { get; set; } = string.Empty;
    public string NetworkName { get; set; } = string.Empty;
    public List<string> ScoreBreakdown { get; set; } = new();
    public decimal EstimatedDealVnd { get; set; }
    public string PitchAngle { get; set; } = string.Empty;
    public string Stage { get; set; } = "new";
    public string Notes { get; set; } = string.Empty;
    public bool SyncedToCrm { get; set; }
    public string SyncedCrmTarget { get; set; } = string.Empty;
    public DateTime? LastContactedAt { get; set; }
    public int? MergedIntoLeadId { get; set; }
    public DateTime? EnrichedAtUtc { get; set; }
    public string EnrichmentMetadataJson { get; set; } = "{}";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int OutreachCount { get; set; }
}

public sealed class UpsertB2bLeadRequest
{
    [Required, MaxLength(240)]
    public string CompanyName { get; set; } = string.Empty;

    [MaxLength(32)]
    public string TaxCode { get; set; } = string.Empty;

    [MaxLength(100)]
    public string Industry { get; set; } = "Thương mại & Dịch vụ B2B";

    [MaxLength(80)]
    public string Province { get; set; } = "Hà Nội";

    [MaxLength(360)]
    public string Address { get; set; } = string.Empty;

    [MaxLength(260)]
    public string Website { get; set; } = string.Empty;

    [MaxLength(180)]
    public string PublicEmail { get; set; } = string.Empty;

    [MaxLength(40)]
    public string PublicHotline { get; set; } = string.Empty;

    [MaxLength(40)]
    public string CompanySize { get; set; } = "SME 10-50";

    [MaxLength(80)]
    public string Source { get; set; } = "Danh bạ DN B2B";

    public int? AiScore { get; set; }

    public List<string>? DigitalGaps { get; set; }

    public List<string>? RecommendedApps { get; set; }

    public decimal? EstimatedDealVnd { get; set; }

    [MaxLength(1000)]
    public string? PitchAngle { get; set; }

    [MaxLength(32)]
    public string? Stage { get; set; }

    [MaxLength(1200)]
    public string? Notes { get; set; }
}

public sealed class UpdateB2bLeadStageRequest
{
    [Required, MaxLength(32)]
    public string Stage { get; set; } = "new";

    [MaxLength(1200)]
    public string? Notes { get; set; }
}

public sealed class B2bScanRequest
{
    [MaxLength(160)]
    public string? Query { get; set; }

    [MaxLength(32)]
    public string? TaxCode { get; set; }

    [MaxLength(100)]
    public string? Industry { get; set; }

    [MaxLength(80)]
    public string? Province { get; set; }

    [MaxLength(80)]
    public string? Source { get; set; }

    [MaxLength(80)]
    public string? TargetVinaCoreApp { get; set; }
}

public sealed class B2bScanProspectDto
{
    public string ProspectKey { get; set; } = string.Empty;
    public string CompanyName { get; set; } = string.Empty;
    public string TaxCode { get; set; } = string.Empty;
    public string Industry { get; set; } = string.Empty;
    public string Province { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string Website { get; set; } = string.Empty;
    public string PublicEmail { get; set; } = string.Empty;
    public string PublicHotline { get; set; } = string.Empty;
    public string CompanySize { get; set; } = "SME 10-50";
    public string Source { get; set; } = "Danh bạ DN B2B";
    public int AiScore { get; set; }
    public string Tier { get; set; } = "Warm";
    public List<string> ScoreBreakdown { get; set; } = new();
    public List<string> DigitalGaps { get; set; } = new();
    public List<string> RecommendedApps { get; set; } = new();
    public string PrimaryApp { get; set; } = string.Empty;
    public string PrimaryAppDisplayName { get; set; } = string.Empty;
    public string PrimaryAppLiveUrl { get; set; } = string.Empty;
    public string NetworkCode { get; set; } = string.Empty;
    public string NetworkName { get; set; } = string.Empty;
    public decimal EstimatedDealVnd { get; set; }
    public string PitchAngle { get; set; } = string.Empty;
    public bool AlreadySaved { get; set; }
    public int? SavedLeadId { get; set; }
    public bool LiveVerified { get; set; }
}

public sealed class B2bScanResponse
{
    public DateTime ScannedAtUtc { get; set; } = DateTime.UtcNow;
    public string SourceSummary { get; set; } = string.Empty;
    public string? LiveLookupStatus { get; set; }
    public int TotalMatched { get; set; }
    public List<B2bScanProspectDto> Prospects { get; set; } = new();
}

public sealed class B2bImportCsvRequest
{
    [Required]
    public string CsvText { get; set; } = string.Empty;

    [MaxLength(80)]
    public string? DefaultSource { get; set; }
}

public sealed class B2bOutreachRequest
{
    [MaxLength(40)]
    public string Channel { get; set; } = "BrevoEmail";

    [MaxLength(60)]
    public string? AppCode { get; set; }

    [MaxLength(500)]
    public string? CustomNote { get; set; }

    [MaxLength(300)]
    public string? Subject { get; set; }

    [MaxLength(3500)]
    public string? Body { get; set; }

    [MaxLength(180)]
    public string? RecipientEmail { get; set; }
}

public sealed class VinaCoreAppPitchSpec
{
    public string AppCode { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string OneLineValue { get; set; } = string.Empty;
    public string LiveUrl { get; set; } = string.Empty;
    public List<string> TargetIndustries { get; set; } = new();
}

public sealed class VinaCoreNetworkSpec
{
    public string NetworkCode { get; set; } = string.Empty;
    public string NetworkName { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
}

public sealed class TargetedSingleAppPitchDto
{
    public int LeadId { get; set; }
    public string CompanyName { get; set; } = string.Empty;
    public string Industry { get; set; } = string.Empty;
    public string RecipientEmail { get; set; } = string.Empty;
    public string AppCode { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string OneLineValue { get; set; } = string.Empty;
    public string LiveUrl { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string BodyText { get; set; } = string.Empty;
    public string BodyHtml { get; set; } = string.Empty;
}

public sealed class B2bBatchOutreachRequest
{
    [Required]
    public List<int> LeadIds { get; set; } = new();

    [MaxLength(60)]
    public string? OverrideAppCode { get; set; }

    public Dictionary<int, string>? LeadAppOverrides { get; set; }

    [MaxLength(500)]
    public string? CustomNote { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = "BrevoEmail";
}

public sealed class B2bBatchOutreachItemResult
{
    public int LeadId { get; set; }
    public string CompanyName { get; set; } = string.Empty;
    public string Industry { get; set; } = string.Empty;
    public string RecipientEmail { get; set; } = string.Empty;
    public string AppCode { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string LiveUrl { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string ExternalRef { get; set; } = string.Empty;
    public int? LogId { get; set; }
    public string? Error { get; set; }
}

public sealed class B2bBatchOutreachResponse
{
    public int Total { get; set; }
    public int MatchedTotal { get; set; }
    public int SkippedCount { get; set; }
    public int Sent { get; set; }
    public int Simulated { get; set; }
    public int Failed { get; set; }
    public List<B2bBatchOutreachItemResult> Results { get; set; } = new();
}

public sealed class B2bSendAllOutreachRequest
{
    [MaxLength(160)]
    public string? FilterQ { get; set; }

    [MaxLength(32)]
    public string? FilterTier { get; set; }

    [MaxLength(100)]
    public string? FilterIndustry { get; set; }

    [MaxLength(32)]
    public string? FilterStage { get; set; }

    [MaxLength(60)]
    public string? FilterApp { get; set; }

    public bool ExcludeAlreadyContacted { get; set; } = true;

    [MaxLength(60)]
    public string? OverrideAppCode { get; set; }

    [MaxLength(500)]
    public string? CustomNote { get; set; }

    [MaxLength(40)]
    public string Channel { get; set; } = "BrevoEmail";

    [Range(1, 200)]
    public int MaxBatch { get; set; } = 200;
}

public sealed class SaveB2bAutoScheduleRequest
{
    public bool IsEnabled { get; set; }

    [Range(0, 43200)]
    public int IntervalMinutes { get; set; } = 1440;

    [Range(1, 200)]
    public int MaxPerRun { get; set; } = 20;

    public bool OnlyUncontacted { get; set; } = true;

    [MaxLength(32)]
    public string? TierFilter { get; set; } = "Tất cả";

    [MaxLength(100)]
    public string? IndustryFilter { get; set; } = "Tất cả";

    [MaxLength(60)]
    public string? OverrideAppCode { get; set; } = "AUTO";

    [MaxLength(40)]
    public string Channel { get; set; } = "BrevoEmail";

    [MaxLength(500)]
    public string? CustomNote { get; set; }
}

public sealed class B2bSyncCrmRequest
{
    [MaxLength(40)]
    public string TargetCrm { get; set; } = "MiniCSKH";

    [MaxLength(500)]
    public string? Note { get; set; }
}

public sealed class B2bOutreachLogDto
{
    public int Id { get; set; }
    public int LeadId { get; set; }
    public string CompanyName { get; set; } = string.Empty;
    public string TaxCode { get; set; } = string.Empty;
    public string Industry { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;
    public string BodyPreview { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string ExternalRef { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
