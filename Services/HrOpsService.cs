using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ Nhân sự &amp; Cộng tác viên (Leave/OT Approval Chain, Shift Conflict Validator,
/// 3-Step Immutable Payout Lock &amp; Employee Self-Service).
/// </summary>
public sealed class HrOpsService
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    private readonly AppDbContext _db;

    public HrOpsService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<ShiftConflictValidationResult> ValidateShiftConflictsAsync(
        ValidateShiftConflictRequest req,
        CancellationToken ct = default)
    {
        if (req.EndUtc <= req.StartUtc)
        {
            throw new ArgumentException("Thời gian kết thúc ca phải sau thời gian bắt đầu.");
        }

        var memberCode = req.MemberCode.Trim().ToUpperInvariant();
        var startUtc = DateTime.SpecifyKind(req.StartUtc, DateTimeKind.Utc);
        var endUtc = DateTime.SpecifyKind(req.EndUtc, DateTimeKind.Utc);

        var conflicts = new List<ShiftConflictItemDto>();

        var overlappingShifts = await _db.SubcontractorShifts.AsNoTracking()
            .Where(s => s.MemberCode == memberCode
                        && s.Status != "Cancelled"
                        && (!req.ExcludeShiftId.HasValue || s.Id != req.ExcludeShiftId.Value)
                        && s.StartUtc < endUtc
                        && s.EndUtc > startUtc)
            .OrderBy(s => s.StartUtc)
            .ToListAsync(ct);

        foreach (var sh in overlappingShifts)
        {
            conflicts.Add(new ShiftConflictItemDto(
                Kind: "ShiftOverlap",
                ReferenceCode: sh.ShiftCode,
                Title: $"Trùng ca trực {sh.ShiftType} ({sh.ProjectCode})",
                StartUtc: sh.StartUtc,
                EndUtc: sh.EndUtc,
                Severity: "Critical",
                Message: $"Thành viên {memberCode} đã có ca {sh.ShiftCode} từ {sh.StartUtc:dd/MM HH:mm} đến {sh.EndUtc:dd/MM HH:mm} UTC."));
        }

        var overlappingLeaves = await _db.LeaveOvertimeRequests.AsNoTracking()
            .Where(r => r.MemberCode == memberCode
                        && (r.RequestType == "AnnualLeave" || r.RequestType == "SickLeave" || r.RequestType == "CompOff")
                        && (r.ApprovalStage == "Submitted" || r.ApprovalStage == "HrApproved" || r.ApprovalStage == "Approved")
                        && r.StartUtc < endUtc
                        && r.EndUtc > startUtc)
            .OrderBy(r => r.StartUtc)
            .ToListAsync(ct);

        foreach (var lv in overlappingLeaves)
        {
            conflicts.Add(new ShiftConflictItemDto(
                Kind: "LeaveOverlap",
                ReferenceCode: lv.RequestCode,
                Title: $"Trùng đơn nghỉ phép ({lv.ApprovalStage})",
                StartUtc: lv.StartUtc,
                EndUtc: lv.EndUtc,
                Severity: lv.ApprovalStage == "Approved" ? "Critical" : "Warning",
                Message: $"Đơn nghỉ {lv.RequestCode} ({lv.ApprovalStage}) trùng khung giờ {lv.StartUtc:dd/MM HH:mm} - {lv.EndUtc:dd/MM HH:mm} UTC."));
        }

        var hours = (endUtc - startUtc).TotalHours;
        if (hours > 12)
        {
            conflicts.Add(new ShiftConflictItemDto(
                Kind: "ExcessiveDuration",
                ReferenceCode: "POLICY-12H",
                Title: "Ca trực vượt ngưỡng 12 giờ liên tục",
                StartUtc: startUtc,
                EndUtc: endUtc,
                Severity: "Warning",
                Message: $"Thời lượng ca {hours:N1} giờ vượt quá giới hạn an toàn 12 giờ/ca."));
        }

        return new ShiftConflictValidationResult(
            MemberCode: memberCode,
            HasConflict: conflicts.Count > 0,
            ConflictCount: conflicts.Count,
            Conflicts: conflicts);
    }

    public async Task<(SubcontractorShift Shift, ShiftConflictValidationResult Validation)> CreateShiftAsync(
        CreateShiftRequest req,
        CancellationToken ct = default)
    {
        var memberCode = req.MemberCode.Trim().ToUpperInvariant();
        var member = await _db.MemberLeaveBalances.AsNoTracking()
            .FirstOrDefaultAsync(m => m.MemberCode == memberCode, ct)
            ?? throw new KeyNotFoundException($"Không tìm thấy nhân sự/cộng tác viên '{memberCode}'.");

        var validation = await ValidateShiftConflictsAsync(new ValidateShiftConflictRequest
        {
            MemberCode = memberCode,
            StartUtc = req.StartUtc,
            EndUtc = req.EndUtc
        }, ct);

        if (req.RejectOnConflict && validation.HasConflict)
        {
            throw new ConflictException($"Phát hiện {validation.ConflictCount} xung đột lịch trực: {validation.Conflicts[0].Message}");
        }

        var now = DateTime.UtcNow;
        var shift = new SubcontractorShift
        {
            ShiftCode = $"SHF-{now:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}",
            MemberCode = memberCode,
            MemberName = member.MemberName,
            ProjectCode = string.IsNullOrWhiteSpace(req.ProjectCode) ? "OPS-CORE" : req.ProjectCode.Trim().ToUpperInvariant(),
            StartUtc = DateTime.SpecifyKind(req.StartUtc, DateTimeKind.Utc),
            EndUtc = DateTime.SpecifyKind(req.EndUtc, DateTimeKind.Utc),
            ShiftType = string.IsNullOrWhiteSpace(req.ShiftType) ? "Regular" : req.ShiftType.Trim(),
            Status = "Scheduled",
            HasConflict = validation.HasConflict,
            ConflictSummary = validation.HasConflict
                ? string.Join(" | ", validation.Conflicts.Select(c => c.Message))
                : string.Empty,
            Notes = req.Notes.Trim(),
            CreatedAtUtc = now
        };

        _db.SubcontractorShifts.Add(shift);
        await _db.SaveChangesAsync(ct);
        return (shift, validation);
    }

    public async Task<LeaveOvertimeRequest> CreateLeaveOrOvertimeAsync(
        CreateLeaveOvertimeRequest req,
        string actor,
        CancellationToken ct = default)
    {
        if (req.EndUtc <= req.StartUtc)
        {
            throw new ArgumentException("Thời gian kết thúc phải sau thời gian bắt đầu.");
        }

        var memberCode = req.MemberCode.Trim().ToUpperInvariant();
        var balance = await _db.MemberLeaveBalances
            .Where(m => m.MemberCode == memberCode)
            .OrderByDescending(m => m.Year)
            .FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException($"Không tìm thấy hồ sơ quỹ phép của '{memberCode}'.");

        var isLeave = req.RequestType is "AnnualLeave" or "SickLeave" or "CompOff";
        var days = req.DaysRequested > 0
            ? req.DaysRequested
            : (isLeave ? Math.Max(0.5m, Math.Round((decimal)(req.EndUtc - req.StartUtc).TotalHours / 8m, 1)) : 0m);
        var hours = req.HoursRequested > 0
            ? req.HoursRequested
            : Math.Round((decimal)(req.EndUtc - req.StartUtc).TotalHours, 1);

        if (req.RequestType == "AnnualLeave" && days > balance.RemainingDays)
        {
            throw new ArgumentException($"Số ngày phép yêu cầu ({days:N1}) vượt quá phép còn lại ({balance.RemainingDays:N1} ngày).");
        }

        var now = DateTime.UtcNow;
        var trail = new List<ApprovalTrailEntry>();
        var stage = "Draft";
        var step = 0;

        if (req.AutoSubmit)
        {
            stage = "Submitted";
            step = 1;
            trail.Add(new ApprovalTrailEntry("submit", actor, now, "Khởi tạo & gửi duyệt bước 1"));
            if (req.RequestType == "AnnualLeave")
            {
                balance.PendingDays += days;
                balance.UpdatedAtUtc = now;
            }
        }

        var entity = new LeaveOvertimeRequest
        {
            RequestCode = $"LR-{now:yyyyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}",
            MemberCode = memberCode,
            MemberName = balance.MemberName,
            Email = balance.Email,
            RequestType = req.RequestType.Trim(),
            StartUtc = DateTime.SpecifyKind(req.StartUtc, DateTimeKind.Utc),
            EndUtc = DateTime.SpecifyKind(req.EndUtc, DateTimeKind.Utc),
            DaysRequested = days,
            HoursRequested = hours,
            Reason = req.Reason.Trim(),
            ApprovalStage = stage,
            CurrentStep = step,
            SubmittedBy = req.AutoSubmit ? actor : string.Empty,
            SubmittedAtUtc = req.AutoSubmit ? now : null,
            ApprovalTrailJson = JsonSerializer.Serialize(trail, JsonOpts),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        _db.LeaveOvertimeRequests.Add(entity);
        await _db.SaveChangesAsync(ct);
        return entity;
    }

    public async Task<LeaveOvertimeRequest> AdvanceLeaveApprovalAsync(
        int requestId,
        AdvanceLeaveApprovalRequest req,
        string actor,
        CancellationToken ct = default)
    {
        return await DbUtil.ExecuteInTransactionAsync(_db, async innerCt =>
        {
            var entity = await _db.LeaveOvertimeRequests.FirstOrDefaultAsync(r => r.Id == requestId, innerCt)
                         ?? throw new KeyNotFoundException($"Không tìm thấy đơn nghỉ phép/OT #{requestId}.");

            if (entity.ApprovalStage is "Approved" or "Rejected")
            {
                throw new ConflictException($"Đơn {entity.RequestCode} đã kết thúc ở trạng thái '{entity.ApprovalStage}', không thể chuyển bước tiếp.");
            }

            var action = req.Action.Trim().ToLowerInvariant();
            var now = DateTime.UtcNow;
            var trail = DeserializeTrail(entity.ApprovalTrailJson);
            var balance = await _db.MemberLeaveBalances
                .Where(m => m.MemberCode == entity.MemberCode)
                .OrderByDescending(m => m.Year)
                .FirstOrDefaultAsync(innerCt);

            switch (action)
            {
                case "submit":
                    if (entity.ApprovalStage != "Draft")
                        throw new ConflictException($"Chỉ đơn ở trạng thái Draft mới được gửi duyệt (hiện tại: {entity.ApprovalStage}).");
                    entity.ApprovalStage = "Submitted";
                    entity.CurrentStep = 1;
                    entity.SubmittedBy = actor;
                    entity.SubmittedAtUtc = now;
                    if (balance != null && entity.RequestType == "AnnualLeave")
                    {
                        balance.PendingDays += entity.DaysRequested;
                        balance.UpdatedAtUtc = now;
                    }
                    break;

                case "approve-hr":
                    if (entity.ApprovalStage != "Submitted")
                        throw new ConflictException($"Bước approve-hr yêu cầu trạng thái Submitted (hiện tại: {entity.ApprovalStage}).");
                    entity.ApprovalStage = "HrApproved";
                    entity.CurrentStep = 2;
                    entity.HrApprovedBy = actor;
                    entity.HrApprovedAtUtc = now;
                    break;

                case "approve-cfo":
                    if (entity.ApprovalStage != "HrApproved")
                        throw new ConflictException($"Bước approve-cfo yêu cầu trạng thái HrApproved (hiện tại: {entity.ApprovalStage}).");
                    entity.ApprovalStage = "Approved";
                    entity.CurrentStep = 3;
                    entity.CfoApprovedBy = actor;
                    entity.CfoApprovedAtUtc = now;
                    if (balance != null)
                    {
                        if (entity.RequestType == "AnnualLeave")
                        {
                            balance.PendingDays = Math.Max(0m, balance.PendingDays - entity.DaysRequested);
                            balance.UsedDays += entity.DaysRequested;
                            balance.RemainingDays = Math.Max(0m, balance.AnnualEntitlementDays - balance.UsedDays);
                        }
                        else if (entity.RequestType == "Overtime")
                        {
                            balance.OvertimeHoursYtd += entity.HoursRequested;
                        }
                        balance.UpdatedAtUtc = now;
                    }
                    break;

                case "reject":
                    if (entity.ApprovalStage is not ("Submitted" or "HrApproved"))
                        throw new ConflictException($"Không thể từ chối đơn ở trạng thái {entity.ApprovalStage}.");
                    entity.ApprovalStage = "Rejected";
                    entity.CurrentStep = -1;
                    entity.RejectedBy = actor;
                    entity.RejectedAtUtc = now;
                    entity.RejectionReason = string.IsNullOrWhiteSpace(req.Comment) ? "Từ chối phê duyệt" : req.Comment.Trim();
                    if (balance != null && entity.RequestType == "AnnualLeave")
                    {
                        balance.PendingDays = Math.Max(0m, balance.PendingDays - entity.DaysRequested);
                        balance.UpdatedAtUtc = now;
                    }
                    break;

                default:
                    throw new ArgumentException($"Hành động '{req.Action}' không hợp lệ. Hỗ trợ: submit, approve-hr, approve-cfo, reject.");
            }

            trail.Add(new ApprovalTrailEntry(action, actor, now, req.Comment.Trim()));
            entity.ApprovalTrailJson = JsonSerializer.Serialize(trail, JsonOpts);
            entity.UpdatedAtUtc = now;

            await _db.SaveChangesAsync(innerCt);
            return entity;
        }, ct);
    }

    public async Task<(PayoutLockBatch Batch, List<SubcontractorPayslip> Payslips)> CreatePayoutBatchAsync(
        CreatePayoutLockBatchRequest req,
        string actor,
        CancellationToken ct = default)
    {
        return await DbUtil.ExecuteInTransactionAsync(_db, async innerCt =>
        {
            var now = DateTime.UtcNow;
            var code = string.IsNullOrWhiteSpace(req.BatchCode)
                ? $"PAY-{req.PeriodMonth.Replace("-", "")}-{now:HHmmss}"
                : req.BatchCode.Trim().ToUpperInvariant();

            if (await _db.PayoutLockBatches.AnyAsync(b => b.BatchCode == code, innerCt))
            {
                throw new ArgumentException($"Mã kỳ chi trả '{code}' đã tồn tại.");
            }

            var members = await _db.MemberLeaveBalances.AsNoTracking().ToListAsync(innerCt);
            var memberMap = members.ToDictionary(m => m.MemberCode, StringComparer.OrdinalIgnoreCase);

            var lines = req.Lines.Count > 0
                ? req.Lines
                : members.Select(m => new CreatePayoutLineDto
                {
                    MemberCode = m.MemberCode,
                    WorkingDays = 22m,
                    OvertimeHours = 4m,
                    BonusVnd = 0m
                }).ToList();

            var batch = new PayoutLockBatch
            {
                BatchCode = code,
                PeriodMonth = req.PeriodMonth.Trim(),
                Title = req.Title.Trim(),
                LockState = "Draft",
                IsImmutable = false,
                Notes = req.Notes.Trim(),
                ApprovalTrailJson = JsonSerializer.Serialize(new[]
                {
                    new ApprovalTrailEntry("create", actor, now, "Khởi tạo kỳ quyết toán chi trả")
                }, JsonOpts),
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            _db.PayoutLockBatches.Add(batch);
            await _db.SaveChangesAsync(innerCt);

            var payslips = new List<SubcontractorPayslip>();
            foreach (var line in lines)
            {
                var mc = line.MemberCode.Trim().ToUpperInvariant();
                if (!memberMap.TryGetValue(mc, out var m))
                {
                    throw new KeyNotFoundException($"Không tìm thấy cộng tác viên '{mc}'.");
                }

                var dayRate = Math.Round(m.BaseMonthlyRateVnd / 22m, 0);
                var basePay = Math.Round(dayRate * Math.Max(0m, line.WorkingDays), 0);
                var hourlyOtRate = Math.Round((m.BaseMonthlyRateVnd / 176m) * 1.5m, 0);
                var otPay = Math.Round(hourlyOtRate * Math.Max(0m, line.OvertimeHours), 0);
                var gross = basePay + otPay + Math.Max(0m, line.BonusVnd);
                var tax = Math.Round(gross * 0.10m, 0);
                var net = gross - tax;

                var slip = new SubcontractorPayslip
                {
                    PayslipCode = $"PS-{code}-{mc}",
                    BatchId = batch.Id,
                    MemberCode = mc,
                    MemberName = m.MemberName,
                    Email = m.Email,
                    PeriodMonth = batch.PeriodMonth,
                    WorkingDays = line.WorkingDays,
                    OvertimeHours = line.OvertimeHours,
                    BasePayVnd = basePay,
                    OvertimePayVnd = otPay,
                    BonusVnd = Math.Max(0m, line.BonusVnd),
                    TaxWithheldVnd = tax,
                    NetPayoutVnd = net,
                    PayoutStatus = "Draft",
                    IsLocked = false,
                    CreatedAtUtc = now
                };
                payslips.Add(slip);
            }

            batch.MemberCount = payslips.Count;
            batch.TotalGrossVnd = payslips.Sum(p => p.BasePayVnd + p.OvertimePayVnd + p.BonusVnd);
            batch.TotalOvertimeVnd = payslips.Sum(p => p.OvertimePayVnd);
            batch.TotalTaxWithheldVnd = payslips.Sum(p => p.TaxWithheldVnd);
            batch.TotalNetPayoutVnd = payslips.Sum(p => p.NetPayoutVnd);

            _db.SubcontractorPayslips.AddRange(payslips);
            await _db.SaveChangesAsync(innerCt);

            return (batch, payslips);
        }, ct);
    }

    public async Task<PayoutLockBatch> AdvancePayoutLockAsync(
        int batchId,
        string stepAction,
        string? comment,
        string actor,
        CancellationToken ct = default)
    {
        return await DbUtil.ExecuteInTransactionAsync(_db, async innerCt =>
        {
            var batch = await _db.PayoutLockBatches.FirstOrDefaultAsync(b => b.Id == batchId, innerCt)
                        ?? throw new KeyNotFoundException($"Không tìm thấy kỳ chi trả #{batchId}.");

            if (batch.IsImmutable || string.Equals(batch.LockState, "Locked", StringComparison.OrdinalIgnoreCase))
            {
                throw new ConflictException($"Kỳ chi trả {batch.BatchCode} đã khóa bất biến (Locked) và không thể thay đổi.");
            }

            if (string.Equals(batch.LockState, "Rejected", StringComparison.OrdinalIgnoreCase))
            {
                throw new ConflictException($"Kỳ chi trả {batch.BatchCode} đã bị từ chối, không thể chuyển bước.");
            }

            var now = DateTime.UtcNow;
            var trail = DeserializeTrail(batch.ApprovalTrailJson);
            var slips = await _db.SubcontractorPayslips.Where(p => p.BatchId == batch.Id).ToListAsync(innerCt);

            var normAction = stepAction.Trim().ToLowerInvariant();
            switch (normAction)
            {
                case "submit-lock":
                    if (batch.LockState != "Draft")
                        throw new ConflictException($"Chỉ được submit-lock từ trạng thái Draft (hiện tại: {batch.LockState}).");
                    batch.LockState = "PendingHr";
                    batch.SubmittedBy = actor;
                    batch.SubmittedAtUtc = now;
                    foreach (var s in slips) s.PayoutStatus = "PendingApproval";
                    break;

                case "approve-hr":
                    if (batch.LockState != "PendingHr")
                        throw new ConflictException($"Bước approve-hr yêu cầu trạng thái PendingHr (hiện tại: {batch.LockState}).");
                    batch.LockState = "PendingCfo";
                    batch.HrApprovedBy = actor;
                    batch.HrApprovedAtUtc = now;
                    break;

                case "approve-cfo":
                    if (batch.LockState != "PendingCfo")
                        throw new ConflictException($"Bước approve-cfo yêu cầu trạng thái PendingCfo (hiện tại: {batch.LockState}).");
                    batch.LockState = "Locked";
                    batch.IsImmutable = true;
                    batch.CfoApprovedBy = actor;
                    batch.CfoApprovedAtUtc = now;
                    batch.LockedAtUtc = now;
                    var payload = $"{batch.BatchCode}|{batch.PeriodMonth}|{batch.TotalNetPayoutVnd}|{batch.MemberCount}|{now:O}";
                    batch.ContentSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();
                    foreach (var s in slips)
                    {
                        s.IsLocked = true;
                        s.PayoutStatus = "Locked";
                    }
                    break;

                case "reject":
                    if (batch.LockState is not ("PendingHr" or "PendingCfo"))
                        throw new ConflictException($"Chỉ được từ chối khi kỳ chi trả đang PendingHr hoặc PendingCfo (hiện tại: {batch.LockState}).");
                    batch.LockState = "Rejected";
                    batch.RejectedBy = actor;
                    batch.RejectedAtUtc = now;
                    batch.RejectionReason = string.IsNullOrWhiteSpace(comment) ? "Từ chối khóa chi trả" : comment.Trim();
                    foreach (var s in slips) s.PayoutStatus = "Draft";
                    break;

                default:
                    throw new ArgumentException($"Bước khóa '{stepAction}' không hợp lệ.");
            }

            trail.Add(new ApprovalTrailEntry(normAction, actor, now, comment?.Trim() ?? string.Empty));
            batch.ApprovalTrailJson = JsonSerializer.Serialize(trail, JsonOpts);
            batch.UpdatedAtUtc = now;

            await _db.SaveChangesAsync(innerCt);
            return batch;
        }, ct);
    }

    public async Task DeletePayoutBatchAsync(int batchId, CancellationToken ct = default)
    {
        var batch = await _db.PayoutLockBatches.FirstOrDefaultAsync(b => b.Id == batchId, ct)
                    ?? throw new KeyNotFoundException($"Không tìm thấy kỳ chi trả #{batchId}.");

        if (batch.IsImmutable || string.Equals(batch.LockState, "Locked", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConflictException($"Kỳ chi trả {batch.BatchCode} đã khóa bất biến (Locked), không thể xóa.");
        }

        var slips = await _db.SubcontractorPayslips.Where(p => p.BatchId == batch.Id).ToListAsync(ct);
        _db.SubcontractorPayslips.RemoveRange(slips);
        _db.PayoutLockBatches.Remove(batch);
        await _db.SaveChangesAsync(ct);
    }

    private static List<ApprovalTrailEntry> DeserializeTrail(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<ApprovalTrailEntry>();
        try
        {
            return JsonSerializer.Deserialize<List<ApprovalTrailEntry>>(json, JsonOpts) ?? new List<ApprovalTrailEntry>();
        }
        catch (JsonException)
        {
            return new List<ApprovalTrailEntry>();
        }
    }
}

public sealed record ApprovalTrailEntry(string Step, string Actor, DateTime AtUtc, string Comment);

public sealed record ShiftConflictItemDto(
    string Kind,
    string ReferenceCode,
    string Title,
    DateTime StartUtc,
    DateTime EndUtc,
    string Severity,
    string Message);

public sealed record ShiftConflictValidationResult(
    string MemberCode,
    bool HasConflict,
    int ConflictCount,
    List<ShiftConflictItemDto> Conflicts);

public sealed class ConflictException : Exception
{
    public ConflictException(string message) : base(message) { }
}
