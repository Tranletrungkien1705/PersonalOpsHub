using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;

namespace PersonalOpsHub.Controllers;

/// <summary>Kiểm tra sức khỏe dịch vụ và kết nối cơ sở dữ liệu.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/v1/health")]
public class HealthController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly DatabaseReadyState _readyState;
    private readonly ILogger<HealthController> _logger;

    public HealthController(AppDbContext db, DatabaseReadyState readyState, ILogger<HealthController> logger)
    {
        _db = db;
        _readyState = readyState;
        _logger = logger;
    }

    /// <summary>Trả về HTTP 200 ngay cả khi DB đang warmup ở nền để Render health check ổn định.</summary>
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var provider = _db.Database.IsNpgsql() ? "PostgreSQL (Neon)" : "SQLite";
        var dbConnected = false;
        var jobsCount = 0;

        try
        {
            dbConnected = await _db.Database.CanConnectAsync(ct);
            if (dbConnected && _readyState.IsReady)
            {
                jobsCount = await _db.ScheduledJobs.CountAsync(ct);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Health check kiểm tra DB tạm thời chưa sẵn sàng.");
        }

        return Ok(new
        {
            status = "healthy",
            service = "PersonalOpsHub",
            provider,
            dbConnected,
            dbReady = _readyState.IsReady,
            lastError = _readyState.LastError,
            jobsCount,
            utcNow = DateTime.UtcNow
        });
    }
}
