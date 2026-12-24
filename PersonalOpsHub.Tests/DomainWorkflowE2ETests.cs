using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using PersonalOpsHub.Models;
using Xunit;

namespace PersonalOpsHub.Tests;

/// <summary>
/// E2E business workflow test for PersonalOpsHub:
/// Guest 401 guard -> Lead Discovery -> Scoring/Enrich -> Targeted App Outreach &amp; Campaign Schedule ->
/// Drip Sequence Queue / NĐ 13/2023 Opt-Out -> Excel (.xlsx) &amp; PDF (.pdf) Export.
/// </summary>
public sealed class DomainWorkflowE2ETests
{
    private const string TestAdminEmail = "admin@personalopshub.vn";
    private const string TestAdminPassword = "TestAdmin#2026!";
    private static readonly byte[] ZipMagic = [0x50, 0x4B, 0x03, 0x04];
    private static readonly byte[] PdfMagic = "%PDF-"u8.ToArray();

    private static WebApplicationFactory<Program> CreateFactory(string testDbPath)
        => new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Testing");
                builder.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={testDbPath}");
                builder.UseSetting("Auth:AdminEmail", TestAdminEmail);
                builder.UseSetting("Auth:AdminPassword", TestAdminPassword);
            });

    [Fact]
    public async Task B2bLeadDiscoveryToDripOptOutAndExport_EndToEnd()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_domain_e2e_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(testDbPath);

            // 1. Guest access strictly rejected (401) on Lead Finder & B2B Drip routes
            using (var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false }))
            {
                var guestLeads = await anon.GetAsync("/api/v1/lead-finder/leads");
                Assert.Equal(HttpStatusCode.Unauthorized, guestLeads.StatusCode);

                var guestDrip = await anon.GetAsync("/api/v1/b2b-drip/summary");
                Assert.Equal(HttpStatusCode.Unauthorized, guestDrip.StatusCode);
            }

            // 2. Authenticate as Admin
            using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
            var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
            {
                Email = TestAdminEmail,
                Password = TestAdminPassword
            });
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);

            // 3. Lead Discovery (scan) + create prospect
            var scanResp = await client.PostAsJsonAsync("/api/v1/lead-finder/scan", new B2bScanRequest
            {
                TargetVinaCoreApp = "QinvoiceLite"
            });
            Assert.Equal(HttpStatusCode.OK, scanResp.StatusCode);
            using (var scanDoc = JsonDocument.Parse(await scanResp.Content.ReadAsStringAsync()))
            {
                Assert.True(scanDoc.RootElement.GetProperty("totalMatched").GetInt32() > 0);
                Assert.True(scanDoc.RootElement.GetProperty("prospects").GetArrayLength() > 0);
            }

            var createResp = await client.PostAsJsonAsync("/api/v1/lead-finder/leads", new UpsertB2bLeadRequest
            {
                CompanyName = "Công ty TNHH Thương Mại Minh Phát E2E",
                TaxCode = "0109988776",
                Industry = "Bán lẻ & Siêu thị",
                Province = "Hà Nội",
                PublicEmail = "ketoan@minhphat-e2e.vn",
                CompanySize = "Micro <10",
                DigitalGaps = ["Chưa tự động hóa hóa đơn TT78"],
                Stage = "new"
            });
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

            int leadId;
            int initialScore;
            using (var createdDoc = JsonDocument.Parse(await createResp.Content.ReadAsStringAsync()))
            {
                var root = createdDoc.RootElement;
                leadId = root.GetProperty("id").GetInt32();
                initialScore = root.GetProperty("aiScore").GetInt32();
                Assert.True(leadId > 0);
                Assert.InRange(initialScore, 1, 100);
                Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("tier").GetString()));
                Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("primaryApp").GetString()));
            }

            // 4. Scoring / Enrich via PUT + targeted 1-app pitch preview
            var enrichResp = await client.PutAsJsonAsync($"/api/v1/lead-finder/leads/{leadId}", new UpsertB2bLeadRequest
            {
                CompanyName = "Công ty TNHH Thương Mại Minh Phát E2E",
                TaxCode = "0109988776",
                Industry = "Bán lẻ & Siêu thị",
                Province = "TP.HCM",
                Website = "https://minhphat-e2e.vn",
                PublicEmail = "ketoan@minhphat-e2e.vn",
                PublicHotline = "0905123456",
                CompanySize = "Enterprise 50-200",
                DigitalGaps = ["Chưa tự động hóa hóa đơn TT78", "Chưa đồng bộ tồn kho đa chi nhánh", "Chưa có CRM chăm sóc khách hàng"],
                RecommendedApps = ["QinvoiceLite", "MiniDMS"],
                Notes = "Đã enrich hồ sơ Enterprise & gắn nhu cầu HĐĐT TT78"
            });
            Assert.Equal(HttpStatusCode.OK, enrichResp.StatusCode);
            using (var enrichDoc = JsonDocument.Parse(await enrichResp.Content.ReadAsStringAsync()))
            {
                var root = enrichDoc.RootElement;
                var enrichedScore = root.GetProperty("aiScore").GetInt32();
                Assert.True(enrichedScore >= initialScore, $"Expected enriched score ({enrichedScore}) >= initial ({initialScore})");
                Assert.Equal("QinvoiceLite", root.GetProperty("primaryApp").GetString());
            }

            var pitchResp = await client.GetAsync($"/api/v1/lead-finder/leads/{leadId}/pitch-preview?appCode=QinvoiceLite");
            Assert.Equal(HttpStatusCode.OK, pitchResp.StatusCode);
            using (var pitchDoc = JsonDocument.Parse(await pitchResp.Content.ReadAsStringAsync()))
            {
                Assert.Equal("QinvoiceLite", pitchDoc.RootElement.GetProperty("appCode").GetString());
                var bodyText = pitchDoc.RootElement.GetProperty("bodyText").GetString() ?? "";
                Assert.Contains("QinvoiceLite", bodyText);
            }

            // 5. Targeted App Outreach + Campaign Schedule
            var outreachResp = await client.PostAsJsonAsync($"/api/v1/lead-finder/leads/{leadId}/outreach", new
            {
                overrideAppCode = "QinvoiceLite",
                channel = "BrevoEmail",
                customNote = "Đề xuất demo QinvoiceLite TT78"
            });
            Assert.Equal(HttpStatusCode.OK, outreachResp.StatusCode);
            using (var outDoc = JsonDocument.Parse(await outreachResp.Content.ReadAsStringAsync()))
            {
                Assert.Equal("NotSent", outDoc.RootElement.GetProperty("log").GetProperty("status").GetString());
                Assert.NotEqual("contacted", outDoc.RootElement.GetProperty("lead").GetProperty("stage").GetString());
                Assert.True(outDoc.RootElement.GetProperty("lead").GetProperty("outreachCount").GetInt32() >= 1);
            }

            var schedResp = await client.PutAsJsonAsync("/api/v1/lead-finder/auto-schedule", new
            {
                isEnabled = true,
                intervalMinutes = 60,
                maxPerRun = 5,
                onlyUncontacted = true,
                tierFilter = "Tất cả",
                industryFilter = "Tất cả",
                overrideAppCode = "QinvoiceLite",
                channel = "BrevoEmail",
                customNote = "E2E scheduled targeted campaign"
            });
            Assert.Equal(HttpStatusCode.OK, schedResp.StatusCode);
            using (var schedDoc = JsonDocument.Parse(await schedResp.Content.ReadAsStringAsync()))
            {
                var sched = schedDoc.RootElement.GetProperty("schedule");
                Assert.True(sched.GetProperty("isEnabled").GetBoolean());
                Assert.Equal("QinvoiceLite", sched.GetProperty("overrideAppCode").GetString());
                Assert.Equal(60, sched.GetProperty("intervalMinutes").GetInt32());
            }

            var runNowResp = await client.PostAsync("/api/v1/lead-finder/auto-schedule/run-now", null);
            Assert.Equal(HttpStatusCode.OK, runNowResp.StatusCode);
            using (var runDoc = JsonDocument.Parse(await runNowResp.Content.ReadAsStringAsync()))
            {
                Assert.True(runDoc.RootElement.GetProperty("schedule").GetProperty("totalRuns").GetInt32() >= 1);
            }

            // 6. Drip Sequence Queue + Step Advance + NĐ 13/2023 Opt-Out
            var seqResp = await client.PostAsJsonAsync("/api/v1/b2b-drip/sequences", new
            {
                name = "E2E Targeted QinvoiceLite Drip",
                appCode = "QinvoiceLite",
                targetIndustry = "Bán lẻ & Siêu thị",
                isActive = true
            });
            Assert.Equal(HttpStatusCode.Created, seqResp.StatusCode);
            int seqId;
            using (var seqDoc = JsonDocument.Parse(await seqResp.Content.ReadAsStringAsync()))
            {
                var seq = seqDoc.RootElement.GetProperty("sequence");
                seqId = seq.GetProperty("id").GetInt32();
                Assert.Equal("QinvoiceLite", seq.GetProperty("appCode").GetString());
            }

            var enrollResp = await client.PostAsJsonAsync("/api/v1/b2b-drip/enrollments", new
            {
                sequenceId = seqId,
                leadIds = new[] { leadId },
                networkCode = "VC-HN"
            });
            Assert.Equal(HttpStatusCode.OK, enrollResp.StatusCode);
            int enrollId;
            using (var enrDoc = JsonDocument.Parse(await enrollResp.Content.ReadAsStringAsync()))
            {
                Assert.Equal(1, enrDoc.RootElement.GetProperty("enrolledCount").GetInt32());
                var first = enrDoc.RootElement.GetProperty("enrollments")[0];
                enrollId = first.GetProperty("id").GetInt32();
                Assert.Equal("active", first.GetProperty("status").GetString());
                Assert.Equal(0, first.GetProperty("currentStep").GetInt32());
            }

            var advResp = await client.PostAsync($"/api/v1/b2b-drip/enrollments/{enrollId}/advance-step", null);
            Assert.Equal(HttpStatusCode.Conflict, advResp.StatusCode); // chưa cấu hình Brevo: chưa gửi, giữ nguyên bước
            using (var advDoc = JsonDocument.Parse(await advResp.Content.ReadAsStringAsync()))
            {
                Assert.Equal("NOT_SENT", advDoc.RootElement.GetProperty("code").GetString());
                Assert.Equal(0, advDoc.RootElement.GetProperty("enrollment").GetProperty("currentStep").GetInt32());
            }

            // Opt-out under NĐ 13/2023 -> status becomes unsubscribed & further step advance is blocked (409)
            var optOutResp = await client.PostAsJsonAsync($"/api/v1/b2b-drip/enrollments/{enrollId}/unsubscribe", new
            {
                replyNote = "Khách hàng yêu cầu dừng nhận tin theo NĐ 13/2023"
            });
            Assert.Equal(HttpStatusCode.OK, optOutResp.StatusCode);
            using (var optDoc = JsonDocument.Parse(await optOutResp.Content.ReadAsStringAsync()))
            {
                var enr = optDoc.RootElement.GetProperty("enrollment");
                Assert.True(enr.GetProperty("unsubscribed").GetBoolean());
                Assert.Equal("unsubscribed", enr.GetProperty("status").GetString());
            }

            var blockedAdv = await client.PostAsync($"/api/v1/b2b-drip/enrollments/{enrollId}/advance-step", null);
            Assert.Equal(HttpStatusCode.Conflict, blockedAdv.StatusCode);

            // 7. Real Export (.xlsx magic PK + .pdf magic %PDF-)
            var exportPayload = new
            {
                title = "Bao cao E2E Lead B2B",
                subtitle = "Targeted App Drip & Opt-out E2E",
                fileName = "e2e-leads-report",
                columns = new[] { "Doanh nghiep", "MST", "App chi dinh", "Trang thai" },
                rows = new[]
                {
                    new[] { "Công ty TNHH Thương Mại Minh Phát E2E", "0109988776", "QinvoiceLite", "unsubscribed" }
                }
            };

            var xlsxResp = await client.PostAsJsonAsync("/api/v1/export/table.xlsx", exportPayload);
            Assert.Equal(HttpStatusCode.OK, xlsxResp.StatusCode);
            var xlsxBytes = await xlsxResp.Content.ReadAsByteArrayAsync();
            Assert.Equal(ZipMagic, xlsxBytes[..4]);
            using (var ms = new MemoryStream(xlsxBytes))
            using (var wb = new XLWorkbook(ms))
            {
                Assert.True(wb.Worksheets.Count >= 1);
            }

            var pdfResp = await client.PostAsJsonAsync("/api/v1/export/table.pdf", exportPayload);
            Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
            var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
            Assert.Equal(PdfMagic, pdfBytes[..5]);
        }
        finally
        {
            foreach (var suffix in new[] { "", "-wal", "-shm" })
                try { File.Delete(testDbPath + suffix); } catch { }
        }
    }
}
