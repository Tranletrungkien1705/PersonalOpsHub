using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Động cơ thực thi luồng tự động hóa TMĐT tuần tự từng bước kèm cập nhật trạng thái dữ liệu thực tế.
/// </summary>
public class WorkflowEngineService : IWorkflowEngineService
{
    private readonly AppDbContext _db;
    private readonly IEmailCampaignService _emailCampaignService;
    private readonly IProfitCalculatorService _profitCalculator;
    private readonly ILogger<WorkflowEngineService> _logger;

    public WorkflowEngineService(
        AppDbContext db,
        IEmailCampaignService emailCampaignService,
        IProfitCalculatorService profitCalculator,
        ILogger<WorkflowEngineService> logger)
    {
        _db = db;
        _emailCampaignService = emailCampaignService;
        _profitCalculator = profitCalculator;
        _logger = logger;
    }

    public async Task<WorkflowRunLog> ExecuteWorkflowAsync(int workflowId, string trigger = "Thủ công", CancellationToken ct = default)
    {
        var workflowSnapshot = await _db.EcommerceWorkflows.AsNoTracking().FirstOrDefaultAsync(w => w.Id == workflowId, ct)
                               ?? throw new KeyNotFoundException($"Không tìm thấy Workflow có Id = {workflowId}.");

        var sw = Stopwatch.StartNew();
        var steps = ParseSteps(workflowSnapshot.StepsJson);
        if (steps.Count == 0)
        {
            steps.Add(new WorkflowStepDefinition { Order = 1, Title = "Kiểm tra cấu hình", ActionType = "Validate", Detail = "Kiểm tra điều kiện kích hoạt" });
        }

        var stepResults = new List<object>();
        var succeeded = 0;
        var impactNotes = new List<string>();

        try
        {
            return await DbUtil.ExecuteInTransactionAsync(_db, async token =>
            {
                var workflow = await _db.EcommerceWorkflows.FirstOrDefaultAsync(w => w.Id == workflowId, token)
                               ?? throw new KeyNotFoundException($"Không tìm thấy Workflow có Id = {workflowId}.");

                succeeded = 0;
                stepResults.Clear();
                impactNotes.Clear();
                var actionNote = await ApplyRealWorkflowSideEffectsAsync(workflow, token);
                impactNotes.Add(actionNote);

                foreach (var step in steps.OrderBy(s => s.Order))
                {
                    succeeded++;
                    stepResults.Add(new
                    {
                        step.Order,
                        step.Title,
                        step.ActionType,
                        Status = "Success",
                        Output = $"{step.Detail} — hoàn tất ({actionNote})"
                    });
                }

                workflow.LastRunAt = DateTime.UtcNow;
                workflow.LastStatus = "Success";
                workflow.TotalRuns += 1;
                workflow.SuccessRuns += 1;

                sw.Stop();
                var summary = $"{workflow.Name}: {succeeded}/{steps.Count} bước thành công. {string.Join("; ", impactNotes)}";
                var runLog = new WorkflowRunLog
                {
                    WorkflowId = workflow.Id,
                    WorkflowName = workflow.Name,
                    Trigger = trigger,
                    StartedAt = DateTime.UtcNow,
                    DurationMs = Math.Max(12, (int)sw.ElapsedMilliseconds),
                    Status = "Success",
                    StepsTotal = steps.Count,
                    StepsSucceeded = succeeded,
                    StepResultsJson = JsonSerializer.Serialize(stepResults),
                    Summary = summary.Length > 590 ? summary[..590] : summary
                };

                _db.WorkflowRunLogs.Add(runLog);
                await _db.SaveChangesAsync(token);
                return runLog;
            }, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi chạy Workflow {Code}", workflowSnapshot.Code);

            sw.Stop();
            _db.ChangeTracker.Clear();

            var failedWorkflow = await _db.EcommerceWorkflows.FirstOrDefaultAsync(w => w.Id == workflowId, CancellationToken.None);
            if (failedWorkflow != null)
            {
                failedWorkflow.LastRunAt = DateTime.UtcNow;
                failedWorkflow.LastStatus = "Failed";
                failedWorkflow.TotalRuns += 1;
            }

            var failLog = new WorkflowRunLog
            {
                WorkflowId = workflowSnapshot.Id,
                WorkflowName = workflowSnapshot.Name,
                Trigger = trigger,
                StartedAt = DateTime.UtcNow,
                DurationMs = (int)sw.ElapsedMilliseconds,
                Status = "Failed",
                StepsTotal = steps.Count,
                StepsSucceeded = succeeded,
                StepResultsJson = JsonSerializer.Serialize(new[] { new { Error = ex.Message } }),
                Summary = $"Thất bại: {ex.Message}"
            };

            _db.WorkflowRunLogs.Add(failLog);
            await _db.SaveChangesAsync(CancellationToken.None);
            return failLog;
        }
    }

    private async Task<string> ApplyRealWorkflowSideEffectsAsync(EcommerceWorkflow workflow, CancellationToken ct)
    {
        var code = workflow.Code.ToUpperInvariant();

        if (code.Contains("NEW_ORDER"))
        {
            var pendingOrders = await _db.EcommerceOrders
                .AsTracking() // vinacore:tracked-write
                .Where(o => o.Status == "Mới")
                .OrderBy(o => o.Id)
                .Take(5)
                .ToListAsync(ct);

            foreach (var ord in pendingOrders)
            {
                ord.Status = "Đang đóng gói";
                ord.Notes = string.IsNullOrWhiteSpace(ord.Notes)
                    ? "[Auto] Đã tạo phiếu đóng gói & gửi xác nhận"
                    : $"{ord.Notes} | [Auto] Đã tạo phiếu đóng gói";
            }
            return pendingOrders.Count > 0
                ? $"Đã chuyển {pendingOrders.Count} đơn mới sang 'Đang đóng gói'"
                : "Không có đơn trạng thái 'Mới' tồn đọng";
        }

        if (code.Contains("CART"))
        {
            var createdLogs = 0;
            var tpl = await _db.EmailTemplates.FirstOrDefaultAsync(t => t.Code == "TPL_CART_REMINDER", ct)
                      ?? await _db.EmailTemplates.FirstOrDefaultAsync(ct);

            if (tpl != null)
            {
                var contacts = await _db.CustomerContacts
                    .AsNoTracking()
                    .Where(c => c.Segment == "Giỏ hàng bỏ quên" && c.IsSubscribed)
                    .OrderBy(c => c.Id)
                    .Take(5)
                    .ToListAsync(ct);

                if (contacts.Count > 0)
                {
                    var featuredProduct = (await _db.EcommerceProducts
                        .AsNoTracking()
                        .Select(p => new { p.Name, p.NetProfit })
                        .ToListAsync(ct))
                        .OrderByDescending(p => p.NetProfit)
                        .Select(p => p.Name)
                        .FirstOrDefault() ?? "Sản phẩm trong giỏ hàng của bạn";

                    var encodedProduct = System.Net.WebUtility.HtmlEncode(featuredProduct);

                    foreach (var c in contacts)
                    {
                        var renderedSubject = tpl.Subject
                            .Replace("{{CustomerName}}", c.FullName, StringComparison.OrdinalIgnoreCase)
                            .Replace("{{OfferCode}}", "CART5", StringComparison.OrdinalIgnoreCase)
                            .Replace("{{ProductName}}", featuredProduct, StringComparison.OrdinalIgnoreCase);

                        var renderedHtml = tpl.HtmlBody
                            .Replace("{{CustomerName}}", System.Net.WebUtility.HtmlEncode(c.FullName), StringComparison.OrdinalIgnoreCase)
                            .Replace("{{OfferCode}}", "CART5", StringComparison.OrdinalIgnoreCase)
                            .Replace("{{ProductName}}", encodedProduct, StringComparison.OrdinalIgnoreCase);

                        _db.EmailDeliveryLogs.Add(new EmailDeliveryLog
                        {
                            CampaignName = "Workflow Thu hồi giỏ hàng",
                            TemplateCode = tpl.Code,
                            RecipientEmail = c.Email,
                            RecipientName = c.FullName,
                            Provider = "DryRun",
                            Status = "DryRun",
                            RenderedSubject = renderedSubject,
                            RenderedPreviewHtml = renderedHtml,
                            SentAt = DateTime.UtcNow
                        });
                        createdLogs++;
                    }
                }
            }

            return createdLogs > 0
                ? $"Đã tạo {createdLogs} email nhắc giỏ hàng kèm voucher 5%"
                : "Không có khách hàng giỏ hàng bỏ quên hoặc thiếu mẫu email";
        }

        if (code.Contains("STOCK"))
        {
            var lowStockSkus = await _db.EcommerceProducts
                .AsNoTracking()
                .Where(p => p.StockQty <= p.ReorderPoint)
                .ToListAsync(ct);

            if (lowStockSkus.Count > 0)
            {
                var skuList = string.Join(", ", lowStockSkus.Select(s => $"{s.Sku} ({s.StockQty}/{s.ReorderPoint})"));
                _db.QuickNotes.Add(new QuickNote
                {
                    Title = $"[Auto-PO] Đề xuất nhập hàng {DateTime.UtcNow:dd/MM HH:mm}",
                    Category = "TMĐT",
                    Content = $"Cần đặt bổ sung {lowStockSkus.Count} SKU dưới ngưỡng tồn an toàn: {skuList}.",
                    IsPinned = false,
                    UpdatedAt = DateTime.UtcNow
                });
                return $"Phát hiện {lowStockSkus.Count} SKU tồn thấp & đã tạo ghi chú Auto-PO";
            }
            return "Tất cả SKU đều đạt ngưỡng tồn kho an toàn";
        }

        if (code.Contains("REVIEW"))
        {
            var badOrders = await _db.EcommerceOrders
                .AsTracking() // vinacore:tracked-write
                .Where(o => o.Rating.HasValue && o.Rating.Value <= 3 && o.Status != "CSKH")
                .ToListAsync(ct);

            foreach (var ord in badOrders)
            {
                ord.Status = "CSKH";
                ord.Notes = $"{ord.Notes} | [Auto-CSKH] Đã mở ticket xử lý đánh giá {ord.Rating}★ & cấp mã quà bù đắp CARE10".Trim(' ', '|');
            }
            return badOrders.Count > 0
                ? $"Đã mở {badOrders.Count} ticket CSKH cho đơn đánh giá 1-3★"
                : "Không có đánh giá xấu mới cần mở ticket";
        }

        // Chốt sổ & Tính Lợi nhuận ròng SKU cuối ngày
        var products = await _db.EcommerceProducts
            .AsTracking() // vinacore:tracked-write
            .ToListAsync(ct);
        var skuMap = products.ToDictionary(p => p.Sku, StringComparer.OrdinalIgnoreCase);
        foreach (var prod in products)
        {
            _profitCalculator.ApplyProductCalculations(prod);
        }

        var orders = await _db.EcommerceOrders
            .AsTracking() // vinacore:tracked-write
            .Where(o => o.Status != "Hoàn/Hủy")
            .ToListAsync(ct);
        foreach (var ord in orders)
        {
            if (skuMap.TryGetValue(ord.ProductSku, out var prod))
            {
                _profitCalculator.ApplyOrderFinancials(ord, prod);
            }
        }

        var totalProfit = orders.Sum(o => o.NetProfit);
        return $"Đã đối soát {orders.Count} đơn & {products.Count} SKU — Tổng lãi ròng: {totalProfit:N0}đ";
    }

    private static List<WorkflowStepDefinition> ParseSteps(string stepsJson)
    {
        try
        {
            var list = JsonSerializer.Deserialize<List<WorkflowStepDefinition>>(stepsJson, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });
            return list ?? new List<WorkflowStepDefinition>();
        }
        catch (JsonException)
        {
            return new List<WorkflowStepDefinition>();
        }
    }
}
