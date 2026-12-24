using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Động cơ đánh giá quy tắc tự động hóa CRM &amp; leo thang vi phạm SLA (hỗ trợ Dry-Run và thực thi nền).
/// </summary>
public sealed class AutomationRuleService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly AppDbContext _db;
    private readonly ILogger<AutomationRuleService> _logger;
    private readonly B2bLeadFinderService _leadService;

    public AutomationRuleService(AppDbContext db, ILogger<AutomationRuleService> logger, B2bLeadFinderService leadService)
    {
        _db = db;
        _logger = logger;
        _leadService = leadService;
    }

    public static List<RuleConditionItem> ParseConditions(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            return JsonSerializer.Deserialize<List<RuleConditionItem>>(json, JsonOpts) ?? new();
        }
        catch
        {
            return new();
        }
    }

    public static List<RuleActionItem> ParseActions(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            return JsonSerializer.Deserialize<List<RuleActionItem>>(json, JsonOpts) ?? new();
        }
        catch
        {
            return new();
        }
    }

    public sealed class RuleEvaluationResult
    {
        public int RuleId { get; set; }
        public string RuleName { get; set; } = string.Empty;
        public string TriggerEvent { get; set; } = string.Empty;
        public bool IsDryRun { get; set; }
        public int TotalEvaluated { get; set; }
        public int MatchedCount { get; set; }
        public List<MatchedLeadPreview> MatchedLeads { get; set; } = new();
        public List<string> PlannedActions { get; set; } = new();
        public DateTime EvaluatedAtUtc { get; set; } = DateTime.UtcNow;
    }

    public sealed class MatchedLeadPreview
    {
        public int LeadId { get; set; }
        public string CompanyName { get; set; } = string.Empty;
        public string Tier { get; set; } = string.Empty;
        public string Stage { get; set; } = string.Empty;
        public int AiScore { get; set; }
        public double IdleHours { get; set; }
        public decimal EstimatedDealVnd { get; set; }
        public List<string> ActionsApplied { get; set; } = new();
    }

    /// <summary>
    /// Đánh giá quy tắc tự động hóa (`EvaluateRules`) theo sự kiện hoặc chạy thử Dry-Run cho 1 rule cụ thể.
    /// </summary>
    public async Task<List<RuleEvaluationResult>> EvaluateRulesAsync(
        string triggerEvent = "*",
        int? specificRuleId = null,
        bool dryRun = false,
        B2bLead? targetLead = null,
        CancellationToken ct = default,
        TimeSpan? skipIfRunWithin = null)
    {
        var ruleQuery = _db.AutomationRules.AsQueryable();
        if (specificRuleId.HasValue)
        {
            ruleQuery = ruleQuery.Where(r => r.Id == specificRuleId.Value);
        }
        else
        {
            ruleQuery = ruleQuery.Where(r => r.IsActive);
            if (!string.IsNullOrWhiteSpace(triggerEvent) && triggerEvent != "*")
            {
                ruleQuery = ruleQuery.Where(r => r.TriggerEvent == triggerEvent);
            }
        }

        var rules = await ruleQuery
            .OrderBy(r => r.Priority)
            .ThenBy(r => r.Id)
            .ToListAsync(ct);

        // Lượt nền nhận từng quy tắc trên chính dòng dữ liệu: hai tiến trình cùng sống khi deploy không chạy trùng.
        if (skipIfRunWithin.HasValue && !dryRun)
        {
            var claimedAt = DateTime.UtcNow;
            var before = claimedAt - skipIfRunWithin.Value;
            var mine = new List<AutomationRule>();
            foreach (var rule in rules)
            {
                if (await _db.AutomationRules.Where(r => r.Id == rule.Id && (r.LastRunUtc == null || r.LastRunUtc <= before))
                        .ExecuteUpdateAsync(s => s.SetProperty(r => r.LastRunUtc, claimedAt), ct) == 1) mine.Add(rule);
            }
            rules = mine;
        }

        if (rules.Count == 0) return new List<RuleEvaluationResult>();

        List<B2bLead> candidates;
        if (targetLead != null)
        {
            candidates = new List<B2bLead> { targetLead };
        }
        else
        {
            var leadsQuery = _db.B2bLeads
                .Where(l => l.Stage != "merged" && l.MergedIntoLeadId == null && l.Stage != "lost");
            if (dryRun)
            {
                leadsQuery = leadsQuery.AsNoTracking();
            }
            candidates = await leadsQuery.OrderByDescending(l => l.AiScore).ToListAsync(ct);
        }

        var now = DateTime.UtcNow;
        var results = new List<RuleEvaluationResult>();
        var anyMutation = false;
        var stoppedTargets = new HashSet<string>();

        foreach (var rule in rules)
        {
            var conditions = ParseConditions(rule.ConditionsJson);
            var actions = ParseActions(rule.ActionsJson);
            var evalResult = new RuleEvaluationResult
            {
                RuleId = rule.Id,
                RuleName = rule.Name,
                TriggerEvent = rule.TriggerEvent,
                IsDryRun = dryRun,
                TotalEvaluated = candidates.Count,
                EvaluatedAtUtc = now
            };

            foreach (var lead in candidates)
            {
                if (!MatchesAllConditions(lead, conditions, now)) continue;

                var idleHours = Math.Round(Math.Max(0, (now - (lead.LastContactedAt ?? lead.UpdatedAt)).TotalHours), 1);
                var actionLabels = new List<string>();
                var sendFailed = false;

                foreach (var act in actions)
                {
                    if (!dryRun && string.Equals(act.Type?.Trim(), "sync_crm", StringComparison.OrdinalIgnoreCase))
                    {
                        var (syncLabel, failed) = await SyncLeadByRuleAsync(lead, act, stoppedTargets, ct);
                        actionLabels.Add(syncLabel);
                        sendFailed |= failed;
                        continue;
                    }
                    var label = FormatActionLabel(act);
                    actionLabels.Add(label);
                    if (!dryRun)
                    {
                        ApplyActionToLead(lead, act, rule, now);
                        anyMutation = true;
                    }
                }

                evalResult.MatchedLeads.Add(new MatchedLeadPreview
                {
                    LeadId = lead.Id,
                    CompanyName = lead.CompanyName,
                    Tier = lead.Tier,
                    Stage = lead.Stage,
                    AiScore = lead.AiScore,
                    IdleHours = idleHours,
                    EstimatedDealVnd = lead.EstimatedDealVnd,
                    ActionsApplied = actionLabels
                });

                if (!dryRun)
                {
                    _db.RuleExecutionLogs.Add(new RuleExecutionLog
                    {
                        RuleId = rule.Id,
                        RuleName = rule.Name,
                        TriggerEvent = rule.TriggerEvent,
                        EntityType = "B2bLead",
                        EntityId = lead.Id,
                        EntityLabel = lead.CompanyName,
                        IsDryRun = false,
                        Status = sendFailed ? "Failed" : "Success",
                        MatchedConditionsJson = rule.ConditionsJson,
                        ExecutedActionsJson = JsonSerializer.Serialize(actionLabels, JsonOpts),
                        Summary = $"Khớp quy tắc '{rule.Name}' (Chờ {idleHours:0.0}h): {string.Join("; ", actionLabels)}",
                        ExecutedAtUtc = now
                    });
                    anyMutation = true;
                }
            }

            evalResult.MatchedCount = evalResult.MatchedLeads.Count;
            evalResult.PlannedActions = actions.Select(FormatActionLabel).ToList();

            if (!dryRun && evalResult.MatchedCount > 0)
            {
                rule.ExecutionCount += evalResult.MatchedCount;
                rule.LastRunUtc = now;
                rule.UpdatedAtUtc = now;
                anyMutation = true;
            }

            results.Add(evalResult);
        }

        if (!dryRun && anyMutation)
        {
            await _db.SaveChangesAsync(ct);
        }

        return results;
    }

    public async Task<(int PoliciesEvaluated, int BreachedCount, List<RuleExecutionLog> NewLogs)> EvaluateSlaPoliciesAsync(
        int? policyId = null,
        CancellationToken ct = default)
    {
        var policyQuery = _db.SlaEscalationPolicies.AsNoTracking().Where(p => p.IsActive);
        if (policyId.HasValue && policyId.Value > 0)
        {
            policyQuery = _db.SlaEscalationPolicies.AsNoTracking().Where(p => p.Id == policyId.Value);
        }

        var policies = await policyQuery.OrderBy(p => p.EscalationLevel).ThenBy(p => p.Id).ToListAsync(ct);
        if (policies.Count == 0) return (0, 0, new List<RuleExecutionLog>());

        return await DbUtil.ExecuteInTransactionAsync(_db, async token =>
        {
            // Giữ khóa một dòng tới khi ghi xong: lượt song song phải chờ, rồi mới đọc và thấy các cảnh báo vừa ghi.
            var lockId = await _db.SlaEscalationPolicies.MinAsync(p => p.Id, token);
            await _db.SlaEscalationPolicies.Where(p => p.Id == lockId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, p => p.IsActive), token);

            var leads = await _db.B2bLeads
                .AsNoTracking()
                .Where(l => l.Stage != "merged" && l.MergedIntoLeadId == null && l.Stage != "won" && l.Stage != "lost")
                .ToListAsync(token);

            var now = DateTime.UtcNow;
            var recentThreshold = now.AddHours(-12);
            var recentLogKeys = await _db.RuleExecutionLogs
                .AsNoTracking()
                .Where(l => !l.IsDryRun && l.ExecutedAtUtc >= recentThreshold && l.EntityId != null)
                .Select(l => new { l.RuleId, l.EntityId, l.TriggerEvent })
                .ToListAsync(token);

            var existingSet = recentLogKeys
                .Select(x => $"{x.RuleId}:{x.EntityId}:{x.TriggerEvent}")
                .ToHashSet(StringComparer.Ordinal);

            var newLogs = new List<RuleExecutionLog>();
            var totalBreached = 0;

            foreach (var policy in policies)
            {
                var matchedLeads = leads.Where(l =>
                {
                    if (!string.IsNullOrWhiteSpace(policy.TargetStage) &&
                        !string.Equals(policy.TargetStage, "all", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(l.Stage, policy.TargetStage, StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                    var idleHours = (now - (l.LastContactedAt ?? l.UpdatedAt)).TotalHours;
                    return idleHours >= policy.ThresholdHours;
                }).ToList();

                totalBreached += matchedLeads.Count;

                foreach (var lead in matchedLeads)
                {
                    var refRuleId = policy.RuleId ?? -policy.Id;
                    var key = $"{refRuleId}:{lead.Id}:SlaBreach";
                    if (existingSet.Contains(key)) continue;

                    var idleHours = Math.Round((now - (lead.LastContactedAt ?? lead.UpdatedAt)).TotalHours, 1);
                    var log = new RuleExecutionLog
                    {
                        RuleId = refRuleId,
                        RuleName = policy.PolicyName,
                        TriggerEvent = "SlaBreach",
                        EntityType = policy.EntityScope,
                        EntityId = lead.Id,
                        EntityLabel = lead.CompanyName,
                        IsDryRun = false,
                        Status = "Escalated",
                        MatchedConditionsJson = JsonSerializer.Serialize(new
                        {
                            targetStage = policy.TargetStage,
                            thresholdHours = policy.ThresholdHours,
                            actualIdleHours = idleHours
                        }, JsonOpts),
                        ExecutedActionsJson = JsonSerializer.Serialize(new[]
                        {
                            $"Leo thang cấp {policy.EscalationLevel} tới {policy.EscalateToRole} ({policy.NotifyChannel})"
                        }, JsonOpts),
                        Summary = $"Vi phạm SLA {policy.ThresholdHours}h (thực tế {idleHours:0.0}h) tại chặng '{lead.Stage}' -> Leo thang cấp {policy.EscalationLevel} tới {policy.EscalateToRole}.",
                        ExecutedAtUtc = now
                    };
                    newLogs.Add(log);
                    existingSet.Add(key);
                }
            }

            if (newLogs.Count > 0)
            {
                _db.RuleExecutionLogs.AddRange(newLogs);
                await _db.SaveChangesAsync(token);
                _logger.LogInformation("SlaEscalation: Đã ghi nhận {Count} cảnh báo vi phạm SLA.", newLogs.Count);
            }

            return (policies.Count, totalBreached, newLogs);
        }, ct);
    }

    private static bool MatchesAllConditions(B2bLead lead, List<RuleConditionItem> conditions, DateTime now)
    {
        if (conditions.Count == 0) return true;
        foreach (var c in conditions)
        {
            if (!EvaluateCondition(lead, c, now)) return false;
        }
        return true;
    }

    private static bool EvaluateCondition(B2bLead lead, RuleConditionItem cond, DateTime now)
    {
        var field = (cond.Field ?? string.Empty).Trim().ToLowerInvariant();
        var op = (cond.Op ?? "eq").Trim().ToLowerInvariant();
        var targetVal = (cond.Value ?? string.Empty).Trim();

        double? numericActual = field switch
        {
            "aiscore" or "ai_score" => lead.AiScore,
            "estimateddealvnd" or "estimated_deal_vnd" or "dealvalue" => (double)lead.EstimatedDealVnd,
            "idlehours" or "idle_hours" => Math.Max(0, (now - (lead.LastContactedAt ?? lead.UpdatedAt)).TotalHours),
            _ => null
        };

        if (numericActual.HasValue && double.TryParse(targetVal, NumberStyles.Any, CultureInfo.InvariantCulture, out var targetNum))
        {
            return op switch
            {
                "gt" => numericActual.Value > targetNum,
                "gte" => numericActual.Value >= targetNum,
                "lt" => numericActual.Value < targetNum,
                "lte" => numericActual.Value <= targetNum,
                "neq" => Math.Abs(numericActual.Value - targetNum) > 0.0001,
                _ => Math.Abs(numericActual.Value - targetNum) <= 0.0001
            };
        }

        var actualStr = field switch
        {
            "tier" => lead.Tier,
            "stage" => lead.Stage,
            "industry" => lead.Industry,
            "province" => lead.Province,
            "companysize" or "company_size" => lead.CompanySize,
            "syncedtocrm" or "synced_to_crm" => lead.SyncedToCrm ? "true" : "false",
            "hasemail" or "has_email" => !string.IsNullOrWhiteSpace(lead.PublicEmail) ? "true" : "false",
            "hastaxcode" or "has_tax_code" => !string.IsNullOrWhiteSpace(lead.TaxCode) ? "true" : "false",
            _ => string.Empty
        };

        return op switch
        {
            "neq" => !string.Equals(actualStr, targetVal, StringComparison.OrdinalIgnoreCase),
            "contains" => actualStr.Contains(targetVal, StringComparison.OrdinalIgnoreCase),
            "in" => targetVal.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Any(x => string.Equals(x, actualStr, StringComparison.OrdinalIgnoreCase)),
            _ => string.Equals(actualStr, targetVal, StringComparison.OrdinalIgnoreCase)
        };
    }

    /// <summary>
    /// Quy tắc gửi CRM qua đúng một hàm với nút bấm. Worker chạy lặp nên không gửi lại hồ sơ đã được xác nhận hoặc đang chờ,
    /// tối đa 3 lần lỗi mỗi 24 giờ, và dừng app nhận đó trong lượt này sau lần lỗi đầu tiên.
    /// </summary>
    private async Task<(string Label, bool Failed)> SyncLeadByRuleAsync(B2bLead lead, RuleActionItem act, HashSet<string> stoppedTargets, CancellationToken ct)
    {
        var target = string.Equals(act.Target?.Trim(), "MiniDMS", StringComparison.OrdinalIgnoreCase) ? "MiniDMS" : "MiniCSKH";
        if (stoppedTargets.Contains(target)) return ($"Chưa gửi sang {target}: {target} vừa lỗi trong lượt này", false);

        var channel = $"Sync{target}";
        var confirmedRef = $"{target}-HTTP2";
        var since = DateTime.UtcNow.AddHours(-24);
        var past = await _db.B2bOutreachLogs.AsNoTracking()
            .Where(x => x.LeadId == lead.Id && x.Channel == channel)
            .Select(x => new { x.Status, x.ExternalRef, x.CreatedAt })
            .ToListAsync(ct);
        if (past.Any(x => x.Status == "Synced" && x.ExternalRef.StartsWith(confirmedRef))) return ($"{target} đã xác nhận hồ sơ từ trước", false);
        if (past.Any(x => x.Status == "Pending" && x.CreatedAt > since)) return ($"Đang chờ {target} xác nhận", false);
        if (past.Count(x => x.Status == "Failed" && x.CreatedAt > since) >= 3) return ($"Chưa gửi sang {target}: đã lỗi 3 lần trong 24 giờ", false);

        var res = await _leadService.SyncToCrmAsync(_db, lead, new B2bSyncCrmRequest { TargetCrm = target }, ct);
        if (res.Status == "Failed") stoppedTargets.Add(target);
        return (B2bLeadFinderService.CrmSyncMessage(res.Status, res.HttpStatus, lead.CompanyName, target), res.Status == "Failed");
    }

    private void ApplyActionToLead(B2bLead lead, RuleActionItem act, AutomationRule rule, DateTime now)
    {
        var type = (act.Type ?? string.Empty).Trim().ToLowerInvariant();
        switch (type)
        {
            case "set_stage":
                if (!string.IsNullOrWhiteSpace(act.Value))
                {
                    lead.Stage = B2bLeadFinderService.NormalizeStage(act.Value);
                    lead.UpdatedAt = now;
                }
                break;

            case "escalate_sla":
            case "assign_tag":
            case "append_note":
                var tag = string.IsNullOrWhiteSpace(act.Value)
                    ? $"[SLA:{rule.Name}]"
                    : $"[{act.Value.Trim()}]";
                if (!lead.Notes.Contains(tag, StringComparison.OrdinalIgnoreCase))
                {
                    lead.Notes = string.IsNullOrWhiteSpace(lead.Notes)
                        ? tag
                        : $"{tag} {lead.Notes}".Trim();
                    if (lead.Notes.Length > 1200) lead.Notes = lead.Notes[..1200];
                    lead.UpdatedAt = now;
                }
                break;

            case "notify_in_app":
            case "create_note":
                _db.QuickNotes.Add(new QuickNote
                {
                    Title = $"[Tự động] {rule.Name} — {lead.CompanyName}",
                    Category = "Công việc",
                    Content = string.IsNullOrWhiteSpace(act.Value)
                        ? $"Quy tắc '{rule.Name}' đã kích hoạt cho {lead.CompanyName} (MST: {lead.TaxCode}, Điểm AI: {lead.AiScore})."
                        : act.Value.Trim(),
                    IsPinned = false,
                    UpdatedAt = now
                });
                break;
        }
    }

    private static string FormatActionLabel(RuleActionItem act)
    {
        var type = (act.Type ?? string.Empty).Trim().ToLowerInvariant();
        return type switch
        {
            "escalate_sla" => $"Leo thang SLA tới {(string.IsNullOrWhiteSpace(act.Target) ? "SalesLead" : act.Target)}: {act.Value}",
            "set_stage" => $"Chuyển giai đoạn sang '{act.Value}'",
            "sync_crm" => $"Đồng bộ hồ sơ sang {(string.IsNullOrWhiteSpace(act.Target) ? "MiniCSKH" : act.Target)}",
            "notify_in_app" => $"Gửi thông báo In-App: {act.Value}",
            "create_note" => $"Tạo ghi chú nhắc việc: {act.Value}",
            "assign_tag" or "append_note" => $"Gắn nhãn/ghi chú: {act.Value}",
            "enroll_drip" => $"Đề xuất đưa vào chuỗi Drip ({act.Target})",
            _ => $"{act.Type}: {act.Target} {act.Value}".Trim()
        };
    }
}
