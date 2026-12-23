using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;
using Xunit;

namespace PersonalOpsHub.Tests;

public class ExternalFeedParsingTests
{
    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler, IHttpClientFactory
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(responder(request));
        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task ScanPartTimeLeads_ReadsArbeitnowFeedLargerThan2Mb()
    {
        await using var conn = new SqliteConnection("DataSource=:memory:");
        conn.Open();
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(conn).Options);
        db.Database.EnsureCreated();

        var feed = JsonSerializer.Serialize(new
        {
            data = new[] { new { title = ".NET React Developer", company_name = "Big Feed GmbH", url = "https://www.arbeitnow.com/jobs/big-feed-1", location = "Berlin", remote = true, tags = new[] { "C#" }, description = new string('x', 2_300_000) } }
        });
        var http = new Stub(r => r.RequestUri!.Host == "www.arbeitnow.com" ? Json(feed) : new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        var runner = new JobRunnerService(db, http, new EmailCampaignService(db, http, NullLogger<EmailCampaignService>.Instance),
            new UrlSafetyValidator(NullLogger<UrlSafetyValidator>.Instance), NullLogger<JobRunnerService>.Instance);

        var result = await runner.ScanPartTimeLeadsAsync(".NET, React");

        Assert.Contains(result.NewLeads, l => l.Company == "Big Feed GmbH" && l.Source == "Arbeitnow Live");
    }

    [Theory]
    [InlineData("[\"#Deal\", #SaleTết, \"#Live\"]")] // no quotes
    [InlineData("[\"#Deal\", #SaleTết\", \"#Live\"]")] // opening quote missing
    [InlineData("[\"#Deal\", \"#SaleTết\", \"#Live\"]")] // valid
    public async Task AiStudio_KeepsScriptWhenModelForgetsQuotesAroundHashtag(string hashtags)
    {
        var scenes = string.Join(",", Enumerable.Range(1, 5).Select(i =>
            $"{{\"index\":{i},\"startSec\":{i * 5},\"endSec\":{i * 5 + 5},\"phase\":\"P{i}\",\"headline\":\"Kịch bản AI {i}, #hot\",\"caption\":\"c\",\"voiceoverVi\":\"v\",\"visualCue\":\"q\",\"badgeText\":\"b\",\"accentHex\":\"#14b8a6\"}}"));
        var script = $"{{\"customProductName\":\"Áo khoác\",\"title\":\"T\",\"hashtags\": {hashtags},\"scenes\":[{scenes}]}}";
        var chat = JsonSerializer.Serialize(new { candidates = new[] { new { content = new { parts = new[] { new { text = script } } } } } });
        var http = new Stub(r => r.RequestUri!.AbsoluteUri.Contains("chat") ? Json(chat) : new HttpResponseMessage(HttpStatusCode.BadRequest));

        var result = await new VideoScriptService(http).GenerateAiStudioAsync(new AiVideoStudioRequest { ProductRequest = "áo khoác" });

        Assert.True(result.ScriptFromAi);
        Assert.Contains("#SaleTết", result.Hashtags);
        Assert.Equal("Kịch bản AI 1, #hot", result.Scenes[0].Headline);
    }
}
