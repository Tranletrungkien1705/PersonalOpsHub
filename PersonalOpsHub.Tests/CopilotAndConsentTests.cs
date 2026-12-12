using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using VinaCore.Core.Pdf;
using Xunit;

namespace PersonalOpsHub.Tests;

public class CopilotAndConsentTests
{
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

    [Fact]
    public async Task PersonalOpsCopilot_RbacEnforcedForGuest_AdminRunsAll4ToolsWithConfirmCard_AndPdfCooperation()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_copilot_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateTestFactory(testDbPath);

            // 1. Unauthenticated Guest is strictly blocked from private financial tools
            using var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
            var guestMeta = await anon.GetAsync("/api/v1/copilot/meta");
            Assert.Equal(HttpStatusCode.OK, guestMeta.StatusCode);
            using (var gDoc = JsonDocument.Parse(await guestMeta.Content.ReadAsStringAsync()))
            {
                Assert.Equal("PersonalOpsCopilot", gDoc.RootElement.GetProperty("persona").GetProperty("botName").GetString());
                Assert.Equal(0, gDoc.RootElement.GetProperty("allowedTools").GetArrayLength());
            }

            var guestBlocked = await anon.PostAsJsonAsync("/api/v1/copilot/chat", new
            {
                message = "Tổng hợp dòng tiền đa nguồn và số tháng Runway"
            });
            Assert.True(guestBlocked.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
            using (var bDoc = JsonDocument.Parse(await guestBlocked.Content.ReadAsStringAsync()))
            {
                Assert.True(
                    (bDoc.RootElement.TryGetProperty("blockedByRbac", out var rbacProp) && rbacProp.GetBoolean()) ||
                    (bDoc.RootElement.TryGetProperty("requiresAuth", out var authProp) && authProp.GetBoolean()) ||
                    guestBlocked.StatusCode == HttpStatusCode.Unauthorized);
            }

            // 2. Authenticate as Admin with Tier 1 & Tier 2 NĐ 13/2023 Consent
            using var adminClient = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
            var loginResp = await adminClient.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
            {
                Email = TestAdminEmail,
                Password = TestAdminPassword,
                ConsentProfileAndLogin = true,
                ConsentPreferencesAndAiHistory = true
            });
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            var adminMeta = await adminClient.GetAsync("/api/v1/copilot/meta");
            Assert.Equal(HttpStatusCode.OK, adminMeta.StatusCode);
            using (var aDoc = JsonDocument.Parse(await adminMeta.Content.ReadAsStringAsync()))
            {
                Assert.Equal(5, aDoc.RootElement.GetProperty("allowedTools").GetArrayLength());
            }

            // 3. ReadOnly tools execute against real CashflowBiService & FreelanceContractDeals
            var readTools = new[]
            {
                ("get_cashflow_and_runway_summary", "Tổng hợp dòng tiền đa nguồn, tiết kiệm ròng và số tháng Runway"),
                ("check_hkd_1billion_tax_threshold", "Kiểm tra tiến độ doanh thu và ngưỡng thuế HKD 1 tỷ NĐ 141/2026"),
                ("list_freelance_deal_pipeline", "Danh sách Pipeline hợp đồng Freelance đang theo dõi")
            };

            foreach (var (expectedTool, prompt) in readTools)
            {
                var chatResp = await adminClient.PostAsJsonAsync("/api/v1/copilot/chat", new { message = prompt });
                Assert.Equal(HttpStatusCode.OK, chatResp.StatusCode);
                using var doc = JsonDocument.Parse(await chatResp.Content.ReadAsStringAsync());
                Assert.Equal(expectedTool, doc.RootElement.GetProperty("toolExecuted").GetString());
                Assert.True(doc.RootElement.GetProperty("table").GetProperty("rows").GetArrayLength() >= 1);
            }

            // 3b. AI Video Studio tool executes on video render prompts and emits openVideoStudio actionData
            var prevImgUrl = Environment.GetEnvironmentVariable("AI_EDGE_IMAGE_URL");
            var prevChatUrl = Environment.GetEnvironmentVariable("AI_EDGE_CHAT_URL");
            try
            {
                // Point to closed local port inside unit test so test is fast & offline-deterministic
                Environment.SetEnvironmentVariable("AI_EDGE_IMAGE_URL", "http://127.0.0.1:1/edge/ai/image");
                Environment.SetEnvironmentVariable("AI_EDGE_CHAT_URL", "http://127.0.0.1:1/edge/ai/chat");
                var videoChatResp = await adminClient.PostAsJsonAsync("/api/v1/copilot/chat", new
                {
                    message = "render cho tôi 1 video về chủ đề bao tay cho lễ giáng sinh sắp tới giá 149.000đ"
                });
                Assert.Equal(HttpStatusCode.OK, videoChatResp.StatusCode);
                using var vDoc = JsonDocument.Parse(await videoChatResp.Content.ReadAsStringAsync());
                Assert.Equal("generate_ai_video_studio", vDoc.RootElement.GetProperty("toolExecuted").GetString());
                Assert.True(vDoc.RootElement.GetProperty("table").GetProperty("rows").GetArrayLength() >= 4);
                var actionData = vDoc.RootElement.GetProperty("actionData");
                Assert.Equal("openVideoStudio", actionData.GetProperty("action").GetString());
                Assert.True(actionData.GetProperty("autoRender").GetBoolean());
            }
            finally
            {
                Environment.SetEnvironmentVariable("AI_EDGE_IMAGE_URL", prevImgUrl);
                Environment.SetEnvironmentVariable("AI_EDGE_CHAT_URL", prevChatUrl);
            }

            // 4. Mutating tool create_freelance_deal_draft -> Confirm Card -> Persist Deal to DB
            var dealDraftResp = await adminClient.PostAsJsonAsync("/api/v1/copilot/chat", new
            {
                message = "Tạo nháp hợp đồng Freelance dự án AI Dashboard khách hàng TechVN giá 1500 USD"
            });
            Assert.Equal(HttpStatusCode.OK, dealDraftResp.StatusCode);
            using var draftDoc = JsonDocument.Parse(await dealDraftResp.Content.ReadAsStringAsync());
            var pending = draftDoc.RootElement.GetProperty("pendingAction");
            var actionId = pending.GetProperty("actionId").GetString()!;
            Assert.Equal("create_freelance_deal_draft", pending.GetProperty("toolName").GetString());

            var confirmResp = await adminClient.PostAsync($"/api/v1/copilot/confirm/{actionId}", null);
            Assert.Equal(HttpStatusCode.OK, confirmResp.StatusCode);
            using var confDoc = JsonDocument.Parse(await confirmResp.Content.ReadAsStringAsync());
            var dealCode = confDoc.RootElement.GetProperty("entityCode").GetString();
            Assert.False(string.IsNullOrWhiteSpace(dealCode));
            Assert.StartsWith("DEAL-", dealCode);

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var saved = await db.FreelanceContractDeals.AsNoTracking().FirstOrDefaultAsync(d => d.DealCode == dealCode);
                Assert.NotNull(saved);
                Assert.Equal("USD", saved!.Currency);
                Assert.Equal(1500m, saved.HourlyOrFixedRate);
            }

            // 5. FontResolver cooperation between VinaPdfWriter and existing PdfLayoutWriter
            var vPdf = VinaPdfWriter.Generate(new VinaPdfDocumentRequest
            {
                Title = "Kiểm định Font Unicode PersonalOpsHub",
                SystemName = "PersonalOpsHub",
                Columns = [new VinaPdfColumn("Hạng mục"), new VinaPdfColumn("Giá trị", AlignRight: true)],
                Rows = [["Runway cá nhân", "8.5 tháng"]]
            });
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(vPdf, 0, 5));

            var cashPdf = await adminClient.GetAsync("/api/v1/export/cashflow-bi.pdf");
            Assert.Equal(HttpStatusCode.OK, cashPdf.StatusCode);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(await cashPdf.Content.ReadAsByteArrayAsync(), 0, 5));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) File.Delete(testDbPath);
        }
    }
}
