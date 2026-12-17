using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Controllers;

/// <summary>Kho API và Dịch vụ Free ($0/tháng), Ghi chú nhanh cá nhân và Chỉ số kinh tế vĩ mô.</summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/resources")]
public class ResourcesController : ControllerBase
{
    private readonly AppDbContext _db;

    public ResourcesController(AppDbContext db)
    {
        _db = db;
    }

    [HttpGet("free-apis")]
    public async Task<IActionResult> GetFreeApis([FromQuery] string? category, [FromQuery] string? q, CancellationToken ct)
    {
        var query = _db.FreeApiResources.AsQueryable();

        if (!string.IsNullOrWhiteSpace(category) && category != "Tất cả")
        {
            query = query.Where(r => r.Category == category);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(r => EF.Functions.ILike(r.Name, pattern) || EF.Functions.ILike(r.Notes, pattern) || EF.Functions.ILike(r.Category, pattern))
                : query.Where(r => EF.Functions.Like(r.Name, pattern) || EF.Functions.Like(r.Notes, pattern) || EF.Functions.Like(r.Category, pattern));
        }

        var items = await query.AsNoTracking().OrderByDescending(r => r.IsFavorite).ThenBy(r => r.Category).ThenBy(r => r.Name).ToListAsync(ct);
        return Ok(items);
    }

    [HttpPost("free-apis/{id:int}/favorite")]
    public async Task<IActionResult> ToggleFavorite(int id, CancellationToken ct)
    {
        var item = await _db.FreeApiResources.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (item == null) return NotFound(new { message = "Không tìm thấy tài nguyên API." });

        item.IsFavorite = !item.IsFavorite;
        await _db.SaveChangesAsync(ct);
        return Ok(item);
    }

    [HttpGet("notes")]
    public async Task<IActionResult> GetNotes([FromQuery] string? q, CancellationToken ct)
    {
        var query = _db.QuickNotes.AsQueryable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(n => EF.Functions.ILike(n.Title, pattern) || EF.Functions.ILike(n.Content, pattern))
                : query.Where(n => EF.Functions.Like(n.Title, pattern) || EF.Functions.Like(n.Content, pattern));
        }

        var items = await query.AsNoTracking().OrderByDescending(n => n.IsPinned).ThenByDescending(n => n.UpdatedAt).ToListAsync(ct);
        return Ok(items);
    }

    [HttpPost("notes")]
    public async Task<IActionResult> CreateNote([FromBody] UpsertQuickNoteRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var note = new QuickNote
        {
            Title = req.Title.Trim(),
            Category = req.Category.Trim(),
            Content = req.Content.Trim(),
            IsPinned = req.IsPinned,
            UpdatedAt = DateTime.UtcNow
        };

        _db.QuickNotes.Add(note);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetNotes), new { id = note.Id }, note);
    }

    [HttpPost("notes/{id:int}/pin")]
    public async Task<IActionResult> TogglePin(int id, CancellationToken ct)
    {
        var note = await _db.QuickNotes.FirstOrDefaultAsync(n => n.Id == id, ct);
        if (note == null) return NotFound(new { message = "Không tìm thấy ghi chú." });

        note.IsPinned = !note.IsPinned;
        note.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Ok(note);
    }

    [HttpDelete("notes/{id:int}")]
    public async Task<IActionResult> DeleteNote(int id, CancellationToken ct)
    {
        var note = await _db.QuickNotes.FirstOrDefaultAsync(n => n.Id == id, ct);
        if (note == null) return NotFound(new { message = "Không tìm thấy ghi chú." });

        _db.QuickNotes.Remove(note);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpGet("macro-snapshots")]
    public async Task<IActionResult> GetMacroSnapshots(CancellationToken ct)
    {
        var items = await _db.MacroSnapshots.AsNoTracking().OrderByDescending(m => m.CapturedAt).Take(20).ToListAsync(ct);
        return Ok(items);
    }
}
