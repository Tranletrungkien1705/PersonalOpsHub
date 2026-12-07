using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Data;

/// <summary>
/// Ngữ cảnh cơ sở dữ liệu EF Core 8 hỗ trợ đồng thời PostgreSQL (Neon) và SQLite.
/// </summary>
public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<ScheduledJob> ScheduledJobs => Set<ScheduledJob>();
    public DbSet<JobExecutionLog> JobExecutionLogs => Set<JobExecutionLog>();
    public DbSet<PartTimeJobLead> PartTimeJobLeads => Set<PartTimeJobLead>();
    public DbSet<MacroSnapshot> MacroSnapshots => Set<MacroSnapshot>();
    public DbSet<EcommerceWorkflow> EcommerceWorkflows => Set<EcommerceWorkflow>();
    public DbSet<WorkflowRunLog> WorkflowRunLogs => Set<WorkflowRunLog>();
    public DbSet<EcommerceProduct> EcommerceProducts => Set<EcommerceProduct>();
    public DbSet<EcommerceOrder> EcommerceOrders => Set<EcommerceOrder>();
    public DbSet<CustomerContact> CustomerContacts => Set<CustomerContact>();
    public DbSet<EmailTemplate> EmailTemplates => Set<EmailTemplate>();
    public DbSet<EmailDeliveryLog> EmailDeliveryLogs => Set<EmailDeliveryLog>();
    public DbSet<QuickNote> QuickNotes => Set<QuickNote>();
    public DbSet<FreeApiResource> FreeApiResources => Set<FreeApiResource>();
    public DbSet<SupplierOffer> SupplierOffers => Set<SupplierOffer>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<NullableUtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ScheduledJob>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.JobType);
        });

        modelBuilder.Entity<JobExecutionLog>(e =>
        {
            e.HasIndex(x => x.JobId);
            e.HasIndex(x => x.StartedAt);
        });

        modelBuilder.Entity<PartTimeJobLead>(e =>
        {
            e.HasIndex(x => x.ApplyUrl).IsUnique();
            e.HasIndex(x => x.Status);
        });

        modelBuilder.Entity<EcommerceWorkflow>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<WorkflowRunLog>(e =>
        {
            e.HasIndex(x => x.WorkflowId);
            e.HasIndex(x => x.StartedAt);
        });

        modelBuilder.Entity<EcommerceProduct>(e =>
        {
            e.HasIndex(x => x.Sku).IsUnique();
            e.Property(x => x.CostPrice).HasPrecision(18, 2);
            e.Property(x => x.SalePrice).HasPrecision(18, 2);
            e.Property(x => x.PlatformFeePercent).HasPrecision(6, 2);
            e.Property(x => x.ShippingFee).HasPrecision(18, 2);
            e.Property(x => x.AdsCostPerUnit).HasPrecision(18, 2);
            e.Property(x => x.NetProfit).HasPrecision(18, 2);
            e.Property(x => x.MarginPercent).HasPrecision(8, 2);
        });

        modelBuilder.Entity<EcommerceOrder>(e =>
        {
            e.HasIndex(x => x.OrderCode).IsUnique();
            e.HasIndex(x => x.Status);
            e.Property(x => x.UnitPrice).HasPrecision(18, 2);
            e.Property(x => x.PlatformFee).HasPrecision(18, 2);
            e.Property(x => x.ShippingFee).HasPrecision(18, 2);
            e.Property(x => x.AdsCost).HasPrecision(18, 2);
            e.Property(x => x.CostTotal).HasPrecision(18, 2);
            e.Property(x => x.NetProfit).HasPrecision(18, 2);
        });

        modelBuilder.Entity<CustomerContact>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.TotalSpent).HasPrecision(18, 2);
        });

        modelBuilder.Entity<EmailTemplate>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
        });

        modelBuilder.Entity<SupplierOffer>(e =>
        {
            e.HasIndex(x => x.SkuCode).IsUnique();
            e.HasIndex(x => x.Category);
            e.HasIndex(x => x.SourcePlatform);
            e.Property(x => x.TrustScore).HasPrecision(4, 2);
            e.Property(x => x.RepeatBuyerRatePct).HasPrecision(6, 2);
            e.Property(x => x.FactoryPriceCny).HasPrecision(18, 2);
            e.Property(x => x.DomesticCnShipCny).HasPrecision(18, 2);
            e.Property(x => x.LocalWholesaleVnd).HasPrecision(18, 2);
            e.Property(x => x.WeightKg).HasPrecision(10, 3);
            e.Property(x => x.MarketPriceTikTokVn).HasPrecision(18, 2);
            e.Property(x => x.TargetSalePriceVnd).HasPrecision(18, 2);
        });
    }
}

internal sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
{
    public UtcDateTimeConverter()
        : base(
            v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
    {
    }
}

internal sealed class NullableUtcDateTimeConverter : ValueConverter<DateTime?, DateTime?>
{
    public NullableUtcDateTimeConverter()
        : base(
            v => v.HasValue
                ? (v.Value.Kind == DateTimeKind.Utc ? v.Value : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc))
                : v,
            v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v)
    {
    }
}
