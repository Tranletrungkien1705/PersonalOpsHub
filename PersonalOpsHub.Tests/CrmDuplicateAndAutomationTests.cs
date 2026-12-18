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
using PersonalOpsHub.Services;
using Xunit;

namespace PersonalOpsHub.Tests;

/// <summary>
/// Integration &amp; Service tests cho Duplicate Detection, Atomic Merge + Audit Trail,
/// Vietnam MST/Domain Enrichment, và CRM SLA Automation Rules + Dry-Run.
/// </summary>
public sealed class CrmDuplicateAndAutomationTests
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
    public void DeduplicateService_NormalizationAndTrigramSimilarity_WorkDeterministically()
    {
        Assert.Equal("0905123456", DeduplicateService.NormalizePhone("+84 905-123.456"));
        Assert.Equal("02743765228", DeduplicateService.NormalizePhone("0274 3765 228"));
        Assert.Equal("otodaiviet.vn", DeduplicateService.ExtractDomain("https://www.otodaiviet.vn/lien-he"));
        Assert.Equal("baobivsip.vn", DeduplicateService.ExtractDomain("", "contact@baobivsip.vn"));
        Assert.Equal(("0108451209001", "0108451209"), DeduplicateService.NormalizeTaxCode("0108451209-001"));

        var sim = DeduplicateService.ComputeTrigramSimilarity(
            "Công ty CP Ô tô Đại Việt Thủ Đô",
            "Cty CP O To Dai Viet Thu Do");
        Assert.True(sim >= 0.85, $"Expected trigram similarity >= 0.85, got {sim}");
    }

    [Fact]
    public async Task DuplicateDetection_AtomicMergeWithChildRelinkAndAudit_AndEnrich_EndToEnd()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_dedup_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(testDbPath);

            // 1. Guest RBAC guard -> 401
            using (var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false }))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/leads/duplicates")).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/customers/duplicates")).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync("/api/v1/leads/merge", new { })).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsync("/api/v1/leads/1/enrich", null)).StatusCode);
            }

            using var client = await CreateAuthenticatedClientAsync(factory);

            // 2. Scan duplicates (both /leads/duplicates and /customers/duplicates alias)
            var dupResp = await client.GetAsync("/api/v1/leads/duplicates?threshold=0.75");
            Assert.Equal(HttpStatusCode.OK, dupResp.StatusCode);

            int survivorId;
            int duplicateId;
            using (var dupDoc = JsonDocument.Parse(await dupResp.Content.ReadAsStringAsync()))
            {
                var clusters = dupDoc.RootElement.GetProperty("clusters");
                Assert.True(clusters.GetArrayLength() >= 3, "Expected at least 3 seeded duplicate clusters.");
                var firstCluster = clusters[0];
                Assert.True(firstCluster.GetProperty("similarityScore").GetDouble() >= 0.75);
                Assert.True(firstCluster.GetProperty("matchedFields").GetArrayLength() >= 1);
                survivorId = firstCluster.GetProperty("suggestedSurvivorId").GetInt32();
                var leadsArr = firstCluster.GetProperty("leads");
                duplicateId = leadsArr.EnumerateArray().First(x => x.GetProperty("id").GetInt32() != survivorId).GetProperty("id").GetInt32();
            }

            var aliasResp = await client.GetAsync("/api/v1/customers/duplicates?threshold=0.75");
            Assert.Equal(HttpStatusCode.OK, aliasResp.StatusCode);

            // 3. Create child records attached to duplicateId (outreach log, drip enrollment, freelance deal)
            var outreachResp = await client.PostAsJsonAsync($"/api/v1/lead-finder/leads/{duplicateId}/outreach", new
            {
                channel = "BrevoEmail",
                customNote = "Test outreach before merge"
            });
            Assert.Equal(HttpStatusCode.OK, outreachResp.StatusCode);

            var seqResp = await client.GetAsync("/api/v1/b2b-drip/sequences");
            Assert.Equal(HttpStatusCode.OK, seqResp.StatusCode);
            int seqId;
            using (var seqDoc = JsonDocument.Parse(await seqResp.Content.ReadAsStringAsync()))
            {
                seqId = seqDoc.RootElement[0].GetProperty("id").GetInt32();
            }
            var enrollResp = await client.PostAsJsonAsync("/api/v1/b2b-drip/enrollments", new
            {
                sequenceId = seqId,
                leadIds = new[] { duplicateId }
            });
            Assert.Equal(HttpStatusCode.OK, enrollResp.StatusCode);

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                db.FreelanceContractDeals.Add(new FreelanceContractDeal
                {
                    DealCode = "DEAL-MERGE-TEST",
                    SourceLeadId = duplicateId,
                    ProjectTitle = "Triển khai MiniDMS test relink",
                    ClientName = "Khách gộp trùng",
                    PipelineStage = "Lead",
                    Currency = "VND",
                    ContractValueVnd = 50_000_000m,
                    UpdatedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }

            // 4. Perform atomic merge with fieldOverrides
            var mergeResp = await client.PostAsJsonAsync("/api/v1/leads/merge", new
            {
                entityType = "Lead",
                survivorId,
                duplicateIds = new[] { duplicateId },
                fieldOverrides = new Dictionary<string, string>
                {
                    ["publicHotline"] = "1900 636 482",
                    ["notes"] = "Hồ sơ đã hợp nhất sạch dữ liệu"
                }
            });
            Assert.Equal(HttpStatusCode.OK, mergeResp.StatusCode);

            using (var mergeDoc = JsonDocument.Parse(await mergeResp.Content.ReadAsStringAsync()))
            {
                var root = mergeDoc.RootElement;
                Assert.True(root.GetProperty("auditRecordId").GetInt32() > 0);
                Assert.Equal(survivorId, root.GetProperty("survivorId").GetInt32());
                var relinked = root.GetProperty("relinkedCounts");
                Assert.True(relinked.GetProperty("outreachLogs").GetInt32() >= 1);
                Assert.True(relinked.GetProperty("dripEnrollments").GetInt32() >= 1);
                Assert.True(relinked.GetProperty("contractDeals").GetInt32() >= 1);
                Assert.Equal("1900 636 482", root.GetProperty("survivor").GetProperty("publicHotline").GetString());
            }

            // Verify DB state: duplicate marked merged, child rows relinked, MergeAuditRecord saved
            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var mergedDup = await db.B2bLeads.AsNoTracking().FirstAsync(x => x.Id == duplicateId);
                Assert.Equal("merged", mergedDup.Stage);
                Assert.Equal(survivorId, mergedDup.MergedIntoLeadId);

                var audit = await db.MergeAuditRecords.AsNoTracking().FirstOrDefaultAsync(x => x.SurvivorId == survivorId);
                Assert.NotNull(audit);

                var relinkedDeal = await db.FreelanceContractDeals.AsNoTracking().FirstAsync(x => x.DealCode == "DEAL-MERGE-TEST");
                Assert.Equal(survivorId, relinkedDeal.SourceLeadId);
            }

            // 5. Enrich survivor lead (deterministic Vietnam MST/domain/contact enrichment)
            var enrichResp = await client.PostAsync($"/api/v1/leads/{survivorId}/enrich", null);
            Assert.Equal(HttpStatusCode.OK, enrichResp.StatusCode);
            using (var enrDoc = JsonDocument.Parse(await enrichResp.Content.ReadAsStringAsync()))
            {
                var root = enrDoc.RootElement;
                Assert.NotNull(root.GetProperty("lead").GetProperty("enrichedAtUtc").GetString());
                var meta = root.GetProperty("metadata");
                Assert.Equal("VietnamMST+DomainDeterministic", meta.GetProperty("enrichmentSource").GetString());
                Assert.True(meta.GetProperty("confidenceScore").GetDouble() >= 0.8);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) { try { File.Delete(testDbPath); } catch { } }
        }
    }

    [Fact]
    public async Task AutomationRulesCrud_DryRun_AndSlaEscalationPolicies_EndToEnd()
    {
        var testDbPath = Path.Combine(Path.GetTempPath(), $"personalops_auto_{Guid.NewGuid():N}.db");
        try
        {
            await using var factory = CreateFactory(testDbPath);

            using (var anon = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false }))
            {
                Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/automation-rules")).StatusCode);
                Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/v1/sla-policies/0/escalations")).StatusCode);
            }

            using var client = await CreateAuthenticatedClientAsync(factory);

            // 1. Seeded rules & SLA policies visible
            var listResp = await client.GetAsync("/api/v1/automation-rules");
            Assert.Equal(HttpStatusCode.OK, listResp.StatusCode);
            using (var listDoc = JsonDocument.Parse(await listResp.Content.ReadAsStringAsync()))
            {
                Assert.True(listDoc.RootElement.GetArrayLength() >= 4);
            }

            // 2. Create custom rule
            var createResp = await client.PostAsJsonAsync("/api/v1/automation-rules", new UpsertAutomationRuleRequest
            {
                Name = "Test SLA Lead Hot > 12h",
                TriggerEvent = "LeadIdleSla",
                Priority = 5,
                IsActive = true,
                Description = "Quy tắc test tự động hóa",
                Conditions =
                [
                    new RuleConditionItem { Field = "tier", Op = "eq", Value = "Hot" },
                    new RuleConditionItem { Field = "idleHours", Op = "gte", Value = "12" }
                ],
                Actions =
                [
                    new RuleActionItem { Type = "escalate_sla", Target = "SalesLead", Value = "Quá 12h chưa xử lý" }
                ]
            });
            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);

            int ruleId;
            using (var cDoc = JsonDocument.Parse(await createResp.Content.ReadAsStringAsync()))
            {
                ruleId = cDoc.RootElement.GetProperty("id").GetInt32();
                Assert.Equal(0, cDoc.RootElement.GetProperty("executionCount").GetInt32());
            }

            // 3. Update rule
            var updateResp = await client.PutAsJsonAsync($"/api/v1/automation-rules/{ruleId}", new UpsertAutomationRuleRequest
            {
                Name = "Test SLA Lead Hot > 12h (Updated)",
                TriggerEvent = "LeadIdleSla",
                Priority = 2,
                IsActive = true,
                Description = "Đã cập nhật",
                Conditions = [new RuleConditionItem { Field = "tier", Op = "eq", Value = "Hot" }],
                Actions = [new RuleActionItem { Type = "escalate_sla", Target = "Director", Value = "Cảnh báo Director" }]
            });
            Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

            // 4. Dry-run must match leads WITHOUT incrementing executionCount
            var dryResp = await client.PostAsync($"/api/v1/automation-rules/{ruleId}/dry-run", null);
            Assert.Equal(HttpStatusCode.OK, dryResp.StatusCode);
            using (var dryDoc = JsonDocument.Parse(await dryResp.Content.ReadAsStringAsync()))
            {
                Assert.True(dryDoc.RootElement.GetProperty("isDryRun").GetBoolean());
                Assert.True(dryDoc.RootElement.GetProperty("matchedCount").GetInt32() >= 1);
            }

            using (var scope = factory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var ruleAfterDry = await db.AutomationRules.AsNoTracking().FirstAsync(r => r.Id == ruleId);
                Assert.Equal(0, ruleAfterDry.ExecutionCount);
            }

            // 5. SLA escalation GET & POST
            var slaGetResp = await client.GetAsync("/api/v1/sla-policies/0/escalations");
            Assert.Equal(HttpStatusCode.OK, slaGetResp.StatusCode);

            var slaPostResp = await client.PostAsJsonAsync("/api/v1/sla-policies/0/escalations", new UpsertSlaEscalationRequest
            {
                PolicyName = "SLA E2E Test > 12h",
                ThresholdHours = 12,
                EscalationLevel = 2,
                EscalateToRole = "Director",
                NotifyChannel = "InApp",
                TargetStage = "new",
                EvaluateNow = true
            });
            Assert.Equal(HttpStatusCode.OK, slaPostResp.StatusCode);
            using (var slaDoc = JsonDocument.Parse(await slaPostResp.Content.ReadAsStringAsync()))
            {
                Assert.True(slaDoc.RootElement.GetProperty("breachedCount").GetInt32() >= 1);
                Assert.True(slaDoc.RootElement.GetProperty("escalationsCreated").GetInt32() >= 1);
            }

            // 6. Delete created rule
            var delResp = await client.DeleteAsync($"/api/v1/automation-rules/{ruleId}");
            Assert.Equal(HttpStatusCode.NoContent, delResp.StatusCode);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(testDbPath)) { try { File.Delete(testDbPath); } catch { } }
        }
    }
}
