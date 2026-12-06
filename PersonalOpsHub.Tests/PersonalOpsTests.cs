using System.Net;
using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;
using Xunit;

namespace PersonalOpsHub.Tests;

public class PersonalOpsTests
{
    private static (AppDbContext Db, SqliteConnection Conn) CreateInMemoryDb()
    {
        var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(conn)
            .Options;
        var db = new AppDbContext(options);
        db.Database.EnsureCreated();
        return (db, conn);
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_responder(request));
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        private readonly HttpClient _client;
        public StubHttpClientFactory(HttpMessageHandler handler) => _client = new HttpClient(handler);
        public HttpClient CreateClient(string name) => _client;
    }

    [Fact]
    public void ProfitCalculator_ComputesExactNetProfitAndHealthBadge()
    {
        var calc = new ProfitCalculatorService();
        var res = calc.CalculateProductMargin(
            costPrice: 1480000m,
            salePrice: 2290000m,
            platformFeePercent: 9.5m,
            shippingFee: 32000m,
            adsCostPerUnit: 110000m);

        Assert.Equal(217550m, res.PlatformFeeAmount);
        Assert.Equal(450450m, res.NetProfit);
        Assert.Equal(19.67m, res.MarginPercent);
        Assert.Equal("Tốt", res.HealthBadge);
    }

    [Fact]
    public async Task UrlSafetyValidator_BlocksSsrfTargets_AllowsPublicHttps()
    {
        var validator = new UrlSafetyValidator(NullLogger<UrlSafetyValidator>.Instance);

        var rLocal = await validator.ValidatePublicHttpUrlAsync("http://localhost:8080/secret");
        var rMeta = await validator.ValidatePublicHttpUrlAsync("http://169.254.169.254/latest/meta-data/");
        var rPrivate = await validator.ValidatePublicHttpUrlAsync("http://192.168.1.10/api");
        var rScheme = await validator.ValidatePublicHttpUrlAsync("file:///etc/passwd");
        var rPublic = await validator.ValidatePublicHttpUrlAsync("https://1.1.1.1/health");

        Assert.False(rLocal.IsSafe);
        Assert.False(rMeta.IsSafe);
        Assert.False(rPrivate.IsSafe);
        Assert.False(rScheme.IsSafe);
        Assert.True(rPublic.IsSafe);
    }

    [Fact]
    public async Task EmailCampaignService_DryRun_RendersPlaceholdersAndLogs()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        var calc = new ProfitCalculatorService();
        await PersonalOpsSeeder.SeedAsync(db, calc);

        var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
        var svc = new EmailCampaignService(db, httpFactory, NullLogger<EmailCampaignService>.Instance);

        var (processed, summary, status) = await svc.ExecuteCampaignAsync(new RunEmailCampaignRequest
        {
            TemplateCode = "TPL_VOUCHER_RETURN",
            CampaignName = "Test VIP DryRun",
            SegmentFilter = "VIP",
            OfferCode = "VIP99",
            ProductName = "Keychron K2 Pro",
            Provider = "DryRun"
        });

        Assert.Equal("Success", status);
        Assert.Equal(2, processed);
        Assert.Contains("Dry-Run", summary);
        var logs = await db.EmailDeliveryLogs.Where(l => l.CampaignName == "Test VIP DryRun").ToListAsync();
        Assert.Equal(2, logs.Count);
        Assert.All(logs, l => Assert.Contains("VIP99", l.RenderedSubject));
    }

    [Fact]
    public async Task JobRunner_ExecutesEmailCampaignJob_UpdatesStatsAndLogs()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        var calc = new ProfitCalculatorService();
        await PersonalOpsSeeder.SeedAsync(db, calc);

        var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
        var emailSvc = new EmailCampaignService(db, httpFactory, NullLogger<EmailCampaignService>.Instance);
        var urlVal = new UrlSafetyValidator(NullLogger<UrlSafetyValidator>.Instance);
        var runner = new JobRunnerService(db, httpFactory, emailSvc, urlVal, NullLogger<JobRunnerService>.Instance);

        var emailJob = await db.ScheduledJobs.FirstAsync(j => j.Code == "JOB_EMAIL_CSKH");
        var beforeRuns = emailJob.TotalRuns;

        var log = await runner.RunJobAsync(emailJob.Id, "Thủ công");

        Assert.Equal("Success", log.Status);
        Assert.True(log.ItemsProcessed >= 1);
        Assert.Equal(beforeRuns + 1, emailJob.TotalRuns);
    }

    [Fact]
    public async Task JobRunner_BlocksUnsafeWebhookSsrf()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;

        var badJob = new ScheduledJob
        {
            Code = "JOB_BAD_SSRF",
            Name = "Unsafe SSRF Test",
            JobType = "CustomHttpWebhook",
            ConfigJson = "{\"url\":\"http://127.0.0.1:9000/internal\",\"method\":\"GET\"}"
        };
        db.ScheduledJobs.Add(badJob);
        await db.SaveChangesAsync();

        var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
        var emailSvc = new EmailCampaignService(db, httpFactory, NullLogger<EmailCampaignService>.Instance);
        var urlVal = new UrlSafetyValidator(NullLogger<UrlSafetyValidator>.Instance);
        var runner = new JobRunnerService(db, httpFactory, emailSvc, urlVal, NullLogger<JobRunnerService>.Instance);

        var log = await runner.RunJobAsync(badJob.Id, "Thủ công");

        Assert.Equal("Failed", log.Status);
        Assert.Contains("SSRF", log.Summary);
    }

    [Fact]
    public async Task JobRunner_ExecutesPublicWebhook_WithMockHttp()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;

        var okJob = new ScheduledJob
        {
            Code = "JOB_PING_PUBLIC",
            Name = "Ping Public IP",
            JobType = "CustomHttpWebhook",
            ConfigJson = "{\"url\":\"https://1.1.1.1/health\",\"method\":\"GET\"}"
        };
        db.ScheduledJobs.Add(okJob);
        await db.SaveChangesAsync();

        var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"ok\":true}", Encoding.UTF8, "application/json")
        }));
        var emailSvc = new EmailCampaignService(db, httpFactory, NullLogger<EmailCampaignService>.Instance);
        var urlVal = new UrlSafetyValidator(NullLogger<UrlSafetyValidator>.Instance);
        var runner = new JobRunnerService(db, httpFactory, emailSvc, urlVal, NullLogger<JobRunnerService>.Instance);

        var log = await runner.RunJobAsync(okJob.Id, "Thủ công");

        Assert.Equal("Success", log.Status);
        Assert.Contains("200", log.Summary);
    }

    [Fact]
    public async Task JobRunner_PartTimeHunter_ParsesRemotiveFeedAndSavesNewLeads()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;

        var remotiveJson = """
        {
          "jobs": [
            {
              "title": "Part-time .NET 8 React Developer",
              "company_name": "RemoteVN Labs",
              "url": "https://remotive.com/remote-jobs/test-unique-999",
              "candidate_required_location": "Worldwide",
              "salary": "$40/hr",
              "tags": [".NET", "React", "Remote"]
            }
          ]
        }
        """;

        var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(req =>
        {
            if (req.RequestUri!.Host.Contains("remotive"))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(remotiveJson, Encoding.UTF8, "application/json") };
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"data\":[]}", Encoding.UTF8, "application/json") };
        }));

        var emailSvc = new EmailCampaignService(db, httpFactory, NullLogger<EmailCampaignService>.Instance);
        var urlVal = new UrlSafetyValidator(NullLogger<UrlSafetyValidator>.Instance);
        var runner = new JobRunnerService(db, httpFactory, emailSvc, urlVal, NullLogger<JobRunnerService>.Instance);

        var (added, _, src, newLeads) = await runner.ScanPartTimeLeadsAsync(".NET,React,Remote");

        Assert.Equal(1, added);
        Assert.Contains("Remotive Live", src);
        Assert.Single(newLeads);
        Assert.True(newLeads[0].MatchScore >= 85);
    }

    [Fact]
    public async Task WorkflowEngine_NewOrderWorkflow_TransitionsPendingOrders()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        var calc = new ProfitCalculatorService();
        await PersonalOpsSeeder.SeedAsync(db, calc);

        var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
        var emailSvc = new EmailCampaignService(db, httpFactory, NullLogger<EmailCampaignService>.Instance);
        var engine = new WorkflowEngineService(db, emailSvc, calc, NullLogger<WorkflowEngineService>.Instance);

        var wf = await db.EcommerceWorkflows.FirstAsync(w => w.Code == "WF_NEW_ORDER");
        var pendingBefore = await db.EcommerceOrders.CountAsync(o => o.Status == "Mới");
        Assert.True(pendingBefore > 0);

        var log = await engine.ExecuteWorkflowAsync(wf.Id);

        Assert.Equal("Success", log.Status);
        Assert.Equal(log.StepsTotal, log.StepsSucceeded);
        var pendingAfter = await db.EcommerceOrders.CountAsync(o => o.Status == "Mới");
        Assert.Equal(0, pendingAfter);
    }

    [Fact]
    public async Task WorkflowEngine_LowStockWorkflow_CreatesAutoPoNote()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        var calc = new ProfitCalculatorService();
        await PersonalOpsSeeder.SeedAsync(db, calc);

        var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
        var emailSvc = new EmailCampaignService(db, httpFactory, NullLogger<EmailCampaignService>.Instance);
        var engine = new WorkflowEngineService(db, emailSvc, calc, NullLogger<WorkflowEngineService>.Instance);

        var wf = await db.EcommerceWorkflows.FirstAsync(w => w.Code == "WF_LOW_STOCK_PO");
        var notesBefore = await db.QuickNotes.CountAsync();

        var log = await engine.ExecuteWorkflowAsync(wf.Id);

        Assert.Equal("Success", log.Status);
        var notesAfter = await db.QuickNotes.CountAsync();
        Assert.Equal(notesBefore + 1, notesAfter);
    }

    [Fact]
    public async Task WorkflowEngine_BadReviewWorkflow_OpensCskhTicket()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        var calc = new ProfitCalculatorService();
        await PersonalOpsSeeder.SeedAsync(db, calc);

        var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
        var emailSvc = new EmailCampaignService(db, httpFactory, NullLogger<EmailCampaignService>.Instance);
        var engine = new WorkflowEngineService(db, emailSvc, calc, NullLogger<WorkflowEngineService>.Instance);

        var wf = await db.EcommerceWorkflows.FirstAsync(w => w.Code == "WF_BAD_REVIEW_CSKH");
        var log = await engine.ExecuteWorkflowAsync(wf.Id);

        Assert.Equal("Success", log.Status);
        var cskhOrder = await db.EcommerceOrders.FirstOrDefaultAsync(o => o.Status == "CSKH");
        Assert.NotNull(cskhOrder);
        Assert.Contains("CARE10", cskhOrder!.Notes);
    }

    [Fact]
    public async Task ApiEndpoints_HealthDashboardAndOrderCreation_WorkEndToEnd()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_test_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                });

            using var client = factory.CreateClient();

            var healthResp = await client.GetAsync("/api/v1/health");
            Assert.Equal(HttpStatusCode.OK, healthResp.StatusCode);

            var dashResp = await client.GetAsync("/api/v1/dashboard/summary");
            Assert.Equal(HttpStatusCode.OK, dashResp.StatusCode);
            var dashText = await dashResp.Content.ReadAsStringAsync();
            Assert.Contains("totalJobs", dashText);

            var orderResp = await client.PostAsJsonAsync("/api/v1/ecommerce/orders", new CreateOrderRequest
            {
                Channel = "Shopee",
                CustomerName = "Khách Test Integration",
                CustomerEmail = "integration@test.vn",
                ProductSku = "SKU-KB-K2PRO",
                Quantity = 1,
                Notes = "Test E2E API"
            });
            Assert.Equal(HttpStatusCode.Created, orderResp.StatusCode);
            var createdOrder = await orderResp.Content.ReadFromJsonAsync<EcommerceOrder>();
            Assert.NotNull(createdOrder);
            Assert.True(createdOrder!.NetProfit > 0);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }
}
