using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Quản lý Thu chi Đa nguồn, Báo cáo Tiết kiệm ròng &amp; Runway BI,
/// Phễu Hợp đồng Freelance 6 chặng &amp; Quy tắc Cảnh báo.
/// </summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/finance")]
public class FinancePipelineController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly CashflowBiService _biService;

    public FinancePipelineController(AppDbContext db, CashflowBiService biService)
    {
        _db = db;
        _biService = biService;
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 1. MULTI-SOURCE CASHFLOW TRACKER & RUNWAY BI
    // ═══════════════════════════════════════════════════════════════════════════

    [HttpGet("cashflow")]
    public async Task<IActionResult> GetCashflowEntries(
        [FromQuery] string? q = null,
        [FromQuery] string? entryType = null,
        [FromQuery] string? sourceCategory = null,
        [FromQuery] string? month = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var query = _db.CashflowEntries.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(entryType) && entryType != "Tất cả")
        {
            query = query.Where(x => x.EntryType == entryType);
        }

        if (!string.IsNullOrWhiteSpace(sourceCategory) && sourceCategory != "Tất cả")
        {
            query = query.Where(x => x.SourceCategory == sourceCategory);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(x => EF.Functions.ILike(x.Title, pattern) || EF.Functions.ILike(x.Counterparty, pattern) || EF.Functions.ILike(x.EntryCode, pattern))
                : query.Where(x => EF.Functions.Like(x.Title, pattern) || EF.Functions.Like(x.Counterparty, pattern) || EF.Functions.Like(x.EntryCode, pattern));
        }

        var allFiltered = await query.AsNoTracking().OrderByDescending(x => x.OccurredDate).ThenByDescending(x => x.Id).ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(month) && month != "Tất cả")
        {
            allFiltered = allFiltered
                .Where(x => x.OccurredDate.ToString("yyyy-MM") == month.Trim())
                .ToList();
        }

        var safeSize = pageSize is 15 or 25 or 50 ? pageSize : 15;
        var total = allFiltered.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)safeSize));
        var safePage = Math.Clamp(page, 1, totalPages);
        var items = allFiltered.Skip((safePage - 1) * safeSize).Take(safeSize).ToList();

        return Ok(new
        {
            items,
            totalCount = total,
            page = safePage,
            pageSize = safeSize,
            totalPages
        });
    }

    [HttpGet("cashflow/bi-report")]
    public async Task<IActionResult> GetCashflowBiReport(CancellationToken ct = default)
    {
        var report = await _biService.BuildBiReportAsync(ct);
        return Ok(report);
    }

    [HttpPost("cashflow")]
    public async Task<IActionResult> CreateCashflowEntry([FromBody] UpsertCashflowEntryRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var code = string.IsNullOrWhiteSpace(req.EntryCode)
            ? $"CF-{DateTime.UtcNow:yyyyMMddHHmmss}"
            : req.EntryCode.Trim().ToUpperInvariant();

        if (await _db.CashflowEntries.AnyAsync(x => x.EntryCode == code, ct))
        {
            return BadRequest(new { message = $"Mã giao dịch '{code}' đã tồn tại." });
        }

        var fx = req.FxRateToVnd > 0 ? req.FxRateToVnd : 1m;
        var amountVnd = Math.Round(req.OriginalAmount * fx, 0, MidpointRounding.AwayFromZero);

        var entry = new CashflowEntry
        {
            EntryCode = code,
            OccurredDate = DateTime.SpecifyKind(req.OccurredDate, DateTimeKind.Utc),
            EntryType = req.EntryType.Trim(),
            SourceCategory = req.SourceCategory.Trim(),
            Title = req.Title.Trim(),
            Counterparty = req.Counterparty.Trim(),
            Currency = req.Currency.Trim().ToUpperInvariant(),
            OriginalAmount = req.OriginalAmount,
            FxRateToVnd = fx,
            AmountVnd = amountVnd,
            TaxWithheldVnd = req.TaxWithheldVnd,
            IsTaxDeductible = req.IsTaxDeductible,
            LinkedReferenceCode = req.LinkedReferenceCode.Trim(),
            Notes = req.Notes.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.CashflowEntries.Add(entry);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetCashflowEntries), new { id = entry.Id }, entry);
    }

    [HttpPut("cashflow/{id:int}")]
    public async Task<IActionResult> UpdateCashflowEntry(int id, [FromBody] UpsertCashflowEntryRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var entry = await _db.CashflowEntries.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry == null) return NotFound(new { message = "Không tìm thấy bút toán thu chi." });

        var fx = req.FxRateToVnd > 0 ? req.FxRateToVnd : 1m;
        entry.OccurredDate = DateTime.SpecifyKind(req.OccurredDate, DateTimeKind.Utc);
        entry.EntryType = req.EntryType.Trim();
        entry.SourceCategory = req.SourceCategory.Trim();
        entry.Title = req.Title.Trim();
        entry.Counterparty = req.Counterparty.Trim();
        entry.Currency = req.Currency.Trim().ToUpperInvariant();
        entry.OriginalAmount = req.OriginalAmount;
        entry.FxRateToVnd = fx;
        entry.AmountVnd = Math.Round(req.OriginalAmount * fx, 0, MidpointRounding.AwayFromZero);
        entry.TaxWithheldVnd = req.TaxWithheldVnd;
        entry.IsTaxDeductible = req.IsTaxDeductible;
        entry.LinkedReferenceCode = req.LinkedReferenceCode.Trim();
        entry.Notes = req.Notes.Trim();

        await _db.SaveChangesAsync(ct);
        return Ok(entry);
    }

    [HttpDelete("cashflow/{id:int}")]
    public async Task<IActionResult> DeleteCashflowEntry(int id, CancellationToken ct = default)
    {
        var entry = await _db.CashflowEntries.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry == null) return NotFound(new { message = "Không tìm thấy bút toán thu chi." });

        _db.CashflowEntries.Remove(entry);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 2. FREELANCE CONTRACT & JOB APPLICATION PIPELINE (6 STAGES)
    // ═══════════════════════════════════════════════════════════════════════════

    [HttpGet("pipeline")]
    public async Task<IActionResult> GetPipelineDeals(
        [FromQuery] string? q = null,
        [FromQuery] string? stage = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var query = _db.FreelanceContractDeals.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(stage) && stage != "Tất cả")
        {
            query = query.Where(x => x.PipelineStage == stage);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(x => EF.Functions.ILike(x.ProjectTitle, pattern) || EF.Functions.ILike(x.ClientName, pattern) || EF.Functions.ILike(x.DealCode, pattern))
                : query.Where(x => EF.Functions.Like(x.ProjectTitle, pattern) || EF.Functions.Like(x.ClientName, pattern) || EF.Functions.Like(x.DealCode, pattern));
        }

        var all = await query.AsNoTracking().OrderByDescending(x => x.UpdatedAtUtc).ThenByDescending(x => x.Id).ToListAsync(ct);

        var safeSize = pageSize is 15 or 25 or 50 ? pageSize : 15;
        var total = all.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)safeSize));
        var safePage = Math.Clamp(page, 1, totalPages);
        var items = all.Skip((safePage - 1) * safeSize).Take(safeSize).ToList();

        var allDeals = await _db.FreelanceContractDeals.AsNoTracking().ToListAsync(ct);
        var stageCounts = CashflowBiService.ValidPipelineStages
            .Where(s => s != "Cancelled")
            .Select(s => new PipelineStageSummaryDto
            {
                Stage = s,
                Count = allDeals.Count(d => d.PipelineStage == s),
                TotalValueVnd = allDeals.Where(d => d.PipelineStage == s).Sum(d => d.ContractValueVnd)
            })
            .ToList();

        return Ok(new
        {
            items,
            totalCount = total,
            page = safePage,
            pageSize = safeSize,
            totalPages,
            stageSummary = stageCounts
        });
    }

    [HttpPost("pipeline")]
    public async Task<IActionResult> CreatePipelineDeal([FromBody] UpsertFreelanceDealRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        if (!CashflowBiService.IsValidStage(req.PipelineStage)) return BadRequest(new { message = $"Trạng thái '{req.PipelineStage}' không hợp lệ." });
        var stage = CashflowBiService.NormalizeStage(req.PipelineStage);
        var code = string.IsNullOrWhiteSpace(req.DealCode)
            ? $"DEAL-{DateTime.UtcNow:yyyyMMddHHmmss}"
            : req.DealCode.Trim().ToUpperInvariant();

        if (await _db.FreelanceContractDeals.AnyAsync(x => x.DealCode == code, ct))
        {
            return BadRequest(new { message = $"Mã hợp đồng '{code}' đã tồn tại." });
        }

        var fx = req.Currency.Equals("VND", StringComparison.OrdinalIgnoreCase) ? 1m : Math.Max(1m, req.FxRateToVnd);
        var computedContract = req.ContractValueVnd.HasValue && req.ContractValueVnd.Value > 0
            ? req.ContractValueVnd.Value
            : req.BillingModel.Equals("Hourly", StringComparison.OrdinalIgnoreCase)
                ? Math.Round(req.HourlyOrFixedRate * Math.Max(1m, req.EstimatedHours) * fx, 0)
                : Math.Round(req.HourlyOrFixedRate * fx, 0);

        var deal = new FreelanceContractDeal
        {
            DealCode = code,
            SourceLeadId = req.SourceLeadId,
            ProjectTitle = req.ProjectTitle.Trim(),
            ClientName = req.ClientName.Trim(),
            PlatformSource = req.PlatformSource.Trim(),
            PipelineStage = stage,
            BillingModel = req.BillingModel.Trim(),
            Currency = req.Currency.Trim().ToUpperInvariant(),
            HourlyOrFixedRate = req.HourlyOrFixedRate,
            EstimatedHours = req.EstimatedHours,
            FxRateToVnd = fx,
            ContractValueVnd = computedContract,
            InvoicedAmountVnd = req.InvoicedAmountVnd,
            PaidAmountVnd = req.PaidAmountVnd,
            InvoiceNumber = req.InvoiceNumber.Trim(),
            TaxReserve7PctVnd = Math.Round(computedContract * 0.07m, 0),
            StartDateUtc = req.StartDateUtc ?? DateTime.UtcNow,
            DueDateUtc = req.DueDateUtc ?? DateTime.UtcNow.AddDays(30),
            PaidAtUtc = stage == "Paid" ? DateTime.UtcNow : null,
            Notes = req.Notes.Trim(),
            UpdatedAtUtc = DateTime.UtcNow
        };

        _db.FreelanceContractDeals.Add(deal);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetPipelineDeals), new { id = deal.Id }, deal);
    }

    [HttpPost("pipeline/from-lead/{leadId:int}")]
    public async Task<IActionResult> CreateDealFromLead(int leadId, CancellationToken ct = default)
    {
        try
        {
            var deal = await _biService.ConvertLeadToDealAsync(leadId, ct);
            return Ok(deal);
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
    }

    [HttpPut("pipeline/{id:int}")]
    public async Task<IActionResult> UpdatePipelineDeal(int id, [FromBody] UpsertFreelanceDealRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var deal = await _db.FreelanceContractDeals.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (deal == null) return NotFound(new { message = "Không tìm thấy hồ sơ hợp đồng." });

        if (!CashflowBiService.IsValidStage(req.PipelineStage)) return BadRequest(new { message = $"Trạng thái '{req.PipelineStage}' không hợp lệ." });
        var stage = CashflowBiService.NormalizeStage(req.PipelineStage);
        var fx = req.Currency.Equals("VND", StringComparison.OrdinalIgnoreCase) ? 1m : Math.Max(1m, req.FxRateToVnd);
        var computedContract = req.ContractValueVnd.HasValue && req.ContractValueVnd.Value > 0
            ? req.ContractValueVnd.Value
            : req.BillingModel.Equals("Hourly", StringComparison.OrdinalIgnoreCase)
                ? Math.Round(req.HourlyOrFixedRate * Math.Max(1m, req.EstimatedHours) * fx, 0)
                : Math.Round(req.HourlyOrFixedRate * fx, 0);

        deal.ProjectTitle = req.ProjectTitle.Trim();
        deal.ClientName = req.ClientName.Trim();
        deal.PlatformSource = req.PlatformSource.Trim();
        deal.PipelineStage = stage;
        deal.BillingModel = req.BillingModel.Trim();
        deal.Currency = req.Currency.Trim().ToUpperInvariant();
        deal.HourlyOrFixedRate = req.HourlyOrFixedRate;
        deal.EstimatedHours = req.EstimatedHours;
        deal.FxRateToVnd = fx;
        deal.ContractValueVnd = computedContract;
        deal.InvoicedAmountVnd = req.InvoicedAmountVnd;
        deal.PaidAmountVnd = req.PaidAmountVnd;
        deal.InvoiceNumber = req.InvoiceNumber.Trim();
        deal.TaxReserve7PctVnd = Math.Round((deal.PaidAmountVnd > 0 ? deal.PaidAmountVnd : computedContract) * 0.07m, 0);
        if (req.StartDateUtc.HasValue) deal.StartDateUtc = req.StartDateUtc.Value;
        if (req.DueDateUtc.HasValue) deal.DueDateUtc = req.DueDateUtc.Value;
        if (stage == "Paid" && deal.PaidAtUtc == null) deal.PaidAtUtc = DateTime.UtcNow;
        deal.Notes = req.Notes.Trim();
        deal.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return Ok(deal);
    }

    [HttpPatch("pipeline/{id:int}/stage")]
    public async Task<IActionResult> AdvancePipelineStage(int id, [FromBody] AdvanceDealStageRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        try
        {
            var (deal, synced) = await _biService.AdvanceDealStageAsync(id, req, ct);
            return Ok(new { deal, cashflowSynced = synced });
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { message = ex.Message });
        }
    }

    [HttpDelete("pipeline/{id:int}")]
    public async Task<IActionResult> DeletePipelineDeal(int id, CancellationToken ct = default)
    {
        var deal = await _db.FreelanceContractDeals.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (deal == null) return NotFound(new { message = "Không tìm thấy hồ sơ hợp đồng." });

        _db.FreelanceContractDeals.Remove(deal);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 3. ALERT RULES CRUD & LIVE EVALUATION
    // ═══════════════════════════════════════════════════════════════════════════

    [HttpGet("alert-rules")]
    public async Task<IActionResult> GetAlertRules(
        [FromQuery] string? q = null,
        [FromQuery] string? severity = null,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 15,
        CancellationToken ct = default)
    {
        var query = _db.OpsAlertRules.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(severity) && severity != "Tất cả")
        {
            query = query.Where(r => r.Severity == severity);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(r => EF.Functions.ILike(r.RuleName, pattern) || EF.Functions.ILike(r.RuleCode, pattern) || EF.Functions.ILike(r.MetricScope, pattern))
                : query.Where(r => EF.Functions.Like(r.RuleName, pattern) || EF.Functions.Like(r.RuleCode, pattern) || EF.Functions.Like(r.MetricScope, pattern));
        }

        var all = await query.AsNoTracking().OrderByDescending(r => r.IsEnabled).ThenBy(r => r.Id).ToListAsync(ct);
        var safeSize = pageSize is 15 or 25 or 50 ? pageSize : 15;
        var total = all.Count;
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)safeSize));
        var safePage = Math.Clamp(page, 1, totalPages);

        return Ok(new
        {
            items = all.Skip((safePage - 1) * safeSize).Take(safeSize).ToList(),
            totalCount = total,
            page = safePage,
            pageSize = safeSize,
            totalPages
        });
    }

    [HttpPost("alert-rules")]
    public async Task<IActionResult> CreateAlertRule([FromBody] UpsertAlertRuleRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var code = string.IsNullOrWhiteSpace(req.RuleCode)
            ? $"RULE-{DateTime.UtcNow:yyyyMMddHHmmss}"
            : req.RuleCode.Trim().ToUpperInvariant();

        if (await _db.OpsAlertRules.AnyAsync(r => r.RuleCode == code, ct))
        {
            return BadRequest(new { message = $"Mã quy tắc '{code}' đã tồn tại." });
        }

        var rule = new OpsAlertRule
        {
            RuleCode = code,
            RuleName = req.RuleName.Trim(),
            MetricScope = req.MetricScope.Trim(),
            Comparator = req.Comparator.Trim().ToUpperInvariant(),
            ThresholdValue = req.ThresholdValue,
            Severity = req.Severity.Trim(),
            Channel = req.Channel.Trim(),
            IsEnabled = req.IsEnabled,
            Description = req.Description.Trim(),
            CreatedAtUtc = DateTime.UtcNow
        };

        _db.OpsAlertRules.Add(rule);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetAlertRules), new { id = rule.Id }, rule);
    }

    [HttpPut("alert-rules/{id:int}")]
    public async Task<IActionResult> UpdateAlertRule(int id, [FromBody] UpsertAlertRuleRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var rule = await _db.OpsAlertRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc cảnh báo." });

        rule.RuleName = req.RuleName.Trim();
        rule.MetricScope = req.MetricScope.Trim();
        rule.Comparator = req.Comparator.Trim().ToUpperInvariant();
        rule.ThresholdValue = req.ThresholdValue;
        rule.Severity = req.Severity.Trim();
        rule.Channel = req.Channel.Trim();
        rule.IsEnabled = req.IsEnabled;
        rule.Description = req.Description.Trim();

        await _db.SaveChangesAsync(ct);
        return Ok(rule);
    }

    [HttpPost("alert-rules/{id:int}/toggle")]
    public async Task<IActionResult> ToggleAlertRule(int id, CancellationToken ct = default)
    {
        var rule = await _db.OpsAlertRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc cảnh báo." });

        rule.IsEnabled = !rule.IsEnabled;
        await _db.SaveChangesAsync(ct);
        return Ok(rule);
    }

    [HttpDelete("alert-rules/{id:int}")]
    public async Task<IActionResult> DeleteAlertRule(int id, CancellationToken ct = default)
    {
        var rule = await _db.OpsAlertRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc cảnh báo." });

        _db.OpsAlertRules.Remove(rule);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("alert-rules/evaluate")]
    public async Task<IActionResult> EvaluateAlertRules(CancellationToken ct = default)
    {
        var evals = await _biService.EvaluateAllAlertRulesAsync(ct);
        return Ok(new
        {
            evaluatedCount = evals.Count,
            triggeredCount = evals.Count(x => x.IsTriggered),
            items = evals
        });
    }
}
