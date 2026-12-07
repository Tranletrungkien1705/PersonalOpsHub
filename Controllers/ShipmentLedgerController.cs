using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Sổ cái Lô hàng Xuyên biên giới &amp; Công cụ Thuế Việt Nam 2026 / Kế toán kép / MiniWMS / 7-Step Workflow.
/// </summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/ledger")]
public class ShipmentLedgerController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IShipmentLedgerService _ledger;
    private readonly EcosystemBlueprintService _blueprint;
    private readonly DatabaseReadyState _readyState;

    public ShipmentLedgerController(
        AppDbContext db,
        IShipmentLedgerService ledger,
        EcosystemBlueprintService blueprint,
        DatabaseReadyState readyState)
    {
        _db = db;
        _ledger = ledger;
        _blueprint = blueprint;
        _readyState = readyState;
    }

    [HttpGet("batches")]
    [AllowAnonymous]
    public async Task<IActionResult> GetBatches(
        [FromQuery] int? stage,
        [FromQuery] string? taxEntity,
        [FromQuery] string? q,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return Ok(new LedgerOverviewResponse
            {
                WarmingUp = true,
                LastError = _readyState.LastError,
                Batches = new List<ShipmentBatchEvaluatedDto>()
            });
        }

        var overview = await _ledger.GetOverviewAsync(_db, stage, taxEntity, q, ct);
        return Ok(overview);
    }

    [HttpGet("batches/{id:int}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetBatchById(int id, CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return Ok(new
            {
                warmingUp = true,
                lastError = _readyState.LastError
            });
        }

        var batch = await _ledger.GetBatchByIdAsync(_db, id, ct);
        if (batch == null)
        {
            return NotFound(new { message = $"Không tìm thấy lô hàng #{id}." });
        }

        return Ok(batch);
    }

    [HttpPost("simulate-tax-pnl")]
    [AllowAnonymous]
    public IActionResult SimulateTaxPnl([FromBody] SimulateTaxPnlRequest req)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var result = _ledger.SimulateTaxAndPnl(req);
        return Ok(result);
    }

    [HttpPost("compare-regimes")]
    [AllowAnonymous]
    public IActionResult CompareRegimes([FromBody] SimulateTaxPnlRequest req)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var result = _ledger.CompareAllRegimes(req);
        return Ok(result);
    }

    [HttpGet("tax-playbooks")]
    [AllowAnonymous]
    public IActionResult GetTaxPlaybooks()
    {
        var result = _ledger.GetTaxPlaybooks();
        return Ok(result);
    }

    [HttpGet("ecosystem-blueprint")]
    [AllowAnonymous]
    public IActionResult GetEcosystemBlueprint()
    {
        var result = _blueprint.GetBlueprint();
        return Ok(result);
    }

    [HttpPost("batches")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateBatch(
        [FromBody] CreateShipmentBatchRequest req,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var batchCode = req.BatchCode.Trim().ToUpperInvariant();
        if (await _db.ShipmentBatches.AnyAsync(x => x.BatchCode == batchCode, ct))
        {
            return Conflict(new { message = $"Mã lô hàng '{batchCode}' đã tồn tại." });
        }

        try
        {
            var created = await _ledger.CreateBatchAsync(_db, req, ct);
            return CreatedAtAction(nameof(GetBatchById), new { id = created.Id }, created);
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = $"Mã lô hàng '{batchCode}' bị trùng hoặc xung đột dữ liệu." });
        }
    }

    [HttpPost("batches/{id:int}/expenses")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> AddExpense(
        int id,
        [FromBody] AddShipmentExpenseRequest req,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var (found, batch) = await _ledger.AddExpenseAsync(_db, id, req, ct);
        if (!found)
        {
            return NotFound(new { message = $"Không tìm thấy lô hàng #{id}." });
        }

        return Ok(batch);
    }

    [HttpDelete("expenses/{expenseId:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteExpense(int expenseId, CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var deleted = await _ledger.DeleteExpenseAsync(_db, expenseId, ct);
        if (!deleted)
        {
            return NotFound(new { message = $"Không tìm thấy khoản chi phí #{expenseId}." });
        }

        return NoContent();
    }

    [HttpPost("batches/{id:int}/movements")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> AddMovement(
        int id,
        [FromBody] AddWarehouseMovementRequest req,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var (found, error, batch) = await _ledger.AddMovementAsync(_db, id, req, ct);
        if (!found)
        {
            return NotFound(new { message = $"Không tìm thấy lô hàng #{id}." });
        }

        if (!string.IsNullOrWhiteSpace(error))
        {
            return BadRequest(new { message = error });
        }

        return Ok(batch);
    }

    [HttpPost("batches/{id:int}/advance-stage")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> AdvanceStage(
        int id,
        [FromBody] AdvanceStageRequest? req,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        if (req != null && !ModelState.IsValid) return ValidationProblem(ModelState);

        var (found, batch) = await _ledger.AdvanceStageAsync(_db, id, req, ct);
        if (!found)
        {
            return NotFound(new { message = $"Không tìm thấy lô hàng #{id}." });
        }

        return Ok(batch);
    }
}
