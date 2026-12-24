using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>Tổng hợp KPI và hoạt động tức thời cho Command Dashboard.</summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/dashboard")]
public class DashboardController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly DatabaseReadyState _readyState;

    public DashboardController(AppDbContext db, DatabaseReadyState readyState)
    {
        _db = db;
        _readyState = readyState;
    }

    [HttpGet("summary")]
    public async Task<IActionResult> GetSummary(CancellationToken ct)
    {
        if (!_readyState.IsReady)
        {
            return Ok(new
            {
                warmingUp = true,
                lastError = _readyState.LastError,
                kpis = new { },
                channelStats = Array.Empty<object>(),
                recentJobLogs = Array.Empty<object>(),
                recentWorkflowLogs = Array.Empty<object>(),
                topLeads = Array.Empty<object>(),
                macroSnapshots = Array.Empty<object>(),
                pinnedNotes = Array.Empty<object>(),
                jobsQuickList = Array.Empty<object>(),
                workflowsQuickList = Array.Empty<object>()
            });
        }
        var totalJobs = await _db.ScheduledJobs.CountAsync(ct);
        var activeJobs = await _db.ScheduledJobs.CountAsync(j => j.IsEnabled, ct);
        var totalJobRuns = await _db.ScheduledJobs.SumAsync(j => j.TotalRuns, ct);

        var now = DateTime.UtcNow;
        var overdueDeals = await _db.FreelanceContractDeals.CountAsync(d => d.DueDateUtc < now && d.PipelineStage != "Paid" && d.PipelineStage != "Cancelled", ct);

        var totalLeads = await _db.PartTimeJobLeads.CountAsync(ct);
        var highMatchLeads = await _db.PartTimeJobLeads.CountAsync(l => l.MatchScore >= 85 && l.Status != "Bỏ qua", ct);

        var activeWorkflows = await _db.EcommerceWorkflows.CountAsync(w => w.IsEnabled, ct);
        var totalWorkflowRuns = await _db.EcommerceWorkflows.SumAsync(w => w.TotalRuns, ct);

        var orders = await _db.EcommerceOrders.AsNoTracking().ToListAsync(ct);
        var validOrders = orders.Where(o => o.Status != "Hoàn/Hủy").ToList();
        var totalRevenue = validOrders.Sum(o => o.UnitPrice * o.Quantity);
        var totalNetProfit = validOrders.Sum(o => o.NetProfit);
        var pendingOrders = orders.Count(o => o.Status == "Mới" || o.Status == "Đang đóng gói");

        var products = await _db.EcommerceProducts.AsNoTracking().ToListAsync(ct);
        var lowStockCount = products.Count(p => p.StockQty <= p.ReorderPoint);
        var avgMargin = products.Count > 0 ? Math.Round(products.Average(p => p.MarginPercent), 1) : 0m;

        var channelStats = validOrders
            .GroupBy(o => o.Channel)
            .Select(g => new
            {
                channel = g.Key,
                orders = g.Count(),
                revenue = g.Sum(x => x.UnitPrice * x.Quantity),
                netProfit = g.Sum(x => x.NetProfit)
            })
            .OrderByDescending(x => x.revenue)
            .ToList();

        var recentJobLogs = await _db.JobExecutionLogs
            .AsNoTracking()
            .OrderByDescending(x => x.StartedAt)
            .Take(6)
            .ToListAsync(ct);

        var recentWorkflowLogs = await _db.WorkflowRunLogs
            .AsNoTracking()
            .OrderByDescending(x => x.StartedAt)
            .Take(6)
            .ToListAsync(ct);

        var topLeads = await _db.PartTimeJobLeads
            .AsNoTracking()
            .Where(l => l.Status != "Bỏ qua")
            .OrderByDescending(l => l.MatchScore)
            .ThenByDescending(l => l.DiscoveredAt)
            .Take(5)
            .ToListAsync(ct);

        var macroSnapshots = await _db.MacroSnapshots
            .AsNoTracking()
            .OrderByDescending(m => m.CapturedAt)
            .Take(4)
            .ToListAsync(ct);

        var pinnedNotes = await _db.QuickNotes
            .AsNoTracking()
            .OrderByDescending(n => n.IsPinned)
            .ThenByDescending(n => n.UpdatedAt)
            .Take(4)
            .ToListAsync(ct);

        var jobsQuickListRaw = await _db.ScheduledJobs
            .AsNoTracking()
            .OrderByDescending(j => j.IsEnabled)
            .ThenBy(j => j.Id)
            .ToListAsync(ct);
        var jobsQuickList = jobsQuickListRaw.Select(ConfigJsonRedactor.ToSafeJobDto).ToList();

        var workflowsQuickList = await _db.EcommerceWorkflows
            .AsNoTracking()
            .OrderBy(w => w.Id)
            .ToListAsync(ct);

        return Ok(new
        {
            warmingUp = false,
            kpis = new
            {
                totalJobs,
                activeJobs,
                totalJobRuns,
                totalLeads,
                highMatchLeads,
                overdueDeals,
                activeWorkflows,
                totalWorkflowRuns,
                totalRevenue,
                totalNetProfit,
                pendingOrders,
                lowStockCount,
                avgMargin,
                contactsCount = await _db.CustomerContacts.CountAsync(ct),
                emailLogsCount = await _db.EmailDeliveryLogs.CountAsync(ct),
                suppliersCount = await _db.SupplierOffers.CountAsync(ct),
                cashflowCount = await _db.CashflowEntries.CountAsync(ct),
                pipelineDealsCount = await _db.FreelanceContractDeals.CountAsync(ct),
                alertRulesCount = await _db.OpsAlertRules.CountAsync(r => r.IsEnabled, ct),
                b2bLeadsCount = await _db.B2bLeads.CountAsync(x => x.Stage != "merged" && x.MergedIntoLeadId == null, ct),
                b2bOutreachCount = await _db.B2bOutreachLogs.CountAsync(ct),
                cloudInfraCount = await _db.CloudInfraProviders.CountAsync(ct),
                hotWebAppsCount = await _db.HotWebAppItems.CountAsync(ct)
            },
            channelStats,
            recentJobLogs,
            recentWorkflowLogs,
            topLeads,
            macroSnapshots,
            pinnedNotes,
            jobsQuickList,
            workflowsQuickList
        });
    }
}
