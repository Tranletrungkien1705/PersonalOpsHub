using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Bộ thực thi tác vụ cá nhân: PartTimeJobHunter, CustomerEmailCampaign, MacroEconomyScan, CustomHttpWebhook.
/// </summary>
public class JobRunnerService : IJobRunnerService
{
    public const string AutoTrigger = "Tự động";
    public const string RunningStatus = "Running";
    /// <summary>Lần chạy dừng giữa chừng (deploy, sập) quá mức này thì được chạy lại. Việc dài nhất hiện nay khoảng 6 phút.</summary>
    public static readonly TimeSpan AbandonedAfter = TimeSpan.FromMinutes(30);

    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IEmailCampaignService _emailCampaignService;
    private readonly IUrlSafetyValidator _urlSafetyValidator;
    private readonly ILogger<JobRunnerService> _logger;
    private readonly B2bLeadFinderService _b2bLeadFinderService;

    public JobRunnerService(
        AppDbContext db,
        IHttpClientFactory httpClientFactory,
        IEmailCampaignService emailCampaignService,
        IUrlSafetyValidator urlSafetyValidator,
        ILogger<JobRunnerService> logger,
        B2bLeadFinderService? b2bLeadFinderService = null)
    {
        _db = db;
        _httpClientFactory = httpClientFactory;
        _emailCampaignService = emailCampaignService;
        _urlSafetyValidator = urlSafetyValidator;
        _logger = logger;
        _b2bLeadFinderService = b2bLeadFinderService ?? new B2bLeadFinderService(httpClientFactory, NullLogger<B2bLeadFinderService>.Instance);
    }

    /// <summary>
    /// Lượt chạy dở của tiến trình đã chết: chuyển sang lỗi, ghi rõ tiến độ cuối vào nhật ký để người dùng thấy ở dashboard và màn Tác vụ.
    /// </summary>
    public static async Task CloseAbandonedAsync(AppDbContext db, DateTime utcNow, CancellationToken ct = default)
    {
        var before = utcNow - AbandonedAfter;
        var dead = await db.ScheduledJobs.AsNoTracking()
            .Where(j => j.LastStatus == RunningStatus && (j.LastRunAt == null || j.LastRunAt < before)).ToListAsync(ct);
        foreach (var job in dead)
        {
            var summary = $"Dừng giữa chừng vì máy chủ khởi động lại. Tiến độ cuối: {job.LastSummary} Phần còn lại chưa chạy; xem nhật ký gửi trước khi bấm chạy lại.";
            if (summary.Length > 490) summary = summary[..490];
            await DbUtil.ExecuteInTransactionAsync(db, async token =>
            {
                var mine = await db.ScheduledJobs
                    .Where(j => j.Id == job.Id && j.LastStatus == RunningStatus && (j.LastRunAt == null || j.LastRunAt < before))
                    .ExecuteUpdateAsync(s => s.SetProperty(j => j.LastStatus, "Failed").SetProperty(j => j.LastSummary, summary), token);
                if (mine == 1)
                {
                    db.JobExecutionLogs.Add(new JobExecutionLog
                    {
                        JobId = job.Id, JobName = job.Name, Trigger = AutoTrigger, StartedAt = job.LastRunAt ?? utcNow,
                        Status = "Failed", Summary = summary, DetailJson = "{}"
                    });
                    await db.SaveChangesAsync(token);
                }
                return mine;
            }, ct);
        }
    }

    public async Task<JobExecutionLog> RunJobAsync(int jobId, string trigger = "Thủ công", CancellationToken ct = default)
    {
        var job = await _db.ScheduledJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId, ct)
                  ?? throw new KeyNotFoundException($"Không tìm thấy Job có Id = {jobId}.");

        // Nhận việc bằng một câu lệnh trên chính dòng việc: hai tiến trình cùng sống khi deploy thì chỉ một bên chạy.
        // LastRunAt ghi ngay lúc nhận, nên lượt tự động chết giữa chừng chờ tới kỳ sau chứ không gửi email lại từ đầu.
        var claimedAt = DateTime.UtcNow;
        await CloseAbandonedAsync(_db, claimedAt, ct);
        var claim = _db.ScheduledJobs.Where(j => j.Id == jobId && j.LastStatus != RunningStatus);
        if (trigger == AutoTrigger)
        {
            var dueBefore = claimedAt.AddMinutes(-job.IntervalMinutes);
            claim = claim.Where(j => j.LastRunAt == null || j.LastRunAt <= dueBefore);
        }
        var claimed = await claim.ExecuteUpdateAsync(s => s
            .SetProperty(j => j.LastStatus, RunningStatus)
            .SetProperty(j => j.LastSummary, "Đang chạy.")
            .SetProperty(j => j.LastRunAt, claimedAt), ct);
        if (claimed == 0)
        {
            throw new InvalidOperationException($"Job #{jobId} đang được thực thi, vui lòng đợi hoàn tất.");
        }

        // Ghi tiến độ sau từng email: tiến trình chết giữa chừng thì vẫn biết đợt này gửi được bao nhiêu.
        Task Progress(string text) => _db.ScheduledJobs.Where(j => j.Id == jobId)
            .ExecuteUpdateAsync(s => s.SetProperty(j => j.LastSummary, text), CancellationToken.None);

        var sw = Stopwatch.StartNew();
        var status = "Success";
        var itemsProcessed = 0;
        var summary = string.Empty;
        object detailObj;

        try
        {
            switch (job.JobType)
            {
                case "PartTimeJobHunter":
                {
                    var keywords = ExtractConfigString(job.ConfigJson, "keywords", ".NET,C#,React,Fullstack,Remote,Part-time,Backend,Frontend");
                    var (added, scanned, srcSummary, leads) = await ScanPartTimeLeadsAsync(keywords, ct);
                    itemsProcessed = added > 0 ? added : scanned;
                    summary = $"Quét {scanned} tin từ {srcSummary}; lưu mới {added} cơ hội phù hợp.";
                    detailObj = new { keywords, scanned, added, sample = leads.Take(5).Select(x => new { x.Title, x.Company, x.Source, x.MatchScore }) };
                    break;
                }
                case "CustomerEmailCampaign":
                {
                    var req = ParseEmailConfig(job.ConfigJson, job.Name);
                    req.OnProgress = Progress;
                    var (processed, emailSummary, emailStatus) = await _emailCampaignService.ExecuteCampaignAsync(req, ct);
                    itemsProcessed = processed;
                    summary = emailSummary;
                    status = emailStatus;
                    detailObj = new { req.TemplateCode, req.SegmentFilter, req.Provider, processed };
                    break;
                }
                case "MacroEconomyScan":
                {
                    var (saved, macroSummary, macroStatus, details) = await RunMacroScanAsync(ct);
                    itemsProcessed = saved;
                    summary = macroSummary;
                    status = macroStatus;
                    detailObj = details;
                    break;
                }
                case "CustomHttpWebhook":
                {
                    var (code, latency, webhookSummary, webhookStatus, targetUrl) = await RunWebhookAsync(job.ConfigJson, ct);
                    itemsProcessed = code > 0 ? 1 : 0;
                    summary = webhookSummary;
                    status = webhookStatus;
                    detailObj = new { targetUrl = HttpReadHelper.StripQueryString(targetUrl), httpStatus = code, latencyMs = latency };
                    break;
                }
                case B2bLeadFinderService.AutoScheduleJobType:
                {
                    var (processedCount, outreachSummary, outreachStatus, outreachDetails) =
                        await _b2bLeadFinderService.RunAutoScheduleOutreachAsync(_db, job.ConfigJson, ct, Progress);
                    itemsProcessed = processedCount;
                    summary = outreachSummary;
                    status = outreachStatus;
                    detailObj = outreachDetails;
                    break;
                }
                default:
                    status = "Warning";
                    summary = $"Loại JobType '{job.JobType}' chưa được định nghĩa executor.";
                    detailObj = new { job.JobType };
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi thực thi Job {JobCode}", job.Code);
            status = "Failed";
            summary = $"Lỗi thực thi: {ex.Message}";
            detailObj = new { error = ex.Message };
        }

        sw.Stop();

        var log = await DbUtil.ExecuteInTransactionAsync(_db, async token =>
        {
            var trackedJob = await _db.ScheduledJobs.FirstOrDefaultAsync(j => j.Id == jobId, token)
                             ?? throw new KeyNotFoundException($"Không tìm thấy Job có Id = {jobId}.");

            trackedJob.LastRunAt = DateTime.UtcNow;
            trackedJob.LastStatus = status;
            trackedJob.LastSummary = summary.Length > 490 ? summary[..490] : summary;
            trackedJob.TotalRuns += 1;

            var entry = new JobExecutionLog
            {
                JobId = trackedJob.Id,
                JobName = trackedJob.Name,
                Trigger = trigger,
                StartedAt = DateTime.UtcNow,
                DurationMs = (int)sw.ElapsedMilliseconds,
                Status = status,
                ItemsProcessed = itemsProcessed,
                Summary = summary.Length > 590 ? summary[..590] : summary,
                DetailJson = JsonSerializer.Serialize(detailObj)
            };

            _db.JobExecutionLogs.Add(entry);
            await _db.SaveChangesAsync(token);
            return entry;
        }, CancellationToken.None); // app đang tắt vẫn phải trả việc về trạng thái thật

        return log;
    }

    public async Task<(int AddedCount, int TotalScanned, string SourceSummary, List<PartTimeJobLead> NewLeads)> ScanPartTimeLeadsAsync(string keywords, CancellationToken ct = default)
    {
        var kwList = keywords
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(k => k.Length >= 2)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (kwList.Length == 0)
        {
            kwList = new[] { ".NET", "C#", "React", "Fullstack", "Remote", "Part-time" };
        }

        var candidates = new List<PartTimeJobLead>();
        var activeSources = new List<string>();
        var client = _httpClientFactory.CreateClient("ExternalOps");

        // 1. Nguồn công khai Remotive
        try
        {
            using var resp = await client.GetAsync("https://remotive.com/api/remote-jobs?limit=30", HttpCompletionOption.ResponseHeadersRead, ct);
            if (resp.IsSuccessStatusCode)
            {
                var json = await HttpReadHelper.ReadBoundedStringAsync(resp, HttpReadHelper.DefaultMaxBodyBytes, ct);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("jobs", out var jobsArr) && jobsArr.ValueKind == JsonValueKind.Array)
                {
                    activeSources.Add("Remotive Live");
                    foreach (var item in jobsArr.EnumerateArray())
                    {
                        var title = GetStr(item, "title");
                        var company = GetStr(item, "company_name");
                        var url = GetStr(item, "url");
                        var loc = GetStr(item, "candidate_required_location", "Worldwide Remote");
                        var salary = GetStr(item, "salary", "Theo dự án / Thỏa thuận");
                        var category = GetStr(item, "category", "Software");
                        var tagsArr = item.TryGetProperty("tags", out var tEl) && tEl.ValueKind == JsonValueKind.Array
                            ? string.Join(", ", tEl.EnumerateArray().Take(5).Select(x => x.GetString()).Where(s => !string.IsNullOrEmpty(s)))
                            : category;

                        var score = ComputeMatchScore(title, tagsArr, kwList);
                        if (score >= 60 && UrlSafetyValidator.IsValidHttpOrHttpsUri(url, out _))
                        {
                            candidates.Add(new PartTimeJobLead
                            {
                                Title = Truncate(title, 250),
                                Company = Truncate(company, 170),
                                Location = Truncate(string.IsNullOrWhiteSpace(loc) ? "Remote" : loc, 150),
                                SalaryRate = Truncate(string.IsNullOrWhiteSpace(salary) ? "Thỏa thuận USD" : salary, 130),
                                Tags = Truncate(tagsArr, 280),
                                MatchScore = score,
                                Source = "Remotive Live",
                                ApplyUrl = Truncate(url, 490),
                                Status = "Mới",
                                Notes = "Thu thập tự động từ Remotive Public API.",
                                DiscoveredAt = DateTime.UtcNow
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không thể kết nối Remotive API, chuyển sang nguồn kế tiếp.");
        }

        // 2. Nguồn công khai Arbeitnow
        try
        {
            using var resp = await client.GetAsync("https://www.arbeitnow.com/api/job-board-api", HttpCompletionOption.ResponseHeadersRead, ct);
            if (resp.IsSuccessStatusCode)
            {
                // The feed carries full job descriptions and already exceeds the 2 MB default.
                var json = await HttpReadHelper.ReadBoundedStringAsync(resp, 8 * 1024 * 1024, ct);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.TryGetProperty("data", out var dataArr) && dataArr.ValueKind == JsonValueKind.Array)
                {
                    activeSources.Add("Arbeitnow Live");
                    foreach (var item in dataArr.EnumerateArray().Take(35))
                    {
                        var title = GetStr(item, "title");
                        var company = GetStr(item, "company_name");
                        var url = GetStr(item, "url");
                        var loc = GetStr(item, "location", "Remote EU/Global");
                        var remote = item.TryGetProperty("remote", out var rEl) && rEl.ValueKind == JsonValueKind.True;
                        var tagsArr = item.TryGetProperty("tags", out var tEl) && tEl.ValueKind == JsonValueKind.Array
                            ? string.Join(", ", tEl.EnumerateArray().Take(5).Select(x => x.GetString()).Where(s => !string.IsNullOrEmpty(s)))
                            : "Remote";

                        var score = ComputeMatchScore(title, tagsArr, kwList);
                        if ((score >= 60 || remote) && UrlSafetyValidator.IsValidHttpOrHttpsUri(url, out _))
                        {
                            candidates.Add(new PartTimeJobLead
                            {
                                Title = Truncate(title, 250),
                                Company = Truncate(company, 170),
                                Location = Truncate(remote ? $"Remote ({loc})" : loc, 150),
                                SalaryRate = "Thỏa thuận EUR/USD",
                                Tags = Truncate(tagsArr, 280),
                                MatchScore = Math.Max(score, remote ? 72 : 60),
                                Source = "Arbeitnow Live",
                                ApplyUrl = Truncate(url, 490),
                                Status = "Mới",
                                Notes = "Thu thập tự động từ Arbeitnow Public API.",
                                DiscoveredAt = DateTime.UtcNow
                            });
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không thể kết nối Arbeitnow API, dùng fallback nếu cần.");
        }

        // 3. Fallback sạch có gắn nhãn rõ ràng khi mạng ngoài bị chặn hoặc quá tải
        if (candidates.Count == 0)
        {
            activeSources.Add("Curated Fallback");
            candidates.AddRange(BuildFallbackLeads());
        }

        var existingUrls = (await _db.PartTimeJobLeads.AsNoTracking().Select(x => x.ApplyUrl).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var newLeads = new List<PartTimeJobLead>();
        foreach (var lead in candidates.OrderByDescending(c => c.MatchScore))
        {
            if (existingUrls.Add(lead.ApplyUrl))
            {
                newLeads.Add(lead);
                if (newLeads.Count >= 12) break;
            }
        }

        if (newLeads.Count > 0)
        {
            _db.PartTimeJobLeads.AddRange(newLeads);
            await _db.SaveChangesAsync(ct);
        }

        var srcLabel = activeSources.Count > 0 ? string.Join(" + ", activeSources) : "Curated Fallback";
        return (newLeads.Count, candidates.Count, srcLabel, newLeads);
    }

    private async Task<(int SavedCount, string Summary, string Status, object Details)> RunMacroScanAsync(CancellationToken ct)
    {
        var client = _httpClientFactory.CreateClient("ExternalOps");
        var inserted = new List<MacroSnapshot>();
        var notes = new List<string>();

        // 1. World Bank GDP growth cho VNM, USA, CHN
        try
        {
            using var wbResp = await client.GetAsync("https://api.worldbank.org/v2/country/VNM;USA;CHN/indicator/NY.GDP.MKTP.KD.ZG?format=json&mrv=2", HttpCompletionOption.ResponseHeadersRead, ct);
            if (wbResp.IsSuccessStatusCode)
            {
                var json = await HttpReadHelper.ReadBoundedStringAsync(wbResp, HttpReadHelper.DefaultMaxBodyBytes, ct);
                using var doc = JsonDocument.Parse(json);
                if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() >= 2)
                {
                    var latestByCountry = new Dictionary<string, (string Year, double Val)>();
                    foreach (var row in doc.RootElement[1].EnumerateArray())
                    {
                        if (!row.TryGetProperty("value", out var valEl) || valEl.ValueKind != JsonValueKind.Number) continue;
                        var iso = row.TryGetProperty("countryiso3code", out var cEl) ? cEl.GetString() ?? "" : "";
                        var year = row.TryGetProperty("date", out var dEl) ? dEl.GetString() ?? "" : "";
                        var val = valEl.GetDouble();
                        if (!string.IsNullOrEmpty(iso) && !latestByCountry.ContainsKey(iso))
                        {
                            latestByCountry[iso] = (year, Math.Round(val, 2));
                        }
                    }

                    foreach (var kv in latestByCountry)
                    {
                        inserted.Add(new MacroSnapshot
                        {
                            IndicatorCode = "NY.GDP.MKTP.KD.ZG",
                            CountryCode = kv.Key,
                            PeriodLabel = kv.Value.Year,
                            Value = kv.Value.Val,
                            Unit = "%/năm",
                            Source = "World Bank Live",
                            Summary = $"Tăng trưởng GDP thực {kv.Key} kỳ {kv.Value.Year}: {kv.Value.Val:0.##}%.",
                            CapturedAt = DateTime.UtcNow
                        });
                    }
                    notes.Add($"WorldBank({latestByCountry.Count} quốc gia)");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lỗi quét World Bank API");
            notes.Add("WorldBank(timeout)");
        }

        // 2. MacroFlowAtlas Scanner Status
        try
        {
            using var mfResp = await client.GetAsync("https://macroflowatlas.onrender.com/api/v1/scanner/status", HttpCompletionOption.ResponseHeadersRead, ct);
            if (mfResp.IsSuccessStatusCode)
            {
                var body = await HttpReadHelper.ReadBoundedStringAsync(mfResp, HttpReadHelper.DefaultMaxBodyBytes, ct);
                inserted.Add(new MacroSnapshot
                {
                    IndicatorCode = "MACROFLOW_SCANNER_HEALTH",
                    CountryCode = "GLOBAL",
                    PeriodLabel = DateTime.UtcNow.ToString("yyyy-MM-dd"),
                    Value = 100,
                    Unit = "Online",
                    Source = "MacroFlowAtlas Live",
                    Summary = $"MacroFlowAtlas phản hồi HTTP 200 ({body.Length} bytes).",
                    CapturedAt = DateTime.UtcNow
                });
                notes.Add("MacroFlowAtlas(200 OK)");
            }
            else
            {
                notes.Add($"MacroFlowAtlas(HTTP {(int)mfResp.StatusCode})");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lỗi gọi MacroFlowAtlas scanner/status");
            notes.Add("MacroFlowAtlas(đang ngủ/lỗi mạng)");
        }

        if (inserted.Count > 0)
        {
            _db.MacroSnapshots.AddRange(inserted);
            await _db.SaveChangesAsync(ct);
        }

        var status = inserted.Count > 0 ? "Success" : "Warning";
        var summary = inserted.Count > 0
            ? $"Cập nhật {inserted.Count} chỉ số vĩ mô từ {string.Join(", ", notes)}."
            : $"Không lấy được chỉ số mới ({string.Join(", ", notes)}). Dữ liệu cũ vẫn được giữ nguyên.";

        return (inserted.Count, summary, status, new { notes, saved = inserted.Count });
    }

    private async Task<(int HttpStatus, int LatencyMs, string Summary, string Status, string TargetUrl)> RunWebhookAsync(string configJson, CancellationToken ct)
    {
        var url = ExtractConfigString(configJson, "url", "https://minisso-pw2f.onrender.com/portal");
        var safeUrl = HttpReadHelper.StripQueryString(url);
        var method = ExtractConfigString(configJson, "method", "GET").ToUpperInvariant();

        var (isSafe, reason) = await _urlSafetyValidator.ValidatePublicHttpUrlAsync(url, ct);
        if (!isSafe)
        {
            return (0, 0, $"Bị chặn bởi bộ lọc an toàn SSRF: {reason}", "Failed", safeUrl);
        }

        var client = _httpClientFactory.CreateClient("ExternalOps");
        var sw = Stopwatch.StartNew();
        using var req = new HttpRequestMessage(method == "POST" ? HttpMethod.Post : HttpMethod.Get, url);
        if (method == "POST")
        {
            var payload = ExtractConfigString(configJson, "payload", "{\"source\":\"PersonalOpsHub\"}");
            req.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        }

        using var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        sw.Stop();

        var code = (int)resp.StatusCode;
        var ok = resp.IsSuccessStatusCode;
        var summary = $"HTTP {method} {safeUrl} -> {code} ({sw.ElapsedMilliseconds} ms).";
        return (code, (int)sw.ElapsedMilliseconds, summary, ok ? "Success" : "Warning", safeUrl);
    }

    private static RunEmailCampaignRequest ParseEmailConfig(string configJson, string fallbackName)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(configJson) ? "{}" : configJson);
            var root = doc.RootElement;
            return new RunEmailCampaignRequest
            {
                TemplateCode = GetStr(root, "templateCode", "TPL_VOUCHER_RETURN"),
                CampaignName = GetStr(root, "campaignName", fallbackName),
                SegmentFilter = GetStr(root, "segmentFilter", "Tất cả"),
                OfferCode = GetStr(root, "offerCode", "VIPOPS5"),
                ProductName = GetStr(root, "productName", "Bàn phím cơ Keychron K2 Pro"),
                Provider = GetStr(root, "provider", "DryRun")
            };
        }
        catch (JsonException)
        {
            return new RunEmailCampaignRequest { CampaignName = fallbackName };
        }
    }

    private static string ExtractConfigString(string configJson, string key, string fallback)
    {
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(configJson) ? "{}" : configJson);
            if (doc.RootElement.TryGetProperty(key, out var val) && val.ValueKind == JsonValueKind.String)
            {
                var str = val.GetString();
                if (!string.IsNullOrWhiteSpace(str)) return str;
            }
        }
        catch (JsonException ex)
        {
            // Dùng giá trị mặc định nếu JSON cấu hình không hợp lệ
            Console.Error.WriteLine($"[JobRunnerService] Invalid JSON config for key '{key}': {ex.Message}");
        }
        return fallback;
    }

    private static int ComputeMatchScore(string title, string tags, string[] keywords)
    {
        var haystack = $"{title} {tags}";
        var hits = keywords.Count(k => haystack.Contains(k, StringComparison.OrdinalIgnoreCase));
        if (hits == 0) return 55;
        return Math.Min(98, 66 + hits * 9);
    }

    private static string GetStr(JsonElement el, string prop, string fallback = "")
    {
        return el.TryGetProperty(prop, out var val) && val.ValueKind == JsonValueKind.String
            ? val.GetString() ?? fallback
            : fallback;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    private static List<PartTimeJobLead> BuildFallbackLeads() => new()
    {
        new PartTimeJobLead
        {
            Title = "Part-time .NET 8 & React Fullstack Developer (15-20h/tuần)",
            Company = "Saigon Cloud Studio",
            Location = "Remote Việt Nam",
            SalaryRate = "250.000 - 380.000đ/giờ",
            Tags = ".NET 8, C#, React, PostgreSQL, Remote",
            MatchScore = 96,
            Source = "Curated Fallback",
            ApplyUrl = "https://remotive.com/remote-jobs/software-dev/dotnet-react-parttime-sgcloud",
            Status = "Mới",
            Notes = "Dự án SaaS TMĐT vừa và nhỏ, linh hoạt buổi tối và cuối tuần."
        },
        new PartTimeJobLead
        {
            Title = "Freelance E-Commerce Automation & Webhook Integrator",
            Company = "OmniRetail Labs",
            Location = "Remote APAC",
            SalaryRate = "$22 - $35/giờ",
            Tags = "Shopee API, Webhook, ASP.NET Core, Automation",
            MatchScore = 93,
            Source = "Curated Fallback",
            ApplyUrl = "https://www.arbeitnow.com/jobs/freelance-ecommerce-automation-omniretail",
            Status = "Mới",
            Notes = "Kết nối đồng bộ tồn kho sàn TMĐT & xuất hóa đơn tự động."
        }
    };
}
