using System.ComponentModel.DataAnnotations;

namespace PersonalOpsHub.Models;

/// <summary>
/// Nền tảng Hạ tầng Cloud / Hosting miễn phí, giá rẻ hoặc mới ra mắt để tối ưu chi phí triển khai hệ sinh thái VinaCore.
/// </summary>
public class CloudInfraProvider
{
    public int Id { get; set; }

    [Required, MaxLength(160)]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Frontend/Edge | Backend/Container | Database | Storage/CDN | Email/Notify | AI/GPU | VPS Giá Rẻ
    /// </summary>
    [Required, MaxLength(60)]
    public string Category { get; set; } = "Backend/Container";

    [MaxLength(400)]
    public string WebsiteUrl { get; set; } = string.Empty;

    /// <summary>
    /// Free 100% | Freemium | Giá rẻ &lt; $5/tháng | Mới ra mắt
    /// </summary>
    [Required, MaxLength(40)]
    public string PricingTier { get; set; } = "Free 100%";

    [MaxLength(500)]
    public string FreeQuotaSummary { get; set; } = string.Empty;

    [MaxLength(200)]
    public string RamCpuLimit { get; set; } = string.Empty;

    /// <summary>
    /// Không ngủ | Ngủ sau 15 phút | Serverless 0ms
    /// </summary>
    [MaxLength(80)]
    public string SleepColdStart { get; set; } = "Không ngủ";

    public bool RequiresCard { get; set; }

    [MaxLength(240)]
    public string BestForStack { get; set; } = string.Empty;

    public decimal MonthlyCostUsd { get; set; }

    [Range(1, 5)]
    public int Rating { get; set; } = 4;

    public bool IsUserAdded { get; set; }

    public bool IsNewLaunch { get; set; }

    public bool IsPinned { get; set; }

    [MaxLength(800)]
    public string Notes { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Web/App hoặc kho mã nguồn mở đang hot để theo dõi, phân tích logic mượt mà và áp dụng cho các app VinaCore.
/// </summary>
public class HotWebAppItem
{
    public int Id { get; set; }

    [Required, MaxLength(180)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(200)]
    public string RepoFullName { get; set; } = string.Empty;

    [MaxLength(400)]
    public string LiveUrl { get; set; } = string.Empty;

    /// <summary>
    /// UI/UX Admin | CRM &amp; SaaS | AI &amp; Copilot | E-Commerce | Workflow &amp; Kanban | DevTools &amp; Infra | BI &amp; Analytics
    /// </summary>
    [Required, MaxLength(60)]
    public string Category { get; set; } = "UI/UX Admin";

    public int Stars { get; set; }

    [MaxLength(300)]
    public string TechStack { get; set; } = string.Empty;

    [MaxLength(800)]
    public string SmoothnessLogic { get; set; } = string.Empty;

    [MaxLength(300)]
    public string ApplyToVinaCoreApps { get; set; } = string.Empty;

    /// <summary>
    /// GitHub Live | VinaCore Radar | User Submitted
    /// </summary>
    [MaxLength(60)]
    public string Source { get; set; } = "VinaCore Radar";

    /// <summary>
    /// watching | analyzing | applied | archived
    /// </summary>
    [MaxLength(32)]
    public string Status { get; set; } = "watching";

    public bool IsBookmarked { get; set; }

    [MaxLength(1000)]
    public string Notes { get; set; } = string.Empty;

    public DateTime DiscoveredAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public sealed class UpsertCloudInfraRequest
{
    [Required, MaxLength(160)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(60)]
    public string Category { get; set; } = "Backend/Container";

    [MaxLength(400)]
    public string WebsiteUrl { get; set; } = string.Empty;

    [Required, MaxLength(40)]
    public string PricingTier { get; set; } = "Free 100%";

    [MaxLength(500)]
    public string FreeQuotaSummary { get; set; } = string.Empty;

    [MaxLength(200)]
    public string RamCpuLimit { get; set; } = string.Empty;

    [MaxLength(80)]
    public string SleepColdStart { get; set; } = "Không ngủ";

    public bool RequiresCard { get; set; }

    [MaxLength(240)]
    public string BestForStack { get; set; } = string.Empty;

    [Range(0, 10000)]
    public decimal MonthlyCostUsd { get; set; }

    [Range(1, 5)]
    public int Rating { get; set; } = 4;

    public bool IsNewLaunch { get; set; }

    public bool IsPinned { get; set; }

    [MaxLength(800)]
    public string Notes { get; set; } = string.Empty;
}

public sealed class DiscoverNewCloudRequest
{
    [MaxLength(120)]
    public string? Query { get; set; }

    [Range(7, 365)]
    public int DaysBack { get; set; } = 90;
}

public sealed class UpsertHotWebAppRequest
{
    [Required, MaxLength(180)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(200)]
    public string RepoFullName { get; set; } = string.Empty;

    [MaxLength(400)]
    public string LiveUrl { get; set; } = string.Empty;

    [Required, MaxLength(60)]
    public string Category { get; set; } = "UI/UX Admin";

    [Range(0, 10000000)]
    public int Stars { get; set; }

    [MaxLength(300)]
    public string TechStack { get; set; } = string.Empty;

    [MaxLength(800)]
    public string SmoothnessLogic { get; set; } = string.Empty;

    [MaxLength(300)]
    public string ApplyToVinaCoreApps { get; set; } = string.Empty;

    [MaxLength(60)]
    public string? Source { get; set; }

    [MaxLength(32)]
    public string Status { get; set; } = "watching";

    public bool IsBookmarked { get; set; }

    [MaxLength(1000)]
    public string Notes { get; set; } = string.Empty;
}

public sealed class ScanGithubHotWebAppsRequest
{
    [MaxLength(160)]
    public string? Query { get; set; }

    [MaxLength(60)]
    public string? Category { get; set; }

    [Range(0, 500000)]
    public int MinStars { get; set; } = 1000;

    [MaxLength(40)]
    public string? Language { get; set; }
}
