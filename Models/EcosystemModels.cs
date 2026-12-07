using System.ComponentModel.DataAnnotations;

namespace PersonalOpsHub.Models;

/// <summary>Nhóm lĩnh vực trong Hệ sinh thái 35 ứng dụng.</summary>
public class EcosystemDomainSummaryDto
{
    public string Key { get; set; } = string.Empty;
    public string Id => Key;
    public string Label { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int AppCount { get; set; }
    public int Count => AppCount;
}

/// <summary>Thông tin một ứng dụng thành viên đã xác minh trong hệ sinh thái.</summary>
public class EcosystemAppDto
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public string DomainLabel { get; set; } = string.Empty;
    public string RoleSummary { get; set; } = string.Empty;
    public string LiveUrl { get; set; } = string.Empty;
    public string HealthPath { get; set; } = "/healthz";
    public bool SupportsDirectSync { get; set; }
}

/// <summary>Một bước trong chuỗi liên thông ứng dụng của Business Case.</summary>
public class BusinessCaseStepDto
{
    public int StepOrder { get; set; }
    public string AppKey { get; set; } = string.Empty;
    public string AppName { get; set; } = string.Empty;
    public string RoleInCase { get; set; } = string.Empty;
    public string LiveUrl { get; set; } = string.Empty;
    public string ActionHint { get; set; } = string.Empty;
}

/// <summary>Kịch bản nghiệp vụ đầu-cuối (End-to-End Business Case) liên thông đa ứng dụng.</summary>
public class BusinessCaseDto
{
    public string CaseCode { get; set; } = string.Empty;
    public string Pillar { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Trigger { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string Message => Summary;
    public string LegalAndTaxRule { get; set; } = string.Empty;
    public string AccountingNote { get; set; } = string.Empty;
    public List<string> RelatedPlaybookCodes { get; set; } = new();
    public List<BusinessCaseStepDto> AppChain { get; set; } = new();
}

/// <summary>Bản đồ kiến trúc hệ sinh thái 35 ứng dụng &amp; 14 kịch bản nghiệp vụ đầu-cuối.</summary>
public class EcosystemBlueprintResponse
{
    public int TotalApps { get; set; }
    public int TotalCases { get; set; }
    public List<EcosystemDomainSummaryDto> Domains { get; set; } = new();
    public List<EcosystemAppDto> Apps { get; set; } = new();
    public List<BusinessCaseDto> BusinessCases { get; set; } = new();
}

/// <summary>Đích đồng bộ dữ liệu được phép (allowlisted) trong Cầu nối Hệ sinh thái Pha 2.</summary>
public class EcosystemSyncTargetDto
{
    public string TargetKey { get; set; } = string.Empty;
    public string TargetName { get; set; } = string.Empty;
    public string Cluster { get; set; } = string.Empty;
    public string LiveUrl { get; set; } = string.Empty;
    public string SyncPath { get; set; } = string.Empty;
    public string EndpointPath => SyncPath;
    public string HealthPath { get; set; } = "/healthz";
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}

/// <summary>Danh sách 8 đích đồng bộ trong Cầu nối Hệ sinh thái.</summary>
public class EcosystemSyncTargetsResponse
{
    public int Total { get; set; }
    public List<EcosystemSyncTargetDto> Targets { get; set; } = new();
}

/// <summary>Yêu cầu đẩy dữ liệu lô hàng sang một ứng dụng đích thuộc allowlist.</summary>
public class EcosystemSyncDispatchRequest
{
    [Range(1, int.MaxValue)]
    public int BatchId { get; set; }

    [Required, MaxLength(40)]
    public string TargetKey { get; set; } = string.Empty;

    public bool DryRun { get; set; } = true;

    [MaxLength(4096)]
    public string? BearerToken { get; set; }

    [MaxLength(500)]
    public string? Note { get; set; }
}

/// <summary>Kết quả mô phỏng (Dry-Run) hoặc đẩy dữ liệu thực (Live Dispatch) sang ứng dụng đích.</summary>
public class EcosystemSyncDispatchResponse
{
    public int BatchId { get; set; }
    public string BatchCode { get; set; } = string.Empty;
    public string TargetKey { get; set; } = string.Empty;
    public string TargetName { get; set; } = string.Empty;
    public string Cluster { get; set; } = string.Empty;
    public string EndpointUrl { get; set; } = string.Empty;
    public bool DryRun { get; set; }
    public bool Dispatched { get; set; }
    public bool Success { get; set; }
    public int? StatusCode { get; set; }
    public long LatencyMs { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string Message => Summary;
    public string? UpstreamSnippet { get; set; }
    public object PayloadPreview { get; set; } = new();
}

/// <summary>Kết quả kiểm tra sức khỏe (Health Probe) một ứng dụng đích.</summary>
public class EcosystemProbeTargetResultDto
{
    public string TargetKey { get; set; } = string.Empty;
    public string TargetName { get; set; } = string.Empty;
    public string LiveUrl { get; set; } = string.Empty;
    public string HealthUrl { get; set; } = string.Empty;
    public bool Ok { get; set; }
    public int? StatusCode { get; set; }
    public long LatencyMs { get; set; }
    public string Note { get; set; } = string.Empty;
}

/// <summary>Tổng hợp kết quả kiểm tra song song 8 đích đồng bộ trong hệ sinh thái.</summary>
public class EcosystemProbeResponse
{
    public DateTime ProbedAtUtc { get; set; }
    public List<EcosystemProbeTargetResultDto> Results { get; set; } = new();
}
