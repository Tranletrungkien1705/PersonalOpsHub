using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using Xunit;

namespace PersonalOpsHub.Tests;

/// <summary>
/// Integration tests cho BI Scheduled Pulse &amp; Threshold Alerts, Cross-Drilldown + HMAC Snapshot Expiry,
/// Shift Conflict Validator, Multi-step Leave/OT Approval, và 3-Step Payout Lock Immutability + ESS.
/// </summary>
public sealed class BiPulseAndHrOpsTests
{
    private const string TestAdminEmail = "admin@personalopshub.vn";
    private const string TestAdminPassword = "TestAdmin#2026!";

    private static WebApplicationFactory<Program> CreateFactory(string testDbPath)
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
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var loginResp = await client.PostAsJsonAsync("/api/v1/auth/login", new LoginRequest
        {
            Email = TestAdminEmail,
            Password = TestAdminPassword
        });
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        return client;
    }

    [Fact]
    public async Task BiPulses_And_ThresholdAlerts_CrudEvaluateSendTestAndEvents_WorkEndToEnd()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_bi_pulse_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(testDbPath);

            using (var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false }))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/bi/pulses")).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/bi/alert-rules")).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/bi/alert-rules/events")).StatusCode);
            }

            using var client = await CreateAuthenticatedClientAsync(factory);

            // 1. Seeded pulses & create/update/send-test/delete
            var pulsesResp = await client.GetAsync("/api/v1/bi/pulses");
            Assert.Equal(HttpStatusCode.OK, pulsesResp.StatusCode);
            using (var doc = JsonDocument.Parse(await pulsesResp.Content.ReadAsStringAsync()))
            {
                Assert.True(doc.RootElement.GetProperty("items").GetArrayLength() >= 3);
            }

            var createPulseResp = await client.PostAsJsonAsync("/api/v1/bi/pulses", new UpsertPulseSubscriptionRequest
            {
                Name = "Test Daily Cashflow Pulse",
                ReportScope = "CashflowBi",
                Schedule = PulseSchedule.Daily,
                RunHourUtc = 2,
                Channel = "InApp",
                Recipients = "owner@personalopshub.vn",
                IncludedMetrics = new List<string> { "RunwayMonths", "TotalIncomeVnd" },
                IsEnabled = true
            });
            Assert.Equal(HttpStatusCode.Created, createPulseResp.StatusCode);

            int pulseId;
            using (var createdDoc = JsonDocument.Parse(await createPulseResp.Content.ReadAsStringAsync()))
            {
                pulseId = createdDoc.RootElement.GetProperty("id").GetInt32();
            }

            var updatePulseResp = await client.PutAsJsonAsync($"/api/v1/bi/pulses/{pulseId}", new UpsertPulseSubscriptionRequest
            {
                Name = "Updated Daily Cashflow Pulse",
                ReportScope = "ExecutiveOverview",
                Schedule = PulseSchedule.Weekly,
                RunHourUtc = 3,
                DayOfWeekOrMonth = 2,
                Channel = "Email",
                Recipients = "cfo@personalopshub.vn",
                IsEnabled = true
            });
            Assert.Equal(HttpStatusCode.OK, updatePulseResp.StatusCode);

            var sendTestResp = await client.PostAsync($"/api/v1/bi/pulses/{pulseId}/send-test", null);
            Assert.Equal(HttpStatusCode.OK, sendTestResp.StatusCode);
            using (var testDoc = JsonDocument.Parse(await sendTestResp.Content.ReadAsStringAsync()))
            {
                Assert.Equal("PulseTestSent", testDoc.RootElement.GetProperty("eventLog").GetProperty("eventType").GetString());
                Assert.False(string.IsNullOrWhiteSpace(testDoc.RootElement.GetProperty("digest").GetProperty("summaryText").GetString()));
            }

            // 2. Threshold alert rules: create rule guaranteed to trigger (RunwayMonths >= 0) & evaluate
            var createRuleResp = await client.PostAsJsonAsync("/api/v1/bi/alert-rules", new UpsertThresholdAlertRuleRequest
            {
                RuleName = "Test Guaranteed Trigger Runway >= 0",
                MetricKey = "RunwayMonths",
                Operator = "GTE",
                ThresholdValue = 0m,
                Severity = "Warning",
                Channel = "InApp",
                CooldownMinutes = 15,
                IsEnabled = true,
                Description = "Smoke trigger verification"
            });
            Assert.Equal(HttpStatusCode.Created, createRuleResp.StatusCode);

            var evalResp = await client.PostAsync("/api/v1/bi/alert-rules/evaluate", null);
            Assert.Equal(HttpStatusCode.OK, evalResp.StatusCode);
            using (var evalDoc = JsonDocument.Parse(await evalResp.Content.ReadAsStringAsync()))
            {
                Assert.True(evalDoc.RootElement.GetProperty("triggeredCount").GetInt32() >= 1);
            }

            var eventsResp = await client.GetAsync("/api/v1/bi/alert-rules/events?limit=20");
            Assert.Equal(HttpStatusCode.OK, eventsResp.StatusCode);
            using (var evDoc = JsonDocument.Parse(await eventsResp.Content.ReadAsStringAsync()))
            {
                var items = evDoc.RootElement.GetProperty("items");
                Assert.Contains(items.EnumerateArray(), e => e.GetProperty("eventType").GetString() == "PulseTestSent");
                Assert.Contains(items.EnumerateArray(), e => e.GetProperty("eventType").GetString() == "ThresholdTriggered");
            }

            var delPulseResp = await client.DeleteAsync($"/api/v1/bi/pulses/{pulseId}");
            Assert.Equal(HttpStatusCode.NoContent, delPulseResp.StatusCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath))
            {
                try { File.Delete(testDbPath); }
                catch (IOException ex) { Console.Error.WriteLine($"Cleanup skipped for {testDbPath}: {ex.Message}"); }
            }
        }
    }

    [Fact]
    public async Task BiDrilldown_And_SignedSnapshot_VerifyHmacAndExpiry()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_bi_snap_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(testDbPath);
            using var client = await CreateAuthenticatedClientAsync(factory);

            // 1. Cross-drilldown by channel & month
            var channelDrill = await client.GetAsync("/api/v1/bi/drilldown?metric=revenue&dimension=channel&value=Shopee");
            Assert.Equal(HttpStatusCode.OK, channelDrill.StatusCode);
            using (var doc = JsonDocument.Parse(await channelDrill.Content.ReadAsStringAsync()))
            {
                Assert.Equal("Shopee", doc.RootElement.GetProperty("value").GetString());
                Assert.True(doc.RootElement.GetProperty("totalCount").GetInt32() >= 1);
                Assert.True(doc.RootElement.GetProperty("breakdown").GetArrayLength() >= 1);
            }

            var cashflowDrill = await client.GetAsync("/api/v1/bi/drilldown?metric=cashflow&dimension=sourceCategory&value=PartTimeFreelance");
            Assert.Equal(HttpStatusCode.OK, cashflowDrill.StatusCode);
            using (var doc = JsonDocument.Parse(await cashflowDrill.Content.ReadAsStringAsync()))
            {
                Assert.True(doc.RootElement.GetProperty("totalAmountVnd").GetDecimal() > 0);
            }

            // 2. Saved views endpoint from VinaCore.Core
            var saveViewResp = await client.PostAsJsonAsync("/api/v1/saved-views", new
            {
                appCode = "PersonalOpsHub",
                screenKey = "dashboard-overview",
                name = "Kênh Shopee ưu tiên",
                filtersJson = "{\"channel\":\"Shopee\"}",
                isPinned = true
            });
            Assert.Equal(HttpStatusCode.Created, saveViewResp.StatusCode);

            var listViewsResp = await client.GetAsync("/api/v1/saved-views?appCode=PersonalOpsHub&screenKey=dashboard-overview");
            Assert.Equal(HttpStatusCode.OK, listViewsResp.StatusCode);
            using (var svDoc = JsonDocument.Parse(await listViewsResp.Content.ReadAsStringAsync()))
            {
                Assert.True(svDoc.RootElement.GetProperty("items").GetArrayLength() >= 1);
            }

            // 3. Create HMAC-signed expiring snapshot & verify anonymous read + tamper rejection + expiry (410 Gone)
            var snapCreateResp = await client.PostAsJsonAsync("/api/v1/bi/snapshots", new CreateBiSnapshotRequest
            {
                Title = "Báo cáo Q1 Read-Only",
                Scope = "dashboard",
                Filters = new { channel = "Shopee" },
                Payload = new { totalRevenue = 125_000_000 },
                ExpiresInHours = 24
            });
            Assert.Equal(HttpStatusCode.OK, snapCreateResp.StatusCode);

            string token;
            string snapshotCode;
            using (var sDoc = JsonDocument.Parse(await snapCreateResp.Content.ReadAsStringAsync()))
            {
                token = sDoc.RootElement.GetProperty("token").GetString()!;
                snapshotCode = sDoc.RootElement.GetProperty("snapshotCode").GetString()!;
            }

            using var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
            var validGet = await anon.GetAsync($"/api/v1/bi/snapshots/{Uri.EscapeDataString(token)}");
            Assert.Equal(HttpStatusCode.OK, validGet.StatusCode);
            using (var gDoc = JsonDocument.Parse(await validGet.Content.ReadAsStringAsync()))
            {
                Assert.True(gDoc.RootElement.GetProperty("readOnly").GetBoolean());
                Assert.Equal("Báo cáo Q1 Read-Only", gDoc.RootElement.GetProperty("title").GetString());
            }

            // Tampered signature -> 401
            var tampered = token[..^2] + (token.EndsWith("AA", StringComparison.Ordinal) ? "BB" : "AA");
            var tamperedGet = await anon.GetAsync($"/api/v1/bi/snapshots/{Uri.EscapeDataString(tampered)}");
            Assert.Equal(HttpStatusCode.Unauthorized, tamperedGet.StatusCode);

            // Expire snapshot in DB -> 410 Gone
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var row = await db.BiReportSnapshots.FirstAsync(s => s.SnapshotCode == snapshotCode);
                row.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-5);
                await db.SaveChangesAsync();
            }

            var expiredGet = await anon.GetAsync($"/api/v1/bi/snapshots/{Uri.EscapeDataString(token)}");
            Assert.Equal(HttpStatusCode.Gone, expiredGet.StatusCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath))
            {
                try { File.Delete(testDbPath); }
                catch (IOException ex) { Console.Error.WriteLine($"Cleanup skipped for {testDbPath}: {ex.Message}"); }
            }
        }
    }

    [Fact]
    public async Task HrOps_ShiftConflictDetection_LeaveApproval_And_PayoutLock3StepImmutability()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_hrops_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(testDbPath);
            using var client = await CreateAuthenticatedClientAsync(factory);

            // 1. Shift conflict detection against existing shift and against leave request
            var conflictWindowStart = DateTime.UtcNow.Date.AddDays(10).AddHours(1);
            var conflictWindowEnd = DateTime.UtcNow.Date.AddDays(10).AddHours(9);

            var createShiftOk = await client.PostAsJsonAsync("/api/v1/hr/shifts", new CreateShiftRequest
            {
                MemberCode = "OPS-001",
                ProjectCode = "CORE-API",
                StartUtc = conflictWindowStart,
                EndUtc = conflictWindowEnd,
                ShiftType = "Regular",
                RejectOnConflict = true
            });
            Assert.Equal(HttpStatusCode.Created, createShiftOk.StatusCode);

            var overlapCheck = await client.PostAsJsonAsync("/api/v1/hr/shifts/validate-conflicts", new ValidateShiftConflictRequest
            {
                MemberCode = "OPS-001",
                StartUtc = conflictWindowStart.AddHours(2),
                EndUtc = conflictWindowEnd.AddHours(2)
            });
            Assert.Equal(HttpStatusCode.OK, overlapCheck.StatusCode);
            using (var ovDoc = JsonDocument.Parse(await overlapCheck.Content.ReadAsStringAsync()))
            {
                Assert.True(ovDoc.RootElement.GetProperty("hasConflict").GetBoolean());
                Assert.True(ovDoc.RootElement.GetProperty("conflictCount").GetInt32() >= 1);
            }

            var rejectOverlapCreate = await client.PostAsJsonAsync("/api/v1/hr/shifts", new CreateShiftRequest
            {
                MemberCode = "OPS-001",
                ProjectCode = "DUP-SHIFT",
                StartUtc = conflictWindowStart.AddHours(1),
                EndUtc = conflictWindowEnd.AddHours(-1),
                RejectOnConflict = true
            });
            Assert.Equal(HttpStatusCode.Conflict, rejectOverlapCreate.StatusCode);

            // 2. Multi-step leave request approval & leave balance deduction
            var leaveStart = DateTime.UtcNow.Date.AddDays(20).AddHours(1);
            var leaveEnd = DateTime.UtcNow.Date.AddDays(20).AddHours(9);
            var createLeaveResp = await client.PostAsJsonAsync("/api/v1/hr/leave-requests", new CreateLeaveOvertimeRequest
            {
                MemberCode = "OPS-002",
                RequestType = "AnnualLeave",
                StartUtc = leaveStart,
                EndUtc = leaveEnd,
                DaysRequested = 1m,
                HoursRequested = 8m,
                Reason = "Nghỉ phép việc riêng test",
                AutoSubmit = false
            });
            Assert.Equal(HttpStatusCode.Created, createLeaveResp.StatusCode);

            int leaveId;
            using (var lDoc = JsonDocument.Parse(await createLeaveResp.Content.ReadAsStringAsync()))
            {
                leaveId = lDoc.RootElement.GetProperty("id").GetInt32();
                Assert.Equal("Draft", lDoc.RootElement.GetProperty("approvalStage").GetString());
            }

            // Cannot skip directly to approve-cfo from Draft -> 409 Conflict
            var skipStep = await client.PostAsJsonAsync($"/api/v1/hr/leave-requests/{leaveId}/advance-approval", new AdvanceLeaveApprovalRequest { Action = "approve-cfo" });
            Assert.Equal(HttpStatusCode.Conflict, skipStep.StatusCode);

            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/hr/leave-requests/{leaveId}/advance-approval", new AdvanceLeaveApprovalRequest { Action = "submit" })).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.PostAsJsonAsync($"/api/v1/hr/leave-requests/{leaveId}/advance-approval", new AdvanceLeaveApprovalRequest { Action = "approve-hr" })).StatusCode);
            var cfoLeave = await client.PostAsJsonAsync($"/api/v1/hr/leave-requests/{leaveId}/advance-approval", new AdvanceLeaveApprovalRequest { Action = "approve-cfo" });
            Assert.Equal(HttpStatusCode.OK, cfoLeave.StatusCode);
            using (var finDoc = JsonDocument.Parse(await cfoLeave.Content.ReadAsStringAsync()))
            {
                Assert.Equal("Approved", finDoc.RootElement.GetProperty("approvalStage").GetString());
            }

            // 3. 3-step Payout Lock Approval Chain (submit-lock -> approve-hr -> approve-cfo) & Immutability
            var createBatchResp = await client.PostAsJsonAsync("/api/v1/hr/payout-locks", new CreatePayoutLockBatchRequest
            {
                PeriodMonth = "2026-11",
                Title = "Kỳ chi trả test bất biến 2026-11",
                Lines = new List<CreatePayoutLineDto>
                {
                    new() { MemberCode = "OPS-001", WorkingDays = 22m, OvertimeHours = 4m, BonusVnd = 500_000m },
                    new() { MemberCode = "OPS-002", WorkingDays = 20m, OvertimeHours = 0m, BonusVnd = 0m }
                }
            });
            Assert.Equal(HttpStatusCode.Created, createBatchResp.StatusCode);

            int batchId;
            using (var bDoc = JsonDocument.Parse(await createBatchResp.Content.ReadAsStringAsync()))
            {
                batchId = bDoc.RootElement.GetProperty("batch").GetProperty("id").GetInt32();
                Assert.Equal("Draft", bDoc.RootElement.GetProperty("batch").GetProperty("lockState").GetString());
            }

            // Out-of-order approve-hr from Draft -> 409 Conflict
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hr/payout-locks/{batchId}/approve-hr", new { })).StatusCode);

            // Step 1: submit-lock -> PendingHr
            var step1 = await client.PostAsJsonAsync($"/api/v1/hr/payout-locks/{batchId}/submit-lock", new { comment = "Submit lock" });
            Assert.Equal(HttpStatusCode.OK, step1.StatusCode);
            using (var s1Doc = JsonDocument.Parse(await step1.Content.ReadAsStringAsync()))
            {
                Assert.Equal("PendingHr", s1Doc.RootElement.GetProperty("lockState").GetString());
            }

            // Step 2: approve-hr -> PendingCfo
            var step2 = await client.PostAsJsonAsync($"/api/v1/hr/payout-locks/{batchId}/approve-hr", new { comment = "HR approved" });
            Assert.Equal(HttpStatusCode.OK, step2.StatusCode);
            using (var s2Doc = JsonDocument.Parse(await step2.Content.ReadAsStringAsync()))
            {
                Assert.Equal("PendingCfo", s2Doc.RootElement.GetProperty("lockState").GetString());
            }

            // Step 3: approve-cfo -> Locked + Immutable
            var step3 = await client.PostAsJsonAsync($"/api/v1/hr/payout-locks/{batchId}/approve-cfo", new { comment = "CFO locked" });
            Assert.Equal(HttpStatusCode.OK, step3.StatusCode);
            using (var s3Doc = JsonDocument.Parse(await step3.Content.ReadAsStringAsync()))
            {
                Assert.Equal("Locked", s3Doc.RootElement.GetProperty("lockState").GetString());
                Assert.True(s3Doc.RootElement.GetProperty("isImmutable").GetBoolean());
                Assert.False(string.IsNullOrWhiteSpace(s3Doc.RootElement.GetProperty("contentSha256").GetString()));
            }

            // Immutability check: any mutation/reject/delete after Locked MUST return 409 Conflict
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hr/payout-locks/{batchId}/submit-lock", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hr/payout-locks/{batchId}/approve-hr", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hr/payout-locks/{batchId}/approve-cfo", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync($"/api/v1/hr/payout-locks/{batchId}/reject", new { })).StatusCode);
            Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/v1/hr/payout-locks/{batchId}")).StatusCode);

            // 4. ESS endpoints
            var essPayslips = await client.GetAsync("/api/v1/hr/ess/my-payslips?memberCode=OPS-001");
            Assert.Equal(HttpStatusCode.OK, essPayslips.StatusCode);
            using (var epDoc = JsonDocument.Parse(await essPayslips.Content.ReadAsStringAsync()))
            {
                Assert.True(epDoc.RootElement.GetProperty("items").GetArrayLength() >= 2);
            }

            var essBalance = await client.GetAsync("/api/v1/hr/ess/my-leave-balance?memberCode=OPS-002");
            Assert.Equal(HttpStatusCode.OK, essBalance.StatusCode);
            using (var ebDoc = JsonDocument.Parse(await essBalance.Content.ReadAsStringAsync()))
            {
                Assert.Equal("OPS-002", ebDoc.RootElement.GetProperty("member").GetProperty("memberCode").GetString());
                Assert.Equal(3m, ebDoc.RootElement.GetProperty("member").GetProperty("usedDays").GetDecimal());
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath))
            {
                try { File.Delete(testDbPath); }
                catch (IOException ex) { Console.Error.WriteLine($"Cleanup skipped for {testDbPath}: {ex.Message}"); }
            }
        }
    }
}
