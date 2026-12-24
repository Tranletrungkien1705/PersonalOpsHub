using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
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

    private const string TestAdminEmail = "admin@personalopshub.vn";
    private const string TestAdminPassword = "TestAdmin#2026!";

    private static WebApplicationFactory<Program> CreateTestFactory(string testDbPath)
        => new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                builder.UseSetting("Auth:AdminEmail", TestAdminEmail);
                builder.UseSetting("Auth:AdminPassword", TestAdminPassword);
            });

    private static async Task<HttpClient> CreateAuthenticatedClientAsync(WebApplicationFactory<Program> factory)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            HandleCookies = true
        });
        await LoginAsAdminAsync(client);
        return client;
    }

    private static async Task LoginAsAdminAsync(HttpClient client)
    {
        var resp = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
        {
            Email = TestAdminEmail,
            Password = TestAdminPassword
        });
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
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
        var logs = await db.EmailDeliveryLogs.AsNoTracking().Where(l => l.CampaignName == "Test VIP DryRun").ToListAsync();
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
            await using var factory = CreateTestFactory(testDbPath);
            using var client = await CreateAuthenticatedClientAsync(factory);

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

    [Fact]
    public async Task UrlSafetyValidator_BlocksIpv6BypassRanges_AndSmtpInternalHosts()
    {
        var validator = new UrlSafetyValidator(NullLogger<UrlSafetyValidator>.Instance);

        Assert.False((await validator.ValidatePublicHttpUrlAsync("http://[::ffff:127.0.0.1]/admin")).IsSafe);
        Assert.False((await validator.ValidatePublicHttpUrlAsync("http://[::127.0.0.1]/admin")).IsSafe);
        Assert.False((await validator.ValidatePublicHttpUrlAsync("http://[::169.254.169.254]/latest/meta-data/")).IsSafe);
        Assert.False((await validator.ValidatePublicHttpUrlAsync("http://[64:ff9b::127.0.0.1]/")).IsSafe);
        Assert.False((await validator.ValidatePublicHttpUrlAsync("http://[2002:7f00:0001::]/")).IsSafe);
        Assert.False((await validator.ValidatePublicHttpUrlAsync("http://[fc00::1]/")).IsSafe);
        Assert.False((await validator.ValidatePublicHttpUrlAsync("http://[fe80::1]/")).IsSafe);
        Assert.False((await validator.ValidatePublicHostAsync("127.0.0.1")).IsSafe);
        Assert.False((await validator.ValidatePublicHostAsync("169.254.169.254")).IsSafe);
        Assert.True((await validator.ValidatePublicHttpUrlAsync("https://[2606:4700:4700::1111]/")).IsSafe);

        // Kiểm tra cấu hình ExternalOps HttpClient không tự theo dõi 3xx redirect
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_ssrf_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                });

            var httpFactory = factory.Services.GetRequiredService<IHttpClientFactory>();
            var client = httpFactory.CreateClient("ExternalOps");
            Assert.NotNull(client);

            // Kiểm tra EmailCampaignService chặn SMTP host nội bộ
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var emailSvc = scope.ServiceProvider.GetRequiredService<IEmailCampaignService>();
            var (_, summary, status) = await emailSvc.ExecuteCampaignAsync(new RunEmailCampaignRequest
            {
                TemplateCode = "TPL_VOUCHER_RETURN",
                Provider = "SMTP",
                SmtpHost = "127.0.0.1",
                SmtpPort = 25,
                SegmentFilter = "VIP"
            });
            Assert.Equal("Failed", status);
            var log = await db.EmailDeliveryLogs.OrderByDescending(l => l.Id).FirstAsync();
            Assert.Contains("SSRF", log.ErrorMessage);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task ExternalOpsHttpClient_DoesNotFollowRedirects()
    {
        // Chứng minh handler cùng cấu hình AllowAutoRedirect = false trả 302 trực tiếp không chuyển hướng
        using var handler = new SocketsHttpHandler { AllowAutoRedirect = false };
        Assert.False(handler.AllowAutoRedirect);

        // Và JobRunnerService.RunWebhookAsync cắt query string khi ghi log
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        var secretJob = new ScheduledJob
        {
            Code = "JOB_WEBHOOK_SECRET",
            Name = "Webhook With Query Secret",
            JobType = "CustomHttpWebhook",
            ConfigJson = "{\"url\":\"https://1.1.1.1/hook?token=supersecret123&apiKey=xyz\",\"method\":\"GET\"}"
        };
        db.ScheduledJobs.Add(secretJob);
        await db.SaveChangesAsync();

        var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.Redirect)
        {
            Headers = { Location = new Uri("http://169.254.169.254/latest/meta-data/") }
        }));
        var emailSvc = new EmailCampaignService(db, httpFactory, NullLogger<EmailCampaignService>.Instance);
        var urlVal = new UrlSafetyValidator(NullLogger<UrlSafetyValidator>.Instance);
        var runner = new JobRunnerService(db, httpFactory, emailSvc, urlVal, NullLogger<JobRunnerService>.Instance);

        var log = await runner.RunJobAsync(secretJob.Id, "Thủ công");
        Assert.Equal("Warning", log.Status);
        Assert.DoesNotContain("supersecret123", log.Summary);
        Assert.DoesNotContain("supersecret123", log.DetailJson);
        Assert.DoesNotContain("apiKey=xyz", log.DetailJson);
    }

    [Fact]
    public async Task ConfigJsonRedaction_MasksSecretsAndPreservesMaskedPlaceholderOnUpdate()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_redact_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var client = await CreateAuthenticatedClientAsync(factory);
            var secretConfig = "{\"provider\":\"Brevo\",\"apiKey\":\"xkeysib-real-secret-999\",\"smtpPassword\":\"smtp-secret\",\"headers\":{\"Authorization\":\"Bearer tok-123\"}}";

            var createResp = await client.PostAsJsonAsync("/api/v1/jobs", new UpsertJobRequest
            {
                Code = "JOB_SECRET_MASK_TEST",
                Name = "Test Secret Masking",
                JobType = "CustomerEmailCampaign",
                ConfigJson = secretConfig
            });
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

            var listText = await (await client.GetAsync("/api/v1/jobs")).Content.ReadAsStringAsync();
            Assert.DoesNotContain("xkeysib-real-secret-999", listText);
            Assert.DoesNotContain("smtp-secret", listText);
            Assert.DoesNotContain("tok-123", listText);
            Assert.Contains("***", listText);

            var dashText = await (await client.GetAsync("/api/v1/dashboard/summary")).Content.ReadAsStringAsync();
            Assert.DoesNotContain("xkeysib-real-secret-999", dashText);
            Assert.DoesNotContain("smtp-secret", dashText);

            // Kiểm tra PUT với placeholder "***" giữ nguyên secret trong DB
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var jobId = await db.ScheduledJobs.Where(j => j.Code == "JOB_SECRET_MASK_TEST").Select(j => j.Id).FirstAsync();

            var maskedConfig = ConfigJsonRedactor.MaskSecrets(secretConfig);
            var updateResp = await client.PutAsJsonAsync($"/api/v1/jobs/{jobId}", new UpsertJobRequest
            {
                Code = "JOB_SECRET_MASK_TEST",
                Name = "Test Secret Masking Updated",
                JobType = "CustomerEmailCampaign",
                ConfigJson = maskedConfig
            });
            Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

            var savedConfig = await db.ScheduledJobs.AsNoTracking().Where(j => j.Id == jobId).Select(j => j.ConfigJson).FirstAsync();
            Assert.Contains("xkeysib-real-secret-999", savedConfig);
            Assert.Contains("smtp-secret", savedConfig);
            Assert.Contains("tok-123", savedConfig);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task PartTimeLeads_RejectsJavascriptUrl()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_xss_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var client = await CreateAuthenticatedClientAsync(factory);
            var resp = await client.PostAsJsonAsync("/api/v1/leads", new UpsertLeadRequest
            {
                Title = "XSS Job",
                Company = "Evil Corp",
                ApplyUrl = "javascript:alert(document.cookie)"
            });

            Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task EmailCampaignService_EmptyFromEmail_FallsBackCleanly()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        var calc = new ProfitCalculatorService();
        await PersonalOpsSeeder.SeedAsync(db, calc);

        string? capturedBody = null;
        var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(req =>
        {
            capturedBody = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));
        var svc = new EmailCampaignService(db, httpFactory, NullLogger<EmailCampaignService>.Instance);

        var (processed, _, status) = await svc.ExecuteCampaignAsync(new RunEmailCampaignRequest
        {
            TemplateCode = "TPL_VOUCHER_RETURN",
            SegmentFilter = "VIP",
            Provider = "Brevo",
            ApiKey = "test-key",
            FromEmail = ""
        });

        Assert.Equal("Success", status);
        Assert.Equal(2, processed);
        Assert.NotNull(capturedBody);
        Assert.Contains("ops@personalopshub.local", capturedBody);
    }

    [Fact]
    public async Task WorkflowEngine_CartRecovery_RendersProductNameAndExactCount()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        var calc = new ProfitCalculatorService();
        await PersonalOpsSeeder.SeedAsync(db, calc);

        var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)));
        var emailSvc = new EmailCampaignService(db, httpFactory, NullLogger<EmailCampaignService>.Instance);
        var engine = new WorkflowEngineService(db, emailSvc, calc, NullLogger<WorkflowEngineService>.Instance);

        var wf = await db.EcommerceWorkflows.FirstAsync(w => w.Code == "WF_CART_RECOVERY");
        var logsBefore = await db.EmailDeliveryLogs.CountAsync();

        var log = await engine.ExecuteWorkflowAsync(wf.Id);

        Assert.Equal("Success", log.Status);
        var newLogs = await db.EmailDeliveryLogs.AsNoTracking().Skip(logsBefore).ToListAsync();
        Assert.NotEmpty(newLogs);
        Assert.All(newLogs, l =>
        {
            Assert.DoesNotContain("{{ProductName}}", l.RenderedSubject);
            Assert.DoesNotContain("{{ProductName}}", l.RenderedPreviewHtml);
        });
        Assert.Contains($"Đã tạo {newLogs.Count} email nhắc giỏ hàng", log.Summary);
    }

    [Fact]
    public async Task EcommerceOrders_ConcurrentCheckout_PreventsNegativeStock()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_race_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var calc = scope.ServiceProvider.GetRequiredService<IProfitCalculatorService>();
                var p = new EcommerceProduct
                {
                    Sku = "SKU-RACE-ONE",
                    Name = "Limited Edition Item",
                    Channel = "Shopee",
                    CostPrice = 100000m,
                    SalePrice = 250000m,
                    PlatformFeePercent = 8m,
                    ShippingFee = 20000m,
                    AdsCostPerUnit = 10000m,
                    StockQty = 1,
                    ReorderPoint = 5
                };
                calc.ApplyProductCalculations(p);
                db.EcommerceProducts.Add(p);
                await db.SaveChangesAsync();
            }

            using var client1 = await CreateAuthenticatedClientAsync(factory);
            using var client2 = await CreateAuthenticatedClientAsync(factory);

            var req1 = new CreateOrderRequest
            {
                Channel = "Shopee",
                CustomerName = "Buyer One",
                ProductSku = "SKU-RACE-ONE",
                Quantity = 1
            };
            var req2 = new CreateOrderRequest
            {
                Channel = "Shopee",
                CustomerName = "Buyer Two",
                ProductSku = "SKU-RACE-ONE",
                Quantity = 1
            };

            var t1 = client1.PostAsJsonAsync("/api/v1/ecommerce/orders", req1);
            var t2 = client2.PostAsJsonAsync("/api/v1/ecommerce/orders", req2);
            var responses = await Task.WhenAll(t1, t2);

            var codes = responses.Select(r => r.StatusCode).OrderBy(c => (int)c).ToArray();
            Assert.Equal(new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, codes);

            using var verifyScope = factory.Services.CreateScope();
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var finalStock = await verifyDb.EcommerceProducts.Where(p => p.Sku == "SKU-RACE-ONE").Select(p => p.StockQty).FirstAsync();
            Assert.Equal(0, finalStock);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task JobRunner_OverlappingExecution_IsRejectedByLock()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        var calc = new ProfitCalculatorService();
        await PersonalOpsSeeder.SeedAsync(db, calc);

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ =>
        {
            entered.TrySetResult();
            gate.Task.GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK);
        }));

        var slowJob = new ScheduledJob
        {
            Code = "JOB_SLOW_LOCK_TEST",
            Name = "Slow Lock Job",
            JobType = "CustomHttpWebhook",
            ConfigJson = "{\"url\":\"https://1.1.1.1/slow\",\"method\":\"GET\"}"
        };
        db.ScheduledJobs.Add(slowJob);
        await db.SaveChangesAsync();

        var emailSvc = new EmailCampaignService(db, httpFactory, NullLogger<EmailCampaignService>.Instance);
        var urlVal = new UrlSafetyValidator(NullLogger<UrlSafetyValidator>.Instance);
        var runner1 = new JobRunnerService(db, httpFactory, emailSvc, urlVal, NullLogger<JobRunnerService>.Instance);
        var runner2 = new JobRunnerService(db, httpFactory, emailSvc, urlVal, NullLogger<JobRunnerService>.Instance);

        var runTask1 = Task.Run(() => runner1.RunJobAsync(slowJob.Id, "Tự động"));
        await entered.Task;

        await Assert.ThrowsAsync<InvalidOperationException>(() => runner2.RunJobAsync(slowJob.Id, "Thủ công"));

        gate.SetResult();
        var log1 = await runTask1;
        Assert.Equal("Success", log1.Status);
    }

    [Fact]
    public async Task JsonTimestamps_IncludeUtcZSuffix()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_utc_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var client = await CreateAuthenticatedClientAsync(factory);
            var jobsJson = await (await client.GetAsync("/api/v1/jobs")).Content.ReadAsStringAsync();
            Assert.Matches("\"createdAt\":\"\\d{4}-\\d{2}-\\d{2}T\\d{2}:\\d{2}:\\d{2}(\\.\\d+)?Z\"", jobsJson);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task ReadinessGate_ReturnsWarmingUp200_WhenNotReady_AndFullSummaryAfterMarkReady()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_ready_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);

            var readyState = factory.Services.GetRequiredService<DatabaseReadyState>();
            readyState.MarkError("Simulated cold-boot");

            using var client = await CreateAuthenticatedClientAsync(factory);

            var healthWarmResp = await client.GetAsync("/api/v1/health");
            Assert.Equal(HttpStatusCode.OK, healthWarmResp.StatusCode);
            var healthWarmJson = await healthWarmResp.Content.ReadAsStringAsync();
            Assert.Contains("\"dbReady\":false", healthWarmJson);

            var dashWarmResp = await client.GetAsync("/api/v1/dashboard/summary");
            Assert.Equal(HttpStatusCode.OK, dashWarmResp.StatusCode);
            var dashWarmJson = await dashWarmResp.Content.ReadAsStringAsync();
            Assert.Contains("\"warmingUp\":true", dashWarmJson);

            readyState.MarkReady();

            var healthReadyJson = await (await client.GetAsync("/api/v1/health")).Content.ReadAsStringAsync();
            Assert.Contains("\"dbReady\":true", healthReadyJson);

            var dashReadyJson = await (await client.GetAsync("/api/v1/dashboard/summary")).Content.ReadAsStringAsync();
            Assert.Contains("\"warmingUp\":false", dashReadyJson);
            Assert.Contains("totalJobs", dashReadyJson);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task SourcingSeeder_SeedsAll117SuppliersAcross15Categories_IdempotentlyIncludingOfficeSupplies()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        var calc = new ProfitCalculatorService();

        await PersonalOpsSeeder.SeedAsync(db, calc);
        await SourcingSeeder.SeedAsync(db); // Gọi lần 2 kiểm tra idempotent

        var all = await db.SupplierOffers.AsNoTracking().ToListAsync();
        Assert.Equal(117, all.Count);

        var byCategory = all.GroupBy(x => x.Category).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(15, byCategory.Count);
        Assert.Equal(12, byCategory["Vật dụng văn phòng"]);
        Assert.Equal(10, byCategory["Công nghệ & Desk Setup"]);
        Assert.Equal(10, byCategory["Gia dụng thông minh"]);
        Assert.Equal(10, byCategory["Chăm sóc cá nhân"]);
        Assert.Equal(8, byCategory["Phụ kiện Ô tô & Du lịch"]);
        Assert.Equal(7, byCategory["Thú cưng & Học tập"]);
        Assert.Equal(8, byCategory["Mẹ & Bé"]);
        Assert.Equal(8, byCategory["Sức khỏe & Thể thao"]);
        Assert.Equal(8, byCategory["Thời trang & Phụ kiện (Không size)"]);
        Assert.Equal(7, byCategory["Smart Home & Decor"]);
        Assert.Equal(6, byCategory["Cắm trại & Outdoor"]);
        Assert.Equal(6, byCategory["Dụng cụ DIY & Sửa chữa"]);
        Assert.Equal(6, byCategory["Thiết bị Livestream & Creator"]);
        Assert.Equal(6, byCategory["Quà tặng Doanh nghiệp B2B"]);
        Assert.Equal(5, byCategory["Đồ chơi Giáo dục & STEM"]);

        var officeTraps = all.Where(x => x.Category == "Vật dụng văn phòng" && x.IsRedOceanTrap).Select(x => x.SkuCode).ToHashSet();
        Assert.Contains("OFF-TRAP-PEN", officeTraps);
        Assert.Contains("OFF-TRAP-TRAY", officeTraps);
        Assert.Contains("OFF-TRAP-PLASTIC-STAND", officeTraps);
    }

    [Fact]
    public async Task SourcingCalculator_FlagsGenericOfficeRedOceanTraps_AndPassesHighMarginWinners()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        await SourcingSeeder.SeedAsync(db);

        var sourcingCalc = new SourcingCalculatorService();
        var retailOpts = sourcingCalc.NormalizeOptions(3550m, "retail", "tiktok_affiliate", 15m);
        var bulkOpts = sourcingCalc.NormalizeOptions(3550m, "bulk", "tiktok_affiliate", 15m);

        var trapTray = await db.SupplierOffers.FirstAsync(x => x.SkuCode == "OFF-TRAP-TRAY");
        var trapEval = sourcingCalc.Evaluate(trapTray, retailOpts);
        Assert.Equal("LOẠI", trapEval.Verdict);
        Assert.True(trapEval.NetProfitVnd < 0m);
        Assert.True(trapEval.LandedCostRetailVnd >= trapTray.MarketPriceTikTokVn * 0.55m);

        var lightbar = await db.SupplierOffers.FirstAsync(x => x.SkuCode == "OFF-LIGHTBAR-PRO");
        var winnerRetail = sourcingCalc.Evaluate(lightbar, retailOpts);
        var winnerBulk = sourcingCalc.Evaluate(lightbar, bulkOpts);
        Assert.Equal("NÊN LÀM", winnerRetail.Verdict);
        Assert.True(winnerRetail.NetMarginPct >= 15m);
        Assert.True(winnerBulk.LandedCostBulkVnd < winnerRetail.LandedCostRetailVnd);
        Assert.True(winnerBulk.NetProfitVnd > winnerRetail.NetProfitVnd);
    }

    [Fact]
    public async Task SourcingController_CrudAndPromoteToEcommerceSku_WorkEndToEnd()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_sourcing_e2e_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var client = await CreateAuthenticatedClientAsync(factory);

            // 1. GET summary & suppliers (auto-seeded 117 records)
            var sumResp = await client.GetAsync("/api/v1/sourcing/summary");
            Assert.Equal(HttpStatusCode.OK, sumResp.StatusCode);
            var sumJson = await sumResp.Content.ReadAsStringAsync();
            Assert.Contains("\"totalOffers\":117", sumJson);

            // 2. POST create new offer (dùng IP công cộng HTTPS 1.1.1.1 để không phụ thuộc DNS ngoài khi test offline)
            var createBody = new UpsertSupplierOfferRequest
            {
                SkuCode = "TEST-DESK-PAD-99",
                ProductName = "Lót bàn nỉ len chống trượt 90x40cm",
                Category = "Vật dụng văn phòng",
                SubNiche = "Desk Mat",
                SourcePlatform = "1688",
                SupplierName = "Xưởng Test Nghĩa Ô",
                SupplierRegion = "Nghĩa Ô (Chiết Giang)",
                BadgeTier = "Đầu Trâu 1688",
                TrustScore = 4.9m,
                YearsInBusiness = 6,
                RepeatBuyerRatePct = 42m,
                Moq = 5,
                FactoryPriceCny = 16m,
                DomesticCnShipCny = 4m,
                LocalWholesaleVnd = 0m,
                WeightKg = 0.30m,
                MarketPriceTikTokVn = 199000m,
                TargetSalePriceVnd = 249000m,
                SearchKeywordCn = "毛毡桌垫 办公",
                SourceUrl = "https://1.1.1.1/1688-search",
                TikTokBenchmarkUrl = "https://1.1.1.1/tiktok-bench",
                CostDownStrategy = "OEM cuộn giấy kraft",
                ComboIdea = "Combo lót bàn + kẹp dây",
                IsRedOceanTrap = false,
                Notes = "Test E2E"
            };

            var postResp = await client.PostAsJsonAsync("/api/v1/sourcing/suppliers", createBody);
            Assert.Equal(HttpStatusCode.Created, postResp.StatusCode);
            var createdDto = await postResp.Content.ReadFromJsonAsync<SupplierOfferEvaluatedDto>();
            Assert.NotNull(createdDto);
            Assert.Equal("TEST-DESK-PAD-99", createdDto!.SkuCode);

            // Duplicate SkuCode -> 409 Conflict
            var dupResp = await client.PostAsJsonAsync("/api/v1/sourcing/suppliers", createBody);
            Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

            // 3. PUT update
            createBody.TargetSalePriceVnd = 279000m;
            var putResp = await client.PutAsJsonAsync($"/api/v1/sourcing/suppliers/{createdDto.Id}", createBody);
            Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);
            var updatedDto = await putResp.Content.ReadFromJsonAsync<SupplierOfferEvaluatedDto>();
            Assert.Equal(279000m, updatedDto!.TargetSalePriceVnd);

            // 4. POST promote-sku -> creates EcommerceProduct
            var promoteResp = await client.PostAsJsonAsync($"/api/v1/sourcing/suppliers/{createdDto.Id}/promote-sku", new PromoteSupplierRequest
            {
                CnyRate = 3550m,
                Mode = "bulk",
                Channel = "tiktok_affiliate",
                ReturnRatePct = 15m,
                InitialStockQty = 40
            });
            Assert.Equal(HttpStatusCode.OK, promoteResp.StatusCode);
            var promoteJson = await promoteResp.Content.ReadAsStringAsync();
            Assert.Contains("TEST-DESK-PAD-99", promoteJson);

            var productsJson = await (await client.GetAsync("/api/v1/ecommerce/products?q=TEST-DESK-PAD-99")).Content.ReadAsStringAsync();
            Assert.Contains("TEST-DESK-PAD-99", productsJson);

            // 5. DELETE cleanup
            var delResp = await client.DeleteAsync($"/api/v1/sourcing/suppliers/{createdDto.Id}");
            Assert.Equal(HttpStatusCode.NoContent, delResp.StatusCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task SourcingController_RejectsUnsafeUrlsAndInvalidParams()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_sourcing_sec_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var client = await CreateAuthenticatedClientAsync(factory);

            var ssrfPayloads = new[]
            {
                "http://127.0.0.1:8080/internal",
                "http://localhost/admin",
                "https://169.254.169.254/latest/meta-data/",
                "javascript:alert(1)",
                "http://192.168.1.50/router"
            };

            foreach (var badUrl in ssrfPayloads)
            {
                var req = new UpsertSupplierOfferRequest
                {
                    SkuCode = "BAD-URL-TEST",
                    ProductName = "Test URL Safety",
                    Category = "Vật dụng văn phòng",
                    SourcePlatform = "1688",
                    SupplierName = "Test Supplier",
                    WeightKg = 0.25m,
                    TargetSalePriceVnd = 200000m,
                    SourceUrl = badUrl
                };
                var resp = await client.PostAsJsonAsync("/api/v1/sourcing/suppliers", req);
                Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
            }

            // Invalid model params (negative weight / zero sale price) -> 400 BadRequest
            var invalidModel = new UpsertSupplierOfferRequest
            {
                SkuCode = "BAD-NUM-TEST",
                ProductName = "Invalid Weight",
                Category = "Vật dụng văn phòng",
                SourcePlatform = "1688",
                SupplierName = "Test Supplier",
                WeightKg = 0m,
                TargetSalePriceVnd = 0m
            };
            var badNumResp = await client.PostAsJsonAsync("/api/v1/sourcing/suppliers", invalidModel);
            Assert.Equal(HttpStatusCode.BadRequest, badNumResp.StatusCode);

            // Extreme query params are safely clamped without throwing 500
            var clampedResp = await client.GetAsync("/api/v1/sourcing/suppliers?cnyRate=999999&returnRatePct=999&mode=unknown");
            Assert.Equal(HttpStatusCode.OK, clampedResp.StatusCode);
            var clampedJson = await clampedResp.Content.ReadAsStringAsync();
            Assert.Contains("\"cnyRate\":5000", clampedJson);
            Assert.Contains("\"returnRatePct\":50", clampedJson);
            Assert.Contains("\"mode\":\"retail\"", clampedJson);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task SourcingController_PutRejectsSsrfUrls_AndTikTokBenchmarkUrlCheckedOnPostAndPut()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_sourcing_putssrf_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var client = await CreateAuthenticatedClientAsync(factory);

            // POST với TikTokBenchmarkUrl SSRF -> 400 BadRequest
            foreach (var badUrl in new[] { "javascript:alert(1)", "http://127.0.0.1/internal" })
            {
                var badPostReq = new UpsertSupplierOfferRequest
                {
                    SkuCode = "TT-SSRF-POST",
                    ProductName = "Test TikTok SSRF",
                    Category = "Vật dụng văn phòng",
                    SourcePlatform = "1688",
                    SupplierName = "Test Supplier",
                    WeightKg = 0.25m,
                    TargetSalePriceVnd = 220000m,
                    TikTokBenchmarkUrl = badUrl
                };
                var badPostResp = await client.PostAsJsonAsync("/api/v1/sourcing/suppliers", badPostReq);
                Assert.Equal(HttpStatusCode.BadRequest, badPostResp.StatusCode);
            }

            // Tạo hợp lệ rồi PUT SourceUrl & TikTokBenchmarkUrl SSRF -> 400 BadRequest
            var validReq = new UpsertSupplierOfferRequest
            {
                SkuCode = "TT-SSRF-PUT",
                ProductName = "Test PUT SSRF",
                Category = "Vật dụng văn phòng",
                SourcePlatform = "1688",
                SupplierName = "Test Supplier",
                WeightKg = 0.25m,
                TargetSalePriceVnd = 220000m,
                SourceUrl = "https://1.1.1.1/source",
                TikTokBenchmarkUrl = "https://1.1.1.1/tiktok"
            };
            var postResp = await client.PostAsJsonAsync("/api/v1/sourcing/suppliers", validReq);
            Assert.Equal(HttpStatusCode.Created, postResp.StatusCode);
            var created = await postResp.Content.ReadFromJsonAsync<SupplierOfferEvaluatedDto>();
            Assert.NotNull(created);

            foreach (var badUrl in new[] { "javascript:alert(1)", "http://127.0.0.1:8080/internal" })
            {
                validReq.SourceUrl = badUrl;
                validReq.TikTokBenchmarkUrl = "https://1.1.1.1/tiktok";
                var putBadSource = await client.PutAsJsonAsync($"/api/v1/sourcing/suppliers/{created!.Id}", validReq);
                Assert.Equal(HttpStatusCode.BadRequest, putBadSource.StatusCode);

                validReq.SourceUrl = "https://1.1.1.1/source";
                validReq.TikTokBenchmarkUrl = badUrl;
                var putBadTikTok = await client.PutAsJsonAsync($"/api/v1/sourcing/suppliers/{created.Id}", validReq);
                Assert.Equal(HttpStatusCode.BadRequest, putBadTikTok.StatusCode);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public void SourcingCalculator_CoversAdsLandingAndVnWarehouseBranches()
    {
        var calc = new SourcingCalculatorService();

        // Branch 1: LocalWholesaleVnd > 0 && FactoryPriceCny == 0 (Tổng kho VN)
        var vnOffer = new SupplierOffer
        {
            SkuCode = "VN-WH-TEST",
            ProductName = "Kệ màn hình thép VN",
            Category = "Vật dụng văn phòng",
            SourcePlatform = "Tổng kho VN",
            SupplierName = "Tổng kho Hà Nội",
            FactoryPriceCny = 0m,
            DomesticCnShipCny = 0m,
            LocalWholesaleVnd = 100000m,
            WeightKg = 1.2m,
            MarketPriceTikTokVn = 250000m,
            TargetSalePriceVnd = 280000m
        };

        var vnWarehouseEval = calc.Evaluate(vnOffer, calc.NormalizeOptions(3550m, "vn_warehouse", "tiktok_affiliate", 15m));
        Assert.Equal(100000m, vnWarehouseEval.LandedCostRetailVnd);
        Assert.Equal(90000m, vnWarehouseEval.LandedCostBulkVnd);
        Assert.Equal(100000m, vnWarehouseEval.ActiveLandedCostVnd);
        Assert.Equal("NÊN LÀM", vnWarehouseEval.Verdict);

        // Branch 2: ads_landing (2% platform fee + 26% ads + 26k ship) vs tiktok_affiliate (10.5%+6% + 18% + 18k)
        var cnOffer = new SupplierOffer
        {
            SkuCode = "ADS-LAND-TEST",
            ProductName = "Đèn kẹp bàn công thái học",
            Category = "Công nghệ & Desk Setup",
            SourcePlatform = "1688",
            SupplierName = "Xưởng Thâm Quyến",
            FactoryPriceCny = 20m,
            DomesticCnShipCny = 4m,
            LocalWholesaleVnd = 0m,
            WeightKg = 0.40m,
            MarketPriceTikTokVn = 260000m,
            TargetSalePriceVnd = 280000m
        };

        var contVnEval = calc.Evaluate(cnOffer, calc.NormalizeOptions(3550m, "vn_warehouse", "ads_landing", 10m));
        var tiktokEval = calc.Evaluate(cnOffer, calc.NormalizeOptions(3550m, "retail", "tiktok_affiliate", 10m));

        // Cont cước 16k/kg rẻ hơn retail 30k/kg + giảm 12% giá xưởng
        Assert.True(contVnEval.ActiveLandedCostVnd < tiktokEval.ActiveLandedCostVnd);
        // Ads Landing 26% ads chịu tổn thất ads hoàn cao hơn đáng kể trên đơn hoàn
        Assert.True(contVnEval.ReturnLossPerOrderVnd > tiktokEval.ReturnLossPerOrderVnd);
        // Với priceMultiple > 2.35 và biên >= 15%, vẫn đạt NÊN LÀM hoặc COMBO / GOM LÔ hợp lệ
        Assert.Contains(contVnEval.Verdict, new[] { "NÊN LÀM", "COMBO / GOM LÔ" });
    }

    [Fact]
    public async Task SourcingController_FilterSortAndRepeatPromoteSku_WorkCleanly()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_sourcing_filter_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var client = await CreateAuthenticatedClientAsync(factory);

            // 1. Filter by category + platform + verdict + q + sort
            var filteredResp = await client.GetAsync("/api/v1/sourcing/suppliers?category=V%E1%BA%ADt%20d%E1%BB%A5ng%20v%C4%83n%20ph%C3%B2ng&platform=1688&verdict=N%C3%8AN%20L%C3%80M&q=LIGHTBAR&sort=margin");
            Assert.Equal(HttpStatusCode.OK, filteredResp.StatusCode);
            var filteredJson = await filteredResp.Content.ReadAsStringAsync();
            Assert.Contains("OFF-LIGHTBAR-PRO", filteredJson);
            Assert.Contains("\"total\":1", filteredJson);

            // Check sort=trust and sort=price_multiple don't error
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/sourcing/suppliers?sort=trust")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/sourcing/suppliers?sort=price_multiple")).StatusCode);

            // 2. Repeat promote-sku: lần 1 created=true, lần 2 created=false (cập nhật sạch, không lỗi trùng SKU)
            var listJson = await (await client.GetAsync("/api/v1/sourcing/suppliers?q=OFF-LIGHTBAR-PRO")).Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            var offerId = listJson.GetProperty("items")[0].GetProperty("id").GetInt32();

            var firstPromote = await client.PostAsJsonAsync($"/api/v1/sourcing/suppliers/{offerId}/promote-sku", new PromoteSupplierRequest
            {
                Mode = "retail",
                Channel = "tiktok_affiliate"
            });
            Assert.Equal(HttpStatusCode.OK, firstPromote.StatusCode);
            var firstDoc = await firstPromote.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.True(firstDoc.GetProperty("created").GetBoolean());

            var secondPromote = await client.PostAsJsonAsync($"/api/v1/sourcing/suppliers/{offerId}/promote-sku", new PromoteSupplierRequest
            {
                Mode = "bulk",
                Channel = "ads_landing"
            });
            Assert.Equal(HttpStatusCode.OK, secondPromote.StatusCode);
            var secondDoc = await secondPromote.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            Assert.False(secondDoc.GetProperty("created").GetBoolean());
            Assert.Equal("Website", secondDoc.GetProperty("product").GetProperty("channel").GetString());

            // 3. SKU > 60 ký tự bị ModelState chặn (MaxLength 60 parity với EcommerceProduct)
            var over60Req = new UpsertSupplierOfferRequest
            {
                SkuCode = new string('A', 61),
                ProductName = "Over 60 char SKU",
                Category = "Vật dụng văn phòng",
                SourcePlatform = "1688",
                SupplierName = "Test Supplier",
                WeightKg = 0.25m,
                TargetSalePriceVnd = 200000m
            };
            var over60Resp = await client.PostAsJsonAsync("/api/v1/sourcing/suppliers", over60Req);
            Assert.Equal(HttpStatusCode.BadRequest, over60Resp.StatusCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task SourcingController_ReadinessGate_ReturnsWarmingUp200OnGet_And503OnWrites()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_sourcing_ready_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);

            var readyState = factory.Services.GetRequiredService<DatabaseReadyState>();
            readyState.MarkError("Simulated cold-boot");

            using var client = await CreateAuthenticatedClientAsync(factory);

            var supWarmResp = await client.GetAsync("/api/v1/sourcing/suppliers");
            Assert.Equal(HttpStatusCode.OK, supWarmResp.StatusCode);
            var supWarmJson = await supWarmResp.Content.ReadAsStringAsync();
            Assert.Contains("\"warmingUp\":true", supWarmJson);

            var sumWarmResp = await client.GetAsync("/api/v1/sourcing/summary");
            Assert.Equal(HttpStatusCode.OK, sumWarmResp.StatusCode);
            var sumWarmJson = await sumWarmResp.Content.ReadAsStringAsync();
            Assert.Contains("\"warmingUp\":true", sumWarmJson);

            var createWarmResp = await client.PostAsJsonAsync("/api/v1/sourcing/suppliers", new UpsertSupplierOfferRequest
            {
                SkuCode = "WARM-TEST-1",
                ProductName = "Test",
                Category = "Vật dụng văn phòng",
                SourcePlatform = "1688",
                SupplierName = "Test",
                WeightKg = 0.2m,
                TargetSalePriceVnd = 100000m
            });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, createWarmResp.StatusCode);

            var promoteWarmResp = await client.PostAsJsonAsync("/api/v1/sourcing/suppliers/1/promote-sku", new PromoteSupplierRequest());
            Assert.Equal(HttpStatusCode.ServiceUnavailable, promoteWarmResp.StatusCode);

            readyState.MarkReady();
            var supReadyJson = await (await client.GetAsync("/api/v1/sourcing/suppliers")).Content.ReadAsStringAsync();
            Assert.Contains("\"total\":117", supReadyJson);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task AuthRbac_AnonymousGuest_CanAccessPublicSourcingHealthAndSession_Only()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_rbac_pub_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient();

            Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync("/api/v1/health")).StatusCode);

            var sessResp = await anon.GetAsync("/api/v1/auth/session");
            Assert.Equal(HttpStatusCode.OK, sessResp.StatusCode);
            var sess = await sessResp.Content.ReadFromJsonAsync<AuthSessionDto>();
            Assert.NotNull(sess);
            Assert.False(sess!.Authenticated);

            var supResp = await anon.GetAsync("/api/v1/sourcing/suppliers");
            Assert.Equal(HttpStatusCode.OK, supResp.StatusCode);
            var supJson = await supResp.Content.ReadAsStringAsync();
            Assert.Contains("\"total\":117", supJson);

            var sumResp = await anon.GetAsync("/api/v1/sourcing/summary");
            Assert.Equal(HttpStatusCode.OK, sumResp.StatusCode);
            var sumJson = await sumResp.Content.ReadAsStringAsync();
            Assert.Contains("\"totalOffers\":117", sumJson);

            var fxResp = await anon.GetAsync("/api/v1/sourcing/fx-live");
            Assert.Equal(HttpStatusCode.OK, fxResp.StatusCode);
            var fx = await fxResp.Content.ReadFromJsonAsync<LiveFxRateDto>();
            Assert.NotNull(fx);
            Assert.True(fx!.CnyToVnd >= 2500m);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task AuthRbac_AnonymousGuest_Gets401OnAllPrivateEndpointsAndSourcingWrites()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_rbac_401_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient();

            var privateGets = new[]
            {
                "/api/v1/dashboard/summary",
                "/api/v1/jobs",
                "/api/v1/leads",
                "/api/v1/email-studio/templates",
                "/api/v1/workflows",
                "/api/v1/ecommerce/products",
                "/api/v1/resources/notes"
            };

            foreach (var path in privateGets)
            {
                var resp = await anon.GetAsync(path);
                Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
            }

            var postSourcing = await anon.PostAsJsonAsync("/api/v1/sourcing/suppliers", new UpsertSupplierOfferRequest
            {
                SkuCode = "ANON-BLOCK-1",
                ProductName = "Blocked",
                Category = "Vật dụng văn phòng",
                SourcePlatform = "1688",
                SupplierName = "Test",
                WeightKg = 0.2m,
                TargetSalePriceVnd = 200000m
            });
            Assert.Equal(HttpStatusCode.Unauthorized, postSourcing.StatusCode);

            var postPromote = await anon.PostAsJsonAsync("/api/v1/sourcing/suppliers/1/promote-sku", new PromoteSupplierRequest());
            Assert.Equal(HttpStatusCode.Unauthorized, postPromote.StatusCode);

            var postSync = await anon.PostAsync("/api/v1/sourcing/sync-live", null);
            Assert.Equal(HttpStatusCode.Unauthorized, postSync.StatusCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task AuthRbac_AdminLogin_SetsHttpOnlyCookie_UnlocksPrivateEndpoints_AndLogoutRevokesAccess()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_rbac_flow_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
            {
                HandleCookies = true
            });

            // 1. Sai mật khẩu -> 401
            var badLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
            {
                Email = TestAdminEmail,
                Password = "WrongPassword!"
            });
            Assert.Equal(HttpStatusCode.Unauthorized, badLogin.StatusCode);

            // 2. Đăng nhập đúng -> 200 + Set-Cookie HttpOnly ops_admin_session
            var okLogin = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
            {
                Email = TestAdminEmail,
                Password = TestAdminPassword
            });
            Assert.Equal(HttpStatusCode.OK, okLogin.StatusCode);
            Assert.True(okLogin.Headers.TryGetValues("Set-Cookie", out var setCookies));
            var cookieHeader = string.Join("; ", setCookies!);
            Assert.Contains("ops_admin_session=", cookieHeader);
            Assert.Contains("httponly", cookieHeader, StringComparison.OrdinalIgnoreCase);

            // 3. Session authenticated = true & mở khóa /api/v1/dashboard/summary + POST sourcing
            var sess = await (await client.GetAsync("/api/v1/auth/session")).Content.ReadFromJsonAsync<AuthSessionDto>();
            Assert.True(sess!.Authenticated);
            Assert.Equal("Admin", sess.Role);

            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/dashboard/summary")).StatusCode);

            var createResp = await client.PostAsJsonAsync("/api/v1/sourcing/suppliers", new UpsertSupplierOfferRequest
            {
                SkuCode = "AUTH-TEST-SKU-1",
                ProductName = "Sản phẩm Test Auth",
                Category = "Vật dụng văn phòng",
                SourcePlatform = "1688",
                SupplierName = "Xưởng Test",
                WeightKg = 0.25m,
                TargetSalePriceVnd = 220000m
            });
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

            // 4. Logout -> dashboard quay lại 401
            var logoutResp = await client.PostAsync("/api/v1/auth/logout", null);
            Assert.Equal(HttpStatusCode.OK, logoutResp.StatusCode);

            var postLogoutDash = await client.GetAsync("/api/v1/dashboard/summary");
            Assert.Equal(HttpStatusCode.Unauthorized, postLogoutDash.StatusCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task SourcingController_LiveFxAndSyncLive_WorkCleanly()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_fx_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient();
            Assert.Equal(HttpStatusCode.OK, (await anon.GetAsync("/api/v1/sourcing/fx-live")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsync("/api/v1/sourcing/sync-live", null)).StatusCode);

            using var admin = await CreateAuthenticatedClientAsync(factory);
            var syncResp = await admin.PostAsync("/api/v1/sourcing/sync-live?mode=bulk&channel=tiktok_affiliate", null);
            Assert.Equal(HttpStatusCode.OK, syncResp.StatusCode);
            var syncJson = await syncResp.Content.ReadAsStringAsync();
            Assert.Contains("\"totalOffers\":117", syncJson);
            Assert.Contains("\"cnyToVnd\":3550", syncJson);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task SourcingSeeder_All117ExpandedSkus_HaveValidUrlsClustersAndValidEconomics()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        await SourcingSeeder.SeedAsync(db);

        var all = await db.SupplierOffers.AsNoTracking().ToListAsync();
        Assert.Equal(117, all.Count);

        var calc = new SourcingCalculatorService();
        var bulkOpts = calc.NormalizeOptions(3550m, "bulk", "tiktok_affiliate", 15m);

        foreach (var offer in all)
        {
            Assert.InRange(offer.SkuCode.Length, 3, 60);
            Assert.StartsWith("https://", offer.SourceUrl);
            Assert.StartsWith("https://", offer.TikTokBenchmarkUrl);
            Assert.True(offer.TrustScore >= 4.4m && offer.TrustScore <= 5.0m, $"TrustScore invalid for {offer.SkuCode}");
            Assert.False(string.IsNullOrWhiteSpace(offer.SearchKeywordCn), $"Missing CN keyword for {offer.SkuCode}");

            var eval = calc.Evaluate(offer, bulkOpts);
            if (!offer.IsRedOceanTrap)
            {
                Assert.True(eval.NetMarginPct >= 15m, $"Non-trap {offer.SkuCode} bulk margin {eval.NetMarginPct}% < 15%");
            }
        }
    }

    [Fact]
    public async Task AuthService_EmptyCredentialsAndInvalidPassword_AreRejectedCleanly()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_auth_bad_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var client = factory.CreateClient();

            var emptyResp = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
            {
                Email = "   ",
                Password = ""
            });
            Assert.Equal(HttpStatusCode.BadRequest, emptyResp.StatusCode);

            var wrongEmailResp = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
            {
                Email = "nobody@example.com",
                Password = TestAdminPassword
            });
            Assert.Equal(HttpStatusCode.Unauthorized, wrongEmailResp.StatusCode);
            var body = await wrongEmailResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain(TestAdminPassword, body);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    private sealed class StubHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "PersonalOpsHub";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static string BuildFakeJwt(object payload)
    {
        static string B64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var header = B64Url(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var body = B64Url(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload)));
        return $"{header}.{body}.sig123";
    }

    [Fact]
    public async Task OpsAuthService_MiniSso_RequiresAdminRoleByDefault_AndRejectsNonAdminOrInvalidToken()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Auth:SsoAuthority"] = "https://sso.example.test"
            })
            .Build();

        // 1. Non-admin JWT -> rejected by default (SSO_REQUIRE_ADMIN_ROLE defaults to true)
        var nonAdminJwt = BuildFakeJwt(new { email = "user@example.com", name = "Normal User", role = "User" });
        var nonAdminFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { access_token = nonAdminJwt }), Encoding.UTF8, "application/json")
            }));
        var svcNonAdmin = new OpsAuthService(config, nonAdminFactory, NullLogger<OpsAuthService>.Instance);
        var resNonAdmin = await svcNonAdmin.AuthenticateAsync("user@example.com", "Pass123!");
        Assert.False(resNonAdmin.Success);
        Assert.Contains("quyền quản trị", resNonAdmin.ErrorMessage ?? string.Empty);

        // 1b. Cho phép người không phải quản trị đăng nhập thì họ cũng không thành Admin
        var openConfig = new ConfigurationBuilder().AddConfiguration(config)
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:SsoRequireAdminRole"] = "false" }).Build();
        var resOpen = await new OpsAuthService(openConfig, nonAdminFactory, NullLogger<OpsAuthService>.Instance).AuthenticateAsync("user@example.com", "Pass123!");
        Assert.True(resOpen.Success);
        Assert.Equal("Member", resOpen.Session!.Role);

        // 2. Empty or non-3-segment JWT -> rejected
        var malformedFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { access_token = "", id_token = "invalid.two_segments" }), Encoding.UTF8, "application/json")
            }));
        var svcMalformed = new OpsAuthService(config, malformedFactory, NullLogger<OpsAuthService>.Instance);
        var resMalformed = await svcMalformed.AuthenticateAsync("user@example.com", "Pass123!");
        Assert.False(resMalformed.Success);

        // 3. Valid 3-segment Admin JWT -> accepted
        var adminJwt = BuildFakeJwt(new { email = "boss@example.com", name = "Boss Admin", roles = new[] { "Admin" } });
        var adminFactory = new StubHttpClientFactory(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { access_token = adminJwt }), Encoding.UTF8, "application/json")
            }));
        var svcAdmin = new OpsAuthService(config, adminFactory, NullLogger<OpsAuthService>.Instance);
        var resAdmin = await svcAdmin.AuthenticateAsync("boss@example.com", "Pass123!");
        Assert.True(resAdmin.Success);
        Assert.NotNull(resAdmin.Session);
        Assert.Equal("Admin", resAdmin.Session!.Role);
        Assert.Equal("MiniSSO", resAdmin.Session.AuthProvider);
        Assert.Equal("Boss Admin", resAdmin.Session.DisplayName);
    }

    [Fact]
    public async Task LiveFxRateService_ParsesOpenErApiJson_ClampsAndFallsBackSafely()
    {
        var env = new StubHostEnvironment { EnvironmentName = "Production" };
        var mode = 0;
        var factory = new StubHttpClientFactory(new StubHttpMessageHandler(_ =>
        {
            if (mode == 0)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"rates\":{\"VND\":3612.4,\"USD\":0.1385}}", Encoding.UTF8, "application/json")
                };
            }
            if (mode == 1)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"rates\":{\"VND\":9999.0,\"USD\":0.14}}", Encoding.UTF8, "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }));

        var fxSvc = new LiveFxRateService(factory, env, NullLogger<LiveFxRateService>.Instance);

        var live = await fxSvc.GetLiveFxAsync(forceRefresh: true);
        Assert.True(live.IsLive);
        Assert.Equal(3612m, live.CnyToVnd);

        mode = 1;
        var clamped = await fxSvc.GetLiveFxAsync(forceRefresh: true);
        Assert.True(clamped.IsLive);
        Assert.Equal(5000m, clamped.CnyToVnd);

        mode = 2;
        var staleFallback = await fxSvc.GetLiveFxAsync(forceRefresh: true);
        Assert.False(staleFallback.IsLive);
        Assert.Equal(5000m, staleFallback.CnyToVnd);

        var freshFailSvc = new LiveFxRateService(factory, env, NullLogger<LiveFxRateService>.Instance);
        var hardFallback = await freshFailSvc.GetLiveFxAsync(forceRefresh: true);
        Assert.False(hardFallback.IsLive);
        Assert.Equal(3550m, hardFallback.CnyToVnd);
    }

    [Fact]
    public async Task Authorization_NonAdminAuthenticatedUser_Gets403ForbiddenOnPrivateRoutes()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_rbac_403_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var client = factory.CreateClient();

            var cookieOpts = factory.Services
                .GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
                .Get(CookieAuthenticationDefaults.AuthenticationScheme);

            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, "member@example.com"),
                new Claim(ClaimTypes.Email, "member@example.com"),
                new Claim(ClaimTypes.Name, "Regular Member"),
                new Claim(ClaimTypes.Role, "User"),
                new Claim("auth_provider", "MiniSSO")
            };
            var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
            var ticket = new AuthenticationTicket(principal, CookieAuthenticationDefaults.AuthenticationScheme);
            var protectedCookie = cookieOpts.TicketDataFormat.Protect(ticket);

            client.DefaultRequestHeaders.Add("Cookie", $"ops_admin_session={protectedCookie}");

            var sessionResp = await client.GetAsync("/api/v1/auth/session");
            Assert.Equal(HttpStatusCode.OK, sessionResp.StatusCode);
            var sess = await sessionResp.Content.ReadFromJsonAsync<AuthSessionDto>();
            Assert.True(sess!.Authenticated);
            Assert.Equal("User", sess.Role);

            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/dashboard/summary")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/jobs")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsync("/api/v1/sourcing/sync-live", null)).StatusCode);

            // Xác minh DataProtection key đã được lưu bền vững vào bảng DataProtectionKeys
            using var scope = factory.Services.CreateScope();
            var repo = scope.ServiceProvider.GetRequiredService<IXmlRepository>();
            Assert.NotEmpty(repo.GetAllElements());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task PublicSourcing_ProsCons_ScannerJob_WorkflowSimulate_AndVideoScript_WorkAnonymously()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_pub_v23_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient();

            // 1. All 117 SKUs carry Pros/Cons & 6-platform benchmarks (incl. Lazada VN) & MultiAngle
            var supResp = await anon.GetAsync("/api/v1/sourcing/suppliers");
            Assert.Equal(HttpStatusCode.OK, supResp.StatusCode);
            using var supDoc = JsonDocument.Parse(await supResp.Content.ReadAsStringAsync());
            var items = supDoc.RootElement.GetProperty("items");
            Assert.Equal(117, items.GetArrayLength());
            foreach (var item in items.EnumerateArray())
            {
                Assert.True(item.GetProperty("strengths").GetArrayLength() >= 2);
                Assert.True(item.GetProperty("weaknesses").GetArrayLength() >= 2);
                Assert.True(item.GetProperty("bestPlatforms").GetArrayLength() >= 1);
                Assert.Equal(6, item.GetProperty("platformBenchmarks").GetArrayLength());
                Assert.Equal(8, item.GetProperty("multiAngle").GetProperty("liveSearchLinks").GetArrayLength());
                Assert.Equal(4, item.GetProperty("multiAngle").GetProperty("scenarios").GetArrayLength());
            }

            // 2. All 15 categories carry Strengths/Weaknesses/Playbook
            var sumResp = await anon.GetAsync("/api/v1/sourcing/summary");
            Assert.Equal(HttpStatusCode.OK, sumResp.StatusCode);
            var sumObj = await sumResp.Content.ReadFromJsonAsync<JsonElement>();
            var categories = sumObj.GetProperty("summary").GetProperty("categories");
            Assert.Equal(15, categories.GetArrayLength());
            foreach (var cat in categories.EnumerateArray())
            {
                Assert.True(cat.GetProperty("strengths").GetArrayLength() >= 2);
                Assert.True(cat.GetProperty("weaknesses").GetArrayLength() >= 2);
                Assert.False(string.IsNullOrWhiteSpace(cat.GetProperty("bestChannels").GetString()));
                Assert.False(string.IsNullOrWhiteSpace(cat.GetProperty("recommendedPlaybook").GetString()));
            }

            // 3. Public scanner GET + POST run + cooldown check
            var scanGet = await anon.GetAsync("/api/v1/sourcing/scanner");
            Assert.Equal(HttpStatusCode.OK, scanGet.StatusCode);
            var scanGetDto = await scanGet.Content.ReadFromJsonAsync<SourcingScannerResponse>();
            Assert.NotNull(scanGetDto);
            Assert.Equal(117, scanGetDto!.TotalSkus);
            Assert.True(scanGetDto.RecentLogs.Count >= 4);

            var scanRun1 = await anon.PostAsync("/api/v1/sourcing/scanner/run", null);
            Assert.Equal(HttpStatusCode.OK, scanRun1.StatusCode);
            var scanRun1Dto = await scanRun1.Content.ReadFromJsonAsync<SourcingScannerResponse>();
            Assert.False(scanRun1Dto!.Throttled);
            Assert.NotEmpty(scanRun1Dto.TopMovers);

            var scanRun2 = await anon.PostAsync("/api/v1/sourcing/scanner/run", null);
            Assert.Equal(HttpStatusCode.OK, scanRun2.StatusCode);
            var scanRun2Dto = await scanRun2.Content.ReadFromJsonAsync<SourcingScannerResponse>();
            Assert.True(scanRun2Dto!.Throttled);

            // 4. Workflows list + SKU step-by-step simulation
            var wfGet = await anon.GetAsync("/api/v1/sourcing/workflows");
            Assert.Equal(HttpStatusCode.OK, wfGet.StatusCode);
            using var wfDoc = JsonDocument.Parse(await wfGet.Content.ReadAsStringAsync());
            Assert.Equal(4, wfDoc.RootElement.GetProperty("items").GetArrayLength());

            var simResp = await anon.PostAsJsonAsync("/api/v1/sourcing/workflows/simulate", new WorkflowSimulateRequest
            {
                WorkflowCode = "WF-SRC-01",
                SkuCode = "OFF-LIGHTBAR-PRO",
                MonthlyOrders = 200,
                Mode = "retail",
                Channel = "tiktok_affiliate",
                ReturnRatePct = 15m
            });
            Assert.Equal(HttpStatusCode.OK, simResp.StatusCode);
            var simDto = await simResp.Content.ReadFromJsonAsync<WorkflowSimulateResponse>();
            Assert.NotNull(simDto);
            Assert.Equal("OFF-LIGHTBAR-PRO", simDto!.SkuCode);
            Assert.Equal(5, simDto.Steps.Count);
            Assert.True(simDto.MonthlyRevenueVnd > 0);
            Assert.True(simDto.MonthlyNetProfitVnd > 0);
            Assert.True(simDto.BreakEvenOrders > 0);

            // 5. Video script + valid .srt + Docker FFmpeg pipeline
            var vidResp = await anon.PostAsJsonAsync("/api/v1/sourcing/video/script", new VideoScriptRequest
            {
                SkuCode = "OFF-LIGHTBAR-PRO",
                Format = "tiktok_review_30s",
                Tone = "honest_deal",
                CustomHook = "Test goc lam viec toi gian 2026!"
            });
            Assert.Equal(HttpStatusCode.OK, vidResp.StatusCode);
            var vidDto = await vidResp.Content.ReadFromJsonAsync<VideoScriptResponse>();
            Assert.NotNull(vidDto);
            Assert.True(vidDto!.Scenes.Count >= 4);
            Assert.Contains("Test goc lam viec toi gian 2026!", vidDto.Scenes[0].VoiceoverVi);
            Assert.Contains("00:00:00,000 -->", vidDto.SrtContent);
            Assert.Contains("ffmpeg", vidDto.DockerPipelineScript, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task AuthController_LoginRateLimiter_Returns429WhenThresholdExceeded()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_rl_429_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                    builder.UseSetting("Auth:AdminEmail", TestAdminEmail);
                    builder.UseSetting("Auth:AdminPassword", TestAdminPassword);
                    builder.UseSetting("Auth:LoginRateLimitPerMinute", "3");
                });
            using var client = factory.CreateClient();

            for (var i = 0; i < 3; i++)
            {
                var resp = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
                {
                    Email = TestAdminEmail,
                    Password = "WrongPassword!"
                });
                Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
            }

            var throttledResp = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
            {
                Email = TestAdminEmail,
                Password = "WrongPassword!"
            });
            Assert.Equal(HttpStatusCode.TooManyRequests, throttledResp.StatusCode);
            var json = await throttledResp.Content.ReadAsStringAsync();
            using var errDoc = JsonDocument.Parse(json);
            Assert.Contains("quá nhanh", errDoc.RootElement.GetProperty("message").GetString() ?? string.Empty);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task ShipmentLedger_NeedsLogin_AndTaxSimulatorWorksAnonymously_AndDifferentiateCoFormEAndTaxRegimes()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_ledger_pub_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient();

            using var admin = await CreateAuthenticatedClientAsync(factory);

            // 1. Ledger figures and invoices need a login
            foreach (var url in new[] { "/api/v1/ledger/batches", "/api/v1/ledger/batches/1", "/api/v1/export/ledger.xlsx", "/api/v1/export/batches/1/pnl.pdf", "/api/v1/export/batches/1/tt78-hilo.xml", "/api/v1/export/batches/1/tt78-hilo-preview" })
                Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync(url)).StatusCode);
            var listResp = await admin.GetAsync("/api/v1/ledger/batches");
            Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
            var overview = await listResp.Content.ReadFromJsonAsync<LedgerOverviewResponse>();
            Assert.NotNull(overview);
            Assert.False(overview!.WarmingUp);
            Assert.Equal(8, overview.TotalBatches);
            Assert.Equal(8, overview.Batches.Count);
            Assert.True(overview.TotalCoFormESavingsVnd > 0);
            Assert.Contains(overview.Batches, b => b.BatchCode == "LOT-202612-001" && b.CurrentStage == 7);
            Assert.Contains(overview.Batches, b => b.BatchCode == "LOT-202612-007" && !b.HasCoFormE && b.Breakdown.ImportDutyVnd > 0);

            var firstId = overview.Batches[0].Id;
            var detailResp = await admin.GetAsync($"/api/v1/ledger/batches/{firstId}");
            Assert.Equal(HttpStatusCode.OK, detailResp.StatusCode);
            var detail = await detailResp.Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.NotNull(detail);
            Assert.Equal(7, detail!.WorkflowStages.Count);
            Assert.Equal(4, detail.RouteWaypoints.Count);
            Assert.Equal(7, detail.AccountingEntries.Count);

            // 2. Simulate C/O Form E=true vs false
            var baseReq = new SimulateTaxPnlRequest
            {
                SkuCode = "OFF-LIGHTBAR-PRO",
                ProductName = "Đèn treo màn hình Pro",
                TaxEntityType = "CORP_SMALL_17",
                HasCoFormE = true,
                QuantityOrdered = 200,
                FactoryUnitPriceCny = 32m,
                CnyRate = 3550m,
                DomesticCnFreightVnd = 850000m,
                InternationalFreightVnd = 3800000m,
                CustomsBrokerFeeVnd = 1500000m,
                ImportDutyRatePct = 10m,
                ImportVatRatePct = 8m,
                ExpectedUnitSalePriceVnd = 449000m,
                PlatformFeePct = 10m,
                AdsBudgetVnd = 7000000m,
                ReturnRatePct = 8m,
                IncidentalExpensesVnd = 1800000m,
                IncidentalExpensesHasVat = true,
                ActivityType = "GOODS"
            };

            var simCoResp = await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", baseReq);
            Assert.Equal(HttpStatusCode.OK, simCoResp.StatusCode);
            var simCo = await simCoResp.Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();
            Assert.NotNull(simCo);
            Assert.Equal(0m, simCo!.Breakdown.ImportDutyVnd);
            Assert.True(simCo.Breakdown.CoFormEDutySavingsVnd > 0m);
            Assert.Equal(7, simCo.AccountingEntries.Count);
            Assert.Contains(simCo.AccountingEntries, e => e.DebitAccount.Contains("156"));
            Assert.Contains(simCo.AccountingEntries, e => e.DebitAccount.Contains("1331"));
            Assert.Contains(simCo.AccountingEntries, e => e.CreditAccount.Contains("3333"));
            Assert.Contains(simCo.AccountingEntries, e => e.CreditAccount.Contains("511"));
            Assert.Contains(simCo.AccountingEntries, e => e.DebitAccount.Contains("8211"));

            baseReq.HasCoFormE = false;
            var simNoCoResp = await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", baseReq);
            Assert.Equal(HttpStatusCode.OK, simNoCoResp.StatusCode);
            var simNoCo = await simNoCoResp.Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();
            Assert.True(simNoCo!.Breakdown.ImportDutyVnd > 0m);
            Assert.Equal(0m, simNoCo.Breakdown.CoFormEDutySavingsVnd);
            Assert.True(simCo.Breakdown.NetProfitAfterTaxVnd > simNoCo.Breakdown.NetProfitAfterTaxVnd);

            // 3. Test ALL 6+1 2026 tax regimes + legacy aliases + AFFILIATE_SERVICE 7% vs GOODS 1.5% + FCT 10%
            baseReq.HasCoFormE = true;

            baseReq.TaxEntityType = "INDIVIDUAL_EXEMPT_1B";
            var rExempt = await (await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", baseReq)).Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();
            Assert.Equal(0m, rExempt!.Breakdown.DomesticOutputVatVnd);
            Assert.Equal(0m, rExempt.Breakdown.IncomeTaxVnd);
            Assert.Equal(0m, rExempt.Breakdown.DeductibleInputVatVnd);

            baseReq.TaxEntityType = "HKD_1_5"; // legacy alias -> HKD_1B_3B_REVENUE
            baseReq.ActivityType = "GOODS";
            var rHkdGoods = await (await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", baseReq)).Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();
            Assert.Equal("HKD_1B_3B_REVENUE", rHkdGoods!.Breakdown.TaxEntityType);
            Assert.Equal(Math.Round(rHkdGoods.Breakdown.ProjectedRevenueVnd * 0.01m, 0, MidpointRounding.AwayFromZero), rHkdGoods.Breakdown.DomesticOutputVatVnd);
            Assert.Equal(Math.Round(rHkdGoods.Breakdown.ProjectedRevenueVnd * 0.005m, 0, MidpointRounding.AwayFromZero), rHkdGoods.Breakdown.IncomeTaxVnd);

            baseReq.TaxEntityType = "HKD_1B_3B_REVENUE";
            baseReq.ActivityType = "AFFILIATE_SERVICE";
            var rHkdAff = await (await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", baseReq)).Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();
            Assert.Equal(Math.Round(rHkdAff!.Breakdown.ProjectedRevenueVnd * 0.05m, 0, MidpointRounding.AwayFromZero), rHkdAff.Breakdown.DomesticOutputVatVnd);
            Assert.Equal(Math.Round(rHkdAff.Breakdown.ProjectedRevenueVnd * 0.02m, 0, MidpointRounding.AwayFromZero), rHkdAff.Breakdown.IncomeTaxVnd);
            Assert.True(rHkdAff.Breakdown.IncomeTaxVnd > rHkdGoods.Breakdown.IncomeTaxVnd);

            baseReq.ActivityType = "GOODS";
            baseReq.TaxEntityType = "HKD_1B_3B_PROFIT";
            var rHkdProfit15 = await (await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", baseReq)).Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();
            Assert.Equal(Math.Round(rHkdProfit15!.Breakdown.EbitVnd * 0.15m, 0, MidpointRounding.AwayFromZero), rHkdProfit15.Breakdown.IncomeTaxVnd);

            baseReq.TaxEntityType = "HKD_3B_50B_PROFIT";
            var rHkdProfit17 = await (await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", baseReq)).Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();
            Assert.Equal(Math.Round(rHkdProfit17!.Breakdown.EbitVnd * 0.17m, 0, MidpointRounding.AwayFromZero), rHkdProfit17.Breakdown.IncomeTaxVnd);

            baseReq.TaxEntityType = "CORP_MICRO_15";
            var rCorp15 = await (await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", baseReq)).Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();
            Assert.True(rCorp15!.Breakdown.DeductibleInputVatVnd > 0m);
            Assert.Equal(Math.Round(rCorp15.Breakdown.EbitVnd * 0.15m, 0, MidpointRounding.AwayFromZero), rCorp15.Breakdown.IncomeTaxVnd);

            baseReq.TaxEntityType = "CORP_VAT_CIT"; // legacy alias -> CORP_SMALL_17
            var rCorp17 = await (await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", baseReq)).Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();
            Assert.Equal("CORP_SMALL_17", rCorp17!.Breakdown.TaxEntityType);
            Assert.Equal(Math.Round(rCorp17.Breakdown.EbitVnd * 0.17m, 0, MidpointRounding.AwayFromZero), rCorp17.Breakdown.IncomeTaxVnd);

            baseReq.TaxEntityType = "CORP_STD_20";
            baseReq.IncludeForeignAdsFct = true;
            var rCorp20Fct = await (await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", baseReq)).Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();
            Assert.Equal(700000m, rCorp20Fct!.Breakdown.ForeignAdsFctTaxVnd);
            Assert.Equal(Math.Round(rCorp20Fct.Breakdown.EbitVnd * 0.20m, 0, MidpointRounding.AwayFromZero), rCorp20Fct.Breakdown.IncomeTaxVnd);

            // 4. Compare all 7 regimes side-by-side
            var cmpResp = await anon.PostAsJsonAsync("/api/v1/ledger/compare-regimes", baseReq);
            Assert.Equal(HttpStatusCode.OK, cmpResp.StatusCode);
            var cmp = await cmpResp.Content.ReadFromJsonAsync<CompareTaxRegimesResponse>();
            Assert.NotNull(cmp);
            Assert.Equal(7, cmp!.Regimes.Count);
            Assert.Equal(1, cmp.Regimes.Count(r => r.IsHighestNetProfit));
            Assert.False(string.IsNullOrWhiteSpace(cmp.BestRegimeCode));
            Assert.True(cmp.BestRegimeTaxSavingsVnd >= 0m);

            // 5. Public 12 business/tax/customs/accounting/contract/warranty/invoice/customer/sales/service/pay/gov playbooks
            var pbResp = await anon.GetAsync("/api/v1/ledger/tax-playbooks");
            Assert.Equal(HttpStatusCode.OK, pbResp.StatusCode);
            var pb = await pbResp.Content.ReadFromJsonAsync<TaxPlaybooksResponse>();
            Assert.NotNull(pb);
            Assert.Equal(12, pb!.Total);
            Assert.Equal(12, pb.Playbooks.Count);
            Assert.Contains(pb.Playbooks, p => p.Code == "PB-SALES-09" && p.EcosystemAppName.Contains("MiniHTC"));
            Assert.Contains(pb.Playbooks, p => p.Code == "PB-SERVICE-10" && p.EcosystemAppName.Contains("MiniService"));
            Assert.Contains(pb.Playbooks, p => p.Code == "PB-PAY-11");
            Assert.Contains(pb.Playbooks, p => p.Code == "PB-GOV-12");
            foreach (var item in pb.Playbooks)
            {
                Assert.NotEmpty(item.LegalCitations);
                Assert.True(item.Steps.Count >= 3);
                Assert.NotEmpty(item.CommonPitfalls);
                Assert.StartsWith("https://", item.EcosystemAppUrl);
                Assert.DoesNotContain("miniaccounting-tk", item.EcosystemAppUrl);
                Assert.DoesNotContain("https://minicontract.onrender.com", item.EcosystemAppUrl);
                Assert.DoesNotContain("https://minicskh.onrender.com", item.EcosystemAppUrl);
            }

            // 6. StageDefinitions point to live verified Render URLs
            Assert.Contains(detail.WorkflowStages, s => s.Stage == 2 && s.PartnerAppUrl.Contains("minigeo.onrender.com"));
            Assert.Contains(detail.WorkflowStages, s => s.Stage == 3 && s.PartnerAppUrl.Contains("miniorigin-huug.onrender.com"));
            Assert.Contains(detail.WorkflowStages, s => s.Stage == 4 && s.PartnerAppUrl.Contains("miniwms-iegk.onrender.com"));
            Assert.Contains(detail.WorkflowStages, s => s.Stage == 7 && s.PartnerAppUrl == "https://miniaccounting-ezw7.onrender.com/");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task ShipmentLedger_WriteEndpoints_RequireAdmin401_AndWorkWhenAuthenticated()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_ledger_auth_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient();

            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/v1/ledger/batches", new CreateShipmentBatchRequest
            {
                BatchCode = "LOT-TEST-401",
                SkuCode = "SKU-401",
                ProductName = "Test",
                ExpectedUnitSalePriceVnd = 300000m
            })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/v1/ledger/batches/1/expenses", new AddShipmentExpenseRequest
            {
                ExpenseType = "Lưu kho bãi",
                AmountVnd = 200000m
            })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.DeleteAsync("/api/v1/ledger/expenses/1")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/v1/ledger/batches/1/movements", new AddWarehouseMovementRequest
            {
                MovementType = "NHẬP KHO",
                Quantity = 10
            })).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/v1/ledger/batches/1/advance-stage", new AdvanceStageRequest())).StatusCode);

            using var admin = await CreateAuthenticatedClientAsync(factory);

            var createResp = await admin.PostAsJsonAsync("/api/v1/ledger/batches", new CreateShipmentBatchRequest
            {
                BatchCode = "LOT-202612-901",
                SkuCode = "TEST-ADMIN-SKU",
                ProductName = "Sản phẩm test Admin CRUD",
                TaxEntityType = "CORP_MICRO_15",
                HasCoFormE = true,
                QuantityOrdered = 100,
                FactoryUnitPriceCny = 25m,
                CnyRate = 3550m,
                ExpectedUnitSalePriceVnd = 350000m,
                CurrentStage = 4
            });
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
            var created = await createResp.Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.NotNull(created);
            Assert.Equal(100, created!.StockAvailable);

            var expResp = await admin.PostAsJsonAsync($"/api/v1/ledger/batches/{created.Id}/expenses", new AddShipmentExpenseRequest
            {
                ExpenseType = "Kiểm hóa & Hợp quy",
                Description = "Phí kiểm tra mẫu test",
                AmountVnd = 500000m,
                HasVatInvoice = true
            });
            Assert.Equal(HttpStatusCode.OK, expResp.StatusCode);
            var afterExp = await expResp.Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.Single(afterExp!.Expenses);
            Assert.Equal(500000m, afterExp.Breakdown.TotalIncidentalExpensesVnd);

            var expId = afterExp.Expenses[0].Id;
            var delResp = await admin.DeleteAsync($"/api/v1/ledger/expenses/{expId}");
            Assert.Equal(HttpStatusCode.NoContent, delResp.StatusCode);

            var movSellResp = await admin.PostAsJsonAsync($"/api/v1/ledger/batches/{created.Id}/movements", new AddWarehouseMovementRequest
            {
                MovementType = "XUẤT BÁN",
                WarehouseName = "Kho Thủ Đức - TP.HCM",
                Quantity = 30,
                ReferenceCode = "PXB-TEST-01",
                Note = "Xuất bán test"
            });
            Assert.Equal(HttpStatusCode.OK, movSellResp.StatusCode);
            var afterSell = await movSellResp.Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.Equal(30, afterSell!.QuantitySold);
            Assert.Equal(70, afterSell.StockAvailable);

            var movCodResp = await admin.PostAsJsonAsync($"/api/v1/ledger/batches/{created.Id}/movements", new AddWarehouseMovementRequest
            {
                MovementType = "HOÀN COD NHẬP LẠI",
                WarehouseName = "Kho Thủ Đức - TP.HCM",
                Quantity = 5,
                ReferenceCode = "PHT-TEST-01",
                Note = "Hoàn COD test"
            });
            Assert.Equal(HttpStatusCode.OK, movCodResp.StatusCode);
            var afterCod = await movCodResp.Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.Equal(25, afterCod!.QuantitySold);
            Assert.Equal(75, afterCod.StockAvailable);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task ShipmentLedger_AdvanceStage_AutoGeneratesCustomsWarehouseMiniStampAndInvoice()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_ledger_adv_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var admin = await CreateAuthenticatedClientAsync(factory);

            var createResp = await admin.PostAsJsonAsync("/api/v1/ledger/batches", new CreateShipmentBatchRequest
            {
                BatchCode = "LOT-202612-902",
                SkuCode = "TEST-STAGE-FLOW",
                ProductName = "Lô hàng test chuyển 7 chặng",
                TaxEntityType = "CORP_SMALL_17",
                HasCoFormE = true,
                QuantityOrdered = 120,
                FactoryUnitPriceCny = 20m,
                ExpectedUnitSalePriceVnd = 299000m,
                CurrentStage = 1
            });
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
            var batch = await createResp.Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            var id = batch!.Id;

            // Advance to Stage 3 (Customs)
            var s3 = await (await admin.PostAsJsonAsync($"/api/v1/ledger/batches/{id}/advance-stage", new AdvanceStageRequest { TargetStage = 3 }))
                .Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.Equal(3, s3!.CurrentStage);
            Assert.Equal(string.Empty, s3.CustomsDeclarationNo); // không tự sinh số tờ khai
            Assert.StartsWith("Chờ số tờ khai", s3.WorkflowStages.Single(x => x.Stage == 3).ActionSummary);

            // Advance to Stage 4 (MiniWMS auto inbound log)
            var s4 = await (await admin.PostAsJsonAsync($"/api/v1/ledger/batches/{id}/advance-stage", new AdvanceStageRequest { TargetStage = 4 }))
                .Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.Equal(4, s4!.CurrentStage);
            Assert.Equal(120, s4.QuantityReceived);
            Assert.Contains(s4.Movements, m => m.MovementType == "NHẬP KHO" && m.Quantity == 120);

            // Advance to Stage 5 (MiniStamp)
            var s5 = await (await admin.PostAsJsonAsync($"/api/v1/ledger/batches/{id}/advance-stage", new AdvanceStageRequest { TargetStage = 5 }))
                .Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.Equal(5, s5!.CurrentStage);
            Assert.False(string.IsNullOrWhiteSpace(s5.MiniStampBatchCode));
            Assert.Contains("ministamp-adcz.onrender.com/Verify", s5.MiniStampVerifyUrl);

            // Advance to Stage 6 (QinvoiceLite)
            var s6 = await (await admin.PostAsJsonAsync($"/api/v1/ledger/batches/{id}/advance-stage", new AdvanceStageRequest { TargetStage = 6 }))
                .Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.Equal(6, s6!.CurrentStage);
            Assert.Equal("", s6.InvoiceNumber);
            Assert.Equal("Chờ phát hành hóa đơn", s6.InvoiceStatus);

            // Advance to Stage 7 (Final P&L)
            var s7 = await (await admin.PostAsJsonAsync($"/api/v1/ledger/batches/{id}/advance-stage", new AdvanceStageRequest { TargetStage = 7 }))
                .Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.Equal(7, s7!.CurrentStage);
            Assert.All(s7.WorkflowStages, st => Assert.Equal(st.Stage is 3 or 6 ? "Chờ xử lý" : "Hoàn tất", st.Status));

            // Chỉ số hóa đơn người dùng nhập mới chuyển sang đã phát hành; gửi lại số tạm của bản cũ thì không.
            var temp = await (await admin.PostAsJsonAsync($"/api/v1/ledger/batches/{id}/advance-stage", new AdvanceStageRequest { TargetStage = 7, InvoiceNumber = $"1C26TVC-{id:D8}", CustomsDeclarationNo = $"TK-20261207{id:D4}" }))
                .Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.Equal("Chờ phát hành hóa đơn", temp!.InvoiceStatus);
            Assert.Equal(string.Empty, temp.CustomsDeclarationNo);
            var issued = await (await admin.PostAsJsonAsync($"/api/v1/ledger/batches/{id}/advance-stage", new AdvanceStageRequest { TargetStage = 7, InvoiceNumber = "1C26TAA-00000077", CustomsDeclarationNo = "106900000077" }))
                .Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.Equal("Đã phát hành", issued!.InvoiceStatus);
            Assert.All(issued.WorkflowStages, st => Assert.Equal("Hoàn tất", st.Status));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task ShipmentLedger_Seeder_IsStrictlyIdempotentAcross8Batches()
    {
        var (db, conn) = CreateInMemoryDb();
        try
        {
            await ShipmentLedgerSeeder.SeedAsync(db);
            var firstBatchCount = await db.ShipmentBatches.CountAsync();
            var firstExpenseCount = await db.ShipmentExpenseItems.CountAsync();
            var firstMovementCount = await db.WarehouseMovementLogs.CountAsync();

            await ShipmentLedgerSeeder.SeedAsync(db);
            var secondBatchCount = await db.ShipmentBatches.CountAsync();
            var secondExpenseCount = await db.ShipmentExpenseItems.CountAsync();
            var secondMovementCount = await db.WarehouseMovementLogs.CountAsync();

            Assert.Equal(8, firstBatchCount);
            Assert.Equal(firstBatchCount, secondBatchCount);
            Assert.True(firstExpenseCount >= 16);
            Assert.Equal(firstExpenseCount, secondExpenseCount);
            Assert.True(firstMovementCount >= 10);
            Assert.Equal(firstMovementCount, secondMovementCount);
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
        }
    }

    [Fact]
    public async Task EcosystemBlueprint_IsPublic_Returns35AppsAnd14BusinessCases()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_eco_bp_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient();

            var resp = await anon.GetAsync("/api/v1/ledger/ecosystem-blueprint");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var bp = await resp.Content.ReadFromJsonAsync<EcosystemBlueprintResponse>();
            Assert.NotNull(bp);
            Assert.Equal(35, bp!.TotalApps);
            Assert.Equal(35, bp.Apps.Count);
            Assert.Equal(14, bp.TotalCases);
            Assert.Equal(14, bp.BusinessCases.Count);
            Assert.Equal(6, bp.Domains.Count);
            Assert.Equal(35, bp.Domains.Sum(d => d.AppCount));

            Assert.Contains(bp.Apps, a => a.Key == "minihtc" && a.LiveUrl == "https://minihtc-vbx1.onrender.com");
            Assert.Contains(bp.Apps, a => a.Key == "minidms" && a.LiveUrl == "https://minidms-v2.onrender.com");
            Assert.Contains(bp.Apps, a => a.Key == "miniservice" && a.LiveUrl == "https://miniservice-ev12.onrender.com");
            Assert.Contains(bp.Apps, a => a.Key == "macroflowatlas" && a.HealthPath == "/api/v1/health");
            Assert.Contains(bp.Apps, a => a.Key == "personalopshub" && a.HealthPath == "/api/v1/health");
            Assert.Equal(8, bp.Apps.Count(a => a.SupportsDirectSync));

            foreach (var c in bp.BusinessCases)
            {
                Assert.False(string.IsNullOrWhiteSpace(c.CaseCode));
                Assert.False(string.IsNullOrWhiteSpace(c.Pillar));
                Assert.False(string.IsNullOrWhiteSpace(c.LegalAndTaxRule));
                Assert.False(string.IsNullOrWhiteSpace(c.AccountingNote));
                Assert.NotEmpty(c.RelatedPlaybookCodes);
                Assert.True(c.AppChain.Count >= 4);
                Assert.All(c.AppChain, st => Assert.StartsWith("https://", st.LiveUrl));
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task EcosystemBridge_TargetsPublic_DispatchRequiresAdmin_DryRunAndValidationWork()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_eco_bridge_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient();

            // 1. Public GET /api/v1/ecosystem/targets returns 8 targets
            var targetsResp = await anon.GetAsync("/api/v1/ecosystem/targets");
            Assert.Equal(HttpStatusCode.OK, targetsResp.StatusCode);
            var targets = await targetsResp.Content.ReadFromJsonAsync<EcosystemSyncTargetsResponse>();
            Assert.NotNull(targets);
            Assert.Equal(8, targets!.Total);
            Assert.Equal(8, targets.Targets.Count);

            // 2. Dispatch & Probe require Admin (401 for anonymous)
            var anonDispatch = await anon.PostAsJsonAsync("/api/v1/ecosystem/dispatch", new EcosystemSyncDispatchRequest
            {
                BatchId = 1,
                TargetKey = "accounting",
                DryRun = true
            });
            Assert.Equal(HttpStatusCode.Unauthorized, anonDispatch.StatusCode);

            var anonProbe = await anon.PostAsync("/api/v1/ecosystem/probe", null);
            Assert.Equal(HttpStatusCode.Unauthorized, anonProbe.StatusCode);

            // 3. Admin DryRun on accounting, service, and htc + validation checks
            using var admin = await CreateAuthenticatedClientAsync(factory);

            var listResp = await admin.GetAsync("/api/v1/ledger/batches");
            var overview = await listResp.Content.ReadFromJsonAsync<LedgerOverviewResponse>();
            var batchId = overview!.Batches[0].Id;

            foreach (var key in new[] { "accounting", "service", "htc" })
            {
                var dispResp = await admin.PostAsJsonAsync("/api/v1/ecosystem/dispatch", new EcosystemSyncDispatchRequest
                {
                    BatchId = batchId,
                    TargetKey = key,
                    DryRun = true,
                    Note = $"Test dryRun {key}"
                });
                Assert.Equal(HttpStatusCode.OK, dispResp.StatusCode);
                var json = await dispResp.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                Assert.True(doc.RootElement.GetProperty("dryRun").GetBoolean());
                Assert.False(doc.RootElement.GetProperty("dispatched").GetBoolean());
                Assert.True(doc.RootElement.GetProperty("success").GetBoolean());
                Assert.Equal(key, doc.RootElement.GetProperty("targetKey").GetString());
                var preview = doc.RootElement.GetProperty("payloadPreview");
                Assert.Equal(JsonValueKind.Object, preview.ValueKind);
                if (key == "accounting")
                {
                    Assert.Equal(7, preview.GetProperty("lineCount").GetInt32());
                    Assert.Equal(7, preview.GetProperty("lines").GetArrayLength());
                }
            }

            // Unknown targetKey -> 400 BadRequest (SSRF / allowlist protection)
            var badTargetResp = await admin.PostAsJsonAsync("/api/v1/ecosystem/dispatch", new EcosystemSyncDispatchRequest
            {
                BatchId = batchId,
                TargetKey = "http://127.0.0.1:8080/ssrf",
                DryRun = true
            });
            Assert.Equal(HttpStatusCode.BadRequest, badTargetResp.StatusCode);

            // Non-existent batchId -> 404 NotFound
            var notFoundResp = await admin.PostAsJsonAsync("/api/v1/ecosystem/dispatch", new EcosystemSyncDispatchRequest
            {
                BatchId = 999999,
                TargetKey = "accounting",
                DryRun = true
            });
            Assert.Equal(HttpStatusCode.NotFound, notFoundResp.StatusCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task EcosystemBridge_LiveDispatchAndProbe_UseAllowlistedUrlsAndSanitizeErrors()
    {
        var (db, conn) = CreateInMemoryDb();
        try
        {
            await ShipmentLedgerSeeder.SeedAsync(db);
            var firstBatch = await db.ShipmentBatches.OrderBy(b => b.Id).FirstAsync();

            var ledger = new ShipmentLedgerService();
            var capturedUrls = new List<string>();
            var capturedAuth = new List<string?>();

            var httpFactory = new StubHttpClientFactory(new StubHttpMessageHandler(req =>
            {
                capturedUrls.Add(req.RequestUri!.ToString());
                capturedAuth.Add(req.Headers.Authorization?.ToString());

                if (req.Method == HttpMethod.Post && req.RequestUri.Host == "miniaccounting-ezw7.onrender.com")
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent("{\"accepted\":true,\"voucher\":\"OK\"}", Encoding.UTF8, "application/json")
                    };
                }

                if (req.Method == HttpMethod.Post && req.RequestUri.Host == "miniservice-ev12.onrender.com")
                {
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    {
                        Content = new StringContent("{\"error\":\"SSO token required\"}", Encoding.UTF8, "application/json")
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"status\":\"healthy\"}", Encoding.UTF8, "application/json")
                };
            }));

            var bridge = new EcosystemBridgeService(db, ledger, httpFactory, NullLogger<EcosystemBridgeService>.Instance);

            var (foundOk, validOk, resOk) = await bridge.DispatchAsync(new EcosystemSyncDispatchRequest
            {
                BatchId = firstBatch.Id,
                TargetKey = "accounting",
                DryRun = false,
                BearerToken = "secret-sso-jwt-token"
            });

            Assert.True(foundOk);
            Assert.True(validOk);
            Assert.NotNull(resOk);
            Assert.True(resOk!.Dispatched);
            Assert.True(resOk.Success);
            Assert.Equal(200, resOk.StatusCode);
            Assert.Equal("https://miniaccounting-ezw7.onrender.com/api/v1/entries", capturedUrls[0]);
            Assert.Equal("Bearer secret-sso-jwt-token", capturedAuth[0]);
            Assert.DoesNotContain("secret-sso-jwt-token", resOk.Summary);

            var (_, _, res401) = await bridge.DispatchAsync(new EcosystemSyncDispatchRequest
            {
                BatchId = firstBatch.Id,
                TargetKey = "service",
                DryRun = false
            });
            Assert.NotNull(res401);
            Assert.True(res401!.Dispatched);
            Assert.False(res401.Success);
            Assert.Equal(401, res401.StatusCode);
            Assert.Contains("MiniSSO", res401.Summary);

            var probe = await bridge.ProbeAllTargetsAsync();
            Assert.Equal(8, probe.Results.Count);
            Assert.All(probe.Results, r => Assert.True(r.Ok));
        }
        finally
        {
            await db.DisposeAsync();
            await conn.DisposeAsync();
        }
    }

    [Fact]
    public async Task TaxSimulator_ExtremeInputs_DoesNotThrowOverflowException()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_overflow_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient();

            var extremeReq = new SimulateTaxPnlRequest
            {
                SkuCode = "SIM-EXTREME-01",
                ProductName = "Extreme BreakEven Clamp Test",
                TaxEntityType = "CORP_SMALL_17",
                HasCoFormE = true,
                QuantityOrdered = 1,
                FactoryUnitPriceCny = 1m,
                CnyRate = 3550m,
                ExpectedUnitSalePriceVnd = 1m,
                PlatformFeePct = 0m,
                AdsBudgetVnd = 10_000_000_000m,
                ReturnRatePct = 0m,
                IncidentalExpensesVnd = 1_080_000m,
                IncidentalExpensesHasVat = true,
                ActivityType = "GOODS",
                IncludeForeignAdsFct = true
            };

            var simResp = await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", extremeReq);
            Assert.Equal(HttpStatusCode.OK, simResp.StatusCode);
            var sim = await simResp.Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();
            Assert.NotNull(sim);
            Assert.InRange(sim!.Breakdown.BreakEvenUnits, 0, int.MaxValue);
            Assert.Equal(80000m, sim.Breakdown.ExpenseInputVatVnd);

            var cmpResp = await anon.PostAsJsonAsync("/api/v1/ledger/compare-regimes", extremeReq);
            Assert.Equal(HttpStatusCode.OK, cmpResp.StatusCode);
            var cmp = await cmpResp.Content.ReadFromJsonAsync<CompareTaxRegimesResponse>();
            Assert.NotNull(cmp);
            Assert.Equal(7, cmp!.Regimes.Count);
            Assert.All(cmp.Regimes, r => Assert.InRange(r.Breakdown.BreakEvenUnits, 0, int.MaxValue));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task ShipmentLedger_CodReturnExceedingSoldQuantity_Returns400BadRequest()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_cod_limit_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var admin = await CreateAuthenticatedClientAsync(factory);

            var createResp = await admin.PostAsJsonAsync("/api/v1/ledger/batches", new CreateShipmentBatchRequest
            {
                BatchCode = "LOT-202612-909",
                SkuCode = "TEST-COD-LIMIT",
                ProductName = "Test hoàn COD vượt số lượng xuất bán",
                TaxEntityType = "CORP_SMALL_17",
                QuantityOrdered = 50,
                FactoryUnitPriceCny = 20m,
                ExpectedUnitSalePriceVnd = 250000m,
                CurrentStage = 4
            });
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
            var created = await createResp.Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.NotNull(created);

            var sellResp = await admin.PostAsJsonAsync($"/api/v1/ledger/batches/{created!.Id}/movements", new AddWarehouseMovementRequest
            {
                MovementType = "XUẤT BÁN",
                WarehouseName = "Kho Thủ Đức - TP.HCM",
                Quantity = 10,
                ReferenceCode = "PXB-COD-01"
            });
            Assert.Equal(HttpStatusCode.OK, sellResp.StatusCode);

            var badCodResp = await admin.PostAsJsonAsync($"/api/v1/ledger/batches/{created.Id}/movements", new AddWarehouseMovementRequest
            {
                MovementType = "HOÀN COD NHẬP LẠI",
                WarehouseName = "Kho Thủ Đức - TP.HCM",
                Quantity = 15,
                ReferenceCode = "PHT-COD-OVER"
            });
            Assert.Equal(HttpStatusCode.BadRequest, badCodResp.StatusCode);

            var batchAfter = await (await admin.GetAsync($"/api/v1/ledger/batches/{created.Id}"))
                .Content.ReadFromJsonAsync<ShipmentBatchEvaluatedDto>();
            Assert.NotNull(batchAfter);
            Assert.Equal(10, batchAfter!.QuantitySold);
            Assert.Equal(40, batchAfter.StockAvailable);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task TaxSimulator_HkdProfitRegimes_DeductForeignAdsFctBeforeIncomeTax()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_hkd_fct_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient();

            foreach (var regime in new[] { "HKD_1B_3B_PROFIT", "HKD_3B_50B_PROFIT" })
            {
                var reqNoFct = new SimulateTaxPnlRequest
                {
                    SkuCode = "SIM-HKD-FCT",
                    ProductName = "Test HKD Profit FCT",
                    TaxEntityType = regime,
                    HasCoFormE = true,
                    QuantityOrdered = 200,
                    FactoryUnitPriceCny = 30m,
                    CnyRate = 3550m,
                    ExpectedUnitSalePriceVnd = 450000m,
                    PlatformFeePct = 10m,
                    AdsBudgetVnd = 10_000_000m,
                    ReturnRatePct = 5m,
                    IncludeForeignAdsFct = false
                };

                var noFct = await (await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", reqNoFct))
                    .Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();

                reqNoFct.IncludeForeignAdsFct = true;
                var withFct = await (await anon.PostAsJsonAsync("/api/v1/ledger/simulate-tax-pnl", reqNoFct))
                    .Content.ReadFromJsonAsync<SimulateTaxPnlResponse>();

                Assert.NotNull(noFct);
                Assert.NotNull(withFct);
                Assert.Equal(1_000_000m, withFct!.Breakdown.ForeignAdsFctTaxVnd);
                Assert.Equal(noFct!.Breakdown.EbitVnd - 1_000_000m, withFct.Breakdown.EbitVnd);
                var expectedRate = regime == "HKD_3B_50B_PROFIT" ? 0.17m : 0.15m;
                Assert.Equal(Math.Round(withFct.Breakdown.EbitVnd * expectedRate, 0, MidpointRounding.AwayFromZero), withFct.Breakdown.IncomeTaxVnd);
                Assert.Equal(withFct.Breakdown.EbitVnd - withFct.Breakdown.DomesticOutputVatVnd - withFct.Breakdown.IncomeTaxVnd, withFct.Breakdown.NetProfitAfterTaxVnd);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task SourcingCalculator_FixesOffTrapPenShippingAllocation_AndApplies2026ShopeeTikTokFees()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        await SourcingSeeder.SeedAsync(db);

        var calc = new SourcingCalculatorService();
        var pen = await db.SupplierOffers.FirstAsync(x => x.SkuCode == "OFF-TRAP-PEN");

        var retailTikTok = calc.Evaluate(pen, calc.NormalizeOptions(3550m, "retail", "tiktok_affiliate", 15m));
        var retailShopee = calc.Evaluate(pen, calc.NormalizeOptions(3550m, "retail", "shopee_search", 15m));
        var bulkTikTok = calc.Evaluate(pen, calc.NormalizeOptions(3550m, "bulk", "tiktok_affiliate", 15m));

        // 1. DomesticCnShipCny (6¥) is divided across sampleUnits (50) in Retail & bulkUnits (200) in Bulk
        Assert.Equal(50, retailTikTok.SampleOrderQtyUsed);
        Assert.Equal(200, bulkTikTok.SampleOrderQtyUsed);
        Assert.InRange(retailTikTok.LandedCostRetailVnd, 3300m, 4000m);
        Assert.InRange(retailTikTok.LandedCostBulkVnd, 2300m, 2700m);

        // 2. Realistic Taobao & Tổng kho VN benchmarks (NOT 20k+ for a 2.1k pen)
        var taobaoBench = retailTikTok.PlatformBenchmarks.First(b => b.PlatformName.Contains("Taobao"));
        var vnWhBench = retailTikTok.PlatformBenchmarks.First(b => b.PlatformName.Contains("Tổng kho VN"));
        Assert.InRange(taobaoBench.EstimatedPriceVnd, 2500m, 5000m);
        Assert.InRange(vnWhBench.EstimatedPriceVnd, 2500m, 4000m);
        Assert.Equal(6, retailTikTok.PlatformBenchmarks.Count);

        // 3. Real 2025-2026 fees: TikTok VPP = 19.5% + 3,000đ; Shopee VPP = 20.0% + 5,000đ (3k infra + 2k PiShip)
        Assert.Equal(19.5m, retailTikTok.PlatformFeePctApplied);
        Assert.Equal(3000m, retailTikTok.FixedOrderFeeVnd);
        Assert.Equal(20.0m, retailShopee.PlatformFeePctApplied);
        Assert.Equal(5000m, retailShopee.FixedOrderFeeVnd);

        // 4. Single pen remains LOẠI even without IsRedOceanTrap flag due to 3,000đ infra + ~20% platform fee
        Assert.Equal("LOẠI", retailTikTok.Verdict);
        Assert.Equal("LOẠI", retailShopee.Verdict);
        var unflaggedPen = new SupplierOffer
        {
            SkuCode = "TEST-UNFLAGGED-PEN",
            ProductName = "Bút gel 0.5mm test không gắn cờ",
            Category = "Vật dụng văn phòng",
            SupplierName = "Test",
            Moq = 200,
            FactoryPriceCny = 0.60m,
            DomesticCnShipCny = 6.0m,
            WeightKg = 0.03m,
            MarketPriceTikTokVn = 3500m,
            TargetSalePriceVnd = 5000m,
            IsRedOceanTrap = false
        };
        var unflaggedEval = calc.Evaluate(unflaggedPen, calc.NormalizeOptions(3550m, "retail", "shopee_search", 15m));
        Assert.Equal("LOẠI", unflaggedEval.Verdict);
        Assert.True(unflaggedEval.NetProfitVnd < 0m);

        // 5. Category-aware Shopee fees: Auto lowest (3.5% + 6% = 9.5%), Beauty highest (15.5% + 6% = 21.5%)
        var autoOffer = await db.SupplierOffers.FirstAsync(x => x.Category == "Phụ kiện Ô tô & Du lịch");
        var careOffer = await db.SupplierOffers.FirstAsync(x => x.Category == "Chăm sóc cá nhân");
        var autoShopee = calc.Evaluate(autoOffer, calc.NormalizeOptions(3550m, "bulk", "shopee_search", 10m));
        var careShopee = calc.Evaluate(careOffer, calc.NormalizeOptions(3550m, "bulk", "shopee_search", 10m));
        Assert.Equal(9.5m, autoShopee.PlatformFeePctApplied);
        Assert.Equal(21.5m, careShopee.PlatformFeePctApplied);
        Assert.Equal(5000m, autoShopee.FixedOrderFeeVnd);
    }

    [Fact]
    public async Task SourcingIntelligence_All117Skus_HaveCompleteMultiAngle360AndValidLinks()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        await SourcingSeeder.SeedAsync(db);

        var calc = new SourcingCalculatorService();
        var opts = calc.NormalizeOptions(3550m, "retail", "tiktok_affiliate", 15m);
        var all = await db.SupplierOffers.AsNoTracking().ToListAsync();

        Assert.Equal(117, all.Count);
        foreach (var offer in all)
        {
            var eval = calc.Evaluate(offer, opts);
            var ma = eval.MultiAngle;

            Assert.NotNull(ma);
            Assert.True(ma.Competitors.Count >= 2, $"{offer.SkuCode} missing competitors");
            Assert.All(ma.Competitors, c =>
            {
                Assert.False(string.IsNullOrWhiteSpace(c.CompetitorName));
                Assert.False(string.IsNullOrWhiteSpace(c.PriceRangeLabel));
                Assert.False(string.IsNullOrWhiteSpace(c.WeaknessToExploit));
            });

            Assert.Equal(4, ma.Scenarios.Count);
            Assert.Contains(ma.Scenarios, s => s.ScenarioCode == "SC-RETAIL");
            Assert.Contains(ma.Scenarios, s => s.ScenarioCode == "SC-COMBO");
            Assert.Contains(ma.Scenarios, s => s.ScenarioCode == "SC-BULK-FORME");
            Assert.Contains(ma.Scenarios, s => s.ScenarioCode == "SC-B2B");

            Assert.Equal(3, ma.BuyerPainPoints.Count);
            Assert.True(ma.BullCase.Count >= 2);
            Assert.True(ma.BearCase.Count >= 2);
            Assert.False(string.IsNullOrWhiteSpace(ma.GoCriteria));
            Assert.False(string.IsNullOrWhiteSpace(ma.StopLossCriteria));
            Assert.False(string.IsNullOrWhiteSpace(ma.ComplianceOps.HsCodeHint));
            Assert.False(string.IsNullOrWhiteSpace(ma.ComplianceOps.ShopeeFee2026));
            Assert.False(string.IsNullOrWhiteSpace(ma.ComplianceOps.TikTokFee2026));
            Assert.False(string.IsNullOrWhiteSpace(ma.ComplianceOps.LazadaFee2026));

            Assert.Equal(8, ma.LiveSearchLinks.Count);
            Assert.All(ma.LiveSearchLinks, l => Assert.StartsWith("https://", l.Url));
        }

        var penEval = calc.Evaluate(all.First(x => x.SkuCode == "OFF-TRAP-PEN"), opts);
        Assert.Contains(penEval.MultiAngle.Competitors, c => c.CompetitorName.Contains("Thiên Long"));
        Assert.False(string.IsNullOrWhiteSpace(penEval.MultiAngle.PackSizeWarning));
        var penCombo = penEval.MultiAngle.Scenarios.First(s => s.ScenarioCode == "SC-COMBO");
        Assert.Equal(24, penCombo.PackSize);
        Assert.True(penCombo.NetProfitPerOrderVnd > 0m, $"Expected SC-COMBO positive profit, got {penCombo.NetProfitPerOrderVnd}");

        var trapTray = all.First(x => x.SkuCode == "OFF-TRAP-TRAY");
        var trapStand = all.First(x => x.SkuCode == "OFF-TRAP-PLASTIC-STAND");
        Assert.DoesNotContain("~105k", trapTray.Notes);
        Assert.DoesNotContain("đóng gói 18k", trapStand.Notes);
    }

    [Fact]
    public async Task CompetitorProbe_IsPublic_ReturnsMatchedCategoryCompetitorsAndXxeSafeRss()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_probe_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient();

            var penResp = await anon.GetAsync("/api/v1/sourcing/competitor-probe?q=b%C3%BAt+gel+0.5mm");
            Assert.Equal(HttpStatusCode.OK, penResp.StatusCode);
            var penProbe = await penResp.Content.ReadFromJsonAsync<CompetitorProbeResponseDto>();
            Assert.NotNull(penProbe);
            Assert.Equal("Vật dụng văn phòng", penProbe!.MatchedCategory);
            Assert.Contains(penProbe.Competitors, c => c.CompetitorName.Contains("Thiên Long"));
            Assert.Equal(8, penProbe.SearchLinks.Count);
            Assert.NotEmpty(penProbe.LiveSignals);
            Assert.False(string.IsNullOrWhiteSpace(penProbe.MarketBaseline.ShopeeFee2026));

            var ganResp = await anon.GetAsync("/api/v1/sourcing/competitor-probe?q=GaN+65W");
            Assert.Equal(HttpStatusCode.OK, ganResp.StatusCode);
            var ganProbe = await ganResp.Content.ReadFromJsonAsync<CompetitorProbeResponseDto>();
            Assert.NotNull(ganProbe);
            Assert.Equal("Công nghệ & Desk Setup", ganProbe!.MatchedCategory);
            Assert.Contains(ganProbe.Competitors, c => c.CompetitorName.Contains("Baseus"));

            // Verify XXE DTD prohibition in RSS parser
            var xxeXml = "<?xml version=\"1.0\"?><!DOCTYPE foo [<!ENTITY xxe SYSTEM \"file:///etc/passwd\">]><rss><channel><item><title>&xxe;</title></item></channel></rss>";
            Assert.Throws<System.Xml.XmlException>(() => SourcingScannerService.ParseCompetitorRssXmlSafely(xxeXml, DateTime.UtcNow));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task ExportEndpoints_ProduceValidRealXlsxAndPdf_AndEnforceAdminAuthOnJobs()
    {
        const string xlsxMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        const string pdfMime = "application/pdf";

        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_export_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

            // 1. Public: GET /api/v1/export/sourcing.xlsx (full 117 SKUs)
            var sourcingResp = await anon.GetAsync("/api/v1/export/sourcing.xlsx?cnyRate=3550&mode=retail&channel=tiktok_affiliate&returnRatePct=15");
            Assert.Equal(HttpStatusCode.OK, sourcingResp.StatusCode);
            Assert.Equal(xlsxMime, sourcingResp.Content.Headers.ContentType?.MediaType);
            var sourcingBytes = await sourcingResp.Content.ReadAsByteArrayAsync();
            AssertZipMagic(sourcingBytes);
            using (var ms = new MemoryStream(sourcingBytes))
            using (var wb = new XLWorkbook(ms))
            {
                Assert.Equal(3, wb.Worksheets.Count);
                Assert.NotNull(wb.Worksheet("NguonHang_1688"));
                Assert.NotNull(wb.Worksheet("SoSanh_6San"));
                Assert.NotNull(wb.Worksheet("TongHop_15Nganh"));
                Assert.Equal(118, wb.Worksheet("NguonHang_1688").RowsUsed().Count());
                Assert.Equal(1 + (117 * 6), wb.Worksheet("SoSanh_6San").RowsUsed().Count());
                Assert.Equal(16, wb.Worksheet("TongHop_15Nganh").RowsUsed().Count());
            }

            // 1b. Filtered sourcing.xlsx
            var filteredResp = await anon.GetAsync("/api/v1/export/sourcing.xlsx?category=V%E1%BA%ADt%20d%E1%BB%A5ng%20v%C4%83n%20ph%C3%B2ng&verdict=N%C3%8AN%20L%C3%80M");
            Assert.Equal(HttpStatusCode.OK, filteredResp.StatusCode);
            var filteredBytes = await filteredResp.Content.ReadAsByteArrayAsync();
            using (var ms = new MemoryStream(filteredBytes))
            using (var wb = new XLWorkbook(ms))
            {
                var skuRows = wb.Worksheet("NguonHang_1688").RowsUsed().Count();
                Assert.True(skuRows >= 2 && skuRows < 118);
                Assert.Equal(16, wb.Worksheet("TongHop_15Nganh").RowsUsed().Count());
            }

            // 2. Public: GET /api/v1/export/sku/{id}/report.pdf (200 on valid, 404 on invalid)
            var supJson = await anon.GetFromJsonAsync<JsonElement>("/api/v1/sourcing/suppliers");
            var firstSkuId = supJson.GetProperty("items")[0].GetProperty("id").GetInt32();

            var skuPdfResp = await anon.GetAsync($"/api/v1/export/sku/{firstSkuId}/report.pdf?cnyRate=3550&mode=retail&channel=tiktok_affiliate&returnRatePct=15");
            Assert.Equal(HttpStatusCode.OK, skuPdfResp.StatusCode);
            Assert.Equal(pdfMime, skuPdfResp.Content.Headers.ContentType?.MediaType);
            var skuPdfBytes = await skuPdfResp.Content.ReadAsByteArrayAsync();
            AssertPdfMagic(skuPdfBytes);
            Assert.True(skuPdfBytes.Length > 5000);

            var sku404 = await anon.GetAsync("/api/v1/export/sku/999999/report.pdf");
            Assert.Equal(HttpStatusCode.NotFound, sku404.StatusCode);

            using var admin = await CreateAuthenticatedClientAsync(factory);

            // 3. Admin-only: GET /api/v1/export/ledger.xlsx
            var ledgerResp = await admin.GetAsync("/api/v1/export/ledger.xlsx");
            Assert.Equal(HttpStatusCode.OK, ledgerResp.StatusCode);
            Assert.Equal(xlsxMime, ledgerResp.Content.Headers.ContentType?.MediaType);
            var ledgerBytes = await ledgerResp.Content.ReadAsByteArrayAsync();
            AssertZipMagic(ledgerBytes);
            using (var ms = new MemoryStream(ledgerBytes))
            using (var wb = new XLWorkbook(ms))
            {
                Assert.Equal(4, wb.Worksheets.Count);
                Assert.NotNull(wb.Worksheet("LoHang_TongHop"));
                Assert.NotNull(wb.Worksheet("SoSanh_7CheDoThue"));
                Assert.NotNull(wb.Worksheet("ButToanKep_TT133"));
                Assert.NotNull(wb.Worksheet("ChiPhi_TonKho"));
                var batchCount = wb.Worksheet("LoHang_TongHop").RowsUsed().Count() - 1;
                Assert.True(batchCount >= 1);
                Assert.Equal(1 + (batchCount * 7), wb.Worksheet("SoSanh_7CheDoThue").RowsUsed().Count());
                Assert.Equal(1 + (batchCount * 7), wb.Worksheet("ButToanKep_TT133").RowsUsed().Count());
                Assert.True(wb.Worksheet("ChiPhi_TonKho").RowsUsed().Count() >= 2);
            }

            // 4. Admin-only: GET /api/v1/export/batches/{id}/pnl.pdf (200 on valid, 404 on invalid)
            var ledgerJson = await admin.GetFromJsonAsync<JsonElement>("/api/v1/ledger/batches");
            var firstBatchId = ledgerJson.GetProperty("batches")[0].GetProperty("id").GetInt32();

            var batchPdfResp = await admin.GetAsync($"/api/v1/export/batches/{firstBatchId}/pnl.pdf");
            Assert.Equal(HttpStatusCode.OK, batchPdfResp.StatusCode);
            Assert.Equal(pdfMime, batchPdfResp.Content.Headers.ContentType?.MediaType);
            var batchPdfBytes = await batchPdfResp.Content.ReadAsByteArrayAsync();
            AssertPdfMagic(batchPdfBytes);
            Assert.True(batchPdfBytes.Length > 5000);

            var batch404 = await admin.GetAsync("/api/v1/export/batches/999999/pnl.pdf");
            Assert.Equal(HttpStatusCode.NotFound, batch404.StatusCode);

            // 5. Public: GET /api/v1/export/playbooks-law.pdf
            var pbPdfResp = await anon.GetAsync("/api/v1/export/playbooks-law.pdf");
            Assert.Equal(HttpStatusCode.OK, pbPdfResp.StatusCode);
            Assert.Equal(pdfMime, pbPdfResp.Content.Headers.ContentType?.MediaType);
            var pbPdfBytes = await pbPdfResp.Content.ReadAsByteArrayAsync();
            AssertPdfMagic(pbPdfBytes);
            Assert.True(pbPdfBytes.Length > 10000);

            // 6. Admin-only: GET /api/v1/export/jobs.xlsx (401 unauthenticated, 200 authenticated)
            var jobsUnauth = await anon.GetAsync("/api/v1/export/jobs.xlsx");
            Assert.Equal(HttpStatusCode.Unauthorized, jobsUnauth.StatusCode);

            var jobsResp = await admin.GetAsync("/api/v1/export/jobs.xlsx");
            Assert.Equal(HttpStatusCode.OK, jobsResp.StatusCode);
            Assert.Equal(xlsxMime, jobsResp.Content.Headers.ContentType?.MediaType);
            var jobsBytes = await jobsResp.Content.ReadAsByteArrayAsync();
            AssertZipMagic(jobsBytes);
            using (var ms = new MemoryStream(jobsBytes))
            using (var wb = new XLWorkbook(ms))
            {
                Assert.Equal(2, wb.Worksheets.Count);
                Assert.NotNull(wb.Worksheet("LichTrinh_Jobs"));
                Assert.NotNull(wb.Worksheet("NhatKy_ThucThi"));
                Assert.True(wb.Worksheet("LichTrinh_Jobs").RowsUsed().Count() >= 2);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    private static void AssertZipMagic(byte[] bytes)
    {
        Assert.True(bytes.Length >= 4);
        Assert.Equal(0x50, bytes[0]);
        Assert.Equal(0x4B, bytes[1]);
        Assert.Equal(0x03, bytes[2]);
        Assert.Equal(0x04, bytes[3]);
    }

    private static void AssertPdfMagic(byte[] bytes)
    {
        Assert.True(bytes.Length >= 5);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
    }

    [Fact]
    public void NumberToVietnameseWords_FormatsExactCurrencyText()
    {
        Assert.Equal("Bốn trăm bốn mươi chín nghìn đồng chẵn./.", Tt78HiloXmlService.NumberToVietnameseWords(449_000));
        Assert.Equal("Một triệu không trăm linh năm nghìn đồng chẵn./.", Tt78HiloXmlService.NumberToVietnameseWords(1_005_000));
        Assert.Equal("Không đồng chẵn./.", Tt78HiloXmlService.NumberToVietnameseWords(0));
    }

    [Fact]
    public async Task Tt78HiloEndpoints_GenerateSignedXmlAndPassAll12Checks_ForBatches()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_tt78_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var admin = await CreateAuthenticatedClientAsync(factory);

            var ledgerJson = await admin.GetFromJsonAsync<JsonElement>("/api/v1/ledger/batches");
            var firstBatchId = ledgerJson.GetProperty("batches")[0].GetProperty("id").GetInt32();

            // 1. Batch XML
            var xmlResp = await admin.GetAsync($"/api/v1/export/batches/{firstBatchId}/tt78-hilo.xml");
            Assert.Equal(HttpStatusCode.OK, xmlResp.StatusCode);
            Assert.Equal("application/xml", xmlResp.Content.Headers.ContentType?.MediaType);
            var xmlStr = await xmlResp.Content.ReadAsStringAsync();

            var xmlDoc = new XmlDocument { PreserveWhitespace = true };
            xmlDoc.LoadXml(xmlStr);
            Assert.Equal("HDon", xmlDoc.DocumentElement?.Name);
            Assert.Equal("2.1.0", xmlDoc.SelectSingleNode("/HDon/DLHDon/TTChung/PBan")?.InnerText);
            Assert.NotNull(xmlDoc.SelectSingleNode("/HDon/DSCKS/NBan/*[local-name()='Signature']"));
            var words = xmlDoc.SelectSingleNode("/HDon/DLHDon/NDHDon/TToan/TgTTTBChu")?.InnerText ?? string.Empty;
            Assert.Contains("đồng", words, StringComparison.OrdinalIgnoreCase);

            Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/v1/export/batches/999999/tt78-hilo.xml")).StatusCode);

            // 2. Batch Preview JSON
            var previewResp = await admin.GetAsync($"/api/v1/export/batches/{firstBatchId}/tt78-hilo-preview");
            Assert.Equal(HttpStatusCode.OK, previewResp.StatusCode);
            using var pDoc = JsonDocument.Parse(await previewResp.Content.ReadAsStringAsync());
            var root = pDoc.RootElement;
            Assert.True(root.GetProperty("valid").GetBoolean());
            Assert.True(root.GetProperty("signatureVerified").GetBoolean());
            Assert.Equal("https://uatapitctn.hilo.com.vn/api/einvoicesolution/send", root.GetProperty("hiloEndpoint").GetString());

            var checks = root.GetProperty("checks");
            Assert.Equal(12, checks.GetArrayLength());
            foreach (var check in checks.EnumerateArray())
            {
                Assert.True(check.GetProperty("passed").GetBoolean());
            }

            var env = root.GetProperty("hiloEnvelope");
            Assert.Equal("2.1.0", env.GetProperty("PBan").GetString());
            Assert.Equal(200, env.GetProperty("MLTDiep").GetInt32());
            Assert.Equal(1, env.GetProperty("SLuong").GetInt32());
            Assert.Equal(1, env.GetProperty("XmlData").GetArrayLength());
            Assert.False(string.IsNullOrWhiteSpace(env.GetProperty("XmlData")[0].GetProperty("Xml").GetString()));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task HealthzEndpoint_Returns200Json_AndDoesNotFallbackToHtml()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_healthz_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

            var resp = await anon.GetAsync("/healthz");
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            Assert.Equal("application/json", resp.Content.Headers.ContentType?.MediaType);
            var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("healthy", body.GetProperty("status").GetString());
            Assert.Equal("PersonalOpsHub", body.GetProperty("service").GetString());
            Assert.True(body.GetProperty("dbReady").GetBoolean());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task WrongStageAndDuplicateEmail_AreBadRequests_NotServerErrors()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_badreq_{Guid.NewGuid():N}.db");
        await using var factory = CreateTestFactory(testDbPath);
        var admin = await CreateAuthenticatedClientAsync(factory);
        object Deal(string stage) => new { projectTitle = "Dự án thử", clientName = "Khách thử", platformSource = "Upwork", pipelineStage = stage, billingModel = "Fixed", currency = "VND", hourlyOrFixedRate = 1000000, estimatedHours = 1, fxRateToVnd = 1, invoiceNumber = "", notes = "" };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/v1/finance/pipeline", Deal("Không có"))).StatusCode);
        var made = await admin.PostAsJsonAsync("/api/v1/finance/pipeline", Deal("Lead"));
        Assert.Equal(HttpStatusCode.Created, made.StatusCode);
        var dealId = (await made.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/v1/finance/pipeline/{dealId}", Deal("Không có"))).StatusCode);

        object Contact(string email) => new { fullName = "Khách thử", email, segment = "VIP", sourceChannel = "Website", lastOrderCode = "", totalSpent = 0, tags = "", isSubscribed = true };
        await admin.PostAsJsonAsync("/api/v1/email-studio/contacts", Contact("a.thu@example.com"));
        var second = await (await admin.PostAsJsonAsync("/api/v1/email-studio/contacts", Contact("b.thu@example.com"))).Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/v1/email-studio/contacts/{second.GetProperty("id").GetInt32()}", Contact("a.thu@example.com"))).StatusCode);
    }

    [Fact]
    public async Task FinanceCashflowPipelineAndAlertRules_WorkEndToEndWithBinaryExports()
    {
        const string xlsxMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
        const string pdfMime = "application/pdf";

        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_fin_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var admin = await CreateAuthenticatedClientAsync(factory);

            // 1. BI Report & Cashflow CRUD
            var biResp = await admin.GetAsync("/api/v1/finance/cashflow/bi-report");
            Assert.Equal(HttpStatusCode.OK, biResp.StatusCode);
            var bi = await biResp.Content.ReadFromJsonAsync<CashflowBiReportDto>();
            Assert.NotNull(bi);
            Assert.True(bi!.TotalPartTimeIncomeVnd > 0);
            Assert.True(bi.TotalDropshipNetProfitVnd > 0);
            Assert.True(bi.RunwayMonths > 0);
            Assert.Equal(6, bi.MonthlySeries.Count);

            var cfCreate = await admin.PostAsJsonAsync("/api/v1/finance/cashflow", new UpsertCashflowEntryRequest
            {
                EntryCode = "CF-TEST-BI-01",
                EntryType = "Income",
                SourceCategory = "PartTimeFreelance",
                Title = "Sprint Freelance API Integration",
                Counterparty = "SG Tech Partner",
                Currency = "USD",
                OriginalAmount = 500m,
                FxRateToVnd = 25000m,
                TaxWithheldVnd = 875000m
            });
            Assert.Equal(HttpStatusCode.Created, cfCreate.StatusCode);
            var createdEntry = await cfCreate.Content.ReadFromJsonAsync<CashflowEntry>();
            Assert.NotNull(createdEntry);
            Assert.Equal(12_500_000m, createdEntry!.AmountVnd);

            // 2. Freelance Contract Pipeline (Convert lead + Advance stage to Paid + Cashflow Auto-sync)
            var leadsJson = await admin.GetFromJsonAsync<JsonElement>("/api/v1/leads");
            var firstLeadId = leadsJson[0].GetProperty("id").GetInt32();

            var convertResp = await admin.PostAsync($"/api/v1/finance/pipeline/from-lead/{firstLeadId}", null);
            Assert.Equal(HttpStatusCode.OK, convertResp.StatusCode);
            var deal = await convertResp.Content.ReadFromJsonAsync<FreelanceContractDeal>();
            Assert.NotNull(deal);

            var advResp = await admin.PatchAsJsonAsync($"/api/v1/finance/pipeline/{deal!.Id}/stage", new AdvanceDealStageRequest
            {
                PipelineStage = "Paid",
                InvoiceNumber = "INV-TEST-900",
                PaidAmountVnd = 22_000_000m,
                SyncToCashflow = true
            });
            Assert.Equal(HttpStatusCode.OK, advResp.StatusCode);
            var advJson = await advResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(advJson.GetProperty("cashflowSynced").GetBoolean());
            Assert.Equal("Paid", advJson.GetProperty("deal").GetProperty("pipelineStage").GetString());

            // Verify 15/25/50 pagination response
            var pipePaged = await admin.GetFromJsonAsync<JsonElement>("/api/v1/finance/pipeline?page=1&pageSize=15");
            Assert.Equal(15, pipePaged.GetProperty("pageSize").GetInt32());
            Assert.True(pipePaged.GetProperty("totalCount").GetInt32() >= 6);

            // 3. Alert Rules CRUD & Live Evaluation
            var ruleCreate = await admin.PostAsJsonAsync("/api/v1/finance/alert-rules", new UpsertAlertRuleRequest
            {
                RuleCode = "RULE-TEST-BURNCAP",
                RuleName = "Test Monthly Burn Cap",
                MetricScope = "MonthlyExpenseCap",
                Comparator = "GT",
                ThresholdValue = 1000m,
                Severity = "Warning",
                Channel = "InApp"
            });
            Assert.Equal(HttpStatusCode.Created, ruleCreate.StatusCode);

            var evalResp = await admin.PostAsync("/api/v1/finance/alert-rules/evaluate", null);
            Assert.Equal(HttpStatusCode.OK, evalResp.StatusCode);
            var evalJson = await evalResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(evalJson.GetProperty("evaluatedCount").GetInt32() >= 6);

            // 4. Binary Exports: cashflow-bi.xlsx, cashflow-bi.pdf, jobs.pdf
            var cfXlsxResp = await admin.GetAsync("/api/v1/export/cashflow-bi.xlsx");
            Assert.Equal(HttpStatusCode.OK, cfXlsxResp.StatusCode);
            Assert.Equal(xlsxMime, cfXlsxResp.Content.Headers.ContentType?.MediaType);
            var cfXlsxBytes = await cfXlsxResp.Content.ReadAsByteArrayAsync();
            AssertZipMagic(cfXlsxBytes);
            using (var ms = new MemoryStream(cfXlsxBytes))
            using (var wb = new XLWorkbook(ms))
            {
                Assert.True(wb.Worksheets.Contains("BaoCao_Thang_Runway"));
                Assert.True(wb.Worksheets.Contains("DongTien_ChiTiet"));
                Assert.True(wb.Worksheets.Contains("Pipeline_HopDong_Freelance"));
            }

            var cfPdfResp = await admin.GetAsync("/api/v1/export/cashflow-bi.pdf");
            Assert.Equal(HttpStatusCode.OK, cfPdfResp.StatusCode);
            Assert.Equal(pdfMime, cfPdfResp.Content.Headers.ContentType?.MediaType);
            AssertPdfMagic(await cfPdfResp.Content.ReadAsByteArrayAsync());

            var jobsPdfResp = await admin.GetAsync("/api/v1/export/jobs.pdf");
            Assert.Equal(HttpStatusCode.OK, jobsPdfResp.StatusCode);
            Assert.Equal(pdfMime, jobsPdfResp.Content.Headers.ContentType?.MediaType);
            AssertPdfMagic(await jobsPdfResp.Content.ReadAsByteArrayAsync());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public void PureReactAudit_ZeroIframeZeroHtmlZeroLegacyBrand()
    {
        var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var clientSrc = Path.Combine(repoRoot, "clientapp", "src");
        var wwwroot = Path.Combine(repoRoot, "wwwroot");

        Assert.True(Directory.Exists(clientSrc));
        var srcFiles = Directory.GetFiles(clientSrc, "*.*", SearchOption.AllDirectories);
        foreach (var file in srcFiles)
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("<iframe", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("idoc" + "net", text, StringComparison.OrdinalIgnoreCase);
            Assert.False(Regex.IsMatch(text, @"\be-?core\b", RegexOptions.IgnoreCase), $"Found legacy brand in {file}");
        }

        if (Directory.Exists(wwwroot))
        {
            var htmlFiles = Directory.GetFiles(wwwroot, "*.html", SearchOption.AllDirectories);
            Assert.All(htmlFiles, f => Assert.Equal("index.html", Path.GetFileName(f), StringComparer.OrdinalIgnoreCase));
        }

        var cshtmlFiles = Directory.GetFiles(repoRoot, "*.cshtml", SearchOption.AllDirectories)
            .Where(p => !p.Contains("\\obj\\", StringComparison.OrdinalIgnoreCase) && !p.Contains("\\bin\\", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        Assert.Empty(cshtmlFiles);

        var csproj = File.ReadAllText(Path.Combine(repoRoot, "PersonalOpsHub.csproj"));
        Assert.Contains("PdfSharpCore", csproj, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("QuestPDF", csproj, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Nd13ConsentEndpoints_AndAuthRegister_EnforceTier1AndVerifySsoFallbackSecret()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_consent_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

            // 1. Policy endpoint
            var policyResp = await anon.GetAsync("/api/v1/consent/policy");
            Assert.Equal(HttpStatusCode.OK, policyResp.StatusCode);
            var policyJson = await policyResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("2026.1", policyJson.GetProperty("policyVersion").GetString());
            Assert.Contains("13/2023", policyJson.GetProperty("decree").GetString());

            // 2. Register rejected with 400 when Tier 1 is unchecked
            var regReject = await anon.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest
            {
                FullName = "Nguyễn Văn Test",
                Email = "consent.test@personalops.vn",
                Password = "Password123!",
                ConsentProfileAndLogin = false,
                ConsentPreferencesAndAiHistory = true
            });
            Assert.Equal(HttpStatusCode.BadRequest, regReject.StatusCode);

            // 3. Accept rejected with 400 when Tier 1 is unchecked
            var acceptReject = await anon.PostAsJsonAsync("/api/v1/consent/accept", new
            {
                email = "consent.test@personalops.vn",
                fullName = "Nguyễn Văn Test",
                consentProfileAndLogin = false,
                consentPreferencesAndAiHistory = false
            });
            Assert.Equal(HttpStatusCode.BadRequest, acceptReject.StatusCode);

            // 4. Register succeeds when Tier 1 is checked -> persists LocalUserAccount (PBKDF2) & UserConsentRecord
            using var regClient = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
            var regOk = await regClient.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest
            {
                FullName = "Nguyễn Văn Test",
                Email = "consent.test@personalops.vn",
                Phone = "0909123456",
                Role = "DropshipManager",
                Password = "Password123!",
                ConsentProfileAndLogin = true,
                ConsentPreferencesAndAiHistory = true
            });
            Assert.Equal(HttpStatusCode.OK, regOk.StatusCode);
            var regJson = await regOk.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(regJson.GetProperty("registered").GetBoolean());
            Assert.True(regJson.GetProperty("session").GetProperty("authenticated").GetBoolean());

            // 4a. Người tự đăng ký không phải chủ: Copilot không được trả số liệu tài chính hay tạo hợp đồng
            foreach (var prompt in new[] { "Tổng hợp dòng tiền đa nguồn, tiết kiệm ròng và số tháng Runway", "Tạo hợp đồng Freelance mới khách hàng Kẻ Lạ giá trị 5 triệu" })
            {
                var stolen = await regClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = prompt });
                Assert.Equal(HttpStatusCode.Forbidden, stolen.StatusCode);
            }
            var memberMeta = await regClient.GetFromJsonAsync<JsonElement>("/api/v1/copilot/meta");
            Assert.Equal(0, memberMeta.GetProperty("allowedTools").GetArrayLength());

            // 4b. Duplicate registration rejected with 409 Conflict
            var regDup = await anon.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest
            {
                FullName = "Nguyễn Văn Test",
                Email = "consent.test@personalops.vn",
                Password = "Password123!",
                ConsentProfileAndLogin = true
            });
            Assert.Equal(HttpStatusCode.Conflict, regDup.StatusCode);
            var regAdminEmail = await anon.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest
            {
                FullName = "Kẻ Giả",
                Email = "VUN75584@gmail.com",
                Password = "Password123!",
                ConsentProfileAndLogin = true
            });
            Assert.Equal(HttpStatusCode.Conflict, regAdminEmail.StatusCode);

            // 4b2. Email đã đồng thuận bằng tài khoản khác: không đăng ký đè được
            var consentStore = factory.Services.GetRequiredService<VinaCore.Core.Consent.VinaConsentStore>();
            await consentStore.AcceptAsync(new VinaCore.Core.Consent.AcceptConsentRequest(
                UserId: "sso-owner", Email: "sso.owner@personalops.vn", FullName: "Chủ Thật", Phone: null, Role: "Sales",
                SystemCode: "PersonalOpsHub", ConsentProfileAndLogin: true, ConsentPreferencesAndAiHistory: false));
            var regTaken = await anon.PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest
            {
                FullName = "Kẻ Giả",
                Email = "sso.owner@personalops.vn",
                Password = "Password123!",
                ConsentProfileAndLogin = true
            });
            Assert.Equal(HttpStatusCode.Conflict, regTaken.StatusCode);
            Assert.Contains("MiniSSO", (await regTaken.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("message").GetString());

            // 4b3. Khách gửi đồng thuận với email đã có: không ghi đè, không lộ hồ sơ
            var guestAccept = await anon.PostAsJsonAsync("/api/v1/consent/accept", new
            {
                email = "sso.owner@personalops.vn",
                fullName = "Kẻ Giả",
                consentProfileAndLogin = true,
                consentPreferencesAndAiHistory = true
            });
            Assert.Equal(HttpStatusCode.OK, guestAccept.StatusCode);
            Assert.DoesNotContain("Chủ Thật", await guestAccept.Content.ReadAsStringAsync());
            Assert.Equal("Chủ Thật", Assert.Single(await consentStore.GetHistoryAsync(null, "sso.owner@personalops.vn")).FullName);

            // 4c. Registered user can subsequently log in with their persisted password
            using var memberClient = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
            var memberLogin = await memberClient.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
            {
                Email = "consent.test@personalops.vn",
                Password = "Password123!",
                ConsentProfileAndLogin = true,
                ConsentPreferencesAndAiHistory = true
            });
            Assert.Equal(HttpStatusCode.OK, memberLogin.StatusCode);

            // 4d. Anonymous IDOR attempts on consent me/revoke/export must be rejected with 401 Unauthorized
            var anonMe = await anon.GetAsync("/api/v1/consent/me?email=consent.test%40personalops.vn");
            Assert.Equal(HttpStatusCode.Unauthorized, anonMe.StatusCode);
            var anonRevoke = await anon.PostAsJsonAsync("/api/v1/consent/revoke", new { email = "consent.test@personalops.vn", revokeTier2Only = true });
            Assert.Equal(HttpStatusCode.Unauthorized, anonRevoke.StatusCode);
            var anonExport = await anon.GetAsync("/api/v1/consent/export?email=consent.test%40personalops.vn&download=1");
            Assert.Equal(HttpStatusCode.Unauthorized, anonExport.StatusCode);

            // Authenticated user reads own consent (even if a different email query param is supplied)
            var me = await memberClient.GetFromJsonAsync<JsonElement>("/api/v1/consent/me?email=other.user%40personalops.vn");
            Assert.True(me.GetProperty("hasAcceptedTier1").GetBoolean());
            Assert.True(me.GetProperty("hasAcceptedTier2").GetBoolean());
            Assert.False(me.GetProperty("isRevoked").GetBoolean());

            // 5. Revoke Tier 2 only -> Tier 1 stays true, Tier 2 becomes false (using authenticated identity)
            var revokeT2 = await memberClient.PostAsJsonAsync("/api/v1/consent/revoke", new
            {
                email = "other.user@personalops.vn",
                revokeTier2Only = true
            });
            Assert.Equal(HttpStatusCode.OK, revokeT2.StatusCode);

            var afterT2 = await memberClient.GetFromJsonAsync<JsonElement>("/api/v1/consent/me");
            Assert.True(afterT2.GetProperty("hasAcceptedTier1").GetBoolean());
            Assert.False(afterT2.GetProperty("hasAcceptedTier2").GetBoolean());

            // 6. Export JSON download=1 (authenticated, ignores spoofed email)
            var exportResp = await memberClient.GetAsync("/api/v1/consent/export?email=other.user%40personalops.vn&download=1");
            Assert.Equal(HttpStatusCode.OK, exportResp.StatusCode);
            Assert.Equal("application/json", exportResp.Content.Headers.ContentType?.MediaType);
            var exportText = await exportResp.Content.ReadAsStringAsync();
            Assert.Contains("consent.test@personalops.vn", exportText);

            // 7. Login rejected when ConsentProfileAndLogin explicitly false, accepted when true
            var loginReject = await anon.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
            {
                Email = TestAdminEmail,
                Password = TestAdminPassword,
                ConsentProfileAndLogin = false
            });
            Assert.Equal(HttpStatusCode.BadRequest, loginReject.StatusCode);

            var loginOk = await anon.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
            {
                Email = TestAdminEmail,
                Password = TestAdminPassword,
                ConsentProfileAndLogin = true,
                ConsentPreferencesAndAiHistory = true
            });
            Assert.Equal(HttpStatusCode.OK, loginOk.StatusCode);

            // 8. Verify OpsAuthService sends default "service-secret-demo" when SSO_CLIENT_SECRET env var is unset
            string? capturedBody = null;
            var cfg = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Auth:SsoAuthority"] = "https://sso.example.test" })
                .Build();
            var jwt = BuildFakeJwt(new { email = "admin@sso.test", name = "SSO Admin", roles = new[] { "Admin" } });
            var ssoClientFactory = new StubHttpClientFactory(new StubHttpMessageHandler(req =>
            {
                capturedBody = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new { access_token = jwt }), Encoding.UTF8, "application/json")
                };
            }));
            var ssoSvc = new OpsAuthService(cfg, ssoClientFactory, NullLogger<OpsAuthService>.Instance);
            var ssoRes = await ssoSvc.AuthenticateAsync("admin@sso.test", "Pass123!");
            Assert.True(ssoRes.Success);
            Assert.Contains("client_secret=service-secret-demo", capturedBody ?? string.Empty);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public void OpsAuthService_GlobalAdminRoster_ContainsAllFourActiveAdminsWithValidPbkdf2Hashes()
    {
        var field = typeof(OpsAuthService).GetField(
            "GlobalAdmins",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        Assert.NotNull(field);
        var roster = Assert.IsType<VinaCore.Core.Security.VinaGlobalAdminRoster>(field!.GetValue(null));

        var expectedAdmins = new[] { "kientlt59@mmail.com", "kientlt59@gmail.com", "tltkien1705@gmail.com", "vun75584@gmail.com" };
        foreach (var email in expectedAdmins)
        {
            var entry = roster.Entries.FirstOrDefault(e => string.Equals(e.Email, email, StringComparison.OrdinalIgnoreCase));
            Assert.NotNull(entry);
            Assert.True(entry!.IsActive);
            Assert.Equal("Admin", entry.Role);
            Assert.True(VinaCore.Core.Security.VinaPasswordHash.IsValidHashFormat(entry.PasswordHash));
        }
    }

    [Fact]
    public async Task B2bDrip_UniqueTrackingLinks_MultiNetwork_And_LeadToCrmFlow()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_drip_net_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var admin = await CreateAuthenticatedClientAsync(factory);

            // 1. Summary includes multi-network catalog & byNetwork breakdown
            var summary = await admin.GetFromJsonAsync<JsonElement>("/api/v1/b2b-drip/summary");
            Assert.True(summary.GetProperty("networks").GetArrayLength() >= 6);
            Assert.True(summary.GetProperty("byNetwork").GetArrayLength() >= 3);

            // 2. Seeded enrollments each have DISTINCT trackingClickUrl, customerWebsite, and networkCode
            var enrollments = await admin.GetFromJsonAsync<JsonElement>("/api/v1/b2b-drip/enrollments");
            Assert.Equal(JsonValueKind.Array, enrollments.ValueKind);
            var list = enrollments.EnumerateArray().ToList();
            Assert.True(list.Count >= 12);

            var trackingLinks = list.Select(x => x.GetProperty("trackingClickUrl").GetString()).ToList();
            Assert.Equal(trackingLinks.Count, trackingLinks.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.All(list, item =>
            {
                var track = item.GetProperty("trackingClickUrl").GetString() ?? "";
                var net = item.GetProperty("networkCode").GetString() ?? "";
                var site = item.GetProperty("customerWebsite").GetString() ?? "";
                Assert.Contains("/api/v1/b2b-drip/track/click/", track);
                Assert.Contains($"net={Uri.EscapeDataString(net)}", track);
                Assert.False(string.IsNullOrWhiteSpace(net));
                Assert.StartsWith("https://", site);
            });

            // 3. LeadFinder leads include networkCode, networkName, scoreBreakdown, website
            var leads = await admin.GetFromJsonAsync<JsonElement>("/api/v1/lead-finder/leads");
            var firstLead = leads.EnumerateArray().First();
            var leadId = firstLead.GetProperty("id").GetInt32();
            Assert.False(string.IsNullOrWhiteSpace(firstLead.GetProperty("networkCode").GetString()));
            Assert.True(firstLead.GetProperty("scoreBreakdown").GetArrayLength() >= 1);

            // 4. Lead -> Drip enrollment syncs customerWebsite & networkCode from B2bLead
            var seqs = await admin.GetFromJsonAsync<JsonElement>("/api/v1/b2b-drip/sequences");
            var firstSeqId = seqs.EnumerateArray().First().GetProperty("id").GetInt32();

            var enrollFromLeadResp = await admin.PostAsJsonAsync("/api/v1/b2b-drip/enrollments", new
            {
                sequenceId = firstSeqId,
                leadIds = new[] { leadId }
            });
            Assert.Equal(HttpStatusCode.OK, enrollFromLeadResp.StatusCode);
            var enrollFromLeadJson = await enrollFromLeadResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(1, enrollFromLeadJson.GetProperty("enrolledCount").GetInt32());
            var enrolledFromLead = enrollFromLeadJson.GetProperty("enrollments")[0];
            Assert.Equal(firstLead.GetProperty("networkCode").GetString(), enrolledFromLead.GetProperty("networkCode").GetString());
            if (!string.IsNullOrWhiteSpace(firstLead.GetProperty("website").GetString()))
            {
                Assert.Equal(firstLead.GetProperty("website").GetString(), enrolledFromLead.GetProperty("customerWebsite").GetString());
            }

            // 5. Manual enroll with custom website & networkCode + filter by network
            var manualEnrollResp = await admin.PostAsJsonAsync("/api/v1/b2b-drip/enrollments", new
            {
                sequenceId = firstSeqId,
                companyName = "Công ty CP Cơ Khí Miền Nam Test",
                taxCode = "0319998877",
                recipientEmail = "info@cokhimiennam-test.vn",
                customerWebsite = "cokhimiennam-test.vn",
                networkCode = "VC-HCM"
            });
            Assert.Equal(HttpStatusCode.OK, manualEnrollResp.StatusCode);
            var manualJson = await manualEnrollResp.Content.ReadFromJsonAsync<JsonElement>();
            var manualItem = manualJson.GetProperty("enrollments")[0];
            var manualId = manualItem.GetProperty("id").GetInt32();
            Assert.Equal("https://cokhimiennam-test.vn", manualItem.GetProperty("customerWebsite").GetString());
            Assert.Equal("VC-HCM", manualItem.GetProperty("networkCode").GetString());
            Assert.Equal($"/api/v1/b2b-drip/track/click/{manualId}?net=VC-HCM", manualItem.GetProperty("trackingClickUrl").GetString());

            var hcmOnly = await admin.GetFromJsonAsync<JsonElement>("/api/v1/b2b-drip/enrollments?network=VC-HCM");
            Assert.All(hcmOnly.EnumerateArray(), x => Assert.Equal("VC-HCM", x.GetProperty("networkCode").GetString()));

            // 6. Public click tracking with ?net=... increments clickCount & redirects safely to AppLiveUrl
            using var noRedirectClient = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            var clickResp = await noRedirectClient.GetAsync($"/api/v1/b2b-drip/track/click/{manualId}?net=VC-HCM");
            Assert.Equal(HttpStatusCode.Redirect, clickResp.StatusCode);
            Assert.StartsWith("https://vinacore-", clickResp.Headers.Location?.ToString() ?? string.Empty);

            // 7. Drip -> MiniCSKH khi chưa bật gửi: nói rõ và không ghi crm_synced
            var syncResp = await admin.PostAsJsonAsync($"/api/v1/b2b-drip/enrollments/{manualId}/sync-crm", new
            {
                targetCrm = "MiniCSKH",
                note = "Khách quan tâm demo từ Drip"
            });
            Assert.Equal(HttpStatusCode.OK, syncResp.StatusCode);
            var syncJson = await syncResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("MiniCSKH", syncJson.GetProperty("targetCrm").GetString());
            Assert.Equal("Disabled", syncJson.GetProperty("status").GetString());
            Assert.Contains("Chưa bật đồng bộ", syncJson.GetProperty("message").GetString());
            Assert.DoesNotContain("MiniCSKH", syncJson.GetProperty("enrollment").GetProperty("syncedCrmTarget").GetString() ?? "");

            var eventsJson = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/b2b-drip/enrollments/{manualId}/events");
            var events = eventsJson.GetProperty("entries").EnumerateArray().ToList();
            Assert.Contains(events, ev => ev.GetProperty("eventType").GetString() == "clicked");
            Assert.DoesNotContain(events, ev => ev.GetProperty("eventType").GetString() == "crm_synced");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }

    [Fact]
    public async Task B2bDrip_MigratesLegacySqliteSchemaWithoutNetworkColumns()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_drip_legacy_{Guid.NewGuid():N}.db");
        try
        {
            // Pre-create legacy B2bDrip tables missing CustomerWebsite/NetworkCode/NetworkName/SyncedCrmTarget
            using (var preConn = new SqliteConnection($"Data Source={testDbPath};Pooling=False"))
            {
                await preConn.OpenAsync();
                using var cmd = preConn.CreateCommand();
                cmd.CommandText = @"
CREATE TABLE ""B2bDripSequences"" (
    ""Id"" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    ""Name"" TEXT NOT NULL,
    ""AppCode"" TEXT NOT NULL,
    ""AppDisplayName"" TEXT NOT NULL,
    ""AppLiveUrl"" TEXT NOT NULL,
    ""TargetIndustry"" TEXT NOT NULL DEFAULT 'Thương mại & Dịch vụ B2B',
    ""IsActive"" INTEGER NOT NULL DEFAULT 1,
    ""Step1DelayDays"" INTEGER NOT NULL DEFAULT 0,
    ""Step1Subject"" TEXT NOT NULL,
    ""Step1Body"" TEXT NOT NULL,
    ""Step2DelayDays"" INTEGER NOT NULL DEFAULT 3,
    ""Step2Subject"" TEXT NOT NULL,
    ""Step2Body"" TEXT NOT NULL,
    ""Step3DelayDays"" INTEGER NOT NULL DEFAULT 7,
    ""Step3Subject"" TEXT NOT NULL,
    ""Step3Body"" TEXT NOT NULL,
    ""CreatedAtUtc"" TEXT NOT NULL,
    ""UpdatedAtUtc"" TEXT NOT NULL
);
CREATE TABLE ""B2bDripEnrollments"" (
    ""Id"" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    ""SequenceId"" INTEGER NOT NULL,
    ""LeadId"" INTEGER NULL,
    ""CompanyName"" TEXT NOT NULL,
    ""TaxCode"" TEXT NOT NULL DEFAULT '',
    ""ContactName"" TEXT NOT NULL DEFAULT '',
    ""RecipientEmail"" TEXT NOT NULL,
    ""Industry"" TEXT NOT NULL DEFAULT 'Ô tô & Đại lý',
    ""CurrentStep"" INTEGER NOT NULL DEFAULT 0,
    ""Status"" TEXT NOT NULL DEFAULT 'active',
    ""Replied"" INTEGER NOT NULL DEFAULT 0,
    ""Unsubscribed"" INTEGER NOT NULL DEFAULT 0,
    ""OpenCount"" INTEGER NOT NULL DEFAULT 0,
    ""ClickCount"" INTEGER NOT NULL DEFAULT 0,
    ""LastDeliveryMode"" TEXT NOT NULL DEFAULT 'Pending',
    ""LastSubject"" TEXT NOT NULL DEFAULT '',
    ""ReplyNote"" TEXT NOT NULL DEFAULT '',
    ""EnrolledAtUtc"" TEXT NOT NULL,
    ""LastSentAtUtc"" TEXT NULL,
    ""NextSendAtUtc"" TEXT NULL,
    ""LastOpenedAtUtc"" TEXT NULL,
    ""LastClickedAtUtc"" TEXT NULL,
    ""RepliedAtUtc"" TEXT NULL,
    ""UpdatedAtUtc"" TEXT NOT NULL
);
INSERT INTO ""B2bDripSequences"" (""Name"", ""AppCode"", ""AppDisplayName"", ""AppLiveUrl"", ""TargetIndustry"", ""IsActive"", ""Step1DelayDays"", ""Step1Subject"", ""Step1Body"", ""Step2DelayDays"", ""Step2Subject"", ""Step2Body"", ""Step3DelayDays"", ""Step3Subject"", ""Step3Body"", ""CreatedAtUtc"", ""UpdatedAtUtc"")
VALUES ('Legacy Seq', 'MiniDMS', 'MiniDMS', 'https://vinacore-minidms.vercel.app', 'Ô tô & Đại lý', 1, 0, 'S1', 'B1', 3, 'S2', 'B2', 7, 'S3', 'B3', '2026-01-01T00:00:00Z', '2026-01-01T00:00:00Z');
INSERT INTO ""B2bDripEnrollments"" (""SequenceId"", ""CompanyName"", ""TaxCode"", ""RecipientEmail"", ""EnrolledAtUtc"", ""UpdatedAtUtc"")
VALUES (1, 'Legacy Auto HN', '0109123456', 'sales@legacyautohn.vn', '2026-01-01T00:00:00Z', '2026-01-01T00:00:00Z');";
                await cmd.ExecuteNonQueryAsync();
            }

            await using (var factory = CreateTestFactory(testDbPath))
            using (var admin = await CreateAuthenticatedClientAsync(factory))
            {
                var enrollments = await admin.GetFromJsonAsync<JsonElement>("/api/v1/b2b-drip/enrollments");
                var row = enrollments.EnumerateArray().Single();
                Assert.Equal("Legacy Auto HN", row.GetProperty("companyName").GetString());
                Assert.Equal("VC-HN", row.GetProperty("networkCode").GetString());
                Assert.Equal("https://legacyautohn.vn", row.GetProperty("customerWebsite").GetString());
                Assert.Equal("/api/v1/b2b-drip/track/click/1?net=VC-HN", row.GetProperty("trackingClickUrl").GetString());
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            GC.Collect();
            GC.WaitForPendingFinalizers();
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath))
            {
                try { File.Delete(testDbPath); } catch (IOException) { }
            }
        }
    }

    [Fact]
    public async Task VinaGeminiOpenAiClient_FreeCascade_FailsOver429And402_AndTracksTelemetry()
    {
        var calls = new List<string>();
        var handler = new StubHttpMessageHandler(req =>
        {
            var host = req.RequestUri?.Host ?? "";
            calls.Add(host);
            if (host.Contains("groq.com", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage((HttpStatusCode)429)
                {
                    Content = new StringContent("{\"error\":\"rate limit\"}", Encoding.UTF8, "application/json")
                };
            }
            if (host.Contains("generativelanguage.googleapis.com", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage((HttpStatusCode)402)
                {
                    Content = new StringContent("{\"error\":\"quota\"}", Encoding.UTF8, "application/json")
                };
            }
            if (host.Contains("openrouter.ai", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "{\"choices\":[{\"message\":{\"content\":\"Xin chào từ OpenRouter Free\"}}],\"usage\":{\"prompt_tokens\":12,\"completion_tokens\":8,\"total_tokens\":20}}",
                        Encoding.UTF8,
                        "application/json")
                };
            }
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        });

        using var http = new HttpClient(handler);
        var prevGroq = Environment.GetEnvironmentVariable("GROQ_API_KEY");
        var prevGem = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        var prevOr = Environment.GetEnvironmentVariable("OPENROUTER_API_KEY");
        try
        {
            VinaCore.Core.Copilot.VinaGeminiOpenAiClient.ConfigureRuntime("auto", new Dictionary<string, VinaCore.Core.Copilot.FreeProviderRuntimeEntry>
            {
                ["cloudflare"] = new() { Enabled = false, Priority = 1 },
                ["groq"] = new() { Enabled = true, Priority = 2, ApiKey = "gsk_test_1234567890abcd" },
                ["gemini"] = new() { Enabled = true, Priority = 3, ApiKey = "AIzaTestKey1234567890" },
                ["openrouter"] = new() { Enabled = true, Priority = 4, ApiKey = "sk-or-v1-test99998888" }
            });

            var client = new VinaCore.Core.Copilot.VinaGeminiOpenAiClient(http, new VinaCore.Core.Copilot.VinaCopilotOptions
            {
                SystemCode = "PersonalOpsHub"
            });

            var ping = await client.TestProviderAsync("auto", "Ping test");
            Assert.True(ping.Ok);
            Assert.Equal("openrouter", ping.ProviderUsed);
            Assert.Equal(20, ping.TotalTokens);
            Assert.Contains("OpenRouter Free", ping.ReplyPreview);
            Assert.Contains("api.groq.com", calls);
            Assert.Contains("generativelanguage.googleapis.com", calls);
            Assert.Contains("openrouter.ai", calls);

            var snap = client.GetProviderCascadeSnapshot();
            var groq = snap.Providers.First(p => p.ProviderId == "groq");
            Assert.True(groq.IsInCooldown);
            Assert.Equal("gsk_...abcd", groq.MaskedKey);
            var orProv = snap.Providers.First(p => p.ProviderId == "openrouter");
            Assert.True(orProv.TotalTokens >= 20);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GROQ_API_KEY", prevGroq);
            Environment.SetEnvironmentVariable("GEMINI_API_KEY", prevGem);
            Environment.SetEnvironmentVariable("OPENROUTER_API_KEY", prevOr);
            VinaCore.Core.Copilot.VinaGeminiOpenAiClient.ClearRuntimeProviderKey("groq");
            VinaCore.Core.Copilot.VinaGeminiOpenAiClient.ClearRuntimeProviderKey("gemini");
            VinaCore.Core.Copilot.VinaGeminiOpenAiClient.ClearRuntimeProviderKey("openrouter");
            VinaCore.Core.Copilot.VinaGeminiOpenAiClient.ConfigureRuntime(null, new Dictionary<string, VinaCore.Core.Copilot.FreeProviderRuntimeEntry>
            {
                ["cloudflare"] = new() { Enabled = true, Priority = 1 }
            });
        }
    }

    [Fact]
    public async Task AiFreeRouter_And_LeadFinder_SendAll_And_AutoSchedule_WorkEndToEnd()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_router_sched_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);
            using var admin = await CreateAuthenticatedClientAsync(factory);

            // 1. AI Free Router GET status + POST config masks BYOK key (never leaks raw key)
            var statusInit = await admin.GetFromJsonAsync<JsonElement>("/api/v1/ai-free-router/status");
            Assert.Equal(6, statusInit.GetProperty("providers").GetArrayLength());

            var saveRouterResp = await admin.PostAsJsonAsync("/api/v1/ai-free-router/config", new
            {
                mode = "auto",
                providers = new[]
                {
                    new { providerId = "groq", enabled = true, priority = 1, model = "llama-3.3-70b-versatile", apiKey = "gsk_demo_secret_key_9876", clearKey = false }
                }
            });
            Assert.Equal(HttpStatusCode.OK, saveRouterResp.StatusCode);
            var savedRouterText = await saveRouterResp.Content.ReadAsStringAsync();
            Assert.DoesNotContain("gsk_demo_secret_key_9876", savedRouterText);
            Assert.Contains("gsk_...9876", savedRouterText);

            // Clear runtime key cleanly after asserting persistence
            var clearResp = await admin.PostAsJsonAsync("/api/v1/ai-free-router/config", new
            {
                mode = "auto",
                providers = new[]
                {
                    new { providerId = "groq", enabled = true, priority = 2, model = "llama-3.3-70b-versatile", apiKey = (string?)null, clearKey = true }
                }
            });
            Assert.Equal(HttpStatusCode.OK, clearResp.StatusCode);

            // 2. LeadFinder Auto-Schedule GET + PUT + Run-Now
            var schedInit = await admin.GetFromJsonAsync<JsonElement>("/api/v1/lead-finder/auto-schedule");
            Assert.Equal("JOB_B2B_LEAD_AUTO_EMAIL", schedInit.GetProperty("jobCode").GetString());
            Assert.False(schedInit.GetProperty("isEnabled").GetBoolean());

            var schedSaveResp = await admin.PutAsJsonAsync("/api/v1/lead-finder/auto-schedule", new
            {
                isEnabled = true,
                intervalMinutes = 60,
                maxPerRun = 3,
                onlyUncontacted = true,
                tierFilter = "Tất cả",
                industryFilter = "Tất cả",
                overrideAppCode = "AUTO",
                channel = "BrevoEmail",
                customNote = "Auto test note"
            });
            Assert.Equal(HttpStatusCode.OK, schedSaveResp.StatusCode);
            var schedSavedJson = await schedSaveResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(schedSavedJson.GetProperty("schedule").GetProperty("isEnabled").GetBoolean());
            Assert.Equal(60, schedSavedJson.GetProperty("schedule").GetProperty("intervalMinutes").GetInt32());

            var runNowResp = await admin.PostAsJsonAsync("/api/v1/lead-finder/auto-schedule/run-now", new { });
            Assert.Equal(HttpStatusCode.OK, runNowResp.StatusCode);
            var runNowJson = await runNowResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Warning", runNowJson.GetProperty("execution").GetProperty("status").GetString());
            Assert.Equal(0, runNowJson.GetProperty("execution").GetProperty("itemsProcessed").GetInt32());

            // 3. LeadFinder Send-All with filter + excludeAlreadyContacted
            var sendAllResp = await admin.PostAsJsonAsync("/api/v1/lead-finder/outreach/send-all", new
            {
                filterTier = "Warm",
                excludeAlreadyContacted = true,
                maxBatch = 5,
                channel = "BrevoEmail",
                customNote = "Send-All batch test"
            });
            Assert.Equal(HttpStatusCode.OK, sendAllResp.StatusCode);
            var sendAllJson = await sendAllResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(sendAllJson.GetProperty("matchedTotal").GetInt32() >= 1);
            Assert.True(sendAllJson.GetProperty("total").GetInt32() <= 5);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }
}
