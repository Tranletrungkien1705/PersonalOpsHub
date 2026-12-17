using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>Quản lý Job tự động hóa cá nhân và lịch sử thực thi.</summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/jobs")]
public class JobsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IJobRunnerService _jobRunner;
    private readonly IUrlSafetyValidator _urlValidator;

    public JobsController(AppDbContext db, IJobRunnerService jobRunner, IUrlSafetyValidator urlValidator)
    {
        _db = db;
        _jobRunner = jobRunner;
        _urlValidator = urlValidator;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? q, [FromQuery] string? jobType, CancellationToken ct)
    {
        var query = _db.ScheduledJobs.AsQueryable();

        if (!string.IsNullOrWhiteSpace(jobType) && jobType != "Tất cả")
        {
            query = query.Where(j => j.JobType == jobType);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(j => EF.Functions.ILike(j.Name, pattern) || EF.Functions.ILike(j.Code, pattern) || EF.Functions.ILike(j.Category, pattern))
                : query.Where(j => EF.Functions.Like(j.Name, pattern) || EF.Functions.Like(j.Code, pattern) || EF.Functions.Like(j.Category, pattern));
        }

        var items = await query.AsNoTracking().OrderByDescending(j => j.IsEnabled).ThenBy(j => j.Id).ToListAsync(ct);
        return Ok(items.Select(ConfigJsonRedactor.ToSafeJobDto));
    }

    [HttpGet("logs")]
    public async Task<IActionResult> GetLogs([FromQuery] int? jobId, [FromQuery] int limit = 30, CancellationToken ct = default)
    {
        var query = _db.JobExecutionLogs.AsQueryable();
        if (jobId.HasValue)
        {
            query = query.Where(l => l.JobId == jobId.Value);
        }

        var items = await query
            .AsNoTracking()
            .OrderByDescending(l => l.StartedAt)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] UpsertJobRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var code = req.Code.Trim().ToUpperInvariant();
        if (await _db.ScheduledJobs.AnyAsync(j => j.Code == code, ct))
        {
            return BadRequest(new { message = $"Mã Job '{code}' đã tồn tại." });
        }

        if (req.JobType == "CustomHttpWebhook")
        {
            var check = await ValidateWebhookConfigAsync(req.ConfigJson, ct);
            if (!check.IsSafe)
            {
                return BadRequest(new { message = $"URL Webhook không an toàn: {check.Reason}" });
            }
        }

        var job = new ScheduledJob
        {
            Code = code,
            Name = req.Name.Trim(),
            JobType = req.JobType.Trim(),
            Category = req.Category.Trim(),
            ScheduleCron = req.ScheduleCron.Trim(),
            IntervalMinutes = req.IntervalMinutes,
            IsEnabled = req.IsEnabled,
            ConfigJson = string.IsNullOrWhiteSpace(req.ConfigJson) ? "{}" : req.ConfigJson.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        _db.ScheduledJobs.Add(job);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetAll), new { id = job.Id }, ConfigJsonRedactor.ToSafeJobDto(job));
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpsertJobRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var job = await _db.ScheduledJobs.FirstOrDefaultAsync(j => j.Id == id, ct);
        if (job == null) return NotFound(new { message = "Không tìm thấy Job." });

        var mergedConfig = ConfigJsonRedactor.MergePreservingSecrets(job.ConfigJson, req.ConfigJson);

        if (req.JobType == "CustomHttpWebhook")
        {
            var check = await ValidateWebhookConfigAsync(mergedConfig, ct);
            if (!check.IsSafe)
            {
                return BadRequest(new { message = $"URL Webhook không an toàn: {check.Reason}" });
            }
        }

        job.Name = req.Name.Trim();
        job.JobType = req.JobType.Trim();
        job.Category = req.Category.Trim();
        job.ScheduleCron = req.ScheduleCron.Trim();
        job.IntervalMinutes = req.IntervalMinutes;
        job.IsEnabled = req.IsEnabled;
        job.ConfigJson = mergedConfig;

        await _db.SaveChangesAsync(ct);
        return Ok(ConfigJsonRedactor.ToSafeJobDto(job));
    }

    [HttpPost("{id:int}/toggle")]
    public async Task<IActionResult> Toggle(int id, CancellationToken ct)
    {
        var job = await _db.ScheduledJobs.FirstOrDefaultAsync(j => j.Id == id, ct);
        if (job == null) return NotFound(new { message = "Không tìm thấy Job." });

        job.IsEnabled = !job.IsEnabled;
        await _db.SaveChangesAsync(ct);
        return Ok(ConfigJsonRedactor.ToSafeJobDto(job));
    }

    [HttpPost("{id:int}/run")]
    public async Task<IActionResult> RunNow(int id, CancellationToken ct)
    {
        var exists = await _db.ScheduledJobs.AnyAsync(j => j.Id == id, ct);
        if (!exists) return NotFound(new { message = "Không tìm thấy Job để chạy." });

        try
        {
            var log = await _jobRunner.RunJobAsync(id, "Thủ công", ct);
            var updatedJob = await _db.ScheduledJobs.FirstAsync(j => j.Id == id, ct);
            return Ok(new { job = ConfigJsonRedactor.ToSafeJobDto(updatedJob), log });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var job = await _db.ScheduledJobs.FirstOrDefaultAsync(j => j.Id == id, ct);
        if (job == null) return NotFound(new { message = "Không tìm thấy Job." });

        _db.ScheduledJobs.Remove(job);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<(bool IsSafe, string? Reason)> ValidateWebhookConfigAsync(string configJson, CancellationToken ct)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(string.IsNullOrWhiteSpace(configJson) ? "{}" : configJson);
            if (doc.RootElement.TryGetProperty("url", out var urlEl) && urlEl.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                return await _urlValidator.ValidatePublicHttpUrlAsync(urlEl.GetString(), ct);
            }
            return (false, "Thiếu thuộc tính 'url' trong ConfigJson.");
        }
        catch (System.Text.Json.JsonException)
        {
            return (false, "ConfigJson không đúng định dạng JSON.");
        }
    }
}
