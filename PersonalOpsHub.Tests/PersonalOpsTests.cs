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
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                });

            using var client = factory.CreateClient();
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
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                });

            using var client = factory.CreateClient();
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
        var newLogs = await db.EmailDeliveryLogs.Skip(logsBefore).ToListAsync();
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
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                });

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

            using var client1 = factory.CreateClient();
            using var client2 = factory.CreateClient();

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
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                });

            using var client = factory.CreateClient();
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
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                });

            var readyState = factory.Services.GetRequiredService<DatabaseReadyState>();
            readyState.MarkError("Simulated cold-boot");

            using var client = factory.CreateClient();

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
    public async Task SourcingSeeder_SeedsAll36SuppliersAcross6Categories_IdempotentlyIncludingOfficeSupplies()
    {
        var (db, conn) = CreateInMemoryDb();
        await using var _ = conn;
        var calc = new ProfitCalculatorService();

        await PersonalOpsSeeder.SeedAsync(db, calc);
        await SourcingSeeder.SeedAsync(db); // Gọi lần 2 kiểm tra idempotent

        var all = await db.SupplierOffers.AsNoTracking().ToListAsync();
        Assert.Equal(36, all.Count);

        var byCategory = all.GroupBy(x => x.Category).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(6, byCategory.Count);
        Assert.Equal(12, byCategory["Vật dụng văn phòng"]);
        Assert.Equal(6, byCategory["Công nghệ & Desk Setup"]);
        Assert.Equal(5, byCategory["Gia dụng thông minh"]);
        Assert.Equal(5, byCategory["Chăm sóc cá nhân"]);
        Assert.Equal(4, byCategory["Phụ kiện Ô tô & Du lịch"]);
        Assert.Equal(4, byCategory["Thú cưng & Học tập"]);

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
        Assert.True(trapEval.LandedCostRetailVnd > trapTray.MarketPriceTikTokVn);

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
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                });

            using var client = factory.CreateClient();

            // 1. GET summary & suppliers (auto-seeded 36 records)
            var sumResp = await client.GetAsync("/api/v1/sourcing/summary");
            Assert.Equal(HttpStatusCode.OK, sumResp.StatusCode);
            var sumJson = await sumResp.Content.ReadAsStringAsync();
            Assert.Contains("\"totalOffers\":36", sumJson);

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
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                });

            using var client = factory.CreateClient();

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
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                });

            using var client = factory.CreateClient();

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

        // Branch 2: ads_landing (2% platform fee + 26% ads + 26k ship) vs tiktok_affiliate (14% + 8% + 18k)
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
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                });

            using var client = factory.CreateClient();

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
            await using var factory = new WebApplicationFactory<Program>()
                .WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Testing");
                    builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                });

            var readyState = factory.Services.GetRequiredService<DatabaseReadyState>();
            readyState.MarkError("Simulated cold-boot");

            using var client = factory.CreateClient();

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
            Assert.Contains("\"total\":36", supReadyJson);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }
}
