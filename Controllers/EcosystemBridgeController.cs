using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Cầu nối Hệ sinh thái Pha 2: Kiểm tra sức khỏe và đồng bộ dữ liệu lô hàng sang 8 ứng dụng đích trong allowlist.
/// </summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/ecosystem")]
public class EcosystemBridgeController : ControllerBase
{
    private readonly EcosystemBridgeService _bridge;
    private readonly DatabaseReadyState _readyState;

    public EcosystemBridgeController(
        EcosystemBridgeService bridge,
        DatabaseReadyState readyState)
    {
        _bridge = bridge;
        _readyState = readyState;
    }

    [HttpGet("targets")]
    [AllowAnonymous]
    public IActionResult GetTargets()
    {
        return Ok(_bridge.GetTargets());
    }

    [HttpPost("dispatch")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Dispatch(
        [FromBody] EcosystemSyncDispatchRequest req,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var (batchFound, targetValid, response) = await _bridge.DispatchAsync(req, ct);
        if (!targetValid)
        {
            return BadRequest(new
            {
                message = $"Đích đồng bộ '{req.TargetKey}' không hợp lệ. Chỉ chấp nhận 8 đích thuộc hệ sinh thái: origin, stamp, wms, htc, service, contract, qinvoice, accounting."
            });
        }

        if (!batchFound || response == null)
        {
            return NotFound(new { message = $"Không tìm thấy lô hàng #{req.BatchId}." });
        }

        return Ok(response);
    }

    [HttpPost("probe")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> ProbeTargets(CancellationToken ct = default)
    {
        var result = await _bridge.ProbeAllTargetsAsync(ct);
        return Ok(result);
    }
}
