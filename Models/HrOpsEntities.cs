using System.ComponentModel.DataAnnotations;

namespace PersonalOpsHub.Models;

/// <summary>
/// Quỹ phép năm &amp; tăng ca lũy kế cho nhân sự vận hành / cộng tác viên dự án.
/// </summary>
public class MemberLeaveBalance
{
    public int Id { get; set; }

    [Required, MaxLength(48)]
    public string MemberCode { get; set; } = string.Empty;

    [Required, MaxLength(160)]
    public string MemberName { get; set; } = string.Empty;

    [MaxLength(180)]
    public string Email { get; set; } = string.Empty;

    [MaxLength(120)]
    public string RoleTitle { get; set; } = "Cộng tác viên / Ops";

    [MaxLength(80)]
    public string Department { get; set; } = "PersonalOps Delivery";

    public int Year { get; set; } = DateTime.UtcNow.Year;

    public decimal AnnualEntitlementDays { get; set; } = 12m;

    public decimal UsedDays { get; set; }

    public decimal PendingDays { get; set; }

    public decimal RemainingDays { get; set; } = 12m;

    public decimal OvertimeHoursYtd { get; set; }

    public decimal BaseMonthlyRateVnd { get; set; } = 18_000_000m;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Ca làm việc / lịch trực dự án của thành viên hoặc cộng tác viên.
/// </summary>
public class SubcontractorShift
{
    public int Id { get; set; }

    [Required, MaxLength(64)]
    public string ShiftCode { get; set; } = string.Empty;

    [Required, MaxLength(48)]
    public string MemberCode { get; set; } = string.Empty;

    [Required, MaxLength(160)]
    public string MemberName { get; set; } = string.Empty;

    [MaxLength(64)]
    public string ProjectCode { get; set; } = string.Empty;

    public DateTime StartUtc { get; set; }

    public DateTime EndUtc { get; set; }

    /// <summary>Regular | Overtime | OnCall</summary>
    [Required, MaxLength(24)]
    public string ShiftType { get; set; } = "Regular";

    /// <summary>Scheduled | Completed | Cancelled</summary>
    [Required, MaxLength(24)]
    public string Status { get; set; } = "Scheduled";

    public bool HasConflict { get; set; }

    [MaxLength(400)]
    public string ConflictSummary { get; set; } = string.Empty;

    [MaxLength(400)]
    public string Notes { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Đơn nghỉ phép / đăng ký tăng ca / đổi ca theo chuỗi duyệt đa bước (Submitted -&gt; HrApproved -&gt; Approved).
/// </summary>
public class LeaveOvertimeRequest
{
    public int Id { get; set; }

    [Required, MaxLength(64)]
    public string RequestCode { get; set; } = string.Empty;

    [Required, MaxLength(48)]
    public string MemberCode { get; set; } = string.Empty;

    [Required, MaxLength(160)]
    public string MemberName { get; set; } = string.Empty;

    [MaxLength(180)]
    public string Email { get; set; } = string.Empty;

    /// <summary>AnnualLeave | SickLeave | Overtime | CompOff</summary>
    [Required, MaxLength(32)]
    public string RequestType { get; set; } = "AnnualLeave";

    public DateTime StartUtc { get; set; }

    public DateTime EndUtc { get; set; }

    public decimal DaysRequested { get; set; }

    public decimal HoursRequested { get; set; }

    [Required, MaxLength(500)]
    public string Reason { get; set; } = string.Empty;

    /// <summary>Draft | Submitted | HrApproved | Approved | Rejected</summary>
    [Required, MaxLength(24)]
    public string ApprovalStage { get; set; } = "Draft";

    /// <summary>0=Draft, 1=Submitted, 2=HrApproved, 3=Approved, -1=Rejected</summary>
    public int CurrentStep { get; set; }

    [MaxLength(120)]
    public string SubmittedBy { get; set; } = string.Empty;

    public DateTime? SubmittedAtUtc { get; set; }

    [MaxLength(120)]
    public string HrApprovedBy { get; set; } = string.Empty;

    public DateTime? HrApprovedAtUtc { get; set; }

    [MaxLength(120)]
    public string CfoApprovedBy { get; set; } = string.Empty;

    public DateTime? CfoApprovedAtUtc { get; set; }

    [MaxLength(120)]
    public string RejectedBy { get; set; } = string.Empty;

    public DateTime? RejectedAtUtc { get; set; }

    [MaxLength(400)]
    public string RejectionReason { get; set; } = string.Empty;

    public string ApprovalTrailJson { get; set; } = "[]";

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Kỳ chốt chi trả / bảng lương cộng tác viên với chuỗi khóa 3 bước bất biến (submit-lock -&gt; approve-hr -&gt; approve-cfo).
/// </summary>
public class PayoutLockBatch
{
    public int Id { get; set; }

    [Required, MaxLength(64)]
    public string BatchCode { get; set; } = string.Empty;

    [Required, MaxLength(16)]
    public string PeriodMonth { get; set; } = DateTime.UtcNow.ToString("yyyy-MM");

    [Required, MaxLength(240)]
    public string Title { get; set; } = string.Empty;

    public int MemberCount { get; set; }

    public decimal TotalGrossVnd { get; set; }

    public decimal TotalOvertimeVnd { get; set; }

    public decimal TotalTaxWithheldVnd { get; set; }

    public decimal TotalNetPayoutVnd { get; set; }

    /// <summary>Draft | PendingHr | PendingCfo | Locked | Rejected</summary>
    [Required, MaxLength(24)]
    public string LockState { get; set; } = "Draft";

    public bool IsImmutable { get; set; }

    [MaxLength(120)]
    public string SubmittedBy { get; set; } = string.Empty;

    public DateTime? SubmittedAtUtc { get; set; }

    [MaxLength(120)]
    public string HrApprovedBy { get; set; } = string.Empty;

    public DateTime? HrApprovedAtUtc { get; set; }

    [MaxLength(120)]
    public string CfoApprovedBy { get; set; } = string.Empty;

    public DateTime? CfoApprovedAtUtc { get; set; }

    public DateTime? LockedAtUtc { get; set; }

    [MaxLength(120)]
    public string RejectedBy { get; set; } = string.Empty;

    public DateTime? RejectedAtUtc { get; set; }

    [MaxLength(400)]
    public string RejectionReason { get; set; } = string.Empty;

    public string ApprovalTrailJson { get; set; } = "[]";

    [MaxLength(128)]
    public string ContentSha256 { get; set; } = string.Empty;

    [MaxLength(600)]
    public string Notes { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Phiếu chi trả / bảng lương thành viên gắn với kỳ chốt PayoutLockBatch.
/// </summary>
public class SubcontractorPayslip
{
    public int Id { get; set; }

    [Required, MaxLength(64)]
    public string PayslipCode { get; set; } = string.Empty;

    public int BatchId { get; set; }

    [Required, MaxLength(48)]
    public string MemberCode { get; set; } = string.Empty;

    [Required, MaxLength(160)]
    public string MemberName { get; set; } = string.Empty;

    [MaxLength(180)]
    public string Email { get; set; } = string.Empty;

    [Required, MaxLength(16)]
    public string PeriodMonth { get; set; } = string.Empty;

    public decimal WorkingDays { get; set; }

    public decimal OvertimeHours { get; set; }

    public decimal BasePayVnd { get; set; }

    public decimal OvertimePayVnd { get; set; }

    public decimal BonusVnd { get; set; }

    public decimal TaxWithheldVnd { get; set; }

    public decimal NetPayoutVnd { get; set; }

    /// <summary>Draft | PendingApproval | Locked | Paid</summary>
    [Required, MaxLength(24)]
    public string PayoutStatus { get; set; } = "Draft";

    public bool IsLocked { get; set; }

    public DateTime? PaidAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}

public sealed class CreateLeaveOvertimeRequest
{
    [Required, MaxLength(48)]
    public string MemberCode { get; set; } = string.Empty;

    [Required, MaxLength(32)]
    public string RequestType { get; set; } = "AnnualLeave";

    public DateTime StartUtc { get; set; }

    public DateTime EndUtc { get; set; }

    public decimal DaysRequested { get; set; }

    public decimal HoursRequested { get; set; }

    [Required, MaxLength(500)]
    public string Reason { get; set; } = string.Empty;

    public bool AutoSubmit { get; set; } = true;
}

public sealed class AdvanceLeaveApprovalRequest
{
    /// <summary>submit | approve-hr | approve-cfo | reject</summary>
    [Required, MaxLength(24)]
    public string Action { get; set; } = "approve-hr";

    [MaxLength(400)]
    public string Comment { get; set; } = string.Empty;
}

public sealed class ValidateShiftConflictRequest
{
    [Required, MaxLength(48)]
    public string MemberCode { get; set; } = string.Empty;

    public DateTime StartUtc { get; set; }

    public DateTime EndUtc { get; set; }

    public int? ExcludeShiftId { get; set; }
}

public sealed class CreateShiftRequest
{
    [Required, MaxLength(48)]
    public string MemberCode { get; set; } = string.Empty;

    [MaxLength(64)]
    public string ProjectCode { get; set; } = "OPS-CORE";

    public DateTime StartUtc { get; set; }

    public DateTime EndUtc { get; set; }

    [MaxLength(24)]
    public string ShiftType { get; set; } = "Regular";

    [MaxLength(400)]
    public string Notes { get; set; } = string.Empty;

    public bool RejectOnConflict { get; set; } = false;
}

public sealed class CreatePayoutLockBatchRequest
{
    public string BatchCode { get; set; } = string.Empty;

    [Required, MaxLength(16)]
    public string PeriodMonth { get; set; } = DateTime.UtcNow.ToString("yyyy-MM");

    [Required, MaxLength(240)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(600)]
    public string Notes { get; set; } = string.Empty;

    public List<CreatePayoutLineDto> Lines { get; set; } = new();
}

public sealed class CreatePayoutLineDto
{
    [Required, MaxLength(48)]
    public string MemberCode { get; set; } = string.Empty;

    public decimal WorkingDays { get; set; } = 22m;

    public decimal OvertimeHours { get; set; }

    public decimal BonusVnd { get; set; }
}

public sealed class PayoutApprovalActionRequest
{
    [MaxLength(400)]
    public string Comment { get; set; } = string.Empty;
}

/// <summary>Trạng thái chuỗi phê duyệt khóa lương/chi trả 3 bước bất biến.</summary>
public sealed record PayrollLockApproval(
    int BatchId,
    string BatchCode,
    string PeriodMonth,
    string LockStage,
    bool IsImmutableLocked,
    string SealSha256);

/// <summary>Thông tin bước duyệt nghỉ phép / tăng ca.</summary>
public sealed record LeaveApprovalStep(
    int RequestId,
    string ApprovalStage,
    string ApproverRole,
    string Action,
    DateTime DecidedAtUtc);

/// <summary>Kết quả kiểm tra xung đột ca làm việc / nghỉ phép.</summary>
public static class ShiftConflictValidator
{
    public static bool HasOverlap(DateTime aStart, DateTime aEnd, DateTime bStart, DateTime bEnd)
        => aStart < bEnd && bStart < aEnd;
}
