using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Quản trị quy tắc tự động hóa CRM &amp; chính sách leo thang SLA (CRUD, Dry-Run, Escalations).
/// </summary>
[ApiController]
[Authorize(Roles = "Admin")]
public class AutomationRulesController : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly AppDbContext _db;
    private readonly AutomationRuleService _ruleService;

    public AutomationRulesController(AppDbContext db, AutomationRuleService ruleService)
    {
        _db = db;
        _ruleService = ruleService;
    }

    [HttpGet("api/v1/automation-rules")]
    public async Task<IActionResult> GetRules(
        [FromQuery] string? q = null,
        [FromQuery] string? triggerEvent = null,
        [FromQuery] bool? isActive = null,
        CancellationToken ct = default)
    {
        var query = _db.AutomationRules.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(triggerEvent) && triggerEvent != "Tất cả")
        {
            var trig = triggerEvent.Trim();
            query = query.Where(r => r.TriggerEvent == trig);
        }

        if (isActive.HasValue)
        {
            query = query.Where(r => r.IsActive == isActive.Value);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(r => EF.Functions.ILike(r.Name, pattern) || EF.Functions.ILike(r.Description, pattern) || EF.Functions.ILike(r.TriggerEvent, pattern))
                : query.Where(r => EF.Functions.Like(r.Name, pattern) || EF.Functions.Like(r.Description, pattern) || EF.Functions.Like(r.TriggerEvent, pattern));
        }

        var items = await query
            .AsNoTracking()
            .OrderBy(r => r.Priority)
            .ThenBy(r => r.Id)
            .ToListAsync(ct);

        var dtos = items.Select(ToDto).ToList();
        return Ok(dtos);
    }

    [HttpPost("api/v1/automation-rules")]
    public async Task<IActionResult> CreateRule([FromBody] UpsertAutomationRuleRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var now = DateTime.UtcNow;
        var rule = new AutomationRule
        {
            Name = req.Name.Trim(),
            TriggerEvent = req.TriggerEvent.Trim(),
            ConditionsJson = JsonSerializer.Serialize(req.Conditions ?? new(), JsonOpts),
            ActionsJson = JsonSerializer.Serialize(req.Actions ?? new(), JsonOpts),
            Priority = req.Priority,
            IsActive = req.IsActive,
            Description = (req.Description ?? string.Empty).Trim(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.AutomationRules.Add(rule);
        await _db.SaveChangesAsync(ct);
        return CreatedAtAction(nameof(GetRules), new { id = rule.Id }, ToDto(rule));
    }

    [HttpPut("api/v1/automation-rules/{id:int}")]
    public async Task<IActionResult> UpdateRule(int id, [FromBody] UpsertAutomationRuleRequest req, CancellationToken ct = default)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var rule = await _db.AutomationRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc tự động hóa." });

        rule.Name = req.Name.Trim();
        rule.TriggerEvent = req.TriggerEvent.Trim();
        rule.ConditionsJson = JsonSerializer.Serialize(req.Conditions ?? new(), JsonOpts);
        rule.ActionsJson = JsonSerializer.Serialize(req.Actions ?? new(), JsonOpts);
        rule.Priority = req.Priority;
        rule.IsActive = req.IsActive;
        rule.Description = (req.Description ?? string.Empty).Trim();
        rule.UpdatedAtUtc = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);
        return Ok(ToDto(rule));
    }

    [HttpPatch("api/v1/automation-rules/{id:int}/toggle")]
    public async Task<IActionResult> ToggleRule(int id, CancellationToken ct = default)
    {
        var rule = await _db.AutomationRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc tự động hóa." });

        rule.IsActive = !rule.IsActive;
        rule.UpdatedAtUtc = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        return Ok(ToDto(rule));
    }

    [HttpDelete("api/v1/automation-rules/{id:int}")]
    public async Task<IActionResult> DeleteRule(int id, CancellationToken ct = default)
    {
        var rule = await _db.AutomationRules.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc tự động hóa." });

        _db.AutomationRules.Remove(rule);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("api/v1/automation-rules/{id:int}/dry-run")]
    public async Task<IActionResult> DryRunRule(int id, CancellationToken ct = default)
    {
        var rule = await _db.AutomationRules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc tự động hóa." });

        var evals = await _ruleService.EvaluateRulesAsync(rule.TriggerEvent, specificRuleId: id, dryRun: true, ct: ct);
        var result = evals.FirstOrDefault();
        return Ok(new
        {
            ruleId = id,
            ruleName = rule.Name,
            isDryRun = true,
            totalEvaluated = result?.TotalEvaluated ?? 0,
            matchedCount = result?.MatchedCount ?? 0,
            plannedActions = result?.PlannedActions ?? new List<string>(),
            matchedLeads = result?.MatchedLeads ?? new List<AutomationRuleService.MatchedLeadPreview>(),
            message = result != null && result.MatchedCount > 0
                ? $"Dry-Run: Tìm thấy {result.MatchedCount}/{result.TotalEvaluated} doanh nghiệp khớp quy tắc '{rule.Name}' (chưa ghi thay đổi DB)."
                : $"Dry-Run: Hiện chưa có doanh nghiệp nào khớp điều kiện quy tắc '{rule.Name}'."
        });
    }

    [HttpPost("api/v1/automation-rules/{id:int}/run")]
    public async Task<IActionResult> RunRuleNow(int id, CancellationToken ct = default)
    {
        var rule = await _db.AutomationRules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (rule == null) return NotFound(new { message = "Không tìm thấy quy tắc tự động hóa." });

        var evals = await _ruleService.EvaluateRulesAsync(rule.TriggerEvent, specificRuleId: id, dryRun: false, ct: ct);
        var result = evals.FirstOrDefault();
        var updatedRule = await _db.AutomationRules.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        return Ok(new
        {
            rule = updatedRule != null ? ToDto(updatedRule) : null,
            matchedCount = result?.MatchedCount ?? 0,
            matchedLeads = result?.MatchedLeads ?? new List<AutomationRuleService.MatchedLeadPreview>(),
            message = $"Đã chạy quy tắc '{rule.Name}': khớp {result?.MatchedCount ?? 0} doanh nghiệp."
        });
    }

    [HttpGet("api/v1/automation-rules/logs")]
    public async Task<IActionResult> GetLogs([FromQuery] int? ruleId = null, [FromQuery] int limit = 60, CancellationToken ct = default)
    {
        var query = _db.RuleExecutionLogs.AsNoTracking().AsQueryable();
        if (ruleId.HasValue)
        {
            query = query.Where(x => x.RuleId == ruleId.Value);
        }

        var items = await query
            .AsNoTracking()
            .OrderByDescending(x => x.ExecutedAtUtc)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(ct);

        return Ok(items);
    }

    [HttpGet("api/v1/sla-policies")]
    public async Task<IActionResult> GetSlaPolicies(CancellationToken ct = default)
    {
        var policies = await _db.SlaEscalationPolicies
            .AsNoTracking()
            .OrderBy(p => p.EscalationLevel)
            .ThenBy(p => p.Id)
            .ToListAsync(ct);
        return Ok(policies);
    }

    [HttpGet("api/v1/sla-policies/{id:int}/escalations")]
    public async Task<IActionResult> GetSlaEscalations(int id, CancellationToken ct = default)
    {
        SlaEscalationPolicy? policy = null;
        if (id > 0)
        {
            policy = await _db.SlaEscalationPolicies.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
            if (policy == null) return NotFound(new { message = "Không tìm thấy chính sách SLA." });
        }

        var policies = policy != null
            ? new List<SlaEscalationPolicy> { policy }
            : await _db.SlaEscalationPolicies.AsNoTracking().OrderBy(p => p.EscalationLevel).ToListAsync(ct);

        var leads = await _db.B2bLeads
            .AsNoTracking()
            .Where(l => l.Stage != "merged" && l.MergedIntoLeadId == null && l.Stage != "won" && l.Stage != "lost")
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
        var breaches = new List<object>();
        foreach (var pol in policies.Where(p => p.IsActive))
        {
            foreach (var lead in leads)
            {
                if (!string.IsNullOrWhiteSpace(pol.TargetStage) &&
                    !string.Equals(pol.TargetStage, "all", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(lead.Stage, pol.TargetStage, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                var idleHours = Math.Round((now - (lead.LastContactedAt ?? lead.UpdatedAt)).TotalHours, 1);
                if (idleHours >= pol.ThresholdHours)
                {
                    breaches.Add(new
                    {
                        policyId = pol.Id,
                        policyName = pol.PolicyName,
                        escalationLevel = pol.EscalationLevel,
                        escalateToRole = pol.EscalateToRole,
                        notifyChannel = pol.NotifyChannel,
                        thresholdHours = pol.ThresholdHours,
                        leadId = lead.Id,
                        companyName = lead.CompanyName,
                        tier = lead.Tier,
                        stage = lead.Stage,
                        idleHours
                    });
                }
            }
        }

        var recentLogsQuery = _db.RuleExecutionLogs.AsNoTracking().Where(l => l.TriggerEvent == "SlaBreach");
        if (policy != null)
        {
            var refId = policy.RuleId ?? -policy.Id;
            recentLogsQuery = recentLogsQuery.Where(l => l.RuleId == refId);
        }

        var logs = await recentLogsQuery
            .OrderByDescending(l => l.ExecutedAtUtc)
            .Take(50)
            .ToListAsync(ct);

        return Ok(new
        {
            policyId = id,
            policy,
            policies,
            breachedCount = breaches.Count,
            breaches,
            logs
        });
    }

    [HttpPost("api/v1/sla-policies/{id:int}/escalations")]
    public async Task<IActionResult> UpsertOrTriggerSlaEscalation(
        int id,
        [FromBody] UpsertSlaEscalationRequest? req,
        CancellationToken ct = default)
    {
        if (req != null && !ModelState.IsValid) return ValidationProblem(ModelState);

        SlaEscalationPolicy? policy = null;
        if (id > 0)
        {
            policy = await _db.SlaEscalationPolicies.FirstOrDefaultAsync(p => p.Id == id, ct);
        }

        if (req != null && !string.IsNullOrWhiteSpace(req.PolicyName))
        {
            if (policy == null)
            {
                policy = new SlaEscalationPolicy
                {
                    RuleId = req.RuleId,
                    PolicyName = req.PolicyName.Trim(),
                    EntityScope = string.IsNullOrWhiteSpace(req.EntityScope) ? "B2bLead" : req.EntityScope.Trim(),
                    ThresholdHours = req.ThresholdHours ?? 24,
                    EscalationLevel = req.EscalationLevel ?? 1,
                    EscalateToRole = string.IsNullOrWhiteSpace(req.EscalateToRole) ? "SalesLead" : req.EscalateToRole.Trim(),
                    NotifyChannel = string.IsNullOrWhiteSpace(req.NotifyChannel) ? "InApp" : req.NotifyChannel.Trim(),
                    TargetStage = string.IsNullOrWhiteSpace(req.TargetStage) ? "new" : req.TargetStage.Trim().ToLowerInvariant(),
                    IsActive = req.IsActive ?? true,
                    CreatedAtUtc = DateTime.UtcNow
                };
                _db.SlaEscalationPolicies.Add(policy);
            }
            else
            {
                policy.RuleId = req.RuleId ?? policy.RuleId;
                policy.PolicyName = req.PolicyName.Trim();
                if (!string.IsNullOrWhiteSpace(req.EntityScope)) policy.EntityScope = req.EntityScope.Trim();
                if (req.ThresholdHours.HasValue) policy.ThresholdHours = req.ThresholdHours.Value;
                if (req.EscalationLevel.HasValue) policy.EscalationLevel = req.EscalationLevel.Value;
                if (!string.IsNullOrWhiteSpace(req.EscalateToRole)) policy.EscalateToRole = req.EscalateToRole.Trim();
                if (!string.IsNullOrWhiteSpace(req.NotifyChannel)) policy.NotifyChannel = req.NotifyChannel.Trim();
                if (!string.IsNullOrWhiteSpace(req.TargetStage)) policy.TargetStage = req.TargetStage.Trim().ToLowerInvariant();
                if (req.IsActive.HasValue) policy.IsActive = req.IsActive.Value;
            }
            await _db.SaveChangesAsync(ct);
        }
        else if (id > 0 && policy == null)
        {
            return NotFound(new { message = "Không tìm thấy chính sách SLA." });
        }

        var (policiesEvaluated, breachedCount, newLogs) = await _ruleService.EvaluateSlaPoliciesAsync(
            policy?.Id ?? (id > 0 ? id : null),
            ct);

        return Ok(new
        {
            policy,
            policiesEvaluated,
            breachedCount,
            escalationsCreated = newLogs.Count,
            logs = newLogs,
            message = $"Đã kiểm tra {policiesEvaluated} chính sách SLA: phát hiện {breachedCount} hồ sơ vượt hạn, tạo {newLogs.Count} cảnh báo leo thang mới."
        });
    }

    private static object ToDto(AutomationRule rule) => new
    {
        id = rule.Id,
        name = rule.Name,
        triggerEvent = rule.TriggerEvent,
        conditionsJson = rule.ConditionsJson,
        conditions = AutomationRuleService.ParseConditions(rule.ConditionsJson),
        actionsJson = rule.ActionsJson,
        actions = AutomationRuleService.ParseActions(rule.ActionsJson),
        priority = rule.Priority,
        isActive = rule.IsActive,
        executionCount = rule.ExecutionCount,
        lastRunUtc = rule.LastRunUtc,
        description = rule.Description,
        createdAtUtc = rule.CreatedAtUtc,
        updatedAtUtc = rule.UpdatedAtUtc
    };
}
