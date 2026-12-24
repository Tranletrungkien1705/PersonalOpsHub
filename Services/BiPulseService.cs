using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ quản lý BI Scheduled Pulse, Cảnh báo Ngưỡng, Cross-Drilldown đa chiều &amp; Snapshot ký HMAC có thời hạn.
/// </summary>
public sealed class BiPulseService
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private readonly AppDbContext _db;
    private readonly CashflowBiService _cashflowBi;
    private readonly byte[] _hmacKey;

    public BiPulseService(AppDbContext db, CashflowBiService cashflowBi, IConfiguration configuration)
    {
        _db = db;
        _cashflowBi = cashflowBi;
        var configuredKey = Environment.GetEnvironmentVariable("BI_SNAPSHOT_HMAC_KEY")
                            ?? configuration["Bi:SnapshotHmacKey"];
        var material = !string.IsNullOrWhiteSpace(configuredKey)
            ? configuredKey.Trim()
            : $"PersonalOpsHub|BiSnapshot|{Environment.MachineName}|{AppContext.BaseDirectory}";
        _hmacKey = SHA256.HashData(Encoding.UTF8.GetBytes(material));
    }

    public static DateTime ComputeNextRunUtc(PulseSchedule schedule, int runHourUtc, int dayOfWeekOrMonth, DateTime fromUtc)
    {
        var hour = Math.Clamp(runHourUtc, 0, 23);
        var baseToday = new DateTime(fromUtc.Year, fromUtc.Month, fromUtc.Day, hour, 0, 0, DateTimeKind.Utc);

        switch (schedule)
        {
            case PulseSchedule.Daily:
                return baseToday > fromUtc ? baseToday : baseToday.AddDays(1);

            case PulseSchedule.Weekly:
            {
                var targetDow = (DayOfWeek)Math.Clamp(dayOfWeekOrMonth, 0, 6);
                var daysAhead = ((int)targetDow - (int)fromUtc.DayOfWeek + 7) % 7;
                var candidate = baseToday.AddDays(daysAhead);
                return candidate > fromUtc ? candidate : candidate.AddDays(7);
            }

            case PulseSchedule.Monthly:
            {
                var day = Math.Clamp(dayOfWeekOrMonth, 1, 28);
                var candidate = new DateTime(fromUtc.Year, fromUtc.Month, day, hour, 0, 0, DateTimeKind.Utc);
                if (candidate > fromUtc) return candidate;
                var nextMonth = new DateTime(fromUtc.Year, fromUtc.Month, 1, hour, 0, 0, DateTimeKind.Utc).AddMonths(1);
                return new DateTime(nextMonth.Year, nextMonth.Month, day, hour, 0, 0, DateTimeKind.Utc);
            }

            default:
                return fromUtc.AddDays(1);
        }
    }

    public async Task<Dictionary<string, decimal>> CollectLiveMetricsAsync(CancellationToken ct = default)
    {
        var report = await _cashflowBi.BuildBiReportAsync(ct);
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);

        var monthExpenses = await _db.CashflowEntries.AsNoTracking()
            .Where(x => x.EntryType == "Expense" && x.OccurredDate >= monthStart)
            .Select(x => x.AmountVnd)
            .ToListAsync(ct);

        var recentLogs = await _db.JobExecutionLogs.AsNoTracking()
            .OrderByDescending(x => x.StartedAt)
            .Take(30)
            .ToListAsync(ct);

        var failRate = recentLogs.Count > 0
            ? Math.Round(recentLogs.Count(x => x.Status == "Failed") * 100m / recentLogs.Count, 1)
            : 0m;

        var pendingPayoutLocks = await _db.PayoutLockBatches.AsNoTracking()
            .CountAsync(x => x.LockState == "PendingHr" || x.LockState == "PendingCfo", ct);

        var netSavingsRate = report.TotalIncomeVnd > 0
            ? Math.Round((report.NetCumulativeSavingsVnd / report.TotalIncomeVnd) * 100m, 1)
            : 0m;

        return new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase)
        {
            ["RunwayMonths"] = report.RunwayMonths,
            ["YtdGrossRevenueVnd"] = report.YtdGrossRevenueVnd,
            ["MonthlyExpenseVnd"] = monthExpenses.Sum(),
            ["JobFailureRatePct"] = failRate,
            ["EcomNetProfitVnd"] = report.LiveEcommerceNetProfitVnd,
            ["PendingPayoutLocks"] = pendingPayoutLocks,
            ["NetSavingsRatePct"] = netSavingsRate,
            ["TotalIncomeVnd"] = report.TotalIncomeVnd,
            ["TaxThreshold1BnPct"] = report.TaxThreshold1BnPct
        };
    }

    public async Task<object> BuildDigestForScopeAsync(string scope, CancellationToken ct = default)
    {
        var metrics = await CollectLiveMetricsAsync(ct);
        var activeJobs = await _db.ScheduledJobs.AsNoTracking().CountAsync(j => j.IsEnabled, ct);
        var totalJobs = await _db.ScheduledJobs.AsNoTracking().CountAsync(ct);
        var pendingLeaves = await _db.LeaveOvertimeRequests.AsNoTracking()
            .CountAsync(r => r.ApprovalStage == "Submitted" || r.ApprovalStage == "HrApproved", ct);
        var activeDeals = await _db.FreelanceContractDeals.AsNoTracking()
            .CountAsync(d => d.PipelineStage != "Cancelled" && d.PipelineStage != "Paid", ct);

        var summaryText = scope switch
        {
            "CashflowBi" => $"Thu lũy kế {metrics["TotalIncomeVnd"]:N0}đ · Runway {metrics["RunwayMonths"]:N1} tháng · Ngưỡng 1 tỷ: {metrics["TaxThreshold1BnPct"]:N1}%.",
            "Pipeline" => $"{activeDeals} hợp đồng Freelance đang chạy · Lãi TMĐT {metrics["EcomNetProfitVnd"]:N0}đ.",
            "JobsAutomation" => $"{activeJobs}/{totalJobs} Job bật · Tỷ lệ lỗi 30 lượt gần nhất: {metrics["JobFailureRatePct"]:N1}%.",
            "HrOps" => $"{metrics["PendingPayoutLocks"]:N0} kỳ chi trả chờ duyệt khóa · {pendingLeaves} đơn nghỉ/OT chờ xử lý.",
            _ => $"Runway {metrics["RunwayMonths"]:N1} tháng · Lãi TMĐT {metrics["EcomNetProfitVnd"]:N0}đ · {activeJobs}/{totalJobs} Job chạy · {metrics["PendingPayoutLocks"]:N0} kỳ lương chờ khóa."
        };

        return new
        {
            scope,
            generatedAtUtc = DateTime.UtcNow,
            summaryText,
            metrics,
            counts = new { activeJobs, totalJobs, pendingLeaves, activeDeals }
        };
    }

    public async Task<(ReportPulseSubscription Pulse, ThresholdAlertEvent EventLog, object Digest)> SendPulseAsync(
        int pulseId,
        bool isTest,
        CancellationToken ct = default)
    {
        var pulse = await _db.ReportPulseSubscriptions.FirstOrDefaultAsync(x => x.Id == pulseId, ct)
                    ?? throw new KeyNotFoundException($"Không tìm thấy đăng ký Pulse #{pulseId}.");

        var digest = await BuildDigestForScopeAsync(pulse.ReportScope, ct);
        var digestJson = JsonSerializer.Serialize(digest, JsonOpts);
        using var doc = JsonDocument.Parse(digestJson);
        var summaryText = doc.RootElement.GetProperty("summaryText").GetString() ?? string.Empty;

        var now = DateTime.UtcNow;
        var deliveryStatus = string.Equals(pulse.Channel, "InApp", StringComparison.OrdinalIgnoreCase)
            ? "Delivered"
            : "DryRun";

        pulse.LastSentAtUtc = now;
        pulse.LastStatus = isTest ? "TestSent" : (deliveryStatus == "Delivered" ? "Sent" : "DryRun");
        pulse.LastDigestSummary = summaryText.Length > 980 ? summaryText[..980] : summaryText;
        pulse.UpdatedAtUtc = now;
        if (!isTest)
        {
            pulse.NextRunAtUtc = ComputeNextRunUtc(pulse.Schedule, pulse.RunHourUtc, pulse.DayOfWeekOrMonth, now);
        }

        var ev = new ThresholdAlertEvent
        {
            EventType = isTest ? "PulseTestSent" : "PulseDigestSent",
            PulseId = pulse.Id,
            RuleOrPulseCode = pulse.PulseCode,
            Title = $"{(isTest ? "[Test] " : "")}Bản tin BI: {pulse.Name}",
            MetricKey = pulse.ReportScope,
            Severity = "Info",
            Channel = pulse.Channel,
            DeliveryStatus = deliveryStatus,
            PayloadJson = digestJson,
            Message = summaryText,
            CreatedAtUtc = now
        };

        _db.ThresholdAlertEvents.Add(ev);
        await _db.SaveChangesAsync(ct);

        return (pulse, ev, digest);
    }

    public async Task<(List<object> Results, List<ThresholdAlertEvent> TriggeredEvents)> EvaluateThresholdRulesAsync(
        bool ignoreCooldown = false,
        CancellationToken ct = default)
    {
        return await DbUtil.ExecuteInTransactionAsync(_db, async token =>
        {
            var rules = await _db.ThresholdAlertRules.OrderBy(r => r.Id).ToListAsync(token);
            var metrics = await CollectLiveMetricsAsync(token);
            var now = DateTime.UtcNow;

            var results = new List<object>();
            var createdEvents = new List<ThresholdAlertEvent>();

            foreach (var rule in rules)
            {
                var observed = metrics.TryGetValue(rule.MetricKey, out var val) ? val : 0m;
                var conditionMet = rule.IsEnabled && Compare(observed, rule.Operator, rule.ThresholdValue);
                var cooldownReady = ignoreCooldown
                    || !rule.LastTriggeredAtUtc.HasValue
                    || (now - rule.LastTriggeredAtUtc.Value).TotalMinutes >= Math.Max(1, rule.CooldownMinutes);

                rule.LastEvalValue = observed;
                rule.LastEvalAtUtc = now;
                rule.UpdatedAtUtc = now;

                var eventEmitted = false;
                // Giành quyền báo trên chính dòng quy tắc: hai tiến trình cùng đánh giá thì chỉ một bên tạo cảnh báo.
                var seen = rule.LastTriggeredAtUtc;
                if (conditionMet && cooldownReady && await _db.ThresholdAlertRules
                        .Where(r => r.Id == rule.Id && r.LastTriggeredAtUtc == seen)
                        .ExecuteUpdateAsync(s => s.SetProperty(r => r.LastTriggeredAtUtc, now), token) == 1)
                {
                    rule.LastTriggeredAtUtc = now;
                    var ev = new ThresholdAlertEvent
                    {
                        EventType = "ThresholdTriggered",
                        RuleId = rule.Id,
                        RuleOrPulseCode = rule.RuleCode,
                        Title = $"Cảnh báo ngưỡng: {rule.RuleName}",
                        MetricKey = rule.MetricKey,
                        ObservedValue = observed,
                        ThresholdValue = rule.ThresholdValue,
                        Severity = rule.Severity,
                        Channel = rule.Channel,
                        DeliveryStatus = string.Equals(rule.Channel, "InApp", StringComparison.OrdinalIgnoreCase) ? "Delivered" : "DryRun",
                        PayloadJson = JsonSerializer.Serialize(new
                        {
                            ruleCode = rule.RuleCode,
                            metricKey = rule.MetricKey,
                            @operator = rule.Operator,
                            observed,
                            threshold = rule.ThresholdValue,
                            recipients = rule.Recipients
                        }, JsonOpts),
                        Message = $"Chỉ số {rule.MetricKey} đạt {observed:N2} ({rule.Operator} {rule.ThresholdValue:N2}).",
                        CreatedAtUtc = now
                    };
                    _db.ThresholdAlertEvents.Add(ev);
                    createdEvents.Add(ev);
                    eventEmitted = true;
                }

                results.Add(new
                {
                    ruleId = rule.Id,
                    ruleCode = rule.RuleCode,
                    ruleName = rule.RuleName,
                    metricKey = rule.MetricKey,
                    @operator = rule.Operator,
                    thresholdValue = rule.ThresholdValue,
                    observedValue = observed,
                    isTriggered = conditionMet,
                    eventEmitted,
                    severity = rule.Severity,
                    channel = rule.Channel
                });
            }

            await _db.SaveChangesAsync(token);
            return (results, createdEvents);
        }, ct);
    }

    public async Task<int> DispatchDuePulsesAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var dueIds = await _db.ReportPulseSubscriptions.AsNoTracking()
            .Where(p => p.IsEnabled && p.NextRunAtUtc <= now)
            .Select(p => p.Id)
            .ToListAsync(ct);

        var count = 0;
        foreach (var id in dueIds)
        {
            // Nhận kỳ gửi trên dòng đăng ký, cùng giao dịch với bản tin: gửi hỏng thì kỳ này vẫn còn nguyên.
            count += await DbUtil.ExecuteInTransactionAsync(_db, async token =>
            {
                var claimed = await _db.ReportPulseSubscriptions
                    .Where(p => p.Id == id && p.IsEnabled && p.NextRunAtUtc <= now)
                    .ExecuteUpdateAsync(s => s.SetProperty(p => p.NextRunAtUtc, now.AddMinutes(1)), token);
                if (claimed == 1) await SendPulseAsync(id, isTest: false, token);
                return claimed;
            }, ct);
        }
        return count;
    }

    public async Task<object> RunDrilldownAsync(string metric, string dimension, string? value, CancellationToken ct = default)
    {
        var normMetric = string.IsNullOrWhiteSpace(metric) ? "revenue" : metric.Trim();
        var normDim = string.IsNullOrWhiteSpace(dimension) ? "channel" : dimension.Trim();
        var normVal = string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        if (string.Equals(normDim, "channel", StringComparison.OrdinalIgnoreCase))
        {
            var orders = await _db.EcommerceOrders.AsNoTracking()
                .Where(o => o.Status != "Hoàn/Hủy")
                .OrderByDescending(o => o.CreatedAt)
                .ToListAsync(ct);

            var filtered = normVal == null
                ? orders
                : orders.Where(o => string.Equals(o.Channel, normVal, StringComparison.OrdinalIgnoreCase)).ToList();

            var breakdown = orders
                .GroupBy(o => o.Channel)
                .Select(g => new
                {
                    key = g.Key,
                    count = g.Count(),
                    amountVnd = string.Equals(normMetric, "netProfit", StringComparison.OrdinalIgnoreCase)
                        ? g.Sum(x => x.NetProfit)
                        : g.Sum(x => x.UnitPrice * x.Quantity)
                })
                .OrderByDescending(x => x.amountVnd)
                .ToList();

            var totalAmt = filtered.Sum(o => string.Equals(normMetric, "netProfit", StringComparison.OrdinalIgnoreCase)
                ? o.NetProfit
                : o.UnitPrice * o.Quantity);

            return new
            {
                metric = normMetric,
                dimension = normDim,
                value = normVal ?? "Tất cả",
                totalCount = filtered.Count,
                totalAmountVnd = totalAmt,
                avgAmountVnd = filtered.Count > 0 ? Math.Round(totalAmt / filtered.Count, 0) : 0m,
                breakdown,
                records = filtered.Take(50).Select(o => new
                {
                    id = o.Id,
                    code = o.OrderCode,
                    title = $"{o.ProductSku} · {o.CustomerName}",
                    category = o.Channel,
                    status = o.Status,
                    amountVnd = string.Equals(normMetric, "netProfit", StringComparison.OrdinalIgnoreCase)
                        ? o.NetProfit
                        : o.UnitPrice * o.Quantity,
                    dateUtc = o.CreatedAt
                }).ToList()
            };
        }

        if (string.Equals(normDim, "month", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normDim, "sourceCategory", StringComparison.OrdinalIgnoreCase))
        {
            var entries = await _db.CashflowEntries.AsNoTracking()
                .OrderByDescending(e => e.OccurredDate)
                .ToListAsync(ct);

            var byType = entries;
            if (string.Equals(normMetric, "income", StringComparison.OrdinalIgnoreCase))
                byType = entries.Where(e => e.EntryType == "Income").ToList();
            else if (string.Equals(normMetric, "expense", StringComparison.OrdinalIgnoreCase))
                byType = entries.Where(e => e.EntryType == "Expense").ToList();
            else if (string.Equals(normMetric, "taxReserve", StringComparison.OrdinalIgnoreCase))
                byType = entries.Where(e => e.EntryType == "TaxReserve").ToList();

            var isMonth = string.Equals(normDim, "month", StringComparison.OrdinalIgnoreCase);
            var filtered = normVal == null
                ? byType
                : byType.Where(e => isMonth
                    ? string.Equals(e.OccurredDate.ToString("yyyy-MM", CultureInfo.InvariantCulture), normVal, StringComparison.OrdinalIgnoreCase)
                    : string.Equals(e.SourceCategory, normVal, StringComparison.OrdinalIgnoreCase)).ToList();

            var breakdown = byType
                .GroupBy(e => isMonth ? e.OccurredDate.ToString("yyyy-MM", CultureInfo.InvariantCulture) : e.SourceCategory)
                .Select(g => new
                {
                    key = g.Key,
                    count = g.Count(),
                    amountVnd = g.Sum(x => x.AmountVnd)
                })
                .OrderByDescending(x => x.amountVnd)
                .ToList();

            var totalAmt = filtered.Sum(x => x.AmountVnd);
            return new
            {
                metric = normMetric,
                dimension = normDim,
                value = normVal ?? "Tất cả",
                totalCount = filtered.Count,
                totalAmountVnd = totalAmt,
                avgAmountVnd = filtered.Count > 0 ? Math.Round(totalAmt / filtered.Count, 0) : 0m,
                breakdown,
                records = filtered.Take(50).Select(e => new
                {
                    id = e.Id,
                    code = e.EntryCode,
                    title = e.Title,
                    category = e.SourceCategory,
                    status = e.EntryType,
                    amountVnd = e.AmountVnd,
                    dateUtc = e.OccurredDate
                }).ToList()
            };
        }

        if (string.Equals(normDim, "stage", StringComparison.OrdinalIgnoreCase))
        {
            var deals = await _db.FreelanceContractDeals.AsNoTracking()
                .OrderByDescending(d => d.UpdatedAtUtc)
                .ToListAsync(ct);

            var filtered = normVal == null
                ? deals
                : deals.Where(d => string.Equals(d.PipelineStage, normVal, StringComparison.OrdinalIgnoreCase)).ToList();

            var breakdown = deals
                .GroupBy(d => d.PipelineStage)
                .Select(g => new
                {
                    key = g.Key,
                    count = g.Count(),
                    amountVnd = g.Sum(x => x.ContractValueVnd)
                })
                .OrderByDescending(x => x.amountVnd)
                .ToList();

            var totalAmt = filtered.Sum(d => d.ContractValueVnd);
            return new
            {
                metric = normMetric,
                dimension = normDim,
                value = normVal ?? "Tất cả",
                totalCount = filtered.Count,
                totalAmountVnd = totalAmt,
                avgAmountVnd = filtered.Count > 0 ? Math.Round(totalAmt / filtered.Count, 0) : 0m,
                breakdown,
                records = filtered.Take(50).Select(d => new
                {
                    id = d.Id,
                    code = d.DealCode,
                    title = $"{d.ProjectTitle} ({d.ClientName})",
                    category = d.PlatformSource,
                    status = d.PipelineStage,
                    amountVnd = d.ContractValueVnd,
                    dateUtc = d.UpdatedAtUtc
                }).ToList()
            };
        }

        // Jobs / Execution logs drilldown
        var logs = await _db.JobExecutionLogs.AsNoTracking()
            .OrderByDescending(l => l.StartedAt)
            .Take(100)
            .ToListAsync(ct);

        var jobFiltered = normVal == null
            ? logs
            : logs.Where(l =>
                string.Equals(l.Status, normVal, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(l.JobName, normVal, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(l.Trigger, normVal, StringComparison.OrdinalIgnoreCase)).ToList();

        var jobBreakdown = logs
            .GroupBy(l => l.Status)
            .Select(g => new
            {
                key = g.Key,
                count = g.Count(),
                amountVnd = (decimal)g.Sum(x => x.DurationMs)
            })
            .ToList();

        return new
        {
            metric = normMetric,
            dimension = normDim,
            value = normVal ?? "Tất cả",
            totalCount = jobFiltered.Count,
            totalAmountVnd = (decimal)jobFiltered.Sum(x => x.ItemsProcessed),
            avgAmountVnd = jobFiltered.Count > 0 ? Math.Round((decimal)jobFiltered.Average(x => x.DurationMs), 0) : 0m,
            breakdown = jobBreakdown,
            records = jobFiltered.Take(50).Select(l => new
            {
                id = l.Id,
                code = $"LOG-{l.Id}",
                title = l.JobName,
                category = l.Trigger,
                status = l.Status,
                amountVnd = (decimal)l.DurationMs,
                dateUtc = l.StartedAt
            }).ToList()
        };
    }

    public async Task<(BiReportSnapshot Snapshot, string Token)> CreateSignedSnapshotAsync(
        CreateBiSnapshotRequest req,
        string actor,
        int? expiresInSecondsOverride = null,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var expiresAtUtc = expiresInSecondsOverride.HasValue
            ? now.AddSeconds(expiresInSecondsOverride.Value)
            : now.AddHours(Math.Clamp(req.ExpiresInHours, 1, 720));

        var code = $"SNAP-{now:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";

        var snapshot = new BiReportSnapshot
        {
            SnapshotCode = code,
            Title = req.Title.Trim(),
            Scope = req.Scope.Trim(),
            FiltersJson = req.Filters != null ? JsonSerializer.Serialize(req.Filters, JsonOpts) : "{}",
            SummaryPayloadJson = req.Payload != null ? JsonSerializer.Serialize(req.Payload, JsonOpts) : "{}",
            CreatedBy = string.IsNullOrWhiteSpace(actor) ? "Admin" : actor.Trim(),
            ExpiresAtUtc = expiresAtUtc,
            CreatedAtUtc = now
        };

        _db.BiReportSnapshots.Add(snapshot);
        await _db.SaveChangesAsync(ct);

        var tokenPayload = JsonSerializer.Serialize(new
        {
            sid = snapshot.SnapshotCode,
            exp = new DateTimeOffset(expiresAtUtc).ToUnixTimeSeconds()
        }, JsonOpts);

        var payloadBytes = Encoding.UTF8.GetBytes(tokenPayload);
        var payloadB64 = WebEncoders.Base64UrlEncode(payloadBytes);
        var sigBytes = HMACSHA256.HashData(_hmacKey, payloadBytes);
        var sigB64 = WebEncoders.Base64UrlEncode(sigBytes);

        return (snapshot, $"{payloadB64}.{sigB64}");
    }

    public async Task<object> ResolveSignedSnapshotAsync(string token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token) || !token.Contains('.', StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("Token ảnh chụp báo cáo không hợp lệ.");
        }

        var parts = token.Trim().Split('.', 2);
        byte[] payloadBytes;
        byte[] providedSig;
        try
        {
            payloadBytes = WebEncoders.Base64UrlDecode(parts[0]);
            providedSig = WebEncoders.Base64UrlDecode(parts[1]);
        }
        catch (FormatException)
        {
            throw new UnauthorizedAccessException("Định dạng chữ ký token không hợp lệ.");
        }

        var expectedSig = HMACSHA256.HashData(_hmacKey, payloadBytes);
        if (providedSig.Length != expectedSig.Length || !CryptographicOperations.FixedTimeEquals(providedSig, expectedSig))
        {
            throw new UnauthorizedAccessException("Chữ ký HMAC của ảnh chụp báo cáo không hợp lệ hoặc đã bị chỉnh sửa.");
        }

        string? sid;
        long exp;
        try
        {
            using var doc = JsonDocument.Parse(payloadBytes);
            sid = doc.RootElement.GetProperty("sid").GetString();
            exp = doc.RootElement.GetProperty("exp").GetInt64();
        }
        catch (Exception)
        {
            throw new UnauthorizedAccessException("Nội dung token ảnh chụp không hợp lệ.");
        }

        if (string.IsNullOrWhiteSpace(sid))
        {
            throw new UnauthorizedAccessException("Token thiếu mã ảnh chụp.");
        }

        if (exp <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            throw new SnapshotExpiredException("Liên kết ảnh chụp báo cáo đã hết hạn.");
        }

        var snapshot = await _db.BiReportSnapshots.AsNoTracking()
            .FirstOrDefaultAsync(s => s.SnapshotCode == sid, ct)
            ?? throw new KeyNotFoundException("Không tìm thấy ảnh chụp báo cáo tương ứng.");

        if (snapshot.RevokedAtUtc.HasValue || snapshot.ExpiresAtUtc <= DateTime.UtcNow)
        {
            throw new SnapshotExpiredException("Ảnh chụp báo cáo đã hết hạn hoặc bị thu hồi.");
        }

        return new
        {
            readOnly = true,
            snapshotCode = snapshot.SnapshotCode,
            title = snapshot.Title,
            scope = snapshot.Scope,
            filters = JsonSerializer.Deserialize<JsonElement>(snapshot.FiltersJson),
            payload = JsonSerializer.Deserialize<JsonElement>(snapshot.SummaryPayloadJson),
            createdBy = snapshot.CreatedBy,
            createdAtUtc = snapshot.CreatedAtUtc,
            expiresAtUtc = snapshot.ExpiresAtUtc
        };
    }

    private static bool Compare(decimal val, string op, decimal threshold) => op.ToUpperInvariant() switch
    {
        "LT" => val < threshold,
        "LTE" => val <= threshold,
        "GT" => val > threshold,
        "GTE" => val >= threshold,
        "EQ" => val == threshold,
        _ => false
    };
}

public sealed class SnapshotExpiredException : Exception
{
    public SnapshotExpiredException(string message) : base(message) { }
}
