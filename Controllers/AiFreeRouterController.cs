using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;
using VinaCore.Core.Copilot;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Quản lý cấu hình &amp; kiểm tra live bộ định tuyến AI Token Miễn phí đa nhà cung cấp.
/// </summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/ai-free-router")]
public class AiFreeRouterController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly AiFreeTokenRouterService _routerService;
    private readonly VinaGeminiOpenAiClient _llmClient;

    public AiFreeRouterController(
        AppDbContext db,
        AiFreeTokenRouterService routerService,
        VinaGeminiOpenAiClient llmClient)
    {
        _db = db;
        _routerService = routerService;
        _llmClient = llmClient;
    }

    [HttpGet("status")]
    public async Task<IActionResult> GetStatus(CancellationToken ct)
    {
        var status = await _routerService.GetStatusAsync(_db, _llmClient, ct);
        return Ok(status);
    }

    [HttpPost("config")]
    public async Task<IActionResult> SaveConfig([FromBody] SaveAiFreeRouterConfigRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var status = await _routerService.SaveConfigAsync(_db, _llmClient, req, ct);
        return Ok(new
        {
            message = "Đã lưu cấu hình bộ định tuyến Token AI Miễn phí.",
            status
        });
    }

    [HttpPost("test")]
    public async Task<IActionResult> Test([FromBody] TestAiFreeRouterRequest? req, CancellationToken ct)
    {
        var result = await _routerService.TestAsync(_db, _llmClient, req, ct);
        return Ok(result);
    }
}
