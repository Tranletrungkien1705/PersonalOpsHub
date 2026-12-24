using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;
using Xunit;

namespace PersonalOpsHub.Tests;

/// <summary>Không chỗ nào được báo đã gửi khi nơi nhận chưa xác nhận. Mọi lời gọi ra ngoài đều bị chặn bằng handler giả.</summary>
[Collection("VinaProcessEnvironment")]
public sealed class SendOutcomeTests
{
    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> reply) : HttpMessageHandler, IHttpClientFactory
    {
        public int Calls;
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(reply(request));
        }
    }

    private sealed class Env : IDisposable
    {
        private readonly List<(string, string?)> _old = new();
        public Env(params (string Name, string? Value)[] vars)
        {
            foreach (var (name, value) in vars)
            {
                _old.Add((name, Environment.GetEnvironmentVariable(name)));
                Environment.SetEnvironmentVariable(name, value);
            }
        }
        public void Dispose() => _old.ForEach(x => Environment.SetEnvironmentVariable(x.Item1, x.Item2));
    }

    private static Env CrmOn() => new(("B2B_LIVE_CRM_SYNC", "true"), ("MINIDMS_SYNC_URL", "https://dms.example.test/sync"));

    private static async Task<(SqliteConnection Conn, AppDbContext Db, B2bLead Lead)> NewDbAsync()
    {
        var conn = new SqliteConnection("Data Source=:memory:");
        await conn.OpenAsync();
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        await db.Database.EnsureCreatedAsync();
        var lead = new B2bLead { CompanyName = "Công ty Thử", TaxCode = "0100000001" };
        db.B2bLeads.Add(lead);
        await db.SaveChangesAsync();
        return (conn, db, lead);
    }

    [Theory]
    [InlineData(200, "{\"id\":7}", "Synced")]
    [InlineData(202, "", "Pending")]
    [InlineData(404, "", "Failed")]
    [InlineData(200, "<html>Đăng nhập</html>", "Failed")]
    [InlineData(200, "{\"ok\":false}", "Failed")]
    [InlineData(0, "", "Failed")]
    public async Task Crm_OnlySynced_WhenReceiverConfirms(int http, string body, string expected)
    {
        using var env = CrmOn();
        var (conn, db, lead) = await NewDbAsync();
        await using var _c = conn;
        await using var _d = db;
        string? statusWhileSending = null;
        var stub = new Stub(_ =>
        {
            statusWhileSending = db.B2bOutreachLogs.AsNoTracking().Single().Status;
            if (http == 0) throw new HttpRequestException("mất mạng");
            return new HttpResponseMessage((HttpStatusCode)http) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        });
        var res = await new B2bLeadFinderService(stub, NullLogger<B2bLeadFinderService>.Instance)
            .SyncToCrmAsync(db, lead, new B2bSyncCrmRequest { TargetCrm = "MiniDMS" });

        Assert.Equal(expected, res.Status);
        Assert.Equal("Pending", statusWhileSending);
        var saved = await db.B2bLeads.AsNoTracking().SingleAsync();
        Assert.Equal(expected == "Synced", saved.SyncedToCrm);
        Assert.Equal(expected == "Synced" ? "MiniDMS" : "", saved.SyncedCrmTarget ?? "");
        Assert.Equal(expected, (await db.B2bOutreachLogs.AsNoTracking().SingleAsync()).Status);
    }

    [Theory]
    [InlineData(null, "https://dms.example.test/sync")]
    [InlineData("true", null)]
    [InlineData("true", "không phải địa chỉ")]
    public async Task Crm_OffOrNoValidAddress_ChangesNothing(string? flag, string? url)
    {
        using var env = new Env(("B2B_LIVE_CRM_SYNC", flag), ("MINIDMS_SYNC_URL", url));
        var (conn, db, lead) = await NewDbAsync();
        await using var _c = conn;
        await using var _d = db;
        var stub = new Stub(_ => new HttpResponseMessage(HttpStatusCode.OK));
        var res = await new B2bLeadFinderService(stub, NullLogger<B2bLeadFinderService>.Instance)
            .SyncToCrmAsync(db, lead, new B2bSyncCrmRequest { TargetCrm = "MiniDMS" });
        Assert.Equal("Disabled", res.Status);
        Assert.Equal(0, stub.Calls);
        Assert.False((await db.B2bLeads.AsNoTracking().SingleAsync()).SyncedToCrm);
        Assert.Empty(await db.B2bOutreachLogs.ToListAsync());
    }

    [Fact]
    public async Task Rule_SendsThroughSameFunction_StopsAfterThreeFailures_AndNeverResendsConfirmed()
    {
        using var env = CrmOn();
        var (conn, db, lead) = await NewDbAsync();
        await using var _c = conn;
        await using var _d = db;
        db.AutomationRules.Add(new AutomationRule
        {
            Name = "Gửi DMS", TriggerEvent = "LeadIdleSla", IsActive = true, ConditionsJson = "[]",
            ActionsJson = "[{\"type\":\"sync_crm\",\"target\":\"MiniDMS\"}]"
        });
        await db.SaveChangesAsync();
        var code = HttpStatusCode.InternalServerError;
        var stub = new Stub(_ => new HttpResponseMessage(code) { Content = new StringContent("{}", Encoding.UTF8, "application/json") });
        var rules = new AutomationRuleService(db, NullLogger<AutomationRuleService>.Instance, new B2bLeadFinderService(stub, NullLogger<B2bLeadFinderService>.Instance));

        for (var i = 0; i < 5; i++) await rules.EvaluateRulesAsync("LeadIdleSla");
        Assert.Equal(3, stub.Calls);
        Assert.False((await db.B2bLeads.AsNoTracking().SingleAsync()).SyncedToCrm);
        Assert.Contains(await db.RuleExecutionLogs.AsNoTracking().ToListAsync(), x => x.Status == "Failed");

        foreach (var old in db.B2bOutreachLogs) old.CreatedAt = DateTime.UtcNow.AddDays(-2);
        await db.SaveChangesAsync();
        code = HttpStatusCode.OK;
        for (var i = 0; i < 3; i++) await rules.EvaluateRulesAsync("LeadIdleSla");
        Assert.Equal(4, stub.Calls);
        Assert.True((await db.B2bLeads.AsNoTracking().SingleAsync()).SyncedToCrm);
    }

    [Fact]
    public async Task Drip_KeepsStepWhenBrevoFails_LimitsRetries_AndAdvancesOnlyWhenAccepted()
    {
        using var env = new Env(("BREVO_API_KEY", "khoa-gia-chi-de-test"));
        var path = Path.Combine(Path.GetTempPath(), $"personalops_send_{Guid.NewGuid():N}.db");
        var ok = false;
        var stub = new Stub(_ => new HttpResponseMessage(ok ? HttpStatusCode.Created : HttpStatusCode.BadGateway) { Content = new StringContent("{}") });
        try
        {
            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
            {
                b.UseEnvironment("Testing");
                b.UseSetting("ConnectionStrings:DefaultConnection", $"Data Source={path}");
                b.UseSetting("Auth:AdminEmail", "send-test@example.test");
                b.UseSetting("Auth:AdminPassword", "Send-Test-Pass-123");
                b.ConfigureTestServices(s => s.AddSingleton<IHttpClientFactory>(stub));
            });
            using var admin = factory.CreateClient();
            (await admin.PostAsJsonAsync("/api/v1/auth/login", new { email = "send-test@example.test", password = "Send-Test-Pass-123" })).EnsureSuccessStatusCode();
            var seqId = (await admin.GetFromJsonAsync<JsonElement>("/api/v1/b2b-drip/sequences")).EnumerateArray().First().GetProperty("id").GetInt32();

            async Task<int> EnrollAsync(string mail)
            {
                var r = await admin.PostAsJsonAsync("/api/v1/b2b-drip/enrollments", new { sequenceId = seqId, companyName = $"Công ty {mail}", recipientEmail = mail, networkCode = "VC-HN" });
                r.EnsureSuccessStatusCode();
                return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("enrollments")[0].GetProperty("id").GetInt32();
            }
            async Task<(HttpStatusCode Http, JsonElement Json)> AdvanceAsync(int id)
            {
                var r = await admin.PostAsync($"/api/v1/b2b-drip/enrollments/{id}/advance-step", null);
                return (r.StatusCode, await r.Content.ReadFromJsonAsync<JsonElement>());
            }

            var bad = await EnrollAsync("loi@example.test");
            var before = stub.Calls;
            for (var i = 0; i < 3; i++)
            {
                var res = await AdvanceAsync(bad);
                Assert.Equal(HttpStatusCode.Conflict, res.Http);
                Assert.Equal("SEND_FAILED", res.Json.GetProperty("code").GetString());
                Assert.Equal(0, res.Json.GetProperty("enrollment").GetProperty("currentStep").GetInt32());
            }
            Assert.Equal("SEND_RETRY_LIMIT", (await AdvanceAsync(bad)).Json.GetProperty("code").GetString());
            Assert.Equal(before + 3, stub.Calls);

            ok = true;
            var good = await AdvanceAsync(await EnrollAsync("dat@example.test"));
            Assert.Equal(HttpStatusCode.OK, good.Http);
            Assert.Equal(1, good.Json.GetProperty("enrollment").GetProperty("currentStep").GetInt32());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Theory]
    [InlineData(12, "TK-202612070012", true)]
    [InlineData(12, "TK-202612070013", false)]
    [InlineData(12, "TK-106819044120", false)]
    [InlineData(12, "106819044120", false)]
    [InlineData(12, "", false)]
    public void TemporaryCustomsNumber_IsRecognisedOnlyByExactGeneratedForm(int id, string number, bool expected)
        => Assert.Equal(expected, ShipmentLedgerService.IsTemporaryCustomsNumber(id, number));

    [Theory]
    [InlineData(12, "LOT-X", "1C26TVC-00000012", true)]
    [InlineData(12, "LOT-X", "HKD25-00000012", true)]
    [InlineData(12, "LOT-X", "1C26TVC-00000013", false)]
    [InlineData(12, "LOT-X", "1C26TAA-00000012", false)]
    [InlineData(12, "LOT-X", "", false)]
    public void TemporaryInvoiceNumber_IsRecognisedOnlyByExactGeneratedForm(int id, string code, string number, bool expected)
        => Assert.Equal(expected, ShipmentLedgerService.IsTemporaryInvoiceNumber(id, code, number));
}
