using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PersonalOpsHub.Models;

/// <summary>
/// Cấu hình định tuyến AI Free đa nhà cung cấp (BYOK tùy chọn, bảo vệ khóa bằng DataProtection, không trả về secret thô).
/// </summary>
[Table("FreeAiProviderConfigs")]
public class FreeAiProviderConfig
{
    public int Id { get; set; }

    [Required, MaxLength(48)]
    public string ProviderId { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    public int Priority { get; set; } = 1;

    [MaxLength(160)]
    public string SelectedModel { get; set; } = string.Empty;

    [MaxLength(400)]
    public string CustomEndpointUrl { get; set; } = string.Empty;

    [MaxLength(1200)]
    public string ProtectedApiKey { get; set; } = string.Empty;

    [MaxLength(32)]
    public string MaskedKeyPreview { get; set; } = string.Empty;

    [MaxLength(32)]
    public string RouterMode { get; set; } = "auto";

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class SaveAiFreeRouterConfigRequest
{
    [MaxLength(32)]
    public string Mode { get; set; } = "auto";

    public List<SaveAiFreeProviderItemRequest> Providers { get; set; } = new();
}

public sealed class SaveAiFreeProviderItemRequest
{
    [Required, MaxLength(48)]
    public string ProviderId { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    [Range(1, 20)]
    public int Priority { get; set; } = 1;

    [MaxLength(160)]
    public string? Model { get; set; }

    [MaxLength(400)]
    public string? CustomUrl { get; set; }

    [MaxLength(400)]
    public string? ApiKey { get; set; }

    public bool ClearKey { get; set; }
}

public sealed class TestAiFreeRouterRequest
{
    [MaxLength(48)]
    public string? ProviderId { get; set; }

    [MaxLength(500)]
    public string? Prompt { get; set; }
}
