using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Quản lý Nhân sự / Cộng tác viên: Nghỉ phép &amp; Tăng ca đa bước, Kiểm tra xung đột ca,
/// Khóa chi trả 3 bước bất biến (submit-lock -&gt; approve-hr -&gt; approve-cfo) &amp; Cổng ESS.
/// </summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/hr")]
public class HrOpsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly HrOpsService _hrService;

    public HrOpsController(AppDbContext db, HrOpsService hrService)
    {
        _db = db;
        _hrService = hrService;
    }

    private string CurrentActor =>
        User.FindFirstValue(ClaimTypes.Email)
        ?? User.FindFirstValue("email")
        ?? User.Identity?.Name
        ?? "Admin";

    [HttpGet("members")]
    public async Task<IActionResult> GetMembers(CancellationToken ct = default)
    {
        var items = await _db.MemberLeaveBalances.AsNoTracking()
            .OrderBy(m => m.MemberCode)
            .ToListAsync(ct);
        return Ok(new { items, totalCount = items.Count });
    }

    [HttpGet("leave-requests")]
    public async Task<IActionResult> GetLeaveRequests(
        [FromQuery] string? memberCode = null,
        [FromQuery] string? stage = null,
        [FromQuery] string? requestType = null,
        CancellationToken ct = default)
    {
        var query = _db.LeaveOvertimeRequests.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(memberCode) && memberCode != "Tất cả")
        {
            var mc = memberCode.Trim().ToUpperInvariant();
            query = query.Where(r => r.MemberCode == mc);
        }
        if (!string.IsNullOrWhiteSpace(stage) && stage != "Tất cả")
        {
            query = query.Where(r => r.ApprovalStage == stage);
        }
        if (!string.IsNullOrWhiteSpace(requestType) && requestType != "Tất cả")
        {
            query = query.Where(r => r.RequestType == requestType);
        }

        var items = await query.OrderByDescending(r => r.UpdatedAtUtc).ToListAsync(ct);
        return Ok(new { items, totalCount = items.Count });
    }

    [HttpPost("leave-requests")]
    public async Task<IActionResult> CreateLeaveRequest([FromBody] CreateLeaveOvertimeRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var created = await _hrService.CreateLeaveOrOvertimeAsync(req, CurrentActor, ct);
            return CreatedAtAction(nameof(GetLeaveRequests), new { id = created.Id }, created);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("leave-requests/{id:int}/advance-approval")]
    public async Task<IActionResult> AdvanceLeaveApproval(
        int id,
        [FromBody] AdvanceLeaveApprovalRequest req,
        CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var updated = await _hrService.AdvanceLeaveApprovalAsync(id, req, CurrentActor, ct);
            return Ok(updated);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("shifts")]
    public async Task<IActionResult> GetShifts([FromQuery] string? memberCode = null, CancellationToken ct = default)
    {
        var query = _db.SubcontractorShifts.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(memberCode) && memberCode != "Tất cả")
        {
            var mc = memberCode.Trim().ToUpperInvariant();
            query = query.Where(s => s.MemberCode == mc);
        }

        var items = await query.OrderBy(s => s.StartUtc).ToListAsync(ct);
        return Ok(new { items, totalCount = items.Count });
    }

    [HttpPost("shifts/validate-conflicts")]
    public async Task<IActionResult> ValidateShiftConflicts([FromBody] ValidateShiftConflictRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var result = await _hrService.ValidateShiftConflictsAsync(req, ct);
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("shifts")]
    public async Task<IActionResult> CreateShift([FromBody] CreateShiftRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var (shift, validation) = await _hrService.CreateShiftAsync(req, ct);
            return CreatedAtAction(nameof(GetShifts), new { id = shift.Id }, new { shift, validation });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("payout-locks")]
    public async Task<IActionResult> GetPayoutLocks(CancellationToken ct = default)
    {
        var batches = await _db.PayoutLockBatches.AsNoTracking()
            .OrderByDescending(b => b.PeriodMonth)
            .ThenByDescending(b => b.Id)
            .ToListAsync(ct);

        var payslips = await _db.SubcontractorPayslips.AsNoTracking()
            .OrderBy(p => p.MemberCode)
            .ToListAsync(ct);

        var slipsByBatch = payslips.GroupBy(p => p.BatchId).ToDictionary(g => g.Key, g => g.ToList());
        var items = batches.Select(b => new
        {
            batch = b,
            payslips = slipsByBatch.TryGetValue(b.Id, out var list) ? list : new List<SubcontractorPayslip>()
        }).ToList();

        return Ok(new { items, totalCount = items.Count });
    }

    [HttpPost("payout-locks")]
    public async Task<IActionResult> CreatePayoutLock([FromBody] CreatePayoutLockBatchRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        try
        {
            var (batch, payslips) = await _hrService.CreatePayoutBatchAsync(req, CurrentActor, ct);
            return CreatedAtAction(nameof(GetPayoutLocks), new { id = batch.Id }, new { batch, payslips });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpPost("payout-locks/{id:int}/submit-lock")]
    [HttpPost("payroll-runs/{id:int}/submit-lock")]
    public Task<IActionResult> SubmitLock(int id, [FromBody] PayoutApprovalActionRequest? req, CancellationToken ct = default)
        => HandlePayoutStepAsync(id, "submit-lock", req?.Comment, ct);

    [HttpPost("payout-locks/{id:int}/approve-hr")]
    [HttpPost("payroll-runs/{id:int}/approve-hr")]
    public Task<IActionResult> ApproveHrLock(int id, [FromBody] PayoutApprovalActionRequest? req, CancellationToken ct = default)
        => HandlePayoutStepAsync(id, "approve-hr", req?.Comment, ct);

    [HttpPost("payout-locks/{id:int}/approve-cfo")]
    [HttpPost("payroll-runs/{id:int}/approve-cfo")]
    public Task<IActionResult> ApproveCfoLock(int id, [FromBody] PayoutApprovalActionRequest? req, CancellationToken ct = default)
        => HandlePayoutStepAsync(id, "approve-cfo", req?.Comment, ct);

    [HttpPost("payout-locks/{id:int}/reject")]
    [HttpPost("payroll-runs/{id:int}/reject")]
    public Task<IActionResult> RejectLock(int id, [FromBody] PayoutApprovalActionRequest? req, CancellationToken ct = default)
        => HandlePayoutStepAsync(id, "reject", req?.Comment, ct);

    [HttpDelete("payout-locks/{id:int}")]
    public async Task<IActionResult> DeletePayoutLock(int id, CancellationToken ct = default)
    {
        try
        {
            await _hrService.DeletePayoutBatchAsync(id, ct);
            return NoContent();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }

    private async Task<IActionResult> HandlePayoutStepAsync(int id, string stepAction, string? comment, CancellationToken ct)
    {
        try
        {
            var updated = await _hrService.AdvancePayoutLockAsync(id, stepAction, comment, CurrentActor, ct);
            return Ok(updated);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ConflictException ex)
        {
            return Conflict(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpGet("ess/my-payslips")]
    public async Task<IActionResult> GetEssMyPayslips(
        [FromQuery] string? memberCode = null,
        [FromQuery] string? periodMonth = null,
        CancellationToken ct = default)
    {
        var members = await _db.MemberLeaveBalances.AsNoTracking()
            .OrderBy(m => m.MemberCode)
            .ToListAsync(ct);

        var resolvedMember = ResolveMember(members, memberCode, CurrentActor);
        if (resolvedMember == null)
        {
            return Ok(new { member = (MemberLeaveBalance?)null, items = Array.Empty<object>(), members });
        }

        var query = _db.SubcontractorPayslips.AsNoTracking()
            .Where(p => p.MemberCode == resolvedMember.MemberCode);

        if (!string.IsNullOrWhiteSpace(periodMonth) && periodMonth != "Tất cả")
        {
            query = query.Where(p => p.PeriodMonth == periodMonth.Trim());
        }

        var items = await query.OrderByDescending(p => p.PeriodMonth).ToListAsync(ct);
        return Ok(new
        {
            member = resolvedMember,
            members,
            items,
            totalNetPayoutVnd = items.Sum(x => x.NetPayoutVnd),
            totalTaxWithheldVnd = items.Sum(x => x.TaxWithheldVnd)
        });
    }

    [HttpGet("ess/my-leave-balance")]
    public async Task<IActionResult> GetEssMyLeaveBalance(
        [FromQuery] string? memberCode = null,
        CancellationToken ct = default)
    {
        var members = await _db.MemberLeaveBalances.AsNoTracking()
            .OrderBy(m => m.MemberCode)
            .ToListAsync(ct);

        var resolvedMember = ResolveMember(members, memberCode, CurrentActor);
        if (resolvedMember == null)
        {
            return Ok(new { member = (MemberLeaveBalance?)null, members, requests = Array.Empty<object>(), shifts = Array.Empty<object>() });
        }

        var requests = await _db.LeaveOvertimeRequests.AsNoTracking()
            .Where(r => r.MemberCode == resolvedMember.MemberCode)
            .OrderByDescending(r => r.CreatedAtUtc)
            .Take(20)
            .ToListAsync(ct);

        var shifts = await _db.SubcontractorShifts.AsNoTracking()
            .Where(s => s.MemberCode == resolvedMember.MemberCode)
            .OrderBy(s => s.StartUtc)
            .Take(20)
            .ToListAsync(ct);

        return Ok(new
        {
            member = resolvedMember,
            members,
            requests,
            shifts
        });
    }

    private static MemberLeaveBalance? ResolveMember(List<MemberLeaveBalance> members, string? requestedCode, string actorEmail)
    {
        if (members.Count == 0) return null;
        if (!string.IsNullOrWhiteSpace(requestedCode))
        {
            var code = requestedCode.Trim().ToUpperInvariant();
            var byCode = members.FirstOrDefault(m => string.Equals(m.MemberCode, code, StringComparison.OrdinalIgnoreCase));
            if (byCode != null) return byCode;
        }
        return members.FirstOrDefault(m => string.Equals(m.Email, actorEmail, StringComparison.OrdinalIgnoreCase))
               ?? members[0];
    }
}
