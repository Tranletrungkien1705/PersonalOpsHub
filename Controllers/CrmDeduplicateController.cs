using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Phát hiện trùng lặp, gộp hồ sơ nguyên tử có audit trail và làm giàu MST/Domain cho khách hàng B2B.
/// </summary>
[ApiController]
[Authorize(Roles = "Admin")]
public class CrmDeduplicateController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly DeduplicateService _dedup;

    public CrmDeduplicateController(AppDbContext db, DeduplicateService dedup)
    {
        _db = db;
        _dedup = dedup;
    }

    [HttpGet("api/v1/leads/duplicates")]
    [HttpGet("api/v1/customers/duplicates")]
    public async Task<IActionResult> GetDuplicates(
        [FromQuery] double threshold = 0.75,
        CancellationToken ct = default)
    {
        var entityType = Request.Path.Value?.Contains("/customers/", StringComparison.OrdinalIgnoreCase) == true
            ? "Customer"
            : "Lead";
        var clusters = await _dedup.FindDuplicateClustersAsync(threshold, entityType, ct);
        return Ok(new
        {
            entityType,
            threshold = Math.Clamp(threshold, 0.50, 0.99),
            clusterCount = clusters.Count,
            duplicateLeadCount = clusters.Sum(c => Math.Max(0, c.Leads.Count - 1)),
            clusters
        });
    }

    [HttpPost("api/v1/leads/merge")]
    [HttpPost("api/v1/customers/merge")]
    public async Task<IActionResult> MergeLeads(
        [FromBody] MergeLeadsRequest req,
        CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        if (string.IsNullOrWhiteSpace(req.EntityType))
        {
            req.EntityType = Request.Path.Value?.Contains("/customers/", StringComparison.OrdinalIgnoreCase) == true
                ? "Customer"
                : "Lead";
        }

        var mergedBy = User.FindFirst("email")?.Value
            ?? User.FindFirst(ClaimTypes.Email)?.Value
            ?? User.Identity?.Name
            ?? "Admin";

        try
        {
            var result = await _dedup.MergeLeadsAsync(req, mergedBy, ct);
            return Ok(result);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    [HttpPost("api/v1/leads/{id:int}/enrich")]
    public async Task<IActionResult> EnrichLead(int id, CancellationToken ct = default)
    {
        var enriched = await _dedup.EnrichLeadAsync(id, ct);
        if (enriched == null)
        {
            return NotFound(new { message = "Không tìm thấy hồ sơ doanh nghiệp hợp lệ để làm giàu." });
        }
        return Ok(enriched);
    }

    [HttpGet("api/v1/leads/merge-audits")]
    public async Task<IActionResult> GetMergeAudits([FromQuery] int limit = 30, CancellationToken ct = default)
    {
        var items = await _db.MergeAuditRecords
            .AsNoTracking()
            .OrderByDescending(x => x.MergedAtUtc)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(ct);
        return Ok(items);
    }
}
