using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ nền định kỳ kiểm tra các ScheduledJob đến hạn để tự động thực thi.
/// </summary>
public class ScheduledJobBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ScheduledJobBackgroundService> _logger;

    public ScheduledJobBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<ScheduledJobBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Đợi ứng dụng khởi động xong và DB đã seed trước khi kiểm tra lịch chạy
        await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var runner = scope.ServiceProvider.GetRequiredService<IJobRunnerService>();

                var now = DateTime.UtcNow;
                await JobRunnerService.CloseAbandonedAsync(db, now, stoppingToken);
                var candidateJobs = await db.ScheduledJobs
                    .AsNoTracking()
                    .Where(j => j.IsEnabled && j.IntervalMinutes > 0)
                    .ToListAsync(stoppingToken);

                foreach (var job in candidateJobs)
                {
                    if (stoppingToken.IsCancellationRequested) break;

                    var isDue = !job.LastRunAt.HasValue ||
                                (now - job.LastRunAt.Value).TotalMinutes >= job.IntervalMinutes;

                    if (isDue)
                    {
                        try
                        {
                            _logger.LogInformation("Tự động chạy Job đến hạn: {Code} ({Name})", job.Code, job.Name);
                            await runner.RunJobAsync(job.Id, JobRunnerService.AutoTrigger, stoppingToken);
                        }
                        catch (InvalidOperationException ex)
                        {
                            _logger.LogInformation("Bỏ qua Job {Code} trong chu kỳ nền: {Message}", job.Code, ex.Message);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Chu kỳ kiểm tra ScheduledJobBackgroundService gặp lỗi tạm thời.");
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
}
