using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>Radar việc làm Part-time / Freelance / Remote cá nhân.</summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/leads")]
public class PartTimeLeadsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IJobRunnerService _jobRunner;

    public PartTimeLeadsController(AppDbContext db, IJobRunnerService jobRunner)
    {
        _db = db;
        _jobRunner = jobRunner;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? q, [FromQuery] string? status, CancellationToken ct)
    {
        var query = _db.PartTimeJobLeads.AsQueryable();

        if (!string.IsNullOrWhiteSpace(status) && status != "Tất cả")
        {
            query = query.Where(l => l.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(l => EF.Functions.ILike(l.Title, pattern) || EF.Functions.ILike(l.Company, pattern) || EF.Functions.ILike(l.Tags, pattern))
                : query.Where(l => EF.Functions.Like(l.Title, pattern) || EF.Functions.Like(l.Company, pattern) || EF.Functions.Like(l.Tags, pattern));
        }

        var items = await query
            .AsNoTracking()
            .OrderByDescending(l => l.MatchScore)
            .ThenByDescending(l => l.DiscoveredAt)
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpPost("scan")]
    public async Task<IActionResult> ScanNow([FromBody] ScanPartTimeRequest? req, CancellationToken ct)
    {
        var keywords = req?.Keywords ?? ".NET,C#,React,Fullstack,Remote,Part-time";
        var (added, scanned, sourceSummary, newLeads) = await _jobRunner.ScanPartTimeLeadsAsync(keywords, ct);
        return Ok(new
        {
            addedCount = added,
            totalScanned = scanned,
            sourceSummary,
            newLeads
        });
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] UpsertLeadRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var url = req.ApplyUrl.Trim();
        if (!UrlSafetyValidator.IsValidHttpOrHttpsUri(url, out _))
        {
            return BadRequest(new { message = "ApplyUrl chỉ cho phép đường dẫn http:// hoặc https:// hợp lệ." });
        }

        if (await _db.PartTimeJobLeads.AnyAsync(l => l.ApplyUrl == url, ct))
        {
            return BadRequest(new { message = "Link ứng tuyển này đã tồn tại trong Radar." });
        }

        var lead = new PartTimeJobLead
        {
            Title = req.Title.Trim(),
            Company = req.Company.Trim(),
            Location = req.Location.Trim(),
            SalaryRate = req.SalaryRate.Trim(),
            Tags = req.Tags.Trim(),
            MatchScore = req.MatchScore,
            Source = "Nhập tay",
            ApplyUrl = url,
            Status = req.Status.Trim(),
            Notes = req.Notes.Trim(),
            DiscoveredAt = DateTime.UtcNow
        };

        _db.PartTimeJobLeads.Add(lead);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetAll), new { id = lead.Id }, lead);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpsertLeadRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var lead = await _db.PartTimeJobLeads.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead == null) return NotFound(new { message = "Không tìm thấy tin tuyển dụng." });

        var url = req.ApplyUrl.Trim();
        if (!UrlSafetyValidator.IsValidHttpOrHttpsUri(url, out _))
        {
            return BadRequest(new { message = "ApplyUrl chỉ cho phép đường dẫn http:// hoặc https:// hợp lệ." });
        }

        lead.Title = req.Title.Trim();
        lead.Company = req.Company.Trim();
        lead.Location = req.Location.Trim();
        lead.SalaryRate = req.SalaryRate.Trim();
        lead.Tags = req.Tags.Trim();
        lead.MatchScore = req.MatchScore;
        lead.ApplyUrl = url;
        lead.Status = req.Status.Trim();
        lead.Notes = req.Notes.Trim();

        await _db.SaveChangesAsync(ct);
        return Ok(lead);
    }

    [HttpPatch("{id:int}/status")]
    public async Task<IActionResult> UpdateStatus(int id, [FromBody] UpdateLeadStatusRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var lead = await _db.PartTimeJobLeads.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead == null) return NotFound(new { message = "Không tìm thấy tin tuyển dụng." });

        lead.Status = req.Status.Trim();
        if (req.Notes != null)
        {
            lead.Notes = req.Notes.Trim();
        }

        await _db.SaveChangesAsync(ct);
        return Ok(lead);
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var lead = await _db.PartTimeJobLeads.FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lead == null) return NotFound(new { message = "Không tìm thấy tin tuyển dụng." });

        _db.PartTimeJobLeads.Remove(lead);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }
}
