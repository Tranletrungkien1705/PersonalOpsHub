using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// API cho BI Scheduled Pulse, Cảnh báo Ngưỡng, Cross-Drilldown &amp; Snapshot ký HMAC có thời hạn.
/// </summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/bi")]
public class BiPulseController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly BiPulseService _pulseService;

    public BiPulseController(AppDbContext db, BiPulseService pulseService)
    {
        _db = db;
        _pulseService = pulseService;
    }

    [HttpGet("pulses")]
    public async Task<IActionResult> GetPulses(CancellationToken ct = default)
    {
        var items = await _db.ReportPulseSubscriptions.AsNoTracking()
            .OrderByDescending(p => p.IsEnabled)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);
        return Ok(new { items, totalCount = items.Count });
    }

    [HttpPost("pulses")]
    public async Task<IActionResult> CreatePulse([FromBody] UpsertPulseSubscriptionRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var code = string.IsNullOrWhiteSpace(req.PulseCode)
            ? $"PULSE-{DateTime.UtcNow:yyyyMMddHHmmss}"
            : req.PulseCode.Trim().ToUpperInvariant();

        if (await _db.ReportPulseSubscriptions.AnyAsync(p => p.PulseCode == code, ct))
        {
            return BadRequest(new { message = $"Mã Pulse '{code}' đã tồn tại." });
        }

        var now = DateTime.UtcNow;
        var entity = new ReportPulseSubscription
        {
            PulseCode = code,
            Name = req.Name.Trim(),
            ReportScope = req.ReportScope.Trim(),
            Schedule = req.Schedule,
            RunHourUtc = Math.Clamp(req.RunHourUtc, 0, 23),
            DayOfWeekOrMonth = req.DayOfWeekOrMonth,
            Channel = req.Channel.Trim(),
            Recipients = req.Recipients.Trim(),
            IncludedMetricsJson = JsonSerializer.Serialize(req.IncludedMetrics ?? new List<string>()),
            IsEnabled = req.IsEnabled,
            NextRunAtUtc = BiPulseService.ComputeNextRunUtc(req.Schedule, req.RunHourUtc, req.DayOfWeekOrMonth, now),
            LastStatus = "Pending",
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.ReportPulseSubscriptions.Add(entity);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetPulses), new { id = entity.Id }, entity);
    }

    [HttpPut("pulses/{id:int}")]
    public async Task<IActionResult> UpdatePulse(int id, [FromBody] UpsertPulseSubscriptionRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var entity = await _db.ReportPulseSubscriptions.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (entity == null) return NotFound(new { message = "Không tìm thấy đăng ký Pulse." });

        var now = DateTime.UtcNow;
        entity.Name = req.Name.Trim();
        entity.ReportScope = req.ReportScope.Trim();
        entity.Schedule = req.Schedule;
        entity.RunHourUtc = Math.Clamp(req.RunHourUtc, 0, 23);
        entity.DayOfWeekOrMonth = req.DayOfWeekOrMonth;
        entity.Channel = req.Channel.Trim();
        entity.Recipients = req.Recipients.Trim();
        entity.IncludedMetricsJson = JsonSerializer.Serialize(req.IncludedMetrics ?? new List<string>());
        entity.IsEnabled = req.IsEnabled;
        entity.NextRunAtUtc = BiPulseService.ComputeNextRunUtc(req.Schedule, req.RunHourUtc, req.DayOfWeekOrMonth, now);
        entity.UpdatedAtUtc = now;

        await _db.SaveChangesAsync(ct);
        return Ok(entity);
    }

    [HttpDelete("pulses/{id:int}")]
    public async Task<IActionResult> DeletePulse(int id, CancellationToken ct = default)
    {
        var entity = await _db.ReportPulseSubscriptions.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (entity == null) return NotFound(new { message = "Không tìm thấy đăng ký Pulse." });

        _db.ReportPulseSubscriptions.Remove(entity);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("pulses/{id:int}/send-test")]
    public async Task<IActionResult> SendTestPulse(int id, CancellationToken ct = default)
    {
        try
        {
            var (pulse, ev, digest) = await _pulseService.SendPulseAsync(id, isTest: true, ct);
            return Ok(new { pulse, eventLog = ev, digest });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    [HttpGet("alert-rules")]
    public async Task<IActionResult> GetAlertRules(CancellationToken ct = default)
    {
        var items = await _db.ThresholdAlertRules.AsNoTracking()
            .OrderByDescending(r => r.IsEnabled)
            .ThenBy(r => r.Id)
            .ToListAsync(ct);
        return Ok(new { items, totalCount = items.Count });
    }

    [HttpPost("alert-rules")]
    public async Task<IActionResult> CreateAlertRule([FromBody] UpsertThresholdAlertRuleRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var code = string.IsNullOrWhiteSpace(req.RuleCode)
            ? $"BI-RULE-{DateTime.UtcNow:yyyyMMddHHmmss}"
            : req.RuleCode.Trim().ToUpperInvariant();

        if (await _db.ThresholdAlertRules.AnyAsync(r => r.RuleCode == code, ct))
        {
            return BadRequest(new { message = $"Mã quy tắc '{code}' đã tồn tại." });
        }

        var now = DateTime.UtcNow;
        var entity = new ThresholdAlertRule
        {
            RuleCode = code,
            RuleName = req.RuleName.Trim(),
            MetricKey = req.MetricKey.Trim(),
            DimensionFilter = req.DimensionFilter.Trim(),
            Operator = req.Operator.Trim().ToUpperInvariant(),
            ThresholdValue = req.ThresholdValue,
            Severity = req.Severity.Trim(),
            Channel = req.Channel.Trim(),
            Recipients = req.Recipients.Trim(),
            CooldownMinutes = Math.Clamp(req.CooldownMinutes, 1, 10080),
            IsEnabled = req.IsEnabled,
            Description = req.Description.Trim(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.ThresholdAlertRules.Add(entity);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetAlertRules), new { id = entity.Id }, entity);
    }

    [HttpPut("alert-rules/{id:int}")]
    public async Task<IActionResult> UpdateAlertRule(int id, [FromBody] UpsertThresholdAlertRuleRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var entity = await _db.ThresholdAlertRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (entity == null) return NotFound(new { message = "Không tìm thấy quy tắc cảnh báo ngưỡng." });

        entity.RuleName = req.RuleName.Trim();
        entity.MetricKey = req.MetricKey.Trim();
        entity.DimensionFilter = req.DimensionFilter.Trim();
        entity.Operator = req.Operator.Trim().ToUpperInvariant();
        entity.ThresholdValue = req.ThresholdValue;
        entity.Severity = req.Severity.Trim();
        entity.Channel = req.Channel.Trim();
        entity.Recipients = req.Recipients.Trim();
        entity.CooldownMinutes = Math.Clamp(req.CooldownMinutes, 1, 10080);
        entity.IsEnabled = req.IsEnabled;
        entity.Description = req.Description.Trim();
        entity.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return Ok(entity);
    }

    [HttpPost("alert-rules/{id:int}/toggle")]
    public async Task<IActionResult> ToggleAlertRule(int id, CancellationToken ct = default)
    {
        var entity = await _db.ThresholdAlertRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (entity == null) return NotFound(new { message = "Không tìm thấy quy tắc cảnh báo ngưỡng." });

        entity.IsEnabled = !entity.IsEnabled;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Ok(entity);
    }

    [HttpDelete("alert-rules/{id:int}")]
    public async Task<IActionResult> DeleteAlertRule(int id, CancellationToken ct = default)
    {
        var entity = await _db.ThresholdAlertRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (entity == null) return NotFound(new { message = "Không tìm thấy quy tắc cảnh báo ngưỡng." });

        _db.ThresholdAlertRules.Remove(entity);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("alert-rules/evaluate")]
    public async Task<IActionResult> EvaluateRules(CancellationToken ct = default)
    {
        var (results, createdEvents) = await _pulseService.EvaluateThresholdRulesAsync(ignoreCooldown: true, ct);
        return Ok(new
        {
            evaluatedCount = results.Count,
            triggeredCount = createdEvents.Count,
            items = results,
            events = createdEvents
        });
    }

    [HttpGet("alert-rules/events")]
    public async Task<IActionResult> GetEvents(
        [FromQuery] string? eventType = null,
        [FromQuery] string? severity = null,
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        var query = _db.ThresholdAlertEvents.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(eventType) && eventType != "Tất cả")
        {
            query = query.Where(e => e.EventType == eventType);
        }
        if (!string.IsNullOrWhiteSpace(severity) && severity != "Tất cả")
        {
            query = query.Where(e => e.Severity == severity);
        }

        var safeLimit = Math.Clamp(limit, 1, 200);
        var items = await query.OrderByDescending(e => e.CreatedAtUtc)
            .Take(safeLimit)
            .ToListAsync(ct);

        return Ok(new { items, totalCount = items.Count });
    }

    [HttpGet("drilldown")]
    public async Task<IActionResult> GetDrilldown(
        [FromQuery] string metric = "revenue",
        [FromQuery] string dimension = "channel",
        [FromQuery] string? value = null,
        CancellationToken ct = default)
    {
        var result = await _pulseService.RunDrilldownAsync(metric, dimension, value, ct);
        return Ok(result);
    }

    [HttpPost("snapshots")]
    public async Task<IActionResult> CreateSnapshot([FromBody] CreateBiSnapshotRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var actor = User.FindFirstValue(ClaimTypes.Email)
                    ?? User.FindFirstValue("email")
                    ?? User.Identity?.Name
                    ?? "Admin";

        var (snapshot, token) = await _pulseService.CreateSignedSnapshotAsync(req, actor, null, ct);
        return Ok(new
        {
            id = snapshot.Id,
            snapshotCode = snapshot.SnapshotCode,
            title = snapshot.Title,
            scope = snapshot.Scope,
            expiresAtUtc = snapshot.ExpiresAtUtc,
            token,
            shareUrl = $"/bi/snapshot?token={Uri.EscapeDataString(token)}"
        });
    }

    [HttpGet("snapshots/{token}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetSnapshotByToken(string token, CancellationToken ct = default)
    {
        try
        {
            var data = await _pulseService.ResolveSignedSnapshotAsync(token, ct);
            return Ok(data);
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { error = "INVALID_SNAPSHOT_SIGNATURE", message = ex.Message });
        }
        catch (SnapshotExpiredException ex)
        {
            return StatusCode(StatusCodes.Status410Gone, new { error = "SNAPSHOT_EXPIRED", message = ex.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { error = "SNAPSHOT_NOT_FOUND", message = ex.Message });
        }
    }
}
