using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Controllers;

/// <summary>Studio Email khách hàng, mẫu HTML và nhật ký gửi/Dry-Run.</summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/email-studio")]
public class EmailStudioController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IEmailCampaignService _campaignService;

    public EmailStudioController(AppDbContext db, IEmailCampaignService campaignService)
    {
        _db = db;
        _campaignService = campaignService;
    }

    [HttpGet("contacts")]
    public async Task<IActionResult> GetContacts([FromQuery] string? q, [FromQuery] string? segment, CancellationToken ct)
    {
        var query = _db.CustomerContacts.AsQueryable();

        if (!string.IsNullOrWhiteSpace(segment) && segment != "Tất cả")
        {
            query = query.Where(c => c.Segment == segment);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(c => EF.Functions.ILike(c.FullName, pattern) || EF.Functions.ILike(c.Email, pattern) || EF.Functions.ILike(c.Tags, pattern))
                : query.Where(c => EF.Functions.Like(c.FullName, pattern) || EF.Functions.Like(c.Email, pattern) || EF.Functions.Like(c.Tags, pattern));
        }

        var items = (await query.AsNoTracking().ToListAsync(ct)).OrderByDescending(c => c.TotalSpent).ToList();
        return Ok(items);
    }

    [HttpPost("contacts")]
    public async Task<IActionResult> CreateContact([FromBody] UpsertCustomerRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var email = req.Email.Trim().ToLowerInvariant();
        if (await _db.CustomerContacts.AnyAsync(c => c.Email.ToLower() == email, ct))
        {
            return BadRequest(new { message = $"Email '{email}' đã tồn tại trong danh bạ." });
        }

        var contact = new CustomerContact
        {
            FullName = req.FullName.Trim(),
            Email = email,
            Segment = req.Segment.Trim(),
            SourceChannel = req.SourceChannel.Trim(),
            LastOrderCode = req.LastOrderCode.Trim(),
            TotalSpent = req.TotalSpent,
            Tags = req.Tags.Trim(),
            IsSubscribed = req.IsSubscribed,
            CreatedAt = DateTime.UtcNow
        };

        _db.CustomerContacts.Add(contact);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetContacts), new { id = contact.Id }, contact);
    }

    [HttpPut("contacts/{id:int}")]
    public async Task<IActionResult> UpdateContact(int id, [FromBody] UpsertCustomerRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var contact = await _db.CustomerContacts.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (contact == null) return NotFound(new { message = "Không tìm thấy khách hàng." });

        var email = req.Email.Trim().ToLowerInvariant();
        if (await _db.CustomerContacts.AnyAsync(c => c.Id != id && c.Email.ToLower() == email, ct))
        {
            return BadRequest(new { message = $"Email '{email}' đã tồn tại trong danh bạ." });
        }

        contact.FullName = req.FullName.Trim();
        contact.Email = email;
        contact.Segment = req.Segment.Trim();
        contact.SourceChannel = req.SourceChannel.Trim();
        contact.LastOrderCode = req.LastOrderCode.Trim();
        contact.TotalSpent = req.TotalSpent;
        contact.Tags = req.Tags.Trim();
        contact.IsSubscribed = req.IsSubscribed;

        await _db.SaveChangesAsync(ct);
        return Ok(contact);
    }

    [HttpDelete("contacts/{id:int}")]
    public async Task<IActionResult> DeleteContact(int id, CancellationToken ct)
    {
        var contact = await _db.CustomerContacts.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (contact == null) return NotFound(new { message = "Không tìm thấy khách hàng." });

        _db.CustomerContacts.Remove(contact);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("templates")]
    public async Task<IActionResult> GetTemplates(CancellationToken ct)
    {
        var items = await _db.EmailTemplates.AsNoTracking().OrderBy(t => t.Id).ToListAsync(ct);
        return Ok(items);
    }

    [HttpPost("templates")]
    public async Task<IActionResult> UpsertTemplate([FromBody] UpsertTemplateRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var code = req.Code.Trim().ToUpperInvariant();
        var existing = await _db.EmailTemplates.FirstOrDefaultAsync(t => t.Code == code, ct);
        if (existing != null)
        {
            existing.Name = req.Name.Trim();
            existing.Subject = req.Subject.Trim();
            existing.Category = req.Category.Trim();
            existing.HtmlBody = req.HtmlBody;
            existing.UpdatedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            return Ok(existing);
        }

        var tpl = new EmailTemplate
        {
            Code = code,
            Name = req.Name.Trim(),
            Subject = req.Subject.Trim(),
            Category = req.Category.Trim(),
            HtmlBody = req.HtmlBody,
            UpdatedAt = DateTime.UtcNow
        };

        _db.EmailTemplates.Add(tpl);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetTemplates), new { id = tpl.Id }, tpl);
    }

    [HttpDelete("templates/{id:int}")]
    public async Task<IActionResult> DeleteTemplate(int id, CancellationToken ct)
    {
        var tpl = await _db.EmailTemplates.FirstOrDefaultAsync(t => t.Id == id, ct);
        if (tpl == null) return NotFound(new { message = "Không tìm thấy mẫu Email." });

        _db.EmailTemplates.Remove(tpl);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("logs")]
    public async Task<IActionResult> GetLogs([FromQuery] int limit = 30, CancellationToken ct = default)
    {
        var items = await _db.EmailDeliveryLogs
            .AsNoTracking()
            .OrderByDescending(l => l.SentAt)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(ct);
        return Ok(items);
    }

    [HttpGet("provider-status")]
    public IActionResult GetProviderStatus()
    {
        var status = _campaignService.GetProviderStatus();
        return Ok(new
        {
            brevoConfigured = status.BrevoConfigured,
            senderEmail = status.SenderEmail,
            senderName = status.SenderName,
            transport = status.Transport
        });
    }

    [HttpPost("run-campaign")]
    public async Task<IActionResult> RunCampaign([FromBody] RunEmailCampaignRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var (processed, summary, status) = await _campaignService.ExecuteCampaignAsync(req, ct);
        return Ok(new { processed, summary, status });
    }
}
