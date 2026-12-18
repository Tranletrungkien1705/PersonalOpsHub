using System.Data;
using Microsoft.EntityFrameworkCore;

namespace PersonalOpsHub.Data;

/// <summary>
/// Tiện ích cấu hình kết nối, tìm kiếm không phân biệt hoa thường và nâng cấp lược đồ an toàn cho PostgreSQL (Neon) và SQLite.
/// </summary>
public static class DbUtil
{
    /// <summary>
    /// Kiểm tra chuỗi kết nối có phải PostgreSQL hay không.
    /// </summary>
    public static bool IsPostgres(string? rawConnection)
    {
        if (string.IsNullOrWhiteSpace(rawConnection)) return false;
        var raw = rawConnection.Trim();
        return raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
               || raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)
               || (raw.Contains("Host=", StringComparison.OrdinalIgnoreCase)
                   && raw.Contains("Database=", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Xác định provider ưu tiên từ biến môi trường CONNECTION_STRING, DATABASE_URL hoặc appsettings.
    /// </summary>
    public static (bool UsePostgres, string ConnectionString) ResolveConnection(IConfiguration configuration)
    {
        var raw = Environment.GetEnvironmentVariable("CONNECTION_STRING")
                  ?? Environment.GetEnvironmentVariable("DATABASE_URL")
                  ?? configuration.GetConnectionString("DefaultConnection")
                  ?? "Data Source=personalopshub.db";

        raw = raw.Trim();
        if (raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return (true, ConvertPostgresUriToNpgsql(raw));
        }

        if (IsPostgres(raw))
        {
            return (true, raw);
        }

        return (false, raw);
    }

    /// <summary>
    /// Đăng ký AppDbContext vào bộ DI theo PostgreSQL (Neon) hoặc SQLite.
    /// </summary>
    public static void ConfigureDatabase(IServiceCollection services, IConfiguration configuration)
    {
        var (usePostgres, connStr) = ResolveConnection(configuration);

        services.AddDbContext<AppDbContext>(options =>
        {
            if (usePostgres)
            {
                options.UseNpgsql(connStr, npgsql =>
                {
                    npgsql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null);
                    npgsql.CommandTimeout(30);
                });
            }
            else
            {
                options.UseSqlite(connStr);
            }
        });
    }

    /// <summary>
    /// Bảo đảm bảng và cột tồn tại an toàn (idempotent) trên cả PostgreSQL và SQLite, không nuốt lỗi im lặng.
    /// </summary>
    public static async Task EnsureDatabaseReadyAsync(AppDbContext db, ILogger logger)
    {
        await db.Database.EnsureCreatedAsync();

        await VinaCore.Data.VinaEfSchemaHealer.EnsureSchemaAsync(db);
        if (db.Database.IsSqlite())
        {
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
            await db.Database.ExecuteSqlRawAsync("PRAGMA synchronous=NORMAL;");

            await EnsureSqliteColumnAsync(db, "ScheduledJobs", "IntervalMinutes",
                "ALTER TABLE \"ScheduledJobs\" ADD COLUMN \"IntervalMinutes\" INTEGER NOT NULL DEFAULT 0;", logger);
            await EnsureSqliteColumnAsync(db, "PartTimeJobLeads", "Notes",
                "ALTER TABLE \"PartTimeJobLeads\" ADD COLUMN \"Notes\" TEXT NOT NULL DEFAULT '';", logger);
            await EnsureSqliteColumnAsync(db, "EcommerceOrders", "Rating",
                "ALTER TABLE \"EcommerceOrders\" ADD COLUMN \"Rating\" INTEGER NULL;", logger);
            await EnsureSqliteColumnAsync(db, "B2bLeads", "MergedIntoLeadId",
                "ALTER TABLE \"B2bLeads\" ADD COLUMN \"MergedIntoLeadId\" INTEGER NULL;", logger);
            await EnsureSqliteColumnAsync(db, "B2bLeads", "EnrichedAtUtc",
                "ALTER TABLE \"B2bLeads\" ADD COLUMN \"EnrichedAtUtc\" TEXT NULL;", logger);
            await EnsureSqliteColumnAsync(db, "B2bLeads", "EnrichmentMetadataJson",
                "ALTER TABLE \"B2bLeads\" ADD COLUMN \"EnrichmentMetadataJson\" TEXT NOT NULL DEFAULT '{}';", logger);

            await db.Database.ExecuteSqlRawAsync(@"
CREATE TABLE IF NOT EXISTS ""SupplierOffers"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_SupplierOffers"" PRIMARY KEY AUTOINCREMENT,
    ""SkuCode"" TEXT NOT NULL,
    ""ProductName"" TEXT NOT NULL,
    ""Category"" TEXT NOT NULL,
    ""SubNiche"" TEXT NOT NULL DEFAULT '',
    ""SourcePlatform"" TEXT NOT NULL,
    ""SupplierName"" TEXT NOT NULL,
    ""SupplierRegion"" TEXT NOT NULL DEFAULT '',
    ""BadgeTier"" TEXT NOT NULL DEFAULT '',
    ""TrustScore"" NUMERIC NOT NULL DEFAULT 4.8,
    ""YearsInBusiness"" INTEGER NOT NULL DEFAULT 4,
    ""RepeatBuyerRatePct"" NUMERIC NOT NULL DEFAULT 30,
    ""Moq"" INTEGER NOT NULL DEFAULT 2,
    ""FactoryPriceCny"" NUMERIC NOT NULL DEFAULT 0,
    ""DomesticCnShipCny"" NUMERIC NOT NULL DEFAULT 0,
    ""LocalWholesaleVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""WeightKg"" NUMERIC NOT NULL DEFAULT 0.35,
    ""MarketPriceTikTokVn"" NUMERIC NOT NULL DEFAULT 0,
    ""TargetSalePriceVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""SearchKeywordCn"" TEXT NOT NULL DEFAULT '',
    ""SourceUrl"" TEXT NOT NULL DEFAULT '',
    ""TikTokBenchmarkUrl"" TEXT NOT NULL DEFAULT '',
    ""CostDownStrategy"" TEXT NOT NULL DEFAULT '',
    ""ComboIdea"" TEXT NOT NULL DEFAULT '',
    ""IsRedOceanTrap"" INTEGER NOT NULL DEFAULT 0,
    ""Notes"" TEXT NOT NULL DEFAULT '',
    ""UpdatedAt"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_SupplierOffers_SkuCode"" ON ""SupplierOffers"" (""SkuCode"");
CREATE INDEX IF NOT EXISTS ""IX_SupplierOffers_Category"" ON ""SupplierOffers"" (""Category"");
CREATE INDEX IF NOT EXISTS ""IX_SupplierOffers_SourcePlatform"" ON ""SupplierOffers"" (""SourcePlatform"");

CREATE TABLE IF NOT EXISTS ""DataProtectionKeys"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_DataProtectionKeys"" PRIMARY KEY AUTOINCREMENT,
    ""FriendlyName"" TEXT NOT NULL,
    ""Xml"" TEXT NOT NULL,
    ""CreatedAt"" TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS ""SourcingMarketScanLogs"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_SourcingMarketScanLogs"" PRIMARY KEY AUTOINCREMENT,
    ""TriggerSource"" TEXT NOT NULL,
    ""CnyRateUsed"" NUMERIC NOT NULL DEFAULT 3550,
    ""TotalSkusScanned"" INTEGER NOT NULL DEFAULT 0,
    ""WinnerCount"" INTEGER NOT NULL DEFAULT 0,
    ""TrapCount"" INTEGER NOT NULL DEFAULT 0,
    ""AvgWinnerMarginPct"" NUMERIC NOT NULL DEFAULT 0,
    ""TopOpportunitySku"" TEXT NOT NULL DEFAULT '',
    ""TopOpportunitySummary"" TEXT NOT NULL DEFAULT '',
    ""HighlightsJson"" TEXT NOT NULL DEFAULT '[]',
    ""Status"" TEXT NOT NULL DEFAULT 'Success',
    ""DurationMs"" INTEGER NOT NULL DEFAULT 0,
    ""ScannedAtUtc"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_SourcingMarketScanLogs_ScannedAtUtc"" ON ""SourcingMarketScanLogs"" (""ScannedAtUtc"");

CREATE TABLE IF NOT EXISTS ""ShipmentBatches"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_ShipmentBatches"" PRIMARY KEY AUTOINCREMENT,
    ""BatchCode"" TEXT NOT NULL,
    ""SkuCode"" TEXT NOT NULL,
    ""ProductName"" TEXT NOT NULL,
    ""Category"" TEXT NOT NULL DEFAULT '',
    ""SupplierName"" TEXT NOT NULL DEFAULT '',
    ""HsCode"" TEXT NOT NULL DEFAULT '',
    ""ImportMode"" TEXT NOT NULL DEFAULT 'Chính ngạch C/O Form E',
    ""TaxEntityType"" TEXT NOT NULL DEFAULT 'CORP_VAT_CIT',
    ""HasCoFormE"" INTEGER NOT NULL DEFAULT 1,
    ""QuantityOrdered"" INTEGER NOT NULL DEFAULT 0,
    ""QuantityReceived"" INTEGER NOT NULL DEFAULT 0,
    ""QuantitySold"" INTEGER NOT NULL DEFAULT 0,
    ""QuantityDamaged"" INTEGER NOT NULL DEFAULT 0,
    ""FactoryUnitPriceCny"" NUMERIC NOT NULL DEFAULT 0,
    ""CnyRate"" NUMERIC NOT NULL DEFAULT 3550,
    ""DomesticCnFreightVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""InternationalFreightVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""CustomsBrokerFeeVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""ImportDutyRatePct"" NUMERIC NOT NULL DEFAULT 10,
    ""ImportVatRatePct"" NUMERIC NOT NULL DEFAULT 8,
    ""ExpectedUnitSalePriceVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""PlatformFeePct"" NUMERIC NOT NULL DEFAULT 10,
    ""AdsBudgetVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""ReturnRatePct"" NUMERIC NOT NULL DEFAULT 8,
    ""CurrentStage"" INTEGER NOT NULL DEFAULT 1,
    ""OriginHubName"" TEXT NOT NULL DEFAULT '',
    ""OriginLat"" REAL NOT NULL DEFAULT 0,
    ""OriginLng"" REAL NOT NULL DEFAULT 0,
    ""BorderGateName"" TEXT NOT NULL DEFAULT '',
    ""BorderLat"" REAL NOT NULL DEFAULT 0,
    ""BorderLng"" REAL NOT NULL DEFAULT 0,
    ""CurrentLocationName"" TEXT NOT NULL DEFAULT '',
    ""CurrentLat"" REAL NOT NULL DEFAULT 0,
    ""CurrentLng"" REAL NOT NULL DEFAULT 0,
    ""DestinationWarehouse"" TEXT NOT NULL DEFAULT '',
    ""DestLat"" REAL NOT NULL DEFAULT 0,
    ""DestLng"" REAL NOT NULL DEFAULT 0,
    ""CarrierName"" TEXT NOT NULL DEFAULT '',
    ""TrackingCode"" TEXT NOT NULL DEFAULT '',
    ""CustomsDeclarationNo"" TEXT NOT NULL DEFAULT '',
    ""MiniStampBatchCode"" TEXT NOT NULL DEFAULT '',
    ""MiniStampQuantity"" INTEGER NOT NULL DEFAULT 0,
    ""MiniStampVerifyUrl"" TEXT NOT NULL DEFAULT '',
    ""InvoiceNumber"" TEXT NOT NULL DEFAULT '',
    ""InvoiceStatus"" TEXT NOT NULL DEFAULT 'Chưa phát hành',
    ""OrderDateUtc"" TEXT NOT NULL,
    ""CustomsDeadlineUtc"" TEXT NOT NULL,
    ""WarehouseDeadlineUtc"" TEXT NOT NULL,
    ""TargetSelloutDeadlineUtc"" TEXT NOT NULL,
    ""Notes"" TEXT NOT NULL DEFAULT '',
    ""UpdatedAtUtc"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_ShipmentBatches_BatchCode"" ON ""ShipmentBatches"" (""BatchCode"");
CREATE INDEX IF NOT EXISTS ""IX_ShipmentBatches_SkuCode"" ON ""ShipmentBatches"" (""SkuCode"");
CREATE INDEX IF NOT EXISTS ""IX_ShipmentBatches_CurrentStage"" ON ""ShipmentBatches"" (""CurrentStage"");

CREATE TABLE IF NOT EXISTS ""ShipmentExpenseItems"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_ShipmentExpenseItems"" PRIMARY KEY AUTOINCREMENT,
    ""BatchId"" INTEGER NOT NULL,
    ""ExpenseType"" TEXT NOT NULL,
    ""Description"" TEXT NOT NULL DEFAULT '',
    ""AmountVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""HasVatInvoice"" INTEGER NOT NULL DEFAULT 1,
    ""IncurredAtUtc"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_ShipmentExpenseItems_BatchId"" ON ""ShipmentExpenseItems"" (""BatchId"");

CREATE TABLE IF NOT EXISTS ""WarehouseMovementLogs"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_WarehouseMovementLogs"" PRIMARY KEY AUTOINCREMENT,
    ""BatchId"" INTEGER NOT NULL,
    ""MovementType"" TEXT NOT NULL,
    ""WarehouseName"" TEXT NOT NULL,
    ""Quantity"" INTEGER NOT NULL DEFAULT 0,
    ""ReferenceCode"" TEXT NOT NULL DEFAULT '',
    ""Note"" TEXT NOT NULL DEFAULT '',
    ""MovedAtUtc"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_WarehouseMovementLogs_BatchId"" ON ""WarehouseMovementLogs"" (""BatchId"");
CREATE INDEX IF NOT EXISTS ""IX_WarehouseMovementLogs_MovedAtUtc"" ON ""WarehouseMovementLogs"" (""MovedAtUtc"");

CREATE TABLE IF NOT EXISTS ""CashflowEntries"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_CashflowEntries"" PRIMARY KEY AUTOINCREMENT,
    ""EntryCode"" TEXT NOT NULL,
    ""OccurredDate"" TEXT NOT NULL,
    ""EntryType"" TEXT NOT NULL DEFAULT 'Income',
    ""SourceCategory"" TEXT NOT NULL DEFAULT 'PartTimeFreelance',
    ""Title"" TEXT NOT NULL,
    ""Counterparty"" TEXT NOT NULL DEFAULT '',
    ""Currency"" TEXT NOT NULL DEFAULT 'VND',
    ""OriginalAmount"" NUMERIC NOT NULL DEFAULT 0,
    ""FxRateToVnd"" NUMERIC NOT NULL DEFAULT 1,
    ""AmountVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""TaxWithheldVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""IsTaxDeductible"" INTEGER NOT NULL DEFAULT 0,
    ""LinkedReferenceCode"" TEXT NOT NULL DEFAULT '',
    ""Notes"" TEXT NOT NULL DEFAULT '',
    ""CreatedAtUtc"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_CashflowEntries_EntryCode"" ON ""CashflowEntries"" (""EntryCode"");
CREATE INDEX IF NOT EXISTS ""IX_CashflowEntries_OccurredDate"" ON ""CashflowEntries"" (""OccurredDate"");
CREATE INDEX IF NOT EXISTS ""IX_CashflowEntries_SourceCategory"" ON ""CashflowEntries"" (""SourceCategory"");

CREATE TABLE IF NOT EXISTS ""FreelanceContractDeals"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_FreelanceContractDeals"" PRIMARY KEY AUTOINCREMENT,
    ""DealCode"" TEXT NOT NULL,
    ""SourceLeadId"" INTEGER NULL,
    ""ProjectTitle"" TEXT NOT NULL,
    ""ClientName"" TEXT NOT NULL,
    ""PlatformSource"" TEXT NOT NULL DEFAULT 'Direct',
    ""PipelineStage"" TEXT NOT NULL DEFAULT 'Lead',
    ""BillingModel"" TEXT NOT NULL DEFAULT 'Hourly',
    ""Currency"" TEXT NOT NULL DEFAULT 'USD',
    ""HourlyOrFixedRate"" NUMERIC NOT NULL DEFAULT 0,
    ""EstimatedHours"" NUMERIC NOT NULL DEFAULT 40,
    ""FxRateToVnd"" NUMERIC NOT NULL DEFAULT 25450,
    ""ContractValueVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""InvoicedAmountVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""PaidAmountVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""InvoiceNumber"" TEXT NOT NULL DEFAULT '',
    ""TaxReserve7PctVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""StartDateUtc"" TEXT NOT NULL,
    ""DueDateUtc"" TEXT NULL,
    ""PaidAtUtc"" TEXT NULL,
    ""Notes"" TEXT NOT NULL DEFAULT '',
    ""UpdatedAtUtc"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_FreelanceContractDeals_DealCode"" ON ""FreelanceContractDeals"" (""DealCode"");
CREATE INDEX IF NOT EXISTS ""IX_FreelanceContractDeals_PipelineStage"" ON ""FreelanceContractDeals"" (""PipelineStage"");

CREATE TABLE IF NOT EXISTS ""OpsAlertRules"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_OpsAlertRules"" PRIMARY KEY AUTOINCREMENT,
    ""RuleCode"" TEXT NOT NULL,
    ""RuleName"" TEXT NOT NULL,
    ""MetricScope"" TEXT NOT NULL DEFAULT 'CashflowRunway',
    ""Comparator"" TEXT NOT NULL DEFAULT 'LT',
    ""ThresholdValue"" NUMERIC NOT NULL DEFAULT 0,
    ""Severity"" TEXT NOT NULL DEFAULT 'Warning',
    ""Channel"" TEXT NOT NULL DEFAULT 'InApp',
    ""IsEnabled"" INTEGER NOT NULL DEFAULT 1,
    ""LastEvalValue"" NUMERIC NULL,
    ""LastTriggeredAtUtc"" TEXT NULL,
    ""Description"" TEXT NOT NULL DEFAULT '',
    ""CreatedAtUtc"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_OpsAlertRules_RuleCode"" ON ""OpsAlertRules"" (""RuleCode"");

CREATE TABLE IF NOT EXISTS ""B2bLeads"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_B2bLeads"" PRIMARY KEY AUTOINCREMENT,
    ""CompanyName"" TEXT NOT NULL,
    ""TaxCode"" TEXT NOT NULL DEFAULT '',
    ""Industry"" TEXT NOT NULL DEFAULT 'Thương mại & Dịch vụ B2B',
    ""Province"" TEXT NOT NULL DEFAULT 'Hà Nội',
    ""Address"" TEXT NOT NULL DEFAULT '',
    ""Website"" TEXT NOT NULL DEFAULT '',
    ""PublicEmail"" TEXT NOT NULL DEFAULT '',
    ""PublicHotline"" TEXT NOT NULL DEFAULT '',
    ""CompanySize"" TEXT NOT NULL DEFAULT 'SME 10-50',
    ""Source"" TEXT NOT NULL DEFAULT 'Danh bạ DN B2B',
    ""AiScore"" INTEGER NOT NULL DEFAULT 0,
    ""Tier"" TEXT NOT NULL DEFAULT 'Warm',
    ""DigitalGapsJson"" TEXT NOT NULL DEFAULT '[]',
    ""RecommendedAppsJson"" TEXT NOT NULL DEFAULT '[]',
    ""EstimatedDealVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""PitchAngle"" TEXT NOT NULL DEFAULT '',
    ""Stage"" TEXT NOT NULL DEFAULT 'new',
    ""Notes"" TEXT NOT NULL DEFAULT '',
    ""SyncedToCrm"" INTEGER NOT NULL DEFAULT 0,
    ""SyncedCrmTarget"" TEXT NOT NULL DEFAULT '',
    ""LastContactedAt"" TEXT NULL,
    ""CreatedAt"" TEXT NOT NULL,
    ""UpdatedAt"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_B2bLeads_TaxCode"" ON ""B2bLeads"" (""TaxCode"");
CREATE INDEX IF NOT EXISTS ""IX_B2bLeads_Industry"" ON ""B2bLeads"" (""Industry"");
CREATE INDEX IF NOT EXISTS ""IX_B2bLeads_Stage"" ON ""B2bLeads"" (""Stage"");
CREATE INDEX IF NOT EXISTS ""IX_B2bLeads_Tier"" ON ""B2bLeads"" (""Tier"");
CREATE INDEX IF NOT EXISTS ""IX_B2bLeads_AiScore"" ON ""B2bLeads"" (""AiScore"");

CREATE TABLE IF NOT EXISTS ""B2bOutreachLogs"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_B2bOutreachLogs"" PRIMARY KEY AUTOINCREMENT,
    ""LeadId"" INTEGER NOT NULL,
    ""Channel"" TEXT NOT NULL DEFAULT 'BrevoEmail',
    ""Subject"" TEXT NOT NULL DEFAULT '',
    ""BodyPreview"" TEXT NOT NULL DEFAULT '',
    ""Status"" TEXT NOT NULL DEFAULT 'Simulated',
    ""ExternalRef"" TEXT NOT NULL DEFAULT '',
    ""CreatedAt"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_B2bOutreachLogs_LeadId"" ON ""B2bOutreachLogs"" (""LeadId"");
CREATE INDEX IF NOT EXISTS ""IX_B2bOutreachLogs_Channel"" ON ""B2bOutreachLogs"" (""Channel"");
CREATE INDEX IF NOT EXISTS ""IX_B2bOutreachLogs_CreatedAt"" ON ""B2bOutreachLogs"" (""CreatedAt"");

CREATE TABLE IF NOT EXISTS ""CloudInfraProviders"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_CloudInfraProviders"" PRIMARY KEY AUTOINCREMENT,
    ""Name"" TEXT NOT NULL,
    ""Category"" TEXT NOT NULL DEFAULT 'Backend/Container',
    ""WebsiteUrl"" TEXT NOT NULL DEFAULT '',
    ""PricingTier"" TEXT NOT NULL DEFAULT 'Free 100%',
    ""FreeQuotaSummary"" TEXT NOT NULL DEFAULT '',
    ""RamCpuLimit"" TEXT NOT NULL DEFAULT '',
    ""SleepColdStart"" TEXT NOT NULL DEFAULT 'Không ngủ',
    ""RequiresCard"" INTEGER NOT NULL DEFAULT 0,
    ""BestForStack"" TEXT NOT NULL DEFAULT '',
    ""MonthlyCostUsd"" NUMERIC NOT NULL DEFAULT 0,
    ""Rating"" INTEGER NOT NULL DEFAULT 4,
    ""IsUserAdded"" INTEGER NOT NULL DEFAULT 0,
    ""IsNewLaunch"" INTEGER NOT NULL DEFAULT 0,
    ""IsPinned"" INTEGER NOT NULL DEFAULT 0,
    ""Notes"" TEXT NOT NULL DEFAULT '',
    ""CreatedAt"" TEXT NOT NULL,
    ""UpdatedAt"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_CloudInfraProviders_Category"" ON ""CloudInfraProviders"" (""Category"");
CREATE INDEX IF NOT EXISTS ""IX_CloudInfraProviders_PricingTier"" ON ""CloudInfraProviders"" (""PricingTier"");
CREATE INDEX IF NOT EXISTS ""IX_CloudInfraProviders_IsPinned"" ON ""CloudInfraProviders"" (""IsPinned"");
CREATE INDEX IF NOT EXISTS ""IX_CloudInfraProviders_IsNewLaunch"" ON ""CloudInfraProviders"" (""IsNewLaunch"");

CREATE TABLE IF NOT EXISTS ""HotWebAppItems"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_HotWebAppItems"" PRIMARY KEY AUTOINCREMENT,
    ""Name"" TEXT NOT NULL,
    ""RepoFullName"" TEXT NOT NULL DEFAULT '',
    ""LiveUrl"" TEXT NOT NULL DEFAULT '',
    ""Category"" TEXT NOT NULL DEFAULT 'UI/UX Admin',
    ""Stars"" INTEGER NOT NULL DEFAULT 0,
    ""TechStack"" TEXT NOT NULL DEFAULT '',
    ""SmoothnessLogic"" TEXT NOT NULL DEFAULT '',
    ""ApplyToVinaCoreApps"" TEXT NOT NULL DEFAULT '',
    ""Source"" TEXT NOT NULL DEFAULT 'VinaCore Radar',
    ""Status"" TEXT NOT NULL DEFAULT 'watching',
    ""IsBookmarked"" INTEGER NOT NULL DEFAULT 0,
    ""Notes"" TEXT NOT NULL DEFAULT '',
    ""DiscoveredAt"" TEXT NOT NULL,
    ""UpdatedAt"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_HotWebAppItems_Category"" ON ""HotWebAppItems"" (""Category"");
CREATE INDEX IF NOT EXISTS ""IX_HotWebAppItems_Status"" ON ""HotWebAppItems"" (""Status"");
CREATE INDEX IF NOT EXISTS ""IX_HotWebAppItems_IsBookmarked"" ON ""HotWebAppItems"" (""IsBookmarked"");
CREATE INDEX IF NOT EXISTS ""IX_HotWebAppItems_Stars"" ON ""HotWebAppItems"" (""Stars"");

CREATE TABLE IF NOT EXISTS ""FreeAiProviderConfigs"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_FreeAiProviderConfigs"" PRIMARY KEY AUTOINCREMENT,
    ""ProviderId"" TEXT NOT NULL,
    ""Enabled"" INTEGER NOT NULL DEFAULT 1,
    ""Priority"" INTEGER NOT NULL DEFAULT 1,
    ""SelectedModel"" TEXT NOT NULL DEFAULT '',
    ""CustomEndpointUrl"" TEXT NOT NULL DEFAULT '',
    ""ProtectedApiKey"" TEXT NOT NULL DEFAULT '',
    ""MaskedKeyPreview"" TEXT NOT NULL DEFAULT '',
    ""RouterMode"" TEXT NOT NULL DEFAULT 'auto',
    ""UpdatedAtUtc"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_FreeAiProviderConfigs_ProviderId"" ON ""FreeAiProviderConfigs"" (""ProviderId"");
CREATE INDEX IF NOT EXISTS ""IX_FreeAiProviderConfigs_Priority"" ON ""FreeAiProviderConfigs"" (""Priority"");

CREATE TABLE IF NOT EXISTS ""MergeAuditRecords"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_MergeAuditRecords"" PRIMARY KEY AUTOINCREMENT,
    ""EntityType"" TEXT NOT NULL DEFAULT 'Lead',
    ""SurvivorId"" INTEGER NOT NULL,
    ""MergedIdsJson"" TEXT NOT NULL DEFAULT '[]',
    ""FieldOverridesJson"" TEXT NOT NULL DEFAULT '{{}}',
    ""RelinkedCountsJson"" TEXT NOT NULL DEFAULT '{{}}',
    ""MergedBy"" TEXT NOT NULL DEFAULT 'Admin',
    ""MergedAtUtc"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_MergeAuditRecords_EntityType"" ON ""MergeAuditRecords"" (""EntityType"");
CREATE INDEX IF NOT EXISTS ""IX_MergeAuditRecords_SurvivorId"" ON ""MergeAuditRecords"" (""SurvivorId"");
CREATE INDEX IF NOT EXISTS ""IX_MergeAuditRecords_MergedAtUtc"" ON ""MergeAuditRecords"" (""MergedAtUtc"");

CREATE TABLE IF NOT EXISTS ""AutomationRules"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_AutomationRules"" PRIMARY KEY AUTOINCREMENT,
    ""Name"" TEXT NOT NULL,
    ""TriggerEvent"" TEXT NOT NULL DEFAULT 'LeadIdleSla',
    ""ConditionsJson"" TEXT NOT NULL DEFAULT '[]',
    ""ActionsJson"" TEXT NOT NULL DEFAULT '[]',
    ""Priority"" INTEGER NOT NULL DEFAULT 10,
    ""IsActive"" INTEGER NOT NULL DEFAULT 1,
    ""ExecutionCount"" INTEGER NOT NULL DEFAULT 0,
    ""LastRunUtc"" TEXT NULL,
    ""Description"" TEXT NOT NULL DEFAULT '',
    ""CreatedAtUtc"" TEXT NOT NULL,
    ""UpdatedAtUtc"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_AutomationRules_TriggerEvent"" ON ""AutomationRules"" (""TriggerEvent"");
CREATE INDEX IF NOT EXISTS ""IX_AutomationRules_IsActive"" ON ""AutomationRules"" (""IsActive"");
CREATE INDEX IF NOT EXISTS ""IX_AutomationRules_Priority"" ON ""AutomationRules"" (""Priority"");

CREATE TABLE IF NOT EXISTS ""SlaEscalationPolicies"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_SlaEscalationPolicies"" PRIMARY KEY AUTOINCREMENT,
    ""RuleId"" INTEGER NULL,
    ""PolicyName"" TEXT NOT NULL,
    ""EntityScope"" TEXT NOT NULL DEFAULT 'B2bLead',
    ""ThresholdHours"" INTEGER NOT NULL DEFAULT 24,
    ""EscalationLevel"" INTEGER NOT NULL DEFAULT 1,
    ""EscalateToRole"" TEXT NOT NULL DEFAULT 'SalesLead',
    ""NotifyChannel"" TEXT NOT NULL DEFAULT 'InApp',
    ""TargetStage"" TEXT NOT NULL DEFAULT 'new',
    ""IsActive"" INTEGER NOT NULL DEFAULT 1,
    ""CreatedAtUtc"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_SlaEscalationPolicies_RuleId"" ON ""SlaEscalationPolicies"" (""RuleId"");
CREATE INDEX IF NOT EXISTS ""IX_SlaEscalationPolicies_IsActive"" ON ""SlaEscalationPolicies"" (""IsActive"");

CREATE TABLE IF NOT EXISTS ""RuleExecutionLogs"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_RuleExecutionLogs"" PRIMARY KEY AUTOINCREMENT,
    ""RuleId"" INTEGER NOT NULL,
    ""RuleName"" TEXT NOT NULL DEFAULT '',
    ""TriggerEvent"" TEXT NOT NULL DEFAULT '',
    ""EntityType"" TEXT NOT NULL DEFAULT 'B2bLead',
    ""EntityId"" INTEGER NULL,
    ""EntityLabel"" TEXT NOT NULL DEFAULT '',
    ""IsDryRun"" INTEGER NOT NULL DEFAULT 0,
    ""Status"" TEXT NOT NULL DEFAULT 'Success',
    ""MatchedConditionsJson"" TEXT NOT NULL DEFAULT '[]',
    ""ExecutedActionsJson"" TEXT NOT NULL DEFAULT '[]',
    ""Summary"" TEXT NOT NULL DEFAULT '',
    ""ExecutedAtUtc"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_RuleExecutionLogs_RuleId"" ON ""RuleExecutionLogs"" (""RuleId"");
CREATE INDEX IF NOT EXISTS ""IX_RuleExecutionLogs_ExecutedAtUtc"" ON ""RuleExecutionLogs"" (""ExecutedAtUtc"");
CREATE INDEX IF NOT EXISTS ""IX_RuleExecutionLogs_IsDryRun"" ON ""RuleExecutionLogs"" (""IsDryRun"");

CREATE TABLE IF NOT EXISTS ""ReportPulseSubscriptions"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_ReportPulseSubscriptions"" PRIMARY KEY AUTOINCREMENT,
    ""PulseCode"" TEXT NOT NULL,
    ""Name"" TEXT NOT NULL,
    ""ReportScope"" TEXT NOT NULL DEFAULT 'CashflowBi',
    ""Schedule"" TEXT NOT NULL DEFAULT 'Weekly',
    ""RunHourUtc"" INTEGER NOT NULL DEFAULT 1,
    ""DayOfWeekOrMonth"" INTEGER NOT NULL DEFAULT 1,
    ""Channel"" TEXT NOT NULL DEFAULT 'InApp',
    ""Recipients"" TEXT NOT NULL DEFAULT 'owner@personalopshub.vn',
    ""IncludedMetricsJson"" TEXT NOT NULL DEFAULT '[]',
    ""IsEnabled"" INTEGER NOT NULL DEFAULT 1,
    ""LastSentAtUtc"" TEXT NULL,
    ""NextRunAtUtc"" TEXT NOT NULL,
    ""LastStatus"" TEXT NOT NULL DEFAULT 'Pending',
    ""LastDigestSummary"" TEXT NOT NULL DEFAULT '',
    ""CreatedAtUtc"" TEXT NOT NULL,
    ""UpdatedAtUtc"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_ReportPulseSubscriptions_PulseCode"" ON ""ReportPulseSubscriptions"" (""PulseCode"");
CREATE INDEX IF NOT EXISTS ""IX_ReportPulseSubscriptions_IsEnabled"" ON ""ReportPulseSubscriptions"" (""IsEnabled"");
CREATE INDEX IF NOT EXISTS ""IX_ReportPulseSubscriptions_NextRunAtUtc"" ON ""ReportPulseSubscriptions"" (""NextRunAtUtc"");

CREATE TABLE IF NOT EXISTS ""ThresholdAlertRules"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_ThresholdAlertRules"" PRIMARY KEY AUTOINCREMENT,
    ""RuleCode"" TEXT NOT NULL,
    ""RuleName"" TEXT NOT NULL,
    ""MetricKey"" TEXT NOT NULL DEFAULT 'RunwayMonths',
    ""DimensionFilter"" TEXT NOT NULL DEFAULT '',
    ""Operator"" TEXT NOT NULL DEFAULT 'LT',
    ""ThresholdValue"" NUMERIC NOT NULL DEFAULT 0,
    ""Severity"" TEXT NOT NULL DEFAULT 'Warning',
    ""Channel"" TEXT NOT NULL DEFAULT 'InApp',
    ""Recipients"" TEXT NOT NULL DEFAULT 'owner@personalopshub.vn',
    ""CooldownMinutes"" INTEGER NOT NULL DEFAULT 60,
    ""IsEnabled"" INTEGER NOT NULL DEFAULT 1,
    ""LastEvalValue"" NUMERIC NULL,
    ""LastEvalAtUtc"" TEXT NULL,
    ""LastTriggeredAtUtc"" TEXT NULL,
    ""Description"" TEXT NOT NULL DEFAULT '',
    ""CreatedAtUtc"" TEXT NOT NULL,
    ""UpdatedAtUtc"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_ThresholdAlertRules_RuleCode"" ON ""ThresholdAlertRules"" (""RuleCode"");
CREATE INDEX IF NOT EXISTS ""IX_ThresholdAlertRules_MetricKey"" ON ""ThresholdAlertRules"" (""MetricKey"");
CREATE INDEX IF NOT EXISTS ""IX_ThresholdAlertRules_IsEnabled"" ON ""ThresholdAlertRules"" (""IsEnabled"");

CREATE TABLE IF NOT EXISTS ""ThresholdAlertEvents"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_ThresholdAlertEvents"" PRIMARY KEY AUTOINCREMENT,
    ""EventType"" TEXT NOT NULL DEFAULT 'ThresholdTriggered',
    ""RuleId"" INTEGER NULL,
    ""PulseId"" INTEGER NULL,
    ""RuleOrPulseCode"" TEXT NOT NULL DEFAULT '',
    ""Title"" TEXT NOT NULL,
    ""MetricKey"" TEXT NOT NULL DEFAULT '',
    ""ObservedValue"" NUMERIC NULL,
    ""ThresholdValue"" NUMERIC NULL,
    ""Severity"" TEXT NOT NULL DEFAULT 'Info',
    ""Channel"" TEXT NOT NULL DEFAULT 'InApp',
    ""DeliveryStatus"" TEXT NOT NULL DEFAULT 'Delivered',
    ""PayloadJson"" TEXT NOT NULL DEFAULT '{{}}',
    ""Message"" TEXT NOT NULL DEFAULT '',
    ""CreatedAtUtc"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_ThresholdAlertEvents_EventType"" ON ""ThresholdAlertEvents"" (""EventType"");
CREATE INDEX IF NOT EXISTS ""IX_ThresholdAlertEvents_CreatedAtUtc"" ON ""ThresholdAlertEvents"" (""CreatedAtUtc"");
CREATE INDEX IF NOT EXISTS ""IX_ThresholdAlertEvents_RuleId"" ON ""ThresholdAlertEvents"" (""RuleId"");
CREATE INDEX IF NOT EXISTS ""IX_ThresholdAlertEvents_PulseId"" ON ""ThresholdAlertEvents"" (""PulseId"");

CREATE TABLE IF NOT EXISTS ""BiReportSnapshots"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_BiReportSnapshots"" PRIMARY KEY AUTOINCREMENT,
    ""SnapshotCode"" TEXT NOT NULL,
    ""Title"" TEXT NOT NULL,
    ""Scope"" TEXT NOT NULL DEFAULT 'dashboard',
    ""FiltersJson"" TEXT NOT NULL DEFAULT '{{}}',
    ""SummaryPayloadJson"" TEXT NOT NULL DEFAULT '{{}}',
    ""CreatedBy"" TEXT NOT NULL DEFAULT 'Admin',
    ""ExpiresAtUtc"" TEXT NOT NULL,
    ""CreatedAtUtc"" TEXT NOT NULL,
    ""RevokedAtUtc"" TEXT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_BiReportSnapshots_SnapshotCode"" ON ""BiReportSnapshots"" (""SnapshotCode"");
CREATE INDEX IF NOT EXISTS ""IX_BiReportSnapshots_ExpiresAtUtc"" ON ""BiReportSnapshots"" (""ExpiresAtUtc"");

CREATE TABLE IF NOT EXISTS ""MemberLeaveBalances"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_MemberLeaveBalances"" PRIMARY KEY AUTOINCREMENT,
    ""MemberCode"" TEXT NOT NULL,
    ""MemberName"" TEXT NOT NULL,
    ""Email"" TEXT NOT NULL DEFAULT '',
    ""RoleTitle"" TEXT NOT NULL DEFAULT 'Cộng tác viên / Ops',
    ""Department"" TEXT NOT NULL DEFAULT 'PersonalOps Delivery',
    ""Year"" INTEGER NOT NULL DEFAULT 2026,
    ""AnnualEntitlementDays"" NUMERIC NOT NULL DEFAULT 12,
    ""UsedDays"" NUMERIC NOT NULL DEFAULT 0,
    ""PendingDays"" NUMERIC NOT NULL DEFAULT 0,
    ""RemainingDays"" NUMERIC NOT NULL DEFAULT 12,
    ""OvertimeHoursYtd"" NUMERIC NOT NULL DEFAULT 0,
    ""BaseMonthlyRateVnd"" NUMERIC NOT NULL DEFAULT 18000000,
    ""UpdatedAtUtc"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_MemberLeaveBalances_MemberCode_Year"" ON ""MemberLeaveBalances"" (""MemberCode"", ""Year"");

CREATE TABLE IF NOT EXISTS ""SubcontractorShifts"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_SubcontractorShifts"" PRIMARY KEY AUTOINCREMENT,
    ""ShiftCode"" TEXT NOT NULL,
    ""MemberCode"" TEXT NOT NULL,
    ""MemberName"" TEXT NOT NULL,
    ""ProjectCode"" TEXT NOT NULL DEFAULT '',
    ""StartUtc"" TEXT NOT NULL,
    ""EndUtc"" TEXT NOT NULL,
    ""ShiftType"" TEXT NOT NULL DEFAULT 'Regular',
    ""Status"" TEXT NOT NULL DEFAULT 'Scheduled',
    ""HasConflict"" INTEGER NOT NULL DEFAULT 0,
    ""ConflictSummary"" TEXT NOT NULL DEFAULT '',
    ""Notes"" TEXT NOT NULL DEFAULT '',
    ""CreatedAtUtc"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_SubcontractorShifts_ShiftCode"" ON ""SubcontractorShifts"" (""ShiftCode"");
CREATE INDEX IF NOT EXISTS ""IX_SubcontractorShifts_MemberCode"" ON ""SubcontractorShifts"" (""MemberCode"");
CREATE INDEX IF NOT EXISTS ""IX_SubcontractorShifts_StartUtc"" ON ""SubcontractorShifts"" (""StartUtc"");

CREATE TABLE IF NOT EXISTS ""LeaveOvertimeRequests"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_LeaveOvertimeRequests"" PRIMARY KEY AUTOINCREMENT,
    ""RequestCode"" TEXT NOT NULL,
    ""MemberCode"" TEXT NOT NULL,
    ""MemberName"" TEXT NOT NULL,
    ""Email"" TEXT NOT NULL DEFAULT '',
    ""RequestType"" TEXT NOT NULL DEFAULT 'AnnualLeave',
    ""StartUtc"" TEXT NOT NULL,
    ""EndUtc"" TEXT NOT NULL,
    ""DaysRequested"" NUMERIC NOT NULL DEFAULT 0,
    ""HoursRequested"" NUMERIC NOT NULL DEFAULT 0,
    ""Reason"" TEXT NOT NULL,
    ""ApprovalStage"" TEXT NOT NULL DEFAULT 'Draft',
    ""CurrentStep"" INTEGER NOT NULL DEFAULT 0,
    ""SubmittedBy"" TEXT NOT NULL DEFAULT '',
    ""SubmittedAtUtc"" TEXT NULL,
    ""HrApprovedBy"" TEXT NOT NULL DEFAULT '',
    ""HrApprovedAtUtc"" TEXT NULL,
    ""CfoApprovedBy"" TEXT NOT NULL DEFAULT '',
    ""CfoApprovedAtUtc"" TEXT NULL,
    ""RejectedBy"" TEXT NOT NULL DEFAULT '',
    ""RejectedAtUtc"" TEXT NULL,
    ""RejectionReason"" TEXT NOT NULL DEFAULT '',
    ""ApprovalTrailJson"" TEXT NOT NULL DEFAULT '[]',
    ""CreatedAtUtc"" TEXT NOT NULL,
    ""UpdatedAtUtc"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_LeaveOvertimeRequests_RequestCode"" ON ""LeaveOvertimeRequests"" (""RequestCode"");
CREATE INDEX IF NOT EXISTS ""IX_LeaveOvertimeRequests_MemberCode"" ON ""LeaveOvertimeRequests"" (""MemberCode"");
CREATE INDEX IF NOT EXISTS ""IX_LeaveOvertimeRequests_ApprovalStage"" ON ""LeaveOvertimeRequests"" (""ApprovalStage"");

CREATE TABLE IF NOT EXISTS ""PayoutLockBatches"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_PayoutLockBatches"" PRIMARY KEY AUTOINCREMENT,
    ""BatchCode"" TEXT NOT NULL,
    ""PeriodMonth"" TEXT NOT NULL,
    ""Title"" TEXT NOT NULL,
    ""MemberCount"" INTEGER NOT NULL DEFAULT 0,
    ""TotalGrossVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""TotalOvertimeVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""TotalTaxWithheldVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""TotalNetPayoutVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""LockState"" TEXT NOT NULL DEFAULT 'Draft',
    ""IsImmutable"" INTEGER NOT NULL DEFAULT 0,
    ""SubmittedBy"" TEXT NOT NULL DEFAULT '',
    ""SubmittedAtUtc"" TEXT NULL,
    ""HrApprovedBy"" TEXT NOT NULL DEFAULT '',
    ""HrApprovedAtUtc"" TEXT NULL,
    ""CfoApprovedBy"" TEXT NOT NULL DEFAULT '',
    ""CfoApprovedAtUtc"" TEXT NULL,
    ""LockedAtUtc"" TEXT NULL,
    ""RejectedBy"" TEXT NOT NULL DEFAULT '',
    ""RejectedAtUtc"" TEXT NULL,
    ""RejectionReason"" TEXT NOT NULL DEFAULT '',
    ""ApprovalTrailJson"" TEXT NOT NULL DEFAULT '[]',
    ""ContentSha256"" TEXT NOT NULL DEFAULT '',
    ""Notes"" TEXT NOT NULL DEFAULT '',
    ""CreatedAtUtc"" TEXT NOT NULL,
    ""UpdatedAtUtc"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_PayoutLockBatches_BatchCode"" ON ""PayoutLockBatches"" (""BatchCode"");
CREATE INDEX IF NOT EXISTS ""IX_PayoutLockBatches_PeriodMonth"" ON ""PayoutLockBatches"" (""PeriodMonth"");
CREATE INDEX IF NOT EXISTS ""IX_PayoutLockBatches_LockState"" ON ""PayoutLockBatches"" (""LockState"");

CREATE TABLE IF NOT EXISTS ""SubcontractorPayslips"" (
    ""Id"" INTEGER NOT NULL CONSTRAINT ""PK_SubcontractorPayslips"" PRIMARY KEY AUTOINCREMENT,
    ""PayslipCode"" TEXT NOT NULL,
    ""BatchId"" INTEGER NOT NULL,
    ""MemberCode"" TEXT NOT NULL,
    ""MemberName"" TEXT NOT NULL,
    ""Email"" TEXT NOT NULL DEFAULT '',
    ""PeriodMonth"" TEXT NOT NULL,
    ""WorkingDays"" NUMERIC NOT NULL DEFAULT 0,
    ""OvertimeHours"" NUMERIC NOT NULL DEFAULT 0,
    ""BasePayVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""OvertimePayVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""BonusVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""TaxWithheldVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""NetPayoutVnd"" NUMERIC NOT NULL DEFAULT 0,
    ""PayoutStatus"" TEXT NOT NULL DEFAULT 'Draft',
    ""IsLocked"" INTEGER NOT NULL DEFAULT 0,
    ""PaidAtUtc"" TEXT NULL,
    ""CreatedAtUtc"" TEXT NOT NULL
);
CREATE UNIQUE INDEX IF NOT EXISTS ""IX_SubcontractorPayslips_PayslipCode"" ON ""SubcontractorPayslips"" (""PayslipCode"");
CREATE INDEX IF NOT EXISTS ""IX_SubcontractorPayslips_BatchId"" ON ""SubcontractorPayslips"" (""BatchId"");
CREATE INDEX IF NOT EXISTS ""IX_SubcontractorPayslips_MemberCode"" ON ""SubcontractorPayslips"" (""MemberCode"");
CREATE INDEX IF NOT EXISTS ""IX_SubcontractorPayslips_PeriodMonth"" ON ""SubcontractorPayslips"" (""PeriodMonth"");");
        }
        else if (db.Database.IsNpgsql())
        {
            var ddlStatements = new[]
            {
                "ALTER TABLE IF EXISTS \"ScheduledJobs\" ADD COLUMN IF NOT EXISTS \"IntervalMinutes\" integer NOT NULL DEFAULT 0;",
                "ALTER TABLE IF EXISTS \"PartTimeJobLeads\" ADD COLUMN IF NOT EXISTS \"Notes\" character varying(1000) NOT NULL DEFAULT '';",
                "ALTER TABLE IF EXISTS \"EcommerceOrders\" ADD COLUMN IF NOT EXISTS \"Rating\" integer NULL;",
                "ALTER TABLE IF EXISTS \"B2bLeads\" ADD COLUMN IF NOT EXISTS \"MergedIntoLeadId\" integer NULL;",
                "ALTER TABLE IF EXISTS \"B2bLeads\" ADD COLUMN IF NOT EXISTS \"EnrichedAtUtc\" timestamp with time zone NULL;",
                "ALTER TABLE IF EXISTS \"B2bLeads\" ADD COLUMN IF NOT EXISTS \"EnrichmentMetadataJson\" text NOT NULL DEFAULT '{{}}';",
                @"
CREATE TABLE IF NOT EXISTS ""SupplierOffers"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""SkuCode"" character varying(60) NOT NULL,
    ""ProductName"" character varying(200) NOT NULL,
    ""Category"" character varying(80) NOT NULL,
    ""SubNiche"" character varying(100) NOT NULL DEFAULT '',
    ""SourcePlatform"" character varying(50) NOT NULL,
    ""SupplierName"" character varying(180) NOT NULL,
    ""SupplierRegion"" character varying(100) NOT NULL DEFAULT '',
    ""BadgeTier"" character varying(60) NOT NULL DEFAULT '',
    ""TrustScore"" numeric(4,2) NOT NULL DEFAULT 4.8,
    ""YearsInBusiness"" integer NOT NULL DEFAULT 4,
    ""RepeatBuyerRatePct"" numeric(6,2) NOT NULL DEFAULT 30,
    ""Moq"" integer NOT NULL DEFAULT 2,
    ""FactoryPriceCny"" numeric(18,2) NOT NULL DEFAULT 0,
    ""DomesticCnShipCny"" numeric(18,2) NOT NULL DEFAULT 0,
    ""LocalWholesaleVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""WeightKg"" numeric(10,3) NOT NULL DEFAULT 0.35,
    ""MarketPriceTikTokVn"" numeric(18,2) NOT NULL DEFAULT 0,
    ""TargetSalePriceVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""SearchKeywordCn"" character varying(160) NOT NULL DEFAULT '',
    ""SourceUrl"" character varying(500) NOT NULL DEFAULT '',
    ""TikTokBenchmarkUrl"" character varying(500) NOT NULL DEFAULT '',
    ""CostDownStrategy"" character varying(500) NOT NULL DEFAULT '',
    ""ComboIdea"" character varying(400) NOT NULL DEFAULT '',
    ""IsRedOceanTrap"" boolean NOT NULL DEFAULT false,
    ""Notes"" character varying(600) NOT NULL DEFAULT '',
    ""UpdatedAt"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_SupplierOffers_SkuCode\" ON \"SupplierOffers\" (\"SkuCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_SupplierOffers_Category\" ON \"SupplierOffers\" (\"Category\");",
                "CREATE INDEX IF NOT EXISTS \"IX_SupplierOffers_SourcePlatform\" ON \"SupplierOffers\" (\"SourcePlatform\");",
                @"
CREATE TABLE IF NOT EXISTS ""DataProtectionKeys"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""FriendlyName"" character varying(200) NOT NULL,
    ""Xml"" text NOT NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                @"
CREATE TABLE IF NOT EXISTS ""SourcingMarketScanLogs"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""TriggerSource"" character varying(80) NOT NULL,
    ""CnyRateUsed"" numeric(18,2) NOT NULL DEFAULT 3550,
    ""TotalSkusScanned"" integer NOT NULL DEFAULT 0,
    ""WinnerCount"" integer NOT NULL DEFAULT 0,
    ""TrapCount"" integer NOT NULL DEFAULT 0,
    ""AvgWinnerMarginPct"" numeric(8,2) NOT NULL DEFAULT 0,
    ""TopOpportunitySku"" character varying(60) NOT NULL DEFAULT '',
    ""TopOpportunitySummary"" character varying(500) NOT NULL DEFAULT '',
    ""HighlightsJson"" text NOT NULL DEFAULT '[]',
    ""Status"" character varying(40) NOT NULL DEFAULT 'Success',
    ""DurationMs"" integer NOT NULL DEFAULT 0,
    ""ScannedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE INDEX IF NOT EXISTS \"IX_SourcingMarketScanLogs_ScannedAtUtc\" ON \"SourcingMarketScanLogs\" (\"ScannedAtUtc\");",
                @"
CREATE TABLE IF NOT EXISTS ""ShipmentBatches"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""BatchCode"" character varying(60) NOT NULL,
    ""SkuCode"" character varying(60) NOT NULL,
    ""ProductName"" character varying(200) NOT NULL,
    ""Category"" character varying(80) NOT NULL DEFAULT '',
    ""SupplierName"" character varying(180) NOT NULL DEFAULT '',
    ""HsCode"" character varying(32) NOT NULL DEFAULT '',
    ""ImportMode"" character varying(60) NOT NULL DEFAULT 'Chính ngạch C/O Form E',
    ""TaxEntityType"" character varying(32) NOT NULL DEFAULT 'CORP_VAT_CIT',
    ""HasCoFormE"" boolean NOT NULL DEFAULT true,
    ""QuantityOrdered"" integer NOT NULL DEFAULT 0,
    ""QuantityReceived"" integer NOT NULL DEFAULT 0,
    ""QuantitySold"" integer NOT NULL DEFAULT 0,
    ""QuantityDamaged"" integer NOT NULL DEFAULT 0,
    ""FactoryUnitPriceCny"" numeric(18,2) NOT NULL DEFAULT 0,
    ""CnyRate"" numeric(18,2) NOT NULL DEFAULT 3550,
    ""DomesticCnFreightVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""InternationalFreightVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""CustomsBrokerFeeVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""ImportDutyRatePct"" numeric(8,2) NOT NULL DEFAULT 10,
    ""ImportVatRatePct"" numeric(8,2) NOT NULL DEFAULT 8,
    ""ExpectedUnitSalePriceVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""PlatformFeePct"" numeric(8,2) NOT NULL DEFAULT 10,
    ""AdsBudgetVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""ReturnRatePct"" numeric(8,2) NOT NULL DEFAULT 8,
    ""CurrentStage"" integer NOT NULL DEFAULT 1,
    ""OriginHubName"" character varying(160) NOT NULL DEFAULT '',
    ""OriginLat"" double precision NOT NULL DEFAULT 0,
    ""OriginLng"" double precision NOT NULL DEFAULT 0,
    ""BorderGateName"" character varying(160) NOT NULL DEFAULT '',
    ""BorderLat"" double precision NOT NULL DEFAULT 0,
    ""BorderLng"" double precision NOT NULL DEFAULT 0,
    ""CurrentLocationName"" character varying(160) NOT NULL DEFAULT '',
    ""CurrentLat"" double precision NOT NULL DEFAULT 0,
    ""CurrentLng"" double precision NOT NULL DEFAULT 0,
    ""DestinationWarehouse"" character varying(160) NOT NULL DEFAULT '',
    ""DestLat"" double precision NOT NULL DEFAULT 0,
    ""DestLng"" double precision NOT NULL DEFAULT 0,
    ""CarrierName"" character varying(120) NOT NULL DEFAULT '',
    ""TrackingCode"" character varying(80) NOT NULL DEFAULT '',
    ""CustomsDeclarationNo"" character varying(80) NOT NULL DEFAULT '',
    ""MiniStampBatchCode"" character varying(80) NOT NULL DEFAULT '',
    ""MiniStampQuantity"" integer NOT NULL DEFAULT 0,
    ""MiniStampVerifyUrl"" character varying(300) NOT NULL DEFAULT '',
    ""InvoiceNumber"" character varying(80) NOT NULL DEFAULT '',
    ""InvoiceStatus"" character varying(60) NOT NULL DEFAULT 'Chưa phát hành',
    ""OrderDateUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""CustomsDeadlineUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""WarehouseDeadlineUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""TargetSelloutDeadlineUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""Notes"" character varying(600) NOT NULL DEFAULT '',
    ""UpdatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ShipmentBatches_BatchCode\" ON \"ShipmentBatches\" (\"BatchCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_ShipmentBatches_SkuCode\" ON \"ShipmentBatches\" (\"SkuCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_ShipmentBatches_CurrentStage\" ON \"ShipmentBatches\" (\"CurrentStage\");",
                @"
CREATE TABLE IF NOT EXISTS ""ShipmentExpenseItems"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""BatchId"" integer NOT NULL,
    ""ExpenseType"" character varying(80) NOT NULL,
    ""Description"" character varying(240) NOT NULL DEFAULT '',
    ""AmountVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""HasVatInvoice"" boolean NOT NULL DEFAULT true,
    ""IncurredAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE INDEX IF NOT EXISTS \"IX_ShipmentExpenseItems_BatchId\" ON \"ShipmentExpenseItems\" (\"BatchId\");",
                @"
CREATE TABLE IF NOT EXISTS ""WarehouseMovementLogs"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""BatchId"" integer NOT NULL,
    ""MovementType"" character varying(40) NOT NULL,
    ""WarehouseName"" character varying(160) NOT NULL,
    ""Quantity"" integer NOT NULL DEFAULT 0,
    ""ReferenceCode"" character varying(80) NOT NULL DEFAULT '',
    ""Note"" character varying(300) NOT NULL DEFAULT '',
    ""MovedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE INDEX IF NOT EXISTS \"IX_WarehouseMovementLogs_BatchId\" ON \"WarehouseMovementLogs\" (\"BatchId\");",
                "CREATE INDEX IF NOT EXISTS \"IX_WarehouseMovementLogs_MovedAtUtc\" ON \"WarehouseMovementLogs\" (\"MovedAtUtc\");",
                @"
CREATE TABLE IF NOT EXISTS ""CashflowEntries"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""EntryCode"" character varying(64) NOT NULL,
    ""OccurredDate"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""EntryType"" character varying(24) NOT NULL DEFAULT 'Income',
    ""SourceCategory"" character varying(48) NOT NULL DEFAULT 'PartTimeFreelance',
    ""Title"" character varying(220) NOT NULL,
    ""Counterparty"" character varying(160) NOT NULL DEFAULT '',
    ""Currency"" character varying(12) NOT NULL DEFAULT 'VND',
    ""OriginalAmount"" numeric(18,2) NOT NULL DEFAULT 0,
    ""FxRateToVnd"" numeric(18,2) NOT NULL DEFAULT 1,
    ""AmountVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""TaxWithheldVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""IsTaxDeductible"" boolean NOT NULL DEFAULT false,
    ""LinkedReferenceCode"" character varying(80) NOT NULL DEFAULT '',
    ""Notes"" character varying(600) NOT NULL DEFAULT '',
    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_CashflowEntries_EntryCode\" ON \"CashflowEntries\" (\"EntryCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_CashflowEntries_OccurredDate\" ON \"CashflowEntries\" (\"OccurredDate\");",
                "CREATE INDEX IF NOT EXISTS \"IX_CashflowEntries_SourceCategory\" ON \"CashflowEntries\" (\"SourceCategory\");",
                @"
CREATE TABLE IF NOT EXISTS ""FreelanceContractDeals"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""DealCode"" character varying(64) NOT NULL,
    ""SourceLeadId"" integer NULL,
    ""ProjectTitle"" character varying(240) NOT NULL,
    ""ClientName"" character varying(180) NOT NULL,
    ""PlatformSource"" character varying(80) NOT NULL DEFAULT 'Direct',
    ""PipelineStage"" character varying(32) NOT NULL DEFAULT 'Lead',
    ""BillingModel"" character varying(24) NOT NULL DEFAULT 'Hourly',
    ""Currency"" character varying(12) NOT NULL DEFAULT 'USD',
    ""HourlyOrFixedRate"" numeric(18,2) NOT NULL DEFAULT 0,
    ""EstimatedHours"" numeric(10,2) NOT NULL DEFAULT 40,
    ""FxRateToVnd"" numeric(18,2) NOT NULL DEFAULT 25450,
    ""ContractValueVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""InvoicedAmountVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""PaidAmountVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""InvoiceNumber"" character varying(64) NOT NULL DEFAULT '',
    ""TaxReserve7PctVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""StartDateUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""DueDateUtc"" timestamp with time zone NULL,
    ""PaidAtUtc"" timestamp with time zone NULL,
    ""Notes"" character varying(800) NOT NULL DEFAULT '',
    ""UpdatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_FreelanceContractDeals_DealCode\" ON \"FreelanceContractDeals\" (\"DealCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_FreelanceContractDeals_PipelineStage\" ON \"FreelanceContractDeals\" (\"PipelineStage\");",
                @"
CREATE TABLE IF NOT EXISTS ""OpsAlertRules"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""RuleCode"" character varying(64) NOT NULL,
    ""RuleName"" character varying(200) NOT NULL,
    ""MetricScope"" character varying(48) NOT NULL DEFAULT 'CashflowRunway',
    ""Comparator"" character varying(12) NOT NULL DEFAULT 'LT',
    ""ThresholdValue"" numeric(18,2) NOT NULL DEFAULT 0,
    ""Severity"" character varying(24) NOT NULL DEFAULT 'Warning',
    ""Channel"" character varying(32) NOT NULL DEFAULT 'InApp',
    ""IsEnabled"" boolean NOT NULL DEFAULT true,
    ""LastEvalValue"" numeric(18,2) NULL,
    ""LastTriggeredAtUtc"" timestamp with time zone NULL,
    ""Description"" character varying(500) NOT NULL DEFAULT '',
    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_OpsAlertRules_RuleCode\" ON \"OpsAlertRules\" (\"RuleCode\");",
                @"
CREATE TABLE IF NOT EXISTS ""B2bLeads"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""CompanyName"" character varying(240) NOT NULL,
    ""TaxCode"" character varying(32) NOT NULL DEFAULT '',
    ""Industry"" character varying(100) NOT NULL DEFAULT 'Thương mại & Dịch vụ B2B',
    ""Province"" character varying(80) NOT NULL DEFAULT 'Hà Nội',
    ""Address"" character varying(360) NOT NULL DEFAULT '',
    ""Website"" character varying(260) NOT NULL DEFAULT '',
    ""PublicEmail"" character varying(180) NOT NULL DEFAULT '',
    ""PublicHotline"" character varying(40) NOT NULL DEFAULT '',
    ""CompanySize"" character varying(40) NOT NULL DEFAULT 'SME 10-50',
    ""Source"" character varying(80) NOT NULL DEFAULT 'Danh bạ DN B2B',
    ""AiScore"" integer NOT NULL DEFAULT 0,
    ""Tier"" character varying(16) NOT NULL DEFAULT 'Warm',
    ""DigitalGapsJson"" text NOT NULL DEFAULT '[]',
    ""RecommendedAppsJson"" text NOT NULL DEFAULT '[]',
    ""EstimatedDealVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""PitchAngle"" character varying(1000) NOT NULL DEFAULT '',
    ""Stage"" character varying(32) NOT NULL DEFAULT 'new',
    ""Notes"" character varying(1200) NOT NULL DEFAULT '',
    ""SyncedToCrm"" boolean NOT NULL DEFAULT false,
    ""SyncedCrmTarget"" character varying(120) NOT NULL DEFAULT '',
    ""LastContactedAt"" timestamp with time zone NULL,
    ""CreatedAt"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""UpdatedAt"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE INDEX IF NOT EXISTS \"IX_B2bLeads_TaxCode\" ON \"B2bLeads\" (\"TaxCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_B2bLeads_Industry\" ON \"B2bLeads\" (\"Industry\");",
                "CREATE INDEX IF NOT EXISTS \"IX_B2bLeads_Stage\" ON \"B2bLeads\" (\"Stage\");",
                "CREATE INDEX IF NOT EXISTS \"IX_B2bLeads_Tier\" ON \"B2bLeads\" (\"Tier\");",
                "CREATE INDEX IF NOT EXISTS \"IX_B2bLeads_AiScore\" ON \"B2bLeads\" (\"AiScore\");",
                @"
CREATE TABLE IF NOT EXISTS ""B2bOutreachLogs"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""LeadId"" integer NOT NULL,
    ""Channel"" character varying(40) NOT NULL DEFAULT 'BrevoEmail',
    ""Subject"" character varying(300) NOT NULL DEFAULT '',
    ""BodyPreview"" character varying(4000) NOT NULL DEFAULT '',
    ""Status"" character varying(32) NOT NULL DEFAULT 'Simulated',
    ""ExternalRef"" character varying(240) NOT NULL DEFAULT '',
    ""CreatedAt"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE INDEX IF NOT EXISTS \"IX_B2bOutreachLogs_LeadId\" ON \"B2bOutreachLogs\" (\"LeadId\");",
                "CREATE INDEX IF NOT EXISTS \"IX_B2bOutreachLogs_Channel\" ON \"B2bOutreachLogs\" (\"Channel\");",
                "CREATE INDEX IF NOT EXISTS \"IX_B2bOutreachLogs_CreatedAt\" ON \"B2bOutreachLogs\" (\"CreatedAt\");",
                @"
CREATE TABLE IF NOT EXISTS ""CloudInfraProviders"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""Name"" character varying(160) NOT NULL,
    ""Category"" character varying(60) NOT NULL DEFAULT 'Backend/Container',
    ""WebsiteUrl"" character varying(400) NOT NULL DEFAULT '',
    ""PricingTier"" character varying(40) NOT NULL DEFAULT 'Free 100%',
    ""FreeQuotaSummary"" character varying(500) NOT NULL DEFAULT '',
    ""RamCpuLimit"" character varying(200) NOT NULL DEFAULT '',
    ""SleepColdStart"" character varying(80) NOT NULL DEFAULT 'Không ngủ',
    ""RequiresCard"" boolean NOT NULL DEFAULT false,
    ""BestForStack"" character varying(240) NOT NULL DEFAULT '',
    ""MonthlyCostUsd"" numeric(10,2) NOT NULL DEFAULT 0,
    ""Rating"" integer NOT NULL DEFAULT 4,
    ""IsUserAdded"" boolean NOT NULL DEFAULT false,
    ""IsNewLaunch"" boolean NOT NULL DEFAULT false,
    ""IsPinned"" boolean NOT NULL DEFAULT false,
    ""Notes"" character varying(800) NOT NULL DEFAULT '',
    ""CreatedAt"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""UpdatedAt"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE INDEX IF NOT EXISTS \"IX_CloudInfraProviders_Category\" ON \"CloudInfraProviders\" (\"Category\");",
                "CREATE INDEX IF NOT EXISTS \"IX_CloudInfraProviders_PricingTier\" ON \"CloudInfraProviders\" (\"PricingTier\");",
                "CREATE INDEX IF NOT EXISTS \"IX_CloudInfraProviders_IsPinned\" ON \"CloudInfraProviders\" (\"IsPinned\");",
                "CREATE INDEX IF NOT EXISTS \"IX_CloudInfraProviders_IsNewLaunch\" ON \"CloudInfraProviders\" (\"IsNewLaunch\");",
                @"
CREATE TABLE IF NOT EXISTS ""HotWebAppItems"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""Name"" character varying(180) NOT NULL,
    ""RepoFullName"" character varying(200) NOT NULL DEFAULT '',
    ""LiveUrl"" character varying(400) NOT NULL DEFAULT '',
    ""Category"" character varying(60) NOT NULL DEFAULT 'UI/UX Admin',
    ""Stars"" integer NOT NULL DEFAULT 0,
    ""TechStack"" character varying(300) NOT NULL DEFAULT '',
    ""SmoothnessLogic"" character varying(800) NOT NULL DEFAULT '',
    ""ApplyToVinaCoreApps"" character varying(300) NOT NULL DEFAULT '',
    ""Source"" character varying(60) NOT NULL DEFAULT 'VinaCore Radar',
    ""Status"" character varying(32) NOT NULL DEFAULT 'watching',
    ""IsBookmarked"" boolean NOT NULL DEFAULT false,
    ""Notes"" character varying(1000) NOT NULL DEFAULT '',
    ""DiscoveredAt"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""UpdatedAt"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE INDEX IF NOT EXISTS \"IX_HotWebAppItems_Category\" ON \"HotWebAppItems\" (\"Category\");",
                "CREATE INDEX IF NOT EXISTS \"IX_HotWebAppItems_Status\" ON \"HotWebAppItems\" (\"Status\");",
                "CREATE INDEX IF NOT EXISTS \"IX_HotWebAppItems_IsBookmarked\" ON \"HotWebAppItems\" (\"IsBookmarked\");",
                "CREATE INDEX IF NOT EXISTS \"IX_HotWebAppItems_Stars\" ON \"HotWebAppItems\" (\"Stars\");",
                @"
CREATE TABLE IF NOT EXISTS ""FreeAiProviderConfigs"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""ProviderId"" character varying(48) NOT NULL,
    ""Enabled"" boolean NOT NULL DEFAULT true,
    ""Priority"" integer NOT NULL DEFAULT 1,
    ""SelectedModel"" character varying(160) NOT NULL DEFAULT '',
    ""CustomEndpointUrl"" character varying(400) NOT NULL DEFAULT '',
    ""ProtectedApiKey"" character varying(1200) NOT NULL DEFAULT '',
    ""MaskedKeyPreview"" character varying(32) NOT NULL DEFAULT '',
    ""RouterMode"" character varying(32) NOT NULL DEFAULT 'auto',
    ""UpdatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_FreeAiProviderConfigs_ProviderId\" ON \"FreeAiProviderConfigs\" (\"ProviderId\");",
                "CREATE INDEX IF NOT EXISTS \"IX_FreeAiProviderConfigs_Priority\" ON \"FreeAiProviderConfigs\" (\"Priority\");",
                @"
CREATE TABLE IF NOT EXISTS ""MergeAuditRecords"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""EntityType"" character varying(32) NOT NULL DEFAULT 'Lead',
    ""SurvivorId"" integer NOT NULL,
    ""MergedIdsJson"" text NOT NULL DEFAULT '[]',
    ""FieldOverridesJson"" text NOT NULL DEFAULT '{{}}',
    ""RelinkedCountsJson"" text NOT NULL DEFAULT '{{}}',
    ""MergedBy"" character varying(160) NOT NULL DEFAULT 'Admin',
    ""MergedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE INDEX IF NOT EXISTS \"IX_MergeAuditRecords_EntityType\" ON \"MergeAuditRecords\" (\"EntityType\");",
                "CREATE INDEX IF NOT EXISTS \"IX_MergeAuditRecords_SurvivorId\" ON \"MergeAuditRecords\" (\"SurvivorId\");",
                "CREATE INDEX IF NOT EXISTS \"IX_MergeAuditRecords_MergedAtUtc\" ON \"MergeAuditRecords\" (\"MergedAtUtc\");",
                @"
CREATE TABLE IF NOT EXISTS ""AutomationRules"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""Name"" character varying(200) NOT NULL,
    ""TriggerEvent"" character varying(64) NOT NULL DEFAULT 'LeadIdleSla',
    ""ConditionsJson"" text NOT NULL DEFAULT '[]',
    ""ActionsJson"" text NOT NULL DEFAULT '[]',
    ""Priority"" integer NOT NULL DEFAULT 10,
    ""IsActive"" boolean NOT NULL DEFAULT true,
    ""ExecutionCount"" integer NOT NULL DEFAULT 0,
    ""LastRunUtc"" timestamp with time zone NULL,
    ""Description"" character varying(500) NOT NULL DEFAULT '',
    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""UpdatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE INDEX IF NOT EXISTS \"IX_AutomationRules_TriggerEvent\" ON \"AutomationRules\" (\"TriggerEvent\");",
                "CREATE INDEX IF NOT EXISTS \"IX_AutomationRules_IsActive\" ON \"AutomationRules\" (\"IsActive\");",
                "CREATE INDEX IF NOT EXISTS \"IX_AutomationRules_Priority\" ON \"AutomationRules\" (\"Priority\");",
                @"
CREATE TABLE IF NOT EXISTS ""SlaEscalationPolicies"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""RuleId"" integer NULL,
    ""PolicyName"" character varying(200) NOT NULL,
    ""EntityScope"" character varying(48) NOT NULL DEFAULT 'B2bLead',
    ""ThresholdHours"" integer NOT NULL DEFAULT 24,
    ""EscalationLevel"" integer NOT NULL DEFAULT 1,
    ""EscalateToRole"" character varying(80) NOT NULL DEFAULT 'SalesLead',
    ""NotifyChannel"" character varying(40) NOT NULL DEFAULT 'InApp',
    ""TargetStage"" character varying(40) NOT NULL DEFAULT 'new',
    ""IsActive"" boolean NOT NULL DEFAULT true,
    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE INDEX IF NOT EXISTS \"IX_SlaEscalationPolicies_RuleId\" ON \"SlaEscalationPolicies\" (\"RuleId\");",
                "CREATE INDEX IF NOT EXISTS \"IX_SlaEscalationPolicies_IsActive\" ON \"SlaEscalationPolicies\" (\"IsActive\");",
                @"
CREATE TABLE IF NOT EXISTS ""RuleExecutionLogs"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""RuleId"" integer NOT NULL,
    ""RuleName"" character varying(200) NOT NULL DEFAULT '',
    ""TriggerEvent"" character varying(64) NOT NULL DEFAULT '',
    ""EntityType"" character varying(40) NOT NULL DEFAULT 'B2bLead',
    ""EntityId"" integer NULL,
    ""EntityLabel"" character varying(240) NOT NULL DEFAULT '',
    ""IsDryRun"" boolean NOT NULL DEFAULT false,
    ""Status"" character varying(32) NOT NULL DEFAULT 'Success',
    ""MatchedConditionsJson"" text NOT NULL DEFAULT '[]',
    ""ExecutedActionsJson"" text NOT NULL DEFAULT '[]',
    ""Summary"" character varying(600) NOT NULL DEFAULT '',
    ""ExecutedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE INDEX IF NOT EXISTS \"IX_RuleExecutionLogs_RuleId\" ON \"RuleExecutionLogs\" (\"RuleId\");",
                "CREATE INDEX IF NOT EXISTS \"IX_RuleExecutionLogs_ExecutedAtUtc\" ON \"RuleExecutionLogs\" (\"ExecutedAtUtc\");",
                "CREATE INDEX IF NOT EXISTS \"IX_RuleExecutionLogs_IsDryRun\" ON \"RuleExecutionLogs\" (\"IsDryRun\");",
                @"
CREATE TABLE IF NOT EXISTS ""ReportPulseSubscriptions"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""PulseCode"" character varying(64) NOT NULL,
    ""Name"" character varying(200) NOT NULL,
    ""ReportScope"" character varying(48) NOT NULL DEFAULT 'CashflowBi',
    ""Schedule"" character varying(24) NOT NULL DEFAULT 'Weekly',
    ""RunHourUtc"" integer NOT NULL DEFAULT 1,
    ""DayOfWeekOrMonth"" integer NOT NULL DEFAULT 1,
    ""Channel"" character varying(32) NOT NULL DEFAULT 'InApp',
    ""Recipients"" character varying(500) NOT NULL DEFAULT 'owner@personalopshub.vn',
    ""IncludedMetricsJson"" text NOT NULL DEFAULT '[]',
    ""IsEnabled"" boolean NOT NULL DEFAULT true,
    ""LastSentAtUtc"" timestamp with time zone NULL,
    ""NextRunAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""LastStatus"" character varying(32) NOT NULL DEFAULT 'Pending',
    ""LastDigestSummary"" character varying(1000) NOT NULL DEFAULT '',
    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""UpdatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ReportPulseSubscriptions_PulseCode\" ON \"ReportPulseSubscriptions\" (\"PulseCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_ReportPulseSubscriptions_IsEnabled\" ON \"ReportPulseSubscriptions\" (\"IsEnabled\");",
                "CREATE INDEX IF NOT EXISTS \"IX_ReportPulseSubscriptions_NextRunAtUtc\" ON \"ReportPulseSubscriptions\" (\"NextRunAtUtc\");",
                @"
CREATE TABLE IF NOT EXISTS ""ThresholdAlertRules"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""RuleCode"" character varying(64) NOT NULL,
    ""RuleName"" character varying(200) NOT NULL,
    ""MetricKey"" character varying(64) NOT NULL DEFAULT 'RunwayMonths',
    ""DimensionFilter"" character varying(80) NOT NULL DEFAULT '',
    ""Operator"" character varying(12) NOT NULL DEFAULT 'LT',
    ""ThresholdValue"" numeric(18,2) NOT NULL DEFAULT 0,
    ""Severity"" character varying(24) NOT NULL DEFAULT 'Warning',
    ""Channel"" character varying(32) NOT NULL DEFAULT 'InApp',
    ""Recipients"" character varying(400) NOT NULL DEFAULT 'owner@personalopshub.vn',
    ""CooldownMinutes"" integer NOT NULL DEFAULT 60,
    ""IsEnabled"" boolean NOT NULL DEFAULT true,
    ""LastEvalValue"" numeric(18,2) NULL,
    ""LastEvalAtUtc"" timestamp with time zone NULL,
    ""LastTriggeredAtUtc"" timestamp with time zone NULL,
    ""Description"" character varying(500) NOT NULL DEFAULT '',
    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""UpdatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ThresholdAlertRules_RuleCode\" ON \"ThresholdAlertRules\" (\"RuleCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_ThresholdAlertRules_MetricKey\" ON \"ThresholdAlertRules\" (\"MetricKey\");",
                "CREATE INDEX IF NOT EXISTS \"IX_ThresholdAlertRules_IsEnabled\" ON \"ThresholdAlertRules\" (\"IsEnabled\");",
                @"
CREATE TABLE IF NOT EXISTS ""ThresholdAlertEvents"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""EventType"" character varying(40) NOT NULL DEFAULT 'ThresholdTriggered',
    ""RuleId"" integer NULL,
    ""PulseId"" integer NULL,
    ""RuleOrPulseCode"" character varying(64) NOT NULL DEFAULT '',
    ""Title"" character varying(240) NOT NULL,
    ""MetricKey"" character varying(64) NOT NULL DEFAULT '',
    ""ObservedValue"" numeric(18,2) NULL,
    ""ThresholdValue"" numeric(18,2) NULL,
    ""Severity"" character varying(24) NOT NULL DEFAULT 'Info',
    ""Channel"" character varying(32) NOT NULL DEFAULT 'InApp',
    ""DeliveryStatus"" character varying(32) NOT NULL DEFAULT 'Delivered',
    ""PayloadJson"" text NOT NULL DEFAULT '{{}}',
    ""Message"" character varying(1000) NOT NULL DEFAULT '',
    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE INDEX IF NOT EXISTS \"IX_ThresholdAlertEvents_EventType\" ON \"ThresholdAlertEvents\" (\"EventType\");",
                "CREATE INDEX IF NOT EXISTS \"IX_ThresholdAlertEvents_CreatedAtUtc\" ON \"ThresholdAlertEvents\" (\"CreatedAtUtc\");",
                "CREATE INDEX IF NOT EXISTS \"IX_ThresholdAlertEvents_RuleId\" ON \"ThresholdAlertEvents\" (\"RuleId\");",
                "CREATE INDEX IF NOT EXISTS \"IX_ThresholdAlertEvents_PulseId\" ON \"ThresholdAlertEvents\" (\"PulseId\");",
                @"
CREATE TABLE IF NOT EXISTS ""BiReportSnapshots"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""SnapshotCode"" character varying(64) NOT NULL,
    ""Title"" character varying(240) NOT NULL,
    ""Scope"" character varying(48) NOT NULL DEFAULT 'dashboard',
    ""FiltersJson"" text NOT NULL DEFAULT '{{}}',
    ""SummaryPayloadJson"" text NOT NULL DEFAULT '{{}}',
    ""CreatedBy"" character varying(160) NOT NULL DEFAULT 'Admin',
    ""ExpiresAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""RevokedAtUtc"" timestamp with time zone NULL
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_BiReportSnapshots_SnapshotCode\" ON \"BiReportSnapshots\" (\"SnapshotCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_BiReportSnapshots_ExpiresAtUtc\" ON \"BiReportSnapshots\" (\"ExpiresAtUtc\");",
                @"
CREATE TABLE IF NOT EXISTS ""MemberLeaveBalances"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""MemberCode"" character varying(48) NOT NULL,
    ""MemberName"" character varying(160) NOT NULL,
    ""Email"" character varying(180) NOT NULL DEFAULT '',
    ""RoleTitle"" character varying(120) NOT NULL DEFAULT 'Cộng tác viên / Ops',
    ""Department"" character varying(80) NOT NULL DEFAULT 'PersonalOps Delivery',
    ""Year"" integer NOT NULL DEFAULT 2026,
    ""AnnualEntitlementDays"" numeric(10,2) NOT NULL DEFAULT 12,
    ""UsedDays"" numeric(10,2) NOT NULL DEFAULT 0,
    ""PendingDays"" numeric(10,2) NOT NULL DEFAULT 0,
    ""RemainingDays"" numeric(10,2) NOT NULL DEFAULT 12,
    ""OvertimeHoursYtd"" numeric(10,2) NOT NULL DEFAULT 0,
    ""BaseMonthlyRateVnd"" numeric(18,2) NOT NULL DEFAULT 18000000,
    ""UpdatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_MemberLeaveBalances_MemberCode_Year\" ON \"MemberLeaveBalances\" (\"MemberCode\", \"Year\");",
                @"
CREATE TABLE IF NOT EXISTS ""SubcontractorShifts"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""ShiftCode"" character varying(64) NOT NULL,
    ""MemberCode"" character varying(48) NOT NULL,
    ""MemberName"" character varying(160) NOT NULL,
    ""ProjectCode"" character varying(64) NOT NULL DEFAULT '',
    ""StartUtc"" timestamp with time zone NOT NULL,
    ""EndUtc"" timestamp with time zone NOT NULL,
    ""ShiftType"" character varying(24) NOT NULL DEFAULT 'Regular',
    ""Status"" character varying(24) NOT NULL DEFAULT 'Scheduled',
    ""HasConflict"" boolean NOT NULL DEFAULT false,
    ""ConflictSummary"" character varying(400) NOT NULL DEFAULT '',
    ""Notes"" character varying(400) NOT NULL DEFAULT '',
    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_SubcontractorShifts_ShiftCode\" ON \"SubcontractorShifts\" (\"ShiftCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_SubcontractorShifts_MemberCode\" ON \"SubcontractorShifts\" (\"MemberCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_SubcontractorShifts_StartUtc\" ON \"SubcontractorShifts\" (\"StartUtc\");",
                @"
CREATE TABLE IF NOT EXISTS ""LeaveOvertimeRequests"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""RequestCode"" character varying(64) NOT NULL,
    ""MemberCode"" character varying(48) NOT NULL,
    ""MemberName"" character varying(160) NOT NULL,
    ""Email"" character varying(180) NOT NULL DEFAULT '',
    ""RequestType"" character varying(32) NOT NULL DEFAULT 'AnnualLeave',
    ""StartUtc"" timestamp with time zone NOT NULL,
    ""EndUtc"" timestamp with time zone NOT NULL,
    ""DaysRequested"" numeric(10,2) NOT NULL DEFAULT 0,
    ""HoursRequested"" numeric(10,2) NOT NULL DEFAULT 0,
    ""Reason"" character varying(500) NOT NULL,
    ""ApprovalStage"" character varying(24) NOT NULL DEFAULT 'Draft',
    ""CurrentStep"" integer NOT NULL DEFAULT 0,
    ""SubmittedBy"" character varying(120) NOT NULL DEFAULT '',
    ""SubmittedAtUtc"" timestamp with time zone NULL,
    ""HrApprovedBy"" character varying(120) NOT NULL DEFAULT '',
    ""HrApprovedAtUtc"" timestamp with time zone NULL,
    ""CfoApprovedBy"" character varying(120) NOT NULL DEFAULT '',
    ""CfoApprovedAtUtc"" timestamp with time zone NULL,
    ""RejectedBy"" character varying(120) NOT NULL DEFAULT '',
    ""RejectedAtUtc"" timestamp with time zone NULL,
    ""RejectionReason"" character varying(400) NOT NULL DEFAULT '',
    ""ApprovalTrailJson"" text NOT NULL DEFAULT '[]',
    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""UpdatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_LeaveOvertimeRequests_RequestCode\" ON \"LeaveOvertimeRequests\" (\"RequestCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_LeaveOvertimeRequests_MemberCode\" ON \"LeaveOvertimeRequests\" (\"MemberCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_LeaveOvertimeRequests_ApprovalStage\" ON \"LeaveOvertimeRequests\" (\"ApprovalStage\");",
                @"
CREATE TABLE IF NOT EXISTS ""PayoutLockBatches"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""BatchCode"" character varying(64) NOT NULL,
    ""PeriodMonth"" character varying(16) NOT NULL,
    ""Title"" character varying(240) NOT NULL,
    ""MemberCount"" integer NOT NULL DEFAULT 0,
    ""TotalGrossVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""TotalOvertimeVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""TotalTaxWithheldVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""TotalNetPayoutVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""LockState"" character varying(24) NOT NULL DEFAULT 'Draft',
    ""IsImmutable"" boolean NOT NULL DEFAULT false,
    ""SubmittedBy"" character varying(120) NOT NULL DEFAULT '',
    ""SubmittedAtUtc"" timestamp with time zone NULL,
    ""HrApprovedBy"" character varying(120) NOT NULL DEFAULT '',
    ""HrApprovedAtUtc"" timestamp with time zone NULL,
    ""CfoApprovedBy"" character varying(120) NOT NULL DEFAULT '',
    ""CfoApprovedAtUtc"" timestamp with time zone NULL,
    ""LockedAtUtc"" timestamp with time zone NULL,
    ""RejectedBy"" character varying(120) NOT NULL DEFAULT '',
    ""RejectedAtUtc"" timestamp with time zone NULL,
    ""RejectionReason"" character varying(400) NOT NULL DEFAULT '',
    ""ApprovalTrailJson"" text NOT NULL DEFAULT '[]',
    ""ContentSha256"" character varying(128) NOT NULL DEFAULT '',
    ""Notes"" character varying(600) NOT NULL DEFAULT '',
    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ""UpdatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_PayoutLockBatches_BatchCode\" ON \"PayoutLockBatches\" (\"BatchCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_PayoutLockBatches_PeriodMonth\" ON \"PayoutLockBatches\" (\"PeriodMonth\");",
                "CREATE INDEX IF NOT EXISTS \"IX_PayoutLockBatches_LockState\" ON \"PayoutLockBatches\" (\"LockState\");",
                @"
CREATE TABLE IF NOT EXISTS ""SubcontractorPayslips"" (
    ""Id"" integer GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
    ""PayslipCode"" character varying(64) NOT NULL,
    ""BatchId"" integer NOT NULL,
    ""MemberCode"" character varying(48) NOT NULL,
    ""MemberName"" character varying(160) NOT NULL,
    ""Email"" character varying(180) NOT NULL DEFAULT '',
    ""PeriodMonth"" character varying(16) NOT NULL,
    ""WorkingDays"" numeric(10,2) NOT NULL DEFAULT 0,
    ""OvertimeHours"" numeric(10,2) NOT NULL DEFAULT 0,
    ""BasePayVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""OvertimePayVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""BonusVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""TaxWithheldVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""NetPayoutVnd"" numeric(18,2) NOT NULL DEFAULT 0,
    ""PayoutStatus"" character varying(24) NOT NULL DEFAULT 'Draft',
    ""IsLocked"" boolean NOT NULL DEFAULT false,
    ""PaidAtUtc"" timestamp with time zone NULL,
    ""CreatedAtUtc"" timestamp with time zone NOT NULL DEFAULT CURRENT_TIMESTAMP
);",
                "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_SubcontractorPayslips_PayslipCode\" ON \"SubcontractorPayslips\" (\"PayslipCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_SubcontractorPayslips_BatchId\" ON \"SubcontractorPayslips\" (\"BatchId\");",
                "CREATE INDEX IF NOT EXISTS \"IX_SubcontractorPayslips_MemberCode\" ON \"SubcontractorPayslips\" (\"MemberCode\");",
                "CREATE INDEX IF NOT EXISTS \"IX_SubcontractorPayslips_PeriodMonth\" ON \"SubcontractorPayslips\" (\"PeriodMonth\");"
            };

            foreach (var sql in ddlStatements)
            {
                await db.Database.ExecuteSqlRawAsync(sql);
            }
        }
    }

    /// <summary>
    /// Thực thi giao dịch nguyên tử tương thích với ExecutionStrategy (NpgsqlRetryingExecutionStrategy &amp; SQLite).
    /// </summary>
    public static async Task<T> ExecuteInTransactionAsync<T>(
        AppDbContext db,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken ct = default)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        var attempt = 0;
        return await strategy.ExecuteAsync(async () =>
        {
            if (attempt > 0)
            {
                db.ChangeTracker.Clear();
            }
            attempt++;

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var result = await operation(ct);
            await tx.CommitAsync(ct);
            return result;
        });
    }

    /// <summary>
    /// So khớp chuỗi không phân biệt hoa thường tương thích cả PostgreSQL (ILIKE) và SQLite (LIKE).
    /// </summary>
    public static bool CaseInsensitiveMatch(AppDbContext db, string? value, string pattern)
    {
        if (value == null) return false;
        return db.Database.IsNpgsql()
            ? EF.Functions.ILike(value, pattern)
            : EF.Functions.Like(value, pattern);
    }

    private static async Task EnsureSqliteColumnAsync(AppDbContext db, string tableName, string columnName, string alterSql, ILogger logger)
    {
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose)
        {
            await conn.OpenAsync();
        }

        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = tableName switch
            {
                "ScheduledJobs" => "PRAGMA table_info(\"ScheduledJobs\");",
                "PartTimeJobLeads" => "PRAGMA table_info(\"PartTimeJobLeads\");",
                "EcommerceOrders" => "PRAGMA table_info(\"EcommerceOrders\");",
                "B2bLeads" => "PRAGMA table_info(\"B2bLeads\");",
                _ => throw new ArgumentException($"Bảng không hợp lệ: {tableName}", nameof(tableName))
            };
            using var reader = await cmd.ExecuteReaderAsync();
            var exists = false;
            while (await reader.ReadAsync())
            {
                if (string.Equals(reader["name"]?.ToString(), columnName, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
            {
                logger.LogInformation("Bổ sung cột SQLite {Table}.{Column}", tableName, columnName);
                using var alterCmd = conn.CreateCommand();
                alterCmd.CommandText = alterSql;
                await alterCmd.ExecuteNonQueryAsync();
            }
        }
        finally
        {
            if (shouldClose && conn.State == ConnectionState.Open)
            {
                await conn.CloseAsync();
            }
        }
    }

    private static string ConvertPostgresUriToNpgsql(string uriText)
    {
        var uri = new Uri(uriText);
        var userInfo = uri.UserInfo.Split(':', 2);
        var username = Uri.UnescapeDataString(userInfo[0]);
        var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty;
        var database = uri.AbsolutePath.TrimStart('/');
        var port = uri.Port > 0 ? uri.Port : 5432;

        var builder = new System.Text.StringBuilder();
        builder.Append($"Host={uri.Host};Port={port};Database={database};Username={username};Password={password};");
        if (uriText.Contains("sslmode=require", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.Contains("neon.tech", StringComparison.OrdinalIgnoreCase))
        {
            builder.Append("SSL Mode=Require;Trust Server Certificate=true;");
        }
        return builder.ToString();
    }
}
