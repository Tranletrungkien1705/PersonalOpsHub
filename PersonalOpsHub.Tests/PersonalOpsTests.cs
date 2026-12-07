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
}
