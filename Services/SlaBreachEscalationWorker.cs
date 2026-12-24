namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ nền định kỳ kiểm tra vi phạm SLA và kích hoạt leo thang cảnh báo CRM B2B.
/// </summary>
public class SlaBreachEscalationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SlaBreachEscalationWorker> _logger;

    public SlaBreachEscalationWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<SlaBreachEscalationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(25), stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var automationService = scope.ServiceProvider.GetRequiredService<AutomationRuleService>();
                await automationService.EvaluateSlaPoliciesAsync(null, stoppingToken);
                await automationService.EvaluateRulesAsync("LeadIdleSla", null, dryRun: false, null, stoppingToken, skipIfRunWithin: TimeSpan.FromSeconds(90));
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Chu kỳ kiểm tra SlaBreachEscalationWorker gặp lỗi tạm thời.");
            }

            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
        }
    }
}
