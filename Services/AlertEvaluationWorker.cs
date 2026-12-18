namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ nền định kỳ đánh giá Threshold Alert Rules và gửi Scheduled BI Pulse Digest.
/// </summary>
public class AlertEvaluationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AlertEvaluationWorker> _logger;

    public AlertEvaluationWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<AlertEvaluationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var pulseService = scope.ServiceProvider.GetRequiredService<BiPulseService>();
                await pulseService.EvaluateThresholdRulesAsync(ignoreCooldown: false, stoppingToken);
                await pulseService.DispatchDuePulsesAsync(stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Chu kỳ AlertEvaluationWorker gặp lỗi tạm thời.");
            }

            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
        }
    }
}
