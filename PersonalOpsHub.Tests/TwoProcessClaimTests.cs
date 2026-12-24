using System.Net;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;
using Xunit;

namespace PersonalOpsHub.Tests;

/// <summary>
/// Khi deploy cuốn chiếu có hai tiến trình cùng làm việc nền: mỗi việc chỉ được ra một kết quả.
/// Mặc định chạy trên tệp SQLite; đặt CLAIM_TEST_PG (chuỗi kết nối không có Database) để chạy trên PostgreSQL.
/// </summary>
[Collection("VinaProcessEnvironment")]
public sealed class TwoProcessClaimTests : IAsyncLifetime
{
    private readonly string _name = $"claim_{Guid.NewGuid():N}";
    private readonly string? _pg = Environment.GetEnvironmentVariable("CLAIM_TEST_PG");
    private string SqlitePath => Path.Combine(Path.GetTempPath(), _name + ".db");

    private AppDbContext NewDb()
    {
        var b = new DbContextOptionsBuilder<AppDbContext>();
        if (_pg != null) b.UseNpgsql($"{_pg};Database={_name}"); else b.UseSqlite($"Data Source={SqlitePath}");
        return new AppDbContext(b.Options);
    }

    public async Task InitializeAsync()
    {
        await using var db = NewDb();
        await db.Database.EnsureCreatedAsync();
    }

    public async Task DisposeAsync()
    {
        if (_pg != null) { await using var db = NewDb(); await db.Database.EnsureDeletedAsync(); }
        else { SqliteConnection.ClearAllPools(); File.Delete(SqlitePath); }
    }

    private sealed class SlowStub : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls;
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            await Task.Delay(400, ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"id\":1}", Encoding.UTF8, "application/json") };
        }
    }

    private sealed class SlowCampaign : IEmailCampaignService
    {
        public int Runs;
        public EmailProviderStatusDto GetProviderStatus() => throw new NotSupportedException();
        public async Task<(int Processed, string Summary, string Status)> ExecuteCampaignAsync(RunEmailCampaignRequest request, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Runs);
            await Task.Delay(400, ct);
            return (1, "xong", "Success");
        }
    }

    private static JobRunnerService Runner(AppDbContext db, IEmailCampaignService mail) =>
        new(db, new SlowStub(), mail, new UrlSafetyValidator(NullLogger<UrlSafetyValidator>.Instance), NullLogger<JobRunnerService>.Instance);

    private static async Task<bool> Ran(Func<Task> run)
    {
        try { await run(); return true; } catch (InvalidOperationException) { return false; }
    }

    private async Task<int> SeedJobAsync(string status, DateTime? lastRun)
    {
        await using var db = NewDb();
        var job = new ScheduledJob { Code = "JOB-THU", Name = "Email thử", JobType = "CustomerEmailCampaign", IntervalMinutes = 60, LastSummary = "Đã xử lý 7/25 email, 7 thành công, 0 lỗi.", LastStatus = status, LastRunAt = lastRun };
        db.ScheduledJobs.Add(job);
        await db.SaveChangesAsync();
        return job.Id;
    }

    [Theory]
    [InlineData("Tự động", "Tự động")]
    [InlineData("Tự động", "Thủ công")]
    public async Task Job_TwoRunnersAtOnce_SendOnce(string first, string second)
    {
        var id = await SeedJobAsync("Success", DateTime.UtcNow.AddHours(-2));
        var mail = new SlowCampaign();
        await using var a = NewDb();
        await using var b = NewDb();
        var ran = await Task.WhenAll(Ran(() => Runner(a, mail).RunJobAsync(id, first)), Ran(() => Runner(b, mail).RunJobAsync(id, second)));
        Assert.Equal(1, ran.Count(x => x));
        Assert.Equal(1, mail.Runs);

        // Tiến trình thứ hai đọc danh sách từ trước khi việc chạy xong: chưa tới kỳ kế tiếp nên không được chạy nữa.
        await using var c = NewDb();
        Assert.False(await Ran(() => Runner(c, mail).RunJobAsync(id, JobRunnerService.AutoTrigger)));
        Assert.Equal(1, mail.Runs);
        Assert.Equal("Success", (await c.ScheduledJobs.AsNoTracking().SingleAsync()).LastStatus);
        Assert.Equal(1, await c.JobExecutionLogs.CountAsync());
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(31, true)]
    public async Task Job_LeftRunningByDeadProcess_IsReleasedAfterLimit(int minutes, bool canRun)
    {
        var id = await SeedJobAsync(JobRunnerService.RunningStatus, DateTime.UtcNow.AddMinutes(-minutes));
        await using var db = NewDb();
        await Task.WhenAll(Task.Run(Close), Task.Run(Close)); // hai tiến trình cùng dọn: chỉ một dòng nhật ký
        var dead = await db.JobExecutionLogs.AsNoTracking().Where(x => x.Status == "Failed").ToListAsync();
        Assert.Equal(canRun ? 1 : 0, dead.Count);
        Assert.All(dead, x => Assert.Contains("7/25", x.Summary));
        // Lượt tự động không gửi lại từ đầu; người dùng thấy lỗi và tự bấm chạy.
        Assert.False(await Ran(() => Runner(db, new SlowCampaign()).RunJobAsync(id, JobRunnerService.AutoTrigger)));
        Assert.Equal(canRun, await Ran(() => Runner(db, new SlowCampaign()).RunJobAsync(id)));

        async Task Close() { await using var other = NewDb(); await JobRunnerService.CloseAbandonedAsync(other, DateTime.UtcNow); }
    }

    [Fact]
    public async Task Campaign_StoppedHalfway_KeepsLogOfEveryoneAlreadyHandled()
    {
        await using var db = NewDb();
        db.EmailTemplates.Add(new EmailTemplate { Code = "THU", Name = "Thử", Subject = "Chào", HtmlBody = "Chào" });
        db.CustomerContacts.AddRange(Enumerable.Range(1, 3).Select(i => new CustomerContact { FullName = $"Khách {i}", Email = $"khach{i}@example.test", IsSubscribed = true }));
        await db.SaveChangesAsync();
        var texts = new List<string>();
        var mail = new EmailCampaignService(db, new SlowStub(), NullLogger<EmailCampaignService>.Instance);
        await Assert.ThrowsAsync<IOException>(() => mail.ExecuteCampaignAsync(new RunEmailCampaignRequest
        {
            TemplateCode = "THU",
            OnProgress = x => { texts.Add(x); return texts.Count == 2 ? throw new IOException() : Task.CompletedTask; }
        }));
        await using var check = NewDb();
        Assert.Equal(2, await check.EmailDeliveryLogs.CountAsync());
        Assert.StartsWith("Đã xử lý 2/3", texts[^1]);
    }

    [Fact]
    public async Task AlertsAndPulses_TwoWorkersAtOnce_EmitOnce()
    {
        await using (var db = NewDb())
        {
            db.ThresholdAlertRules.Add(new ThresholdAlertRule { RuleCode = "THU", RuleName = "Thử", MetricKey = "khong-co", Operator = "LT", ThresholdValue = 1, IsEnabled = true, CooldownMinutes = 60 });
            db.ReportPulseSubscriptions.Add(new ReportPulseSubscription { PulseCode = "THU", Name = "Thử", NextRunAtUtc = DateTime.UtcNow.AddMinutes(-1) });
            await db.SaveChangesAsync();
        }
        async Task<int> Tick()
        {
            await using var db = NewDb();
            var pulse = new BiPulseService(db, new CashflowBiService(db), new ConfigurationBuilder().Build());
            await pulse.EvaluateThresholdRulesAsync();
            return await pulse.DispatchDuePulsesAsync();
        }
        var sent = await Task.WhenAll(Task.Run(Tick), Task.Run(Tick));
        Assert.Equal(1, sent.Sum());
        await using var check = NewDb();
        Assert.Equal(1, await check.ThresholdAlertEvents.CountAsync(x => x.EventType == "ThresholdTriggered"));
        Assert.Equal(1, await check.ThresholdAlertEvents.CountAsync(x => x.EventType == "PulseDigestSent"));
        Assert.True((await check.ReportPulseSubscriptions.SingleAsync()).NextRunAtUtc > DateTime.UtcNow.AddMinutes(2));
    }

    [Fact]
    public async Task SlaAndCrm_TwoWorkersAtOnce_RecordAndSendOnce()
    {
        var old = new[] { ("B2B_LIVE_CRM_SYNC", "true"), ("MINIDMS_SYNC_URL", "https://dms.example.test/sync") }
            .Select(x => { var o = (x.Item1, Environment.GetEnvironmentVariable(x.Item1)); Environment.SetEnvironmentVariable(x.Item1, x.Item2); return o; }).ToList();
        try
        {
            int leadId;
            await using (var db = NewDb())
            {
                var lead = new B2bLead { CompanyName = "Công ty Thử", TaxCode = "0100000001", Stage = "new", UpdatedAt = DateTime.UtcNow.AddDays(-9), LastContactedAt = DateTime.UtcNow.AddDays(-9) };
                db.B2bLeads.Add(lead);
                db.SlaEscalationPolicies.Add(new SlaEscalationPolicy { PolicyName = "Thử", ThresholdHours = 24, TargetStage = "all", IsActive = true });
                db.AutomationRules.Add(new AutomationRule { Name = "Gửi DMS", TriggerEvent = "LeadIdleSla", IsActive = true, ConditionsJson = "[]", ActionsJson = "[{\"type\":\"sync_crm\",\"target\":\"MiniDMS\"}]" });
                await db.SaveChangesAsync();
                leadId = lead.Id;
            }
            var crm = new SlowStub();
            var leads = new B2bLeadFinderService(crm, NullLogger<B2bLeadFinderService>.Instance);
            async Task Tick()
            {
                await using var db = NewDb();
                var rules = new AutomationRuleService(db, NullLogger<AutomationRuleService>.Instance, leads);
                await rules.EvaluateSlaPoliciesAsync();
                await rules.EvaluateRulesAsync("LeadIdleSla", skipIfRunWithin: TimeSpan.FromSeconds(90));
            }
            async Task Click()
            {
                await using var db = NewDb();
                await leads.SyncToCrmAsync(db, await db.B2bLeads.SingleAsync(x => x.Id == leadId), new B2bSyncCrmRequest { TargetCrm = "MiniDMS" });
            }
            await Task.WhenAll(Task.Run(Tick), Task.Run(Tick));
            Assert.Equal(1, crm.Calls);
            await Task.WhenAll(Task.Run(Click), Task.Run(Click)); // hai người cùng bấm gửi lại
            Assert.Equal(2, crm.Calls);
            await using var check = NewDb();
            Assert.Equal(1, await check.RuleExecutionLogs.CountAsync(x => x.TriggerEvent == "SlaBreach"));
            Assert.Equal(1, await check.RuleExecutionLogs.CountAsync(x => x.TriggerEvent == "LeadIdleSla"));
            Assert.Equal(1, (await check.AutomationRules.SingleAsync()).ExecutionCount);
        }
        finally { old.ForEach(x => Environment.SetEnvironmentVariable(x.Item1, x.Item2)); }
    }
}
