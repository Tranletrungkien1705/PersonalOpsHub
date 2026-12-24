using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Săn khách hàng B2B &amp; Phễu bán bộ 40 phần mềm VinaCore bên trong PersonalOpsHub.
/// Dữ liệu doanh nghiệp công khai, tuân thủ NĐ 13/2023/NĐ-CP.
/// </summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/lead-finder")]
public class LeadFinderController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly B2bLeadFinderService _service;
    private readonly DatabaseReadyState _readyState;
    private readonly IJobRunnerService _jobRunner;

    public LeadFinderController(
        AppDbContext db,
        B2bLeadFinderService service,
        DatabaseReadyState readyState,
        IJobRunnerService jobRunner)
    {
        _db = db;
        _service = service;
        _readyState = readyState;
        _jobRunner = jobRunner;
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(CancellationToken ct)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var leads = await _db.B2bLeads.AsNoTracking()
            .Where(l => l.Stage != "merged" && l.MergedIntoLeadId == null)
            .ToListAsync(ct);
        var logs = await _db.B2bOutreachLogs.AsNoTracking().OrderByDescending(x => x.CreatedAt).Take(100).ToListAsync(ct);

        var totalLeads = leads.Count;
        var hotCount = leads.Count(l => string.Equals(l.Tier, "Hot", StringComparison.OrdinalIgnoreCase));
        var warmCount = leads.Count(l => string.Equals(l.Tier, "Warm", StringComparison.OrdinalIgnoreCase));
        var coldCount = leads.Count(l => string.Equals(l.Tier, "Cold", StringComparison.OrdinalIgnoreCase));
        var syncedCount = leads.Count(l => l.SyncedToCrm);

        var activePipelineVnd = leads
            .Where(l => !string.Equals(l.Stage, "lost", StringComparison.OrdinalIgnoreCase))
            .Sum(l => l.EstimatedDealVnd);
        var wonRevenueVnd = leads
            .Where(l => string.Equals(l.Stage, "won", StringComparison.OrdinalIgnoreCase))
            .Sum(l => l.EstimatedDealVnd);
        var avgAiScore = totalLeads > 0 ? Math.Round(leads.Average(l => (double)l.AiScore), 1) : 0.0;

        var byIndustry = leads
            .GroupBy(l => l.Industry)
            .Select(g => new
            {
                industry = g.Key,
                count = g.Count(),
                hotCount = g.Count(x => x.Tier == "Hot"),
                pipelineVnd = g.Where(x => x.Stage != "lost").Sum(x => x.EstimatedDealVnd),
                avgScore = Math.Round(g.Average(x => (double)x.AiScore), 1)
            })
            .OrderByDescending(x => x.pipelineVnd)
            .ToList();

        var appCounts = new Dictionary<string, (int Count, decimal PipelineVnd)>(StringComparer.OrdinalIgnoreCase);
        foreach (var lead in leads)
        {
            var apps = B2bLeadFinderService.ParseStringList(lead.RecommendedAppsJson);
            foreach (var app in apps)
            {
                appCounts.TryGetValue(app, out var current);
                appCounts[app] = (current.Count + 1, current.PipelineVnd + (lead.Stage != "lost" ? lead.EstimatedDealVnd : 0m));
            }
        }

        var byRecommendedApp = appCounts
            .Select(kv => new
            {
                app = kv.Key,
                count = kv.Value.Count,
                pipelineVnd = kv.Value.PipelineVnd
            })
            .OrderByDescending(x => x.count)
            .ThenByDescending(x => x.pipelineVnd)
            .ToList();

        var byStage = B2bLeadFinderService.Stages.Select(st =>
        {
            var stageLeads = leads.Where(l => string.Equals(l.Stage, st, StringComparison.OrdinalIgnoreCase)).ToList();
            return new
            {
                stage = st,
                count = stageLeads.Count,
                pipelineVnd = stageLeads.Sum(x => x.EstimatedDealVnd)
            };
        }).ToList();

        var totalOutreachCount = await _db.B2bOutreachLogs.CountAsync(ct);
        var recentOutreach7d = logs.Count(l => l.CreatedAt >= DateTime.UtcNow.AddDays(-7));
        var (brevoKey, brevoSender, _) = EmailCampaignService.ResolveBrevoEnvConfig(null, null);

        return Ok(new
        {
            totalLeads,
            hotCount,
            warmCount,
            coldCount,
            syncedCount,
            totalPipelineVnd = activePipelineVnd,
            wonRevenueVnd,
            avgAiScore,
            totalOutreachCount,
            recentOutreachCount = recentOutreach7d,
            brevoConfigured = !string.IsNullOrWhiteSpace(brevoKey),
            brevoSenderEmail = brevoSender,
            googlePlacesConfigured = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GOOGLE_PLACES_API_KEY")),
            industries = B2bLeadFinderService.Industries,
            provinces = B2bLeadFinderService.Provinces,
            catalogApps = B2bLeadFinderService.VinaCoreCatalogApps,
            byIndustry,
            byRecommendedApp,
            byStage
        });
    }

    [HttpGet("app-catalog")]
    public IActionResult GetAppCatalog()
    {
        return Ok(B2bLeadFinderService.GetAppPitchCatalog());
    }

    [HttpGet("leads/{id:int}/pitch-preview")]
    public async Task<IActionResult> GetPitchPreview(
        int id,
        [FromQuery] string? appCode,
        [FromQuery] string? customNote,
        CancellationToken ct)
    {
        var lead = await _db.B2bLeads.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (lead == null) return NotFound(new { message = "Không tìm thấy doanh nghiệp B2B." });

        var pitch = B2bLeadFinderService.BuildTargetedSingleAppPitch(lead, appCode, customNote);
        return Ok(pitch);
    }

    [HttpGet("templates")]
    public IActionResult GetTemplates()
    {
        var (brevoKey, brevoSender, senderName) = EmailCampaignService.ResolveBrevoEnvConfig(null, null);
        return Ok(new
        {
            brevoConfigured = !string.IsNullOrWhiteSpace(brevoKey),
            brevoSenderEmail = brevoSender,
            brevoSenderName = senderName,
            crmSync = new { miniCskh = B2bLeadFinderService.CrmSyncEndpoint("MiniCSKH") != null, miniDms = B2bLeadFinderService.CrmSyncEndpoint("MiniDMS") != null },
            nd13Footer = B2bLeadFinderService.Nd13OptOutFooter,
            templates = B2bLeadFinderService.GetIndustryEmailTemplates()
        });
    }

    [HttpGet("leads")]
    public async Task<IActionResult> GetLeads(
        [FromQuery] string? q,
        [FromQuery] string? industry,
        [FromQuery] string? province,
        [FromQuery] string? stage,
        [FromQuery] string? tier,
        [FromQuery] string? source,
        [FromQuery] string? app,
        CancellationToken ct)
    {
        var query = _db.B2bLeads.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(industry) && industry != "Tất cả")
        {
            var ind = industry.Trim();
            query = query.Where(x => x.Industry == ind);
        }

        if (!string.IsNullOrWhiteSpace(province) && province != "Tất cả")
        {
            var prov = province.Trim();
            query = query.Where(x => x.Province == prov);
        }

        if (!string.IsNullOrWhiteSpace(stage) && stage != "Tất cả")
        {
            var st = stage.Trim().ToLowerInvariant();
            query = query.Where(x => x.Stage == st);
        }
        else
        {
            query = query.Where(x => x.Stage != "merged" && x.MergedIntoLeadId == null);
        }

        if (!string.IsNullOrWhiteSpace(tier) && tier != "Tất cả")
        {
            var tr = tier.Trim();
            query = query.Where(x => x.Tier == tr);
        }

        if (!string.IsNullOrWhiteSpace(source) && source != "Tất cả")
        {
            var src = source.Trim();
            query = query.Where(x => x.Source == src);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(x =>
                    EF.Functions.ILike(x.CompanyName, pattern) ||
                    EF.Functions.ILike(x.TaxCode, pattern) ||
                    EF.Functions.ILike(x.PublicEmail, pattern) ||
                    EF.Functions.ILike(x.Province, pattern) ||
                    EF.Functions.ILike(x.Industry, pattern) ||
                    EF.Functions.ILike(x.RecommendedAppsJson, pattern))
                : query.Where(x =>
                    EF.Functions.Like(x.CompanyName, pattern) ||
                    EF.Functions.Like(x.TaxCode, pattern) ||
                    EF.Functions.Like(x.PublicEmail, pattern) ||
                    EF.Functions.Like(x.Province, pattern) ||
                    EF.Functions.Like(x.Industry, pattern) ||
                    EF.Functions.Like(x.RecommendedAppsJson, pattern));
        }

        var rows = await query
            .AsNoTracking()
            .OrderByDescending(x => x.AiScore)
            .ThenByDescending(x => x.UpdatedAt)
            .ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(app) && app != "Tất cả")
        {
            var targetApp = app.Trim();
            rows = rows
                .Where(r => B2bLeadFinderService.ParseStringList(r.RecommendedAppsJson)
                    .Any(a => a.Equals(targetApp, StringComparison.OrdinalIgnoreCase)))
                .ToList();
        }

        var leadIds = rows.Select(r => r.Id).ToList();
        var logCounts = leadIds.Count == 0
            ? new Dictionary<int, int>()
            : await _db.B2bOutreachLogs
                .Where(l => leadIds.Contains(l.LeadId))
                .GroupBy(l => l.LeadId)
                .Select(g => new { LeadId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.LeadId, x => x.Count, ct);

        var dtos = rows.Select(r => ToDto(r, logCounts.TryGetValue(r.Id, out var c) ? c : 0)).ToList();
        return Ok(dtos);
    }

    [HttpPost("leads")]
    public async Task<IActionResult> CreateLead([FromBody] UpsertB2bLeadRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var companyName = req.CompanyName.Trim();
        var taxCode = (req.TaxCode ?? string.Empty).Trim();

        if (!string.IsNullOrWhiteSpace(taxCode))
        {
            var duplicateByTax = await _db.B2bLeads.FirstOrDefaultAsync(x => x.TaxCode == taxCode, ct);
            if (duplicateByTax != null)
            {
                return Conflict(new
                {
                    message = $"Doanh nghiệp với MST {taxCode} đã có trong Phễu ({duplicateByTax.CompanyName}).",
                    existingId = duplicateByTax.Id
                });
            }
        }

        if (await _db.B2bLeads.AnyAsync(x => x.CompanyName.ToLower() == companyName.ToLower(), ct))
        {
            return Conflict(new { message = $"Doanh nghiệp '{companyName}' đã tồn tại trong danh sách." });
        }

        var industry = B2bLeadFinderService.NormalizeIndustry(req.Industry);
        var province = string.IsNullOrWhiteSpace(req.Province) ? "Hà Nội" : req.Province.Trim();
        var size = B2bLeadFinderService.NormalizeSize(req.CompanySize);
        var eval = B2bLeadFinderService.EvaluateProspect(
            companyName,
            taxCode,
            industry,
            province,
            req.Website ?? string.Empty,
            req.PublicEmail ?? string.Empty,
            req.PublicHotline ?? string.Empty,
            size,
            req.DigitalGaps,
            req.RecommendedApps);

        var score = req.AiScore.HasValue ? Math.Clamp(req.AiScore.Value, 0, 100) : eval.Score;
        var now = DateTime.UtcNow;

        var lead = new B2bLead
        {
            CompanyName = companyName,
            TaxCode = taxCode,
            Industry = industry,
            Province = province,
            Address = (req.Address ?? string.Empty).Trim(),
            Website = (req.Website ?? string.Empty).Trim(),
            PublicEmail = (req.PublicEmail ?? string.Empty).Trim(),
            PublicHotline = (req.PublicHotline ?? string.Empty).Trim(),
            CompanySize = size,
            Source = string.IsNullOrWhiteSpace(req.Source) ? "Danh bạ DN B2B" : req.Source.Trim(),
            AiScore = score,
            Tier = B2bLeadFinderService.ComputeTier(score),
            DigitalGapsJson = B2bLeadFinderService.SerializeStringList(
                req.DigitalGaps != null && req.DigitalGaps.Count > 0 ? req.DigitalGaps : eval.DigitalGaps),
            RecommendedAppsJson = B2bLeadFinderService.SerializeStringList(
                req.RecommendedApps != null && req.RecommendedApps.Count > 0 ? req.RecommendedApps : eval.RecommendedApps),
            EstimatedDealVnd = req.EstimatedDealVnd.HasValue && req.EstimatedDealVnd.Value > 0
                ? req.EstimatedDealVnd.Value
                : eval.EstimatedDealVnd,
            PitchAngle = string.IsNullOrWhiteSpace(req.PitchAngle) ? eval.PitchAngle : req.PitchAngle.Trim(),
            Stage = B2bLeadFinderService.NormalizeStage(req.Stage),
            Notes = (req.Notes ?? string.Empty).Trim(),
            SyncedToCrm = false,
            SyncedCrmTarget = string.Empty,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.B2bLeads.Add(lead);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetLeads), new { id = lead.Id }, ToDto(lead, 0));
    }

    [HttpPut("leads/{id:int}")]
    public async Task<IActionResult> UpdateLead(int id, [FromBody] UpsertB2bLeadRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var lead = await _db.B2bLeads.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (lead == null) return NotFound(new { message = "Không tìm thấy doanh nghiệp B2B." });

        lead.CompanyName = req.CompanyName.Trim();
        lead.TaxCode = (req.TaxCode ?? string.Empty).Trim();
        lead.Industry = B2bLeadFinderService.NormalizeIndustry(req.Industry);
        lead.Province = string.IsNullOrWhiteSpace(req.Province) ? lead.Province : req.Province.Trim();
        lead.Address = (req.Address ?? string.Empty).Trim();
        lead.Website = (req.Website ?? string.Empty).Trim();
        lead.PublicEmail = (req.PublicEmail ?? string.Empty).Trim();
        lead.PublicHotline = (req.PublicHotline ?? string.Empty).Trim();
        lead.CompanySize = B2bLeadFinderService.NormalizeSize(req.CompanySize);
        if (!string.IsNullOrWhiteSpace(req.Source)) lead.Source = req.Source.Trim();

        var eval = B2bLeadFinderService.EvaluateProspect(
            lead.CompanyName,
            lead.TaxCode,
            lead.Industry,
            lead.Province,
            lead.Website,
            lead.PublicEmail,
            lead.PublicHotline,
            lead.CompanySize,
            req.DigitalGaps ?? B2bLeadFinderService.ParseStringList(lead.DigitalGapsJson),
            req.RecommendedApps ?? B2bLeadFinderService.ParseStringList(lead.RecommendedAppsJson));

        lead.AiScore = req.AiScore.HasValue ? Math.Clamp(req.AiScore.Value, 0, 100) : eval.Score;
        lead.Tier = B2bLeadFinderService.ComputeTier(lead.AiScore);
        if (req.DigitalGaps != null) lead.DigitalGapsJson = B2bLeadFinderService.SerializeStringList(req.DigitalGaps);
        if (req.RecommendedApps != null) lead.RecommendedAppsJson = B2bLeadFinderService.SerializeStringList(req.RecommendedApps);
        if (req.EstimatedDealVnd.HasValue && req.EstimatedDealVnd.Value >= 0) lead.EstimatedDealVnd = req.EstimatedDealVnd.Value;
        if (req.PitchAngle != null) lead.PitchAngle = req.PitchAngle.Trim();
        if (!string.IsNullOrWhiteSpace(req.Stage)) lead.Stage = B2bLeadFinderService.NormalizeStage(req.Stage);
        if (req.Notes != null) lead.Notes = req.Notes.Trim();
        lead.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        var count = await _db.B2bOutreachLogs.CountAsync(x => x.LeadId == id, ct);
        return Ok(ToDto(lead, count));
    }

    [HttpPatch("leads/{id:int}/stage")]
    public async Task<IActionResult> UpdateStage(int id, [FromBody] UpdateB2bLeadStageRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var lead = await _db.B2bLeads.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (lead == null) return NotFound(new { message = "Không tìm thấy doanh nghiệp B2B." });

        lead.Stage = B2bLeadFinderService.NormalizeStage(req.Stage);
        if (req.Notes != null) lead.Notes = req.Notes.Trim();
        if (lead.Stage is "contacted" or "consulting" or "quoted" or "won")
        {
            lead.LastContactedAt ??= DateTime.UtcNow;
        }
        lead.UpdatedAt = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        var count = await _db.B2bOutreachLogs.CountAsync(x => x.LeadId == id, ct);
        return Ok(ToDto(lead, count));
    }

    [HttpDelete("leads/{id:int}")]
    public async Task<IActionResult> DeleteLead(int id, CancellationToken ct)
    {
        var lead = await _db.B2bLeads.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (lead == null) return NotFound(new { message = "Không tìm thấy doanh nghiệp B2B." });

        var logs = await _db.B2bOutreachLogs.Where(x => x.LeadId == id).ToListAsync(ct);
        if (logs.Count > 0)
        {
            _db.B2bOutreachLogs.RemoveRange(logs);
        }

        _db.B2bLeads.Remove(lead);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("scan")]
    public async Task<IActionResult> Scan([FromBody] B2bScanRequest? req, CancellationToken ct)
    {
        var result = await _service.ScanAsync(_db, req ?? new B2bScanRequest(), ct);
        return Ok(result);
    }

    [HttpPost("import-csv")]
    public async Task<IActionResult> ImportCsv([FromBody] B2bImportCsvRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var (importedCount, skippedDuplicates, errors, importedLeads) = await _service.ImportCsvAsync(_db, req, ct);
        return Ok(new
        {
            importedCount,
            skippedDuplicates,
            errors,
            leads = importedLeads.Select(l => ToDto(l, 0)).ToList()
        });
    }

    [HttpPost("leads/{id:int}/outreach")]
    public async Task<IActionResult> SendOutreach(int id, [FromBody] B2bOutreachRequest? req, CancellationToken ct)
    {
        var lead = await _db.B2bLeads.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (lead == null) return NotFound(new { message = "Không tìm thấy doanh nghiệp B2B." });

        var (log, updatedLead, pitch) = await _service.SendOutreachAsync(_db, lead, req ?? new B2bOutreachRequest(), ct);
        var count = await _db.B2bOutreachLogs.CountAsync(x => x.LeadId == id, ct);

        return Ok(new
        {
            log = ToLogDto(log, updatedLead),
            lead = ToDto(updatedLead, count),
            pitch,
            message = log.Status == "Sent"
                ? $"Đã gửi email Brevo giới thiệu {pitch.AppCode} tới {updatedLead.CompanyName} ({log.ExternalRef})."
                : log.Status == "NotSent"
                    ? $"Chưa gửi email giới thiệu {pitch.AppCode} tới {updatedLead.CompanyName}: kênh {log.Channel} chưa được cấu hình. Nội dung đã lưu trong nhật ký."
                    : $"Gửi tiếp cận gặp lỗi: {log.ExternalRef}"
        });
    }

    [HttpPost("outreach/batch")]
    public async Task<IActionResult> SendBatchOutreach([FromBody] B2bBatchOutreachRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid || req.LeadIds == null || req.LeadIds.Count == 0)
        {
            return BadRequest(new { message = "Vui lòng chọn ít nhất 1 khách hàng để gửi email giới thiệu." });
        }

        var result = await _service.SendBatchOutreachAsync(_db, req, ct);
        return Ok(new
        {
            total = result.Total,
            sent = result.Sent,
            simulated = result.Simulated,
            failed = result.Failed,
            results = result.Results,
            message = $"Đã xử lý {result.Total} khách hàng (Gửi thật: {result.Sent} · Chưa gửi: {result.Simulated} · Lỗi: {result.Failed})."
        });
    }

    [HttpPost("outreach/send-all")]
    public async Task<IActionResult> SendAllOutreach([FromBody] B2bSendAllOutreachRequest? req, CancellationToken ct)
    {
        var result = await _service.SendAllOutreachAsync(_db, req ?? new B2bSendAllOutreachRequest(), ct);
        return Ok(new
        {
            total = result.Total,
            matchedTotal = result.MatchedTotal,
            skippedCount = result.SkippedCount,
            sent = result.Sent,
            simulated = result.Simulated,
            failed = result.Failed,
            results = result.Results,
            message = result.Total == 0
                ? $"Không có khách hàng mới nào cần gửi (khớp bộ lọc: {result.MatchedTotal}, đã bỏ qua {result.SkippedCount} khách đã liên hệ/tạm dừng)."
                : $"Đã xử lý {result.Total}/{result.MatchedTotal} khách hàng (Gửi thật: {result.Sent} · Chưa gửi: {result.Simulated} · Lỗi: {result.Failed})."
        });
    }

    [HttpGet("auto-schedule")]
    public async Task<IActionResult> GetAutoSchedule(CancellationToken ct)
    {
        var job = await B2bLeadFinderService.EnsureAutoScheduleJobAsync(_db, ct);
        return Ok(await BuildAutoScheduleResponseAsync(job, ct));
    }

    [HttpPut("auto-schedule")]
    public async Task<IActionResult> SaveAutoSchedule([FromBody] SaveB2bAutoScheduleRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var job = await B2bLeadFinderService.EnsureAutoScheduleJobAsync(_db, ct);
        var interval = Math.Clamp(req.IntervalMinutes, 0, 43200);
        if (req.IsEnabled && interval <= 0)
        {
            interval = 60;
        }

        job.IsEnabled = req.IsEnabled;
        job.IntervalMinutes = interval;
        job.ScheduleCron = B2bLeadFinderService.FormatAutoScheduleCron(interval);
        job.ConfigJson = JsonSerializer.Serialize(
            new
            {
                maxPerRun = Math.Clamp(req.MaxPerRun, 1, 200),
                onlyUncontacted = req.OnlyUncontacted,
                tierFilter = string.IsNullOrWhiteSpace(req.TierFilter) ? "Tất cả" : req.TierFilter.Trim(),
                industryFilter = string.IsNullOrWhiteSpace(req.IndustryFilter) ? "Tất cả" : req.IndustryFilter.Trim(),
                overrideAppCode = string.IsNullOrWhiteSpace(req.OverrideAppCode) ? "AUTO" : req.OverrideAppCode.Trim(),
                channel = string.IsNullOrWhiteSpace(req.Channel) ? "BrevoEmail" : req.Channel.Trim(),
                customNote = req.CustomNote?.Trim() ?? string.Empty
            },
            new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

        await _db.SaveChangesAsync(ct);

        var payload = await BuildAutoScheduleResponseAsync(job, ct);
        return Ok(new
        {
            message = job.IsEnabled
                ? $"Đã bật lịch tự động gửi mail B2B ({job.ScheduleCron}, tối đa {Math.Clamp(req.MaxPerRun, 1, 200)} khách/lần)."
                : "Đã lưu cấu hình lịch gửi mail B2B (đang tạm tắt chạy tự động).",
            schedule = payload
        });
    }

    [HttpPost("auto-schedule/run-now")]
    public async Task<IActionResult> RunAutoScheduleNow(CancellationToken ct)
    {
        var job = await B2bLeadFinderService.EnsureAutoScheduleJobAsync(_db, ct);
        var execLog = await _jobRunner.RunJobAsync(job.Id, "Chạy thử từ /lead-finder/leads", ct);
        var refreshed = await B2bLeadFinderService.EnsureAutoScheduleJobAsync(_db, ct);
        var payload = await BuildAutoScheduleResponseAsync(refreshed, ct);

        return Ok(new
        {
            execution = execLog,
            schedule = payload,
            message = execLog.Summary
        });
    }

    private async Task<object> BuildAutoScheduleResponseAsync(ScheduledJob job, CancellationToken ct)
    {
        var cfg = B2bLeadFinderService.ParseAutoScheduleConfig(job.ConfigJson);
        var recentLogs = await _db.JobExecutionLogs
            .AsNoTracking()
            .Where(l => l.JobId == job.Id)
            .OrderByDescending(l => l.StartedAt)
            .Take(6)
            .ToListAsync(ct);

        DateTime? nextRunAtUtc = null;
        if (job.IsEnabled && job.IntervalMinutes > 0)
        {
            nextRunAtUtc = job.LastRunAt.HasValue
                ? job.LastRunAt.Value.AddMinutes(job.IntervalMinutes)
                : DateTime.UtcNow.AddMinutes(1);
        }

        return new
        {
            jobId = job.Id,
            jobCode = job.Code,
            jobName = job.Name,
            isEnabled = job.IsEnabled,
            intervalMinutes = job.IntervalMinutes,
            scheduleCron = job.ScheduleCron,
            maxPerRun = cfg.MaxPerRun,
            onlyUncontacted = cfg.OnlyUncontacted,
            tierFilter = cfg.TierFilter,
            industryFilter = cfg.IndustryFilter,
            overrideAppCode = cfg.OverrideAppCode,
            channel = cfg.Channel,
            customNote = cfg.CustomNote ?? string.Empty,
            lastRunAt = job.LastRunAt,
            lastStatus = job.LastStatus,
            lastSummary = job.LastSummary,
            totalRuns = job.TotalRuns,
            nextRunAtUtc,
            recentLogs
        };
    }

    [HttpPost("leads/{id:int}/sync-crm")]
    public async Task<IActionResult> SyncCrm(int id, [FromBody] B2bSyncCrmRequest? req, CancellationToken ct)
    {
        var lead = await _db.B2bLeads.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (lead == null) return NotFound(new { message = "Không tìm thấy doanh nghiệp B2B." });

        var (log, updatedLead, payload, status, httpStatus) = await _service.SyncToCrmAsync(_db, lead, req ?? new B2bSyncCrmRequest(), ct);
        var count = await _db.B2bOutreachLogs.CountAsync(x => x.LeadId == id, ct);

        return Ok(new
        {
            log = log == null ? null : ToLogDto(log, updatedLead),
            lead = ToDto(updatedLead, count),
            payload,
            status,
            httpStatus,
            message = B2bLeadFinderService.CrmSyncMessage(status, httpStatus, updatedLead.CompanyName, string.Equals(req?.TargetCrm?.Trim(), "MiniDMS", StringComparison.OrdinalIgnoreCase) ? "MiniDMS" : "MiniCSKH")
        });
    }

    [HttpGet("logs")]
    public async Task<IActionResult> GetLogs(
        [FromQuery] int? leadId,
        [FromQuery] string? channel,
        [FromQuery] int limit = 80,
        CancellationToken ct = default)
    {
        var safeLimit = Math.Clamp(limit, 1, 200);
        var query = _db.B2bOutreachLogs.AsNoTracking().AsQueryable();
        if (leadId.HasValue)
        {
            query = query.Where(x => x.LeadId == leadId.Value);
        }
        if (!string.IsNullOrWhiteSpace(channel) && channel != "Tất cả")
        {
            var ch = channel.Trim();
            query = query.Where(x => x.Channel == ch);
        }

        var logs = await query
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedAt)
            .Take(safeLimit)
            .ToListAsync(ct);

        var ids = logs.Select(l => l.LeadId).Distinct().ToList();
        var leadLookup = ids.Count == 0
            ? new Dictionary<int, B2bLead>()
            : await _db.B2bLeads.AsNoTracking()
                .Where(l => ids.Contains(l.Id))
                .ToDictionaryAsync(l => l.Id, ct);

        var dtos = logs.Select(l =>
        {
            leadLookup.TryGetValue(l.LeadId, out var lead);
            return ToLogDto(l, lead);
        }).ToList();

        return Ok(dtos);
    }

    public static B2bLeadDto ToDto(B2bLead entity, int outreachCount)
    {
        var primary = B2bLeadFinderService.ResolvePrimaryApp(entity);
        var (netCode, netName) = B2bLeadFinderService.ResolveNetwork(null, null, entity.Province, entity.TaxCode);
        var gaps = B2bLeadFinderService.ParseStringList(entity.DigitalGapsJson);
        var apps = B2bLeadFinderService.ParseStringList(entity.RecommendedAppsJson);
        var eval = B2bLeadFinderService.EvaluateProspect(
            entity.CompanyName,
            entity.TaxCode,
            entity.Industry,
            entity.Province,
            entity.Website,
            entity.PublicEmail,
            entity.PublicHotline,
            entity.CompanySize,
            gaps,
            apps,
            primary.AppCode);
        return new()
        {
            Id = entity.Id,
            CompanyName = entity.CompanyName,
            TaxCode = entity.TaxCode,
            Industry = entity.Industry,
            Province = entity.Province,
            Address = entity.Address,
            Website = B2bLeadFinderService.NormalizeCustomerWebsite(entity.Website, entity.PublicEmail),
            PublicEmail = entity.PublicEmail,
            PublicHotline = entity.PublicHotline,
            CompanySize = entity.CompanySize,
            Source = entity.Source,
            AiScore = entity.AiScore,
            Tier = entity.Tier,
            DigitalGapsJson = entity.DigitalGapsJson,
            DigitalGaps = gaps,
            RecommendedAppsJson = entity.RecommendedAppsJson,
            RecommendedApps = apps,
            PrimaryApp = primary.AppCode,
            PrimaryAppDisplayName = primary.DisplayName,
            PrimaryAppLiveUrl = primary.LiveUrl,
            NetworkCode = netCode,
            NetworkName = netName,
            ScoreBreakdown = eval.Breakdown,
            EstimatedDealVnd = entity.EstimatedDealVnd,
            PitchAngle = entity.PitchAngle,
            Stage = entity.Stage,
            Notes = entity.Notes,
            SyncedToCrm = entity.SyncedToCrm,
            SyncedCrmTarget = entity.SyncedCrmTarget,
            LastContactedAt = entity.LastContactedAt,
            MergedIntoLeadId = entity.MergedIntoLeadId,
            EnrichedAtUtc = entity.EnrichedAtUtc,
            EnrichmentMetadataJson = string.IsNullOrWhiteSpace(entity.EnrichmentMetadataJson) ? "{}" : entity.EnrichmentMetadataJson,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
            OutreachCount = outreachCount
        };
    }

    private static B2bOutreachLogDto ToLogDto(B2bOutreachLog log, B2bLead? lead) => new()
    {
        Id = log.Id,
        LeadId = log.LeadId,
        CompanyName = lead?.CompanyName ?? $"Doanh nghiệp #{log.LeadId}",
        TaxCode = lead?.TaxCode ?? string.Empty,
        Industry = lead?.Industry ?? string.Empty,
        Channel = log.Channel,
        Subject = log.Subject,
        BodyPreview = log.BodyPreview,
        Status = log.Status,
        ExternalRef = log.ExternalRef,
        CreatedAt = log.CreatedAt
    };
}
