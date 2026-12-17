using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Controllers;

/// <summary>Studio Workflow tự động hóa kinh doanh Thương mại điện tử.</summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/workflows")]
public class WorkflowsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IWorkflowEngineService _engine;

    public WorkflowsController(AppDbContext db, IWorkflowEngineService engine)
    {
        _db = db;
        _engine = engine;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? q, CancellationToken ct)
    {
        var query = _db.EcommerceWorkflows.AsQueryable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(w => EF.Functions.ILike(w.Name, pattern) || EF.Functions.ILike(w.Channel, pattern) || EF.Functions.ILike(w.Code, pattern))
                : query.Where(w => EF.Functions.Like(w.Name, pattern) || EF.Functions.Like(w.Channel, pattern) || EF.Functions.Like(w.Code, pattern));
        }

        var items = await query.AsNoTracking().OrderBy(w => w.Id).ToListAsync(ct);
        return Ok(items);
    }

    [HttpGet("logs")]
    public async Task<IActionResult> GetLogs([FromQuery] int? workflowId, [FromQuery] int limit = 30, CancellationToken ct = default)
    {
        var query = _db.WorkflowRunLogs.AsQueryable();
        if (workflowId.HasValue)
        {
            query = query.Where(l => l.WorkflowId == workflowId.Value);
        }

        var items = await query
            .AsNoTracking()
            .OrderByDescending(l => l.StartedAt)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] UpsertWorkflowRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var code = req.Code.Trim().ToUpperInvariant();
        if (await _db.EcommerceWorkflows.AnyAsync(w => w.Code == code, ct))
        {
            return BadRequest(new { message = $"Mã Workflow '{code}' đã tồn tại." });
        }

        var wf = new EcommerceWorkflow
        {
            Code = code,
            Name = req.Name.Trim(),
            Channel = req.Channel.Trim(),
            TriggerName = req.TriggerName.Trim(),
            ConditionExpression = req.ConditionExpression.Trim(),
            StepsJson = req.StepsJson.Trim(),
            IsEnabled = req.IsEnabled,
            Description = req.Description.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        _db.EcommerceWorkflows.Add(wf);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetAll), new { id = wf.Id }, wf);
    }

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpsertWorkflowRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var wf = await _db.EcommerceWorkflows.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (wf == null) return NotFound(new { message = "Không tìm thấy Workflow." });

        wf.Name = req.Name.Trim();
        wf.Channel = req.Channel.Trim();
        wf.TriggerName = req.TriggerName.Trim();
        wf.ConditionExpression = req.ConditionExpression.Trim();
        wf.StepsJson = req.StepsJson.Trim();
        wf.IsEnabled = req.IsEnabled;
        wf.Description = req.Description.Trim();

        await _db.SaveChangesAsync(ct);
        return Ok(wf);
    }

    [HttpPost("{id:int}/toggle")]
    public async Task<IActionResult> Toggle(int id, CancellationToken ct)
    {
        var wf = await _db.EcommerceWorkflows.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (wf == null) return NotFound(new { message = "Không tìm thấy Workflow." });

        wf.IsEnabled = !wf.IsEnabled;
        await _db.SaveChangesAsync(ct);
        return Ok(wf);
    }

    [HttpPost("{id:int}/execute")]
    public async Task<IActionResult> Execute(int id, CancellationToken ct)
    {
        var exists = await _db.EcommerceWorkflows.AnyAsync(w => w.Id == id, ct);
        if (!exists) return NotFound(new { message = "Không tìm thấy Workflow để chạy." });

        var log = await _engine.ExecuteWorkflowAsync(id, "Thủ công", ct);
        var updatedWf = await _db.EcommerceWorkflows.FirstAsync(w => w.Id == id, ct);
        return Ok(new { workflow = updatedWf, log });
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var wf = await _db.EcommerceWorkflows.FirstOrDefaultAsync(w => w.Id == id, ct);
        if (wf == null) return NotFound(new { message = "Không tìm thấy Workflow." });

        _db.EcommerceWorkflows.Remove(wf);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }
}
