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
    public DbSet<DataProtectionKeyRecord> DataProtectionKeys => Set<DataProtectionKeyRecord>();
    public DbSet<LocalUserAccount> LocalUserAccounts => Set<LocalUserAccount>();
    public DbSet<SourcingMarketScanLog> SourcingMarketScanLogs => Set<SourcingMarketScanLog>();
    public DbSet<ShipmentBatch> ShipmentBatches => Set<ShipmentBatch>();
    public DbSet<ShipmentExpenseItem> ShipmentExpenseItems => Set<ShipmentExpenseItem>();
    public DbSet<WarehouseMovementLog> WarehouseMovementLogs => Set<WarehouseMovementLog>();
    public DbSet<CashflowEntry> CashflowEntries => Set<CashflowEntry>();
    public DbSet<FreelanceContractDeal> FreelanceContractDeals => Set<FreelanceContractDeal>();
    public DbSet<OpsAlertRule> OpsAlertRules => Set<OpsAlertRule>();
    public DbSet<B2bLead> B2bLeads => Set<B2bLead>();
    public DbSet<B2bOutreachLog> B2bOutreachLogs => Set<B2bOutreachLog>();
    public DbSet<CloudInfraProvider> CloudInfraProviders => Set<CloudInfraProvider>();
    public DbSet<HotWebAppItem> HotWebAppItems => Set<HotWebAppItem>();
    public DbSet<FreeAiProviderConfig> FreeAiProviderConfigs => Set<FreeAiProviderConfig>();
    public DbSet<MergeAuditRecord> MergeAuditRecords => Set<MergeAuditRecord>();
    public DbSet<AutomationRule> AutomationRules => Set<AutomationRule>();
    public DbSet<SlaEscalationPolicy> SlaEscalationPolicies => Set<SlaEscalationPolicy>();
    public DbSet<RuleExecutionLog> RuleExecutionLogs => Set<RuleExecutionLog>();
    public DbSet<ReportPulseSubscription> ReportPulseSubscriptions => Set<ReportPulseSubscription>();
    public DbSet<ThresholdAlertRule> ThresholdAlertRules => Set<ThresholdAlertRule>();
    public DbSet<ThresholdAlertEvent> ThresholdAlertEvents => Set<ThresholdAlertEvent>();
    public DbSet<BiReportSnapshot> BiReportSnapshots => Set<BiReportSnapshot>();
    public DbSet<MemberLeaveBalance> MemberLeaveBalances => Set<MemberLeaveBalance>();
    public DbSet<SubcontractorShift> SubcontractorShifts => Set<SubcontractorShift>();
    public DbSet<LeaveOvertimeRequest> LeaveOvertimeRequests => Set<LeaveOvertimeRequest>();
    public DbSet<PayoutLockBatch> PayoutLockBatches => Set<PayoutLockBatch>();
    public DbSet<SubcontractorPayslip> SubcontractorPayslips => Set<SubcontractorPayslip>();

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

        modelBuilder.Entity<DataProtectionKeyRecord>(e =>
        {
            e.ToTable("DataProtectionKeys");
        });

        modelBuilder.Entity<SourcingMarketScanLog>(e =>
        {
            e.ToTable("SourcingMarketScanLogs");
            e.HasIndex(x => x.ScannedAtUtc);
            e.Property(x => x.CnyRateUsed).HasPrecision(18, 2);
            e.Property(x => x.AvgWinnerMarginPct).HasPrecision(8, 2);
        });

        modelBuilder.Entity<ShipmentBatch>(e =>
        {
            e.ToTable("ShipmentBatches");
            e.HasIndex(x => x.BatchCode).IsUnique();
            e.HasIndex(x => x.SkuCode);
            e.HasIndex(x => x.CurrentStage);
            e.Property(x => x.FactoryUnitPriceCny).HasPrecision(18, 2);
            e.Property(x => x.CnyRate).HasPrecision(18, 2);
            e.Property(x => x.DomesticCnFreightVnd).HasPrecision(18, 2);
            e.Property(x => x.InternationalFreightVnd).HasPrecision(18, 2);
            e.Property(x => x.CustomsBrokerFeeVnd).HasPrecision(18, 2);
            e.Property(x => x.ImportDutyRatePct).HasPrecision(8, 2);
            e.Property(x => x.ImportVatRatePct).HasPrecision(8, 2);
            e.Property(x => x.ExpectedUnitSalePriceVnd).HasPrecision(18, 2);
            e.Property(x => x.PlatformFeePct).HasPrecision(8, 2);
            e.Property(x => x.AdsBudgetVnd).HasPrecision(18, 2);
            e.Property(x => x.ReturnRatePct).HasPrecision(8, 2);
        });

        modelBuilder.Entity<ShipmentExpenseItem>(e =>
        {
            e.ToTable("ShipmentExpenseItems");
            e.HasIndex(x => x.BatchId);
            e.Property(x => x.AmountVnd).HasPrecision(18, 2);
        });

        modelBuilder.Entity<WarehouseMovementLog>(e =>
        {
            e.ToTable("WarehouseMovementLogs");
            e.HasIndex(x => x.BatchId);
            e.HasIndex(x => x.MovedAtUtc);
        });

        modelBuilder.Entity<CashflowEntry>(e =>
        {
            e.ToTable("CashflowEntries");
            e.HasIndex(x => x.EntryCode).IsUnique();
            e.HasIndex(x => x.OccurredDate);
            e.HasIndex(x => x.SourceCategory);
            e.Property(x => x.OriginalAmount).HasPrecision(18, 2);
            e.Property(x => x.FxRateToVnd).HasPrecision(18, 2);
            e.Property(x => x.AmountVnd).HasPrecision(18, 2);
            e.Property(x => x.TaxWithheldVnd).HasPrecision(18, 2);
        });

        modelBuilder.Entity<FreelanceContractDeal>(e =>
        {
            e.ToTable("FreelanceContractDeals");
            e.HasIndex(x => x.DealCode).IsUnique();
            e.HasIndex(x => x.PipelineStage);
            e.Property(x => x.HourlyOrFixedRate).HasPrecision(18, 2);
            e.Property(x => x.EstimatedHours).HasPrecision(10, 2);
            e.Property(x => x.FxRateToVnd).HasPrecision(18, 2);
            e.Property(x => x.ContractValueVnd).HasPrecision(18, 2);
            e.Property(x => x.InvoicedAmountVnd).HasPrecision(18, 2);
            e.Property(x => x.PaidAmountVnd).HasPrecision(18, 2);
            e.Property(x => x.TaxReserve7PctVnd).HasPrecision(18, 2);
        });

        modelBuilder.Entity<OpsAlertRule>(e =>
        {
            e.ToTable("OpsAlertRules");
            e.HasIndex(x => x.RuleCode).IsUnique();
            e.Property(x => x.ThresholdValue).HasPrecision(18, 2);
            e.Property(x => x.LastEvalValue).HasPrecision(18, 2);
        });

        modelBuilder.Entity<B2bLead>(e =>
        {
            e.ToTable("B2bLeads");
            e.HasIndex(x => x.TaxCode);
            e.HasIndex(x => x.Industry);
            e.HasIndex(x => x.Stage);
            e.HasIndex(x => x.Tier);
            e.HasIndex(x => x.AiScore);
            e.Property(x => x.EstimatedDealVnd).HasPrecision(18, 2);
        });

        modelBuilder.Entity<B2bOutreachLog>(e =>
        {
            e.ToTable("B2bOutreachLogs");
            e.HasIndex(x => x.LeadId);
            e.HasIndex(x => x.Channel);
            e.HasIndex(x => x.CreatedAt);
        });

        modelBuilder.Entity<CloudInfraProvider>(e =>
        {
            e.ToTable("CloudInfraProviders");
            e.HasIndex(x => x.Category);
            e.HasIndex(x => x.PricingTier);
            e.HasIndex(x => x.IsPinned);
            e.HasIndex(x => x.IsNewLaunch);
            e.Property(x => x.MonthlyCostUsd).HasPrecision(10, 2);
        });

        modelBuilder.Entity<HotWebAppItem>(e =>
        {
            e.ToTable("HotWebAppItems");
            e.HasIndex(x => x.Category);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.IsBookmarked);
            e.HasIndex(x => x.Stars);
        });

        modelBuilder.Entity<FreeAiProviderConfig>(e =>
        {
            e.ToTable("FreeAiProviderConfigs");
            e.HasIndex(x => x.ProviderId).IsUnique();
            e.HasIndex(x => x.Priority);
        });

        modelBuilder.Entity<MergeAuditRecord>(e =>
        {
            e.ToTable("MergeAuditRecords");
            e.HasIndex(x => x.EntityType);
            e.HasIndex(x => x.SurvivorId);
            e.HasIndex(x => x.MergedAtUtc);
        });

        modelBuilder.Entity<AutomationRule>(e =>
        {
            e.ToTable("AutomationRules");
            e.HasIndex(x => x.TriggerEvent);
            e.HasIndex(x => x.IsActive);
            e.HasIndex(x => x.Priority);
        });

        modelBuilder.Entity<SlaEscalationPolicy>(e =>
        {
            e.ToTable("SlaEscalationPolicies");
            e.HasIndex(x => x.RuleId);
            e.HasIndex(x => x.IsActive);
        });

        modelBuilder.Entity<RuleExecutionLog>(e =>
        {
            e.ToTable("RuleExecutionLogs");
            e.HasIndex(x => x.RuleId);
            e.HasIndex(x => x.ExecutedAtUtc);
            e.HasIndex(x => x.IsDryRun);
        });

        modelBuilder.Entity<ReportPulseSubscription>(e =>
        {
            e.ToTable("ReportPulseSubscriptions");
            e.HasIndex(x => x.PulseCode).IsUnique();
            e.HasIndex(x => x.IsEnabled);
            e.HasIndex(x => x.NextRunAtUtc);
            e.Property(x => x.Schedule).HasConversion<string>().HasMaxLength(24);
        });

        modelBuilder.Entity<ThresholdAlertRule>(e =>
        {
            e.ToTable("ThresholdAlertRules");
            e.HasIndex(x => x.RuleCode).IsUnique();
            e.HasIndex(x => x.MetricKey);
            e.HasIndex(x => x.IsEnabled);
            e.Property(x => x.ThresholdValue).HasPrecision(18, 2);
            e.Property(x => x.LastEvalValue).HasPrecision(18, 2);
        });

        modelBuilder.Entity<ThresholdAlertEvent>(e =>
        {
            e.ToTable("ThresholdAlertEvents");
            e.HasIndex(x => x.EventType);
            e.HasIndex(x => x.CreatedAtUtc);
            e.HasIndex(x => x.RuleId);
            e.HasIndex(x => x.PulseId);
            e.Property(x => x.ObservedValue).HasPrecision(18, 2);
            e.Property(x => x.ThresholdValue).HasPrecision(18, 2);
        });

        modelBuilder.Entity<BiReportSnapshot>(e =>
        {
            e.ToTable("BiReportSnapshots");
            e.HasIndex(x => x.SnapshotCode).IsUnique();
            e.HasIndex(x => x.ExpiresAtUtc);
        });

        modelBuilder.Entity<MemberLeaveBalance>(e =>
        {
            e.ToTable("MemberLeaveBalances");
            e.HasIndex(x => new { x.MemberCode, x.Year }).IsUnique();
            e.Property(x => x.AnnualEntitlementDays).HasPrecision(10, 2);
            e.Property(x => x.UsedDays).HasPrecision(10, 2);
            e.Property(x => x.PendingDays).HasPrecision(10, 2);
            e.Property(x => x.RemainingDays).HasPrecision(10, 2);
            e.Property(x => x.OvertimeHoursYtd).HasPrecision(10, 2);
            e.Property(x => x.BaseMonthlyRateVnd).HasPrecision(18, 2);
        });

        modelBuilder.Entity<SubcontractorShift>(e =>
        {
            e.ToTable("SubcontractorShifts");
            e.HasIndex(x => x.ShiftCode).IsUnique();
            e.HasIndex(x => x.MemberCode);
            e.HasIndex(x => x.StartUtc);
        });

        modelBuilder.Entity<LeaveOvertimeRequest>(e =>
        {
            e.ToTable("LeaveOvertimeRequests");
            e.HasIndex(x => x.RequestCode).IsUnique();
            e.HasIndex(x => x.MemberCode);
            e.HasIndex(x => x.ApprovalStage);
            e.Property(x => x.DaysRequested).HasPrecision(10, 2);
            e.Property(x => x.HoursRequested).HasPrecision(10, 2);
        });

        modelBuilder.Entity<PayoutLockBatch>(e =>
        {
            e.ToTable("PayoutLockBatches");
            e.HasIndex(x => x.BatchCode).IsUnique();
            e.HasIndex(x => x.PeriodMonth);
            e.HasIndex(x => x.LockState);
            e.Property(x => x.TotalGrossVnd).HasPrecision(18, 2);
            e.Property(x => x.TotalOvertimeVnd).HasPrecision(18, 2);
            e.Property(x => x.TotalTaxWithheldVnd).HasPrecision(18, 2);
            e.Property(x => x.TotalNetPayoutVnd).HasPrecision(18, 2);
        });

        modelBuilder.Entity<SubcontractorPayslip>(e =>
        {
            e.ToTable("SubcontractorPayslips");
            e.HasIndex(x => x.PayslipCode).IsUnique();
            e.HasIndex(x => x.BatchId);
            e.HasIndex(x => x.MemberCode);
            e.HasIndex(x => x.PeriodMonth);
            e.Property(x => x.WorkingDays).HasPrecision(10, 2);
            e.Property(x => x.OvertimeHours).HasPrecision(10, 2);
            e.Property(x => x.BasePayVnd).HasPrecision(18, 2);
            e.Property(x => x.OvertimePayVnd).HasPrecision(18, 2);
            e.Property(x => x.BonusVnd).HasPrecision(18, 2);
            e.Property(x => x.TaxWithheldVnd).HasPrecision(18, 2);
            e.Property(x => x.NetPayoutVnd).HasPrecision(18, 2);
        });

        modelBuilder.Entity<LocalUserAccount>(e =>
        {
            e.ToTable("LocalUserAccounts");
            e.HasIndex(x => x.Email).IsUnique();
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
