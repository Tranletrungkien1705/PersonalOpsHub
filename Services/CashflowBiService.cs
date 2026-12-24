using System.Globalization;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ tính toán Dòng tiền Đa nguồn, Tiết kiệm ròng, Runway Cá nhân,
/// Phễu Hợp đồng Freelance 6 chặng &amp; Đánh giá Quy tắc Cảnh báo 2026.
/// </summary>
public sealed class CashflowBiService
{
    public static readonly string[] ValidPipelineStages =
    {
        "Lead", "Applied", "Interview", "ActiveContract", "Invoiced", "Paid", "Cancelled"
    };

    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    private readonly AppDbContext _db;

    public CashflowBiService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<CashflowBiReportDto> BuildBiReportAsync(CancellationToken ct = default)
    {
        var entries = await _db.CashflowEntries.AsNoTracking()
            .OrderBy(x => x.OccurredDate)
            .ToListAsync(ct);

        var deals = await _db.FreelanceContractDeals.AsNoTracking().ToListAsync(ct);
        var validOrders = await _db.EcommerceOrders.AsNoTracking()
            .Where(o => o.Status != "Hoàn/Hủy")
            .ToListAsync(ct);

        var liveEcomGrossRevenue = validOrders.Sum(o => o.UnitPrice * o.Quantity);
        var liveEcomNetProfit = validOrders.Sum(o => o.NetProfit);
        var liveFreelancePaid = deals.Sum(d => d.PaidAmountVnd);

        var totalPartTime = entries.Where(e => e.EntryType == "Income" && e.SourceCategory == "PartTimeFreelance").Sum(e => e.AmountVnd);
        var totalDropship = entries.Where(e => e.EntryType == "Income" && e.SourceCategory == "DropshipNetProfit").Sum(e => e.AmountVnd);
        var totalOther = entries.Where(e => e.EntryType == "Income" && e.SourceCategory != "PartTimeFreelance" && e.SourceCategory != "DropshipNetProfit").Sum(e => e.AmountVnd);

        var totalIncome = totalPartTime + totalDropship + totalOther;
        var totalExpense = entries.Where(e => e.EntryType == "Expense").Sum(e => e.AmountVnd);
        var totalTaxReserved = entries.Where(e => e.EntryType == "TaxReserve").Sum(e => e.AmountVnd);

        // Doanh thu tính ngưỡng thuế 2026 = Doanh thu gộp TMĐT + Thu nhập dịch vụ Freelance đã ghi nhận
        var ytdGrossRevenue = Math.Max(liveEcomGrossRevenue, totalDropship * 3.2m) + Math.Max(totalPartTime, liveFreelancePaid);
        var threshold1BnPct = Math.Round(Math.Min(250m, (ytdGrossRevenue / 1_000_000_000m) * 100m), 1);

        var thresholdStatus = ytdGrossRevenue >= 1_000_000_000m
            ? "Đã vượt ngưỡng 1 tỷ/năm (Bắt buộc kê khai & HĐĐT NĐ141/NĐ70)"
            : ytdGrossRevenue >= 850_000_000m
                ? "Cảnh báo tiệm cận 85% ngưỡng 1 tỷ/năm (NĐ 141/2026)"
                : "An toàn dưới ngưỡng miễn thuế 1 tỷ/năm";

        // Ước tính dự phòng thuế 2026 (7% dịch vụ HKD + 1.5% TMĐT sàn theo NĐ 117/2025)
        var estServiceTax = Math.Round(Math.Max(totalPartTime, liveFreelancePaid) * 0.07m, 0);
        var estEcomTax = Math.Round(liveEcomGrossRevenue * 0.015m, 0);
        var estimatedTaxDue = estServiceTax + estEcomTax;
        var taxGap = estimatedTaxDue - totalTaxReserved;
        var taxCoverage = estimatedTaxDue > 0
            ? Math.Round(Math.Min(200m, (totalTaxReserved / estimatedTaxDue) * 100m), 1)
            : 100m;

        var monthlyGroups = entries
            .GroupBy(e => new DateTime(e.OccurredDate.Year, e.OccurredDate.Month, 1))
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var pt = g.Where(x => x.EntryType == "Income" && x.SourceCategory == "PartTimeFreelance").Sum(x => x.AmountVnd);
                var ds = g.Where(x => x.EntryType == "Income" && x.SourceCategory == "DropshipNetProfit").Sum(x => x.AmountVnd);
                var oth = g.Where(x => x.EntryType == "Income" && x.SourceCategory != "PartTimeFreelance" && x.SourceCategory != "DropshipNetProfit").Sum(x => x.AmountVnd);
                var inc = pt + ds + oth;
                var exp = g.Where(x => x.EntryType == "Expense").Sum(x => x.AmountVnd);
                var tax = g.Where(x => x.EntryType == "TaxReserve").Sum(x => x.AmountVnd);
                var net = inc - exp - tax;
                var rate = inc > 0 ? Math.Round((net / inc) * 100m, 1) : 0m;
                return new MonthlyCashflowPointDto
                {
                    MonthKey = g.Key.ToString("yyyy-MM", CultureInfo.InvariantCulture),
                    MonthLabel = g.Key.ToString("MM/yyyy", ViCulture),
                    PartTimeIncomeVnd = pt,
                    DropshipNetProfitVnd = ds,
                    OtherIncomeVnd = oth,
                    TotalIncomeVnd = inc,
                    TotalExpenseVnd = exp,
                    TaxReserveVnd = tax,
                    NetSavingsVnd = net,
                    SavingsRatePct = rate
                };
            })
            .ToList();

        var monthCount = Math.Max(1, monthlyGroups.Count);
        var avgMonthlyIncome = Math.Round(totalIncome / monthCount, 0);
        var avgMonthlyBurn = Math.Round((totalExpense + totalTaxReserved) / monthCount, 0);
        var netCumulativeSavings = totalIncome - totalExpense - totalTaxReserved;
        var avgMonthlyNetSavings = Math.Round(netCumulativeSavings / monthCount, 0);
        var runwayMonths = avgMonthlyBurn > 0
            ? Math.Round(Math.Max(0m, netCumulativeSavings) / avgMonthlyBurn, 1)
            : 12.0m;

        var pipelineSummary = ValidPipelineStages
            .Where(s => s != "Cancelled")
            .Select(stage =>
            {
                var stageDeals = deals.Where(d => string.Equals(d.PipelineStage, stage, StringComparison.OrdinalIgnoreCase)).ToList();
                return new PipelineStageSummaryDto
                {
                    Stage = stage,
                    Count = stageDeals.Count,
                    TotalValueVnd = stageDeals.Sum(d => d.ContractValueVnd)
                };
            })
            .ToList();

        return new CashflowBiReportDto
        {
            TotalPartTimeIncomeVnd = totalPartTime,
            TotalDropshipNetProfitVnd = totalDropship,
            LiveEcommerceNetProfitVnd = liveEcomNetProfit,
            LiveFreelancePaidVnd = liveFreelancePaid,
            TotalOtherIncomeVnd = totalOther,
            TotalIncomeVnd = totalIncome,
            TotalLivingAndOpsExpenseVnd = totalExpense,
            TotalTaxReservedVnd = totalTaxReserved,
            EstimatedTax2026DueVnd = estimatedTaxDue,
            TaxReserveGapVnd = taxGap,
            TaxReserveCoveragePct = taxCoverage,
            NetCumulativeSavingsVnd = netCumulativeSavings,
            AvgMonthlyIncomeVnd = avgMonthlyIncome,
            AvgMonthlyBurnVnd = avgMonthlyBurn,
            AvgMonthlyNetSavingsVnd = avgMonthlyNetSavings,
            RunwayMonths = runwayMonths,
            YtdGrossRevenueVnd = ytdGrossRevenue,
            TaxThreshold1BnPct = threshold1BnPct,
            TaxThresholdStatus = thresholdStatus,
            MonthlySeries = monthlyGroups,
            PipelineSummary = pipelineSummary
        };
    }

    public async Task<FreelanceContractDeal> ConvertLeadToDealAsync(int leadId, CancellationToken ct = default)
    {
        var lead = await _db.PartTimeJobLeads.FirstOrDefaultAsync(l => l.Id == leadId, ct)
                   ?? throw new KeyNotFoundException($"Không tìm thấy Job Lead #{leadId}.");

        var existing = await _db.FreelanceContractDeals.FirstOrDefaultAsync(d => d.SourceLeadId == leadId, ct);
        if (existing != null) return existing;

        var rate = ParseRateFromText(lead.SalaryRate, out var currency, out var fxRate, out var model);
        var estHours = model == "Hourly" ? 60m : 1m;
        var contractVal = model == "Hourly"
            ? Math.Round(rate * estHours * fxRate, 0)
            : Math.Round(rate * fxRate, 0);

        var stage = lead.Status switch
        {
            "Đã ứng tuyển" => "Applied",
            "Phỏng vấn" => "Interview",
            _ => "Lead"
        };

        var deal = new FreelanceContractDeal
        {
            DealCode = $"DEAL-{DateTime.UtcNow:yyyyMMdd}-{leadId}",
            SourceLeadId = lead.Id,
            ProjectTitle = lead.Title,
            ClientName = lead.Company,
            PlatformSource = lead.Source,
            PipelineStage = stage,
            BillingModel = model,
            Currency = currency,
            HourlyOrFixedRate = rate,
            EstimatedHours = model == "Hourly" ? 60m : 40m,
            FxRateToVnd = fxRate,
            ContractValueVnd = contractVal,
            TaxReserve7PctVnd = Math.Round(contractVal * 0.07m, 0),
            StartDateUtc = DateTime.UtcNow,
            DueDateUtc = DateTime.UtcNow.AddDays(30),
            Notes = string.IsNullOrWhiteSpace(lead.Notes) ? $"Chuyển từ Radar ({lead.SalaryRate})" : lead.Notes,
            UpdatedAtUtc = DateTime.UtcNow
        };

        _db.FreelanceContractDeals.Add(deal);
        await _db.SaveChangesAsync(ct);
        return deal;
    }

    public async Task<(FreelanceContractDeal Deal, bool CashflowSynced)> AdvanceDealStageAsync(
        int dealId,
        AdvanceDealStageRequest req,
        CancellationToken ct = default)
    {
        var deal = await _db.FreelanceContractDeals.FirstOrDefaultAsync(d => d.Id == dealId, ct)
                   ?? throw new KeyNotFoundException($"Không tìm thấy hợp đồng #{dealId}.");

        var targetStage = NormalizeStage(req.PipelineStage);
        deal.PipelineStage = targetStage;
        deal.UpdatedAtUtc = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(req.InvoiceNumber))
        {
            deal.InvoiceNumber = req.InvoiceNumber.Trim();
        }
        if (req.Notes != null)
        {
            deal.Notes = req.Notes.Trim();
        }

        if (targetStage == "Invoiced" && deal.InvoicedAmountVnd <= 0)
        {
            deal.InvoicedAmountVnd = deal.ContractValueVnd;
            if (string.IsNullOrWhiteSpace(deal.InvoiceNumber))
            {
                deal.InvoiceNumber = $"INV-{deal.DealCode}";
            }
        }

        var synced = false;
        if (targetStage == "Paid")
        {
            var paidAmt = req.PaidAmountVnd.HasValue && req.PaidAmountVnd.Value > 0
                ? req.PaidAmountVnd.Value
                : (deal.PaidAmountVnd > 0 ? deal.PaidAmountVnd : deal.ContractValueVnd);

            deal.InvoicedAmountVnd = Math.Max(deal.InvoicedAmountVnd, paidAmt);
            deal.PaidAmountVnd = paidAmt;
            deal.PaidAtUtc ??= DateTime.UtcNow;
            deal.TaxReserve7PctVnd = Math.Round(paidAmt * 0.07m, 0);

            if (req.SyncToCashflow && paidAmt > 0)
            {
                var entryCode = $"CF-DEAL-{deal.DealCode}";
                var alreadySynced = await _db.CashflowEntries.AnyAsync(c => c.EntryCode == entryCode, ct);
                if (!alreadySynced)
                {
                    _db.CashflowEntries.Add(new CashflowEntry
                    {
                        EntryCode = entryCode,
                        OccurredDate = DateTime.UtcNow,
                        EntryType = "Income",
                        SourceCategory = "PartTimeFreelance",
                        Title = $"Thanh toán HĐ: {deal.ProjectTitle}",
                        Counterparty = deal.ClientName,
                        Currency = "VND",
                        OriginalAmount = paidAmt,
                        FxRateToVnd = 1m,
                        AmountVnd = paidAmt,
                        TaxWithheldVnd = deal.TaxReserve7PctVnd,
                        LinkedReferenceCode = deal.DealCode,
                        Notes = $"Đồng bộ tự động từ Pipeline Hợp đồng ({deal.InvoiceNumber})",
                        CreatedAtUtc = DateTime.UtcNow
                    });
                    synced = true;
                }
            }
        }

        await _db.SaveChangesAsync(ct);
        return (deal, synced);
    }

    public async Task<List<AlertEvaluationItemDto>> EvaluateAllAlertRulesAsync(CancellationToken ct = default)
    {
        var rules = await _db.OpsAlertRules.OrderBy(r => r.Id).ToListAsync(ct);
        if (rules.Count == 0) return new List<AlertEvaluationItemDto>();

        var report = await BuildBiReportAsync(ct);
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var expenseAmounts = await _db.CashflowEntries.AsNoTracking()
            .Where(e => e.EntryType == "Expense" && e.OccurredDate >= monthStart)
            .Select(e => e.AmountVnd)
            .ToListAsync(ct);
        var currentMonthBurn = expenseAmounts.Sum();

        var recentLogs = await _db.JobExecutionLogs.AsNoTracking()
            .OrderByDescending(l => l.StartedAt)
            .Take(30)
            .ToListAsync(ct);
        var jobFailureRate = recentLogs.Count > 0
            ? Math.Round(recentLogs.Count(l => l.Status == "Failed") * 100m / recentLogs.Count, 1)
            : 0m;

        var staleHighLeads = await _db.PartTimeJobLeads.AsNoTracking()
            .CountAsync(l => l.Status == "Mới" && l.MatchScore >= 85, ct);

        var results = new List<AlertEvaluationItemDto>();
        foreach (var rule in rules)
        {
            var currentVal = rule.MetricScope switch
            {
                "CashflowRunway" => report.RunwayMonths,
                "MonthlyExpenseCap" => currentMonthBurn,
                "JobFailureRate" => jobFailureRate,
                "TaxThresholdYtd2026" => report.YtdGrossRevenueVnd,
                "PipelineStaleLeads" => staleHighLeads,
                _ => 0m
            };

            var triggered = rule.IsEnabled && Compare(currentVal, rule.Comparator, rule.ThresholdValue);
            rule.LastEvalValue = currentVal;
            if (triggered)
            {
                rule.LastTriggeredAtUtc = now;
            }

            results.Add(new AlertEvaluationItemDto
            {
                RuleId = rule.Id,
                RuleCode = rule.RuleCode,
                RuleName = rule.RuleName,
                MetricScope = rule.MetricScope,
                Comparator = rule.Comparator,
                ThresholdValue = rule.ThresholdValue,
                CurrentValue = currentVal,
                IsTriggered = triggered,
                Severity = rule.Severity,
                Channel = rule.Channel,
                Message = triggered
                    ? $"ĐÃ KÍCH HOẠT: Giá trị hiện tại {currentVal:N1} {rule.Comparator} ngưỡng {rule.ThresholdValue:N1}."
                    : $"Bình thường ({currentVal:N1} vs ngưỡng {rule.ThresholdValue:N1})."
            });
        }

        await _db.SaveChangesAsync(ct);
        return results;
    }

    public static bool IsValidStage(string? raw) => ValidPipelineStages.Contains((raw ?? "Lead").Trim(), StringComparer.OrdinalIgnoreCase);

    public static string NormalizeStage(string? raw)
    {
        var trimmed = (raw ?? "Lead").Trim();
        var match = ValidPipelineStages.FirstOrDefault(s => string.Equals(s, trimmed, StringComparison.OrdinalIgnoreCase));
        return match ?? throw new ArgumentException($"Trạng thái pipeline '{raw}' không hợp lệ.");
    }

    private static bool Compare(decimal val, string comparator, decimal threshold) => comparator.ToUpperInvariant() switch
    {
        "LT" => val < threshold,
        "LTE" => val <= threshold,
        "GT" => val > threshold,
        "GTE" => val >= threshold,
        _ => false
    };

    private static decimal ParseRateFromText(string? raw, out string currency, out decimal fxRate, out string model)
    {
        currency = "USD";
        fxRate = 25450m;
        model = "Hourly";

        if (string.IsNullOrWhiteSpace(raw))
        {
            return 30m;
        }

        var text = raw.Trim();
        var digits = new string(text.Where(c => char.IsDigit(c) || c == '.').ToArray());
        if (text.Contains("đ", StringComparison.OrdinalIgnoreCase) || text.Contains("triệu", StringComparison.OrdinalIgnoreCase))
        {
            currency = "VND";
            fxRate = 1m;
            if (text.Contains("triệu", StringComparison.OrdinalIgnoreCase))
            {
                model = "Retainer";
                return 15_000_000m;
            }
            if (text.Contains("/giờ", StringComparison.OrdinalIgnoreCase))
            {
                return 300_000m;
            }
            return 15_000_000m;
        }

        if (text.Contains("/bài", StringComparison.OrdinalIgnoreCase))
        {
            model = "Fixed";
            return 300m;
        }

        var match = System.Text.RegularExpressions.Regex.Match(text, @"\d+(\.\d+)?");
        if (match.Success && decimal.TryParse(match.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var num) && num > 0)
        {
            return num;
        }

        return 30m;
    }
}
