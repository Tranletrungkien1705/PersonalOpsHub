using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Data;

/// <summary>
/// Nạp dữ liệu khởi tạo cho BI Scheduled Pulse, Threshold Alerts và HR/ESS Ops (Leave, Shift, Payout Lock).
/// </summary>
public static class OpsBiAndHrSeeder
{
    public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;

        if (!await db.ReportPulseSubscriptions.AnyAsync(ct))
        {
            db.ReportPulseSubscriptions.AddRange(
                new ReportPulseSubscription
                {
                    PulseCode = "PULSE-EXEC-WEEKLY",
                    Name = "Báo cáo Điều hành Tổng hợp Thứ 2 hàng tuần",
                    ReportScope = "ExecutiveOverview",
                    Schedule = PulseSchedule.Weekly,
                    RunHourUtc = 1,
                    DayOfWeekOrMonth = 1,
                    Channel = "InApp",
                    Recipients = "owner@personalopshub.vn",
                    IncludedMetricsJson = JsonSerializer.Serialize(new[] { "RunwayMonths", "TotalIncomeVnd", "EcomNetProfitVnd", "ActiveJobs" }),
                    IsEnabled = true,
                    LastSentAtUtc = now.AddDays(-3),
                    NextRunAtUtc = now.AddDays(4),
                    LastStatus = "Sent",
                    LastDigestSummary = "Runway 8.4 tháng · Lãi ròng TMĐT đạt 29.4% biên · 5/6 Job tự động hoạt động ổn định.",
                    CreatedAtUtc = now.AddDays(-14),
                    UpdatedAtUtc = now.AddDays(-3)
                },
                new ReportPulseSubscription
                {
                    PulseCode = "PULSE-CASHFLOW-DAILY",
                    Name = "Nhịp Thu Chi & Ngưỡng Thuế HKD 1 Tỷ hàng ngày",
                    ReportScope = "CashflowBi",
                    Schedule = PulseSchedule.Daily,
                    RunHourUtc = 12,
                    DayOfWeekOrMonth = 0,
                    Channel = "Email",
                    Recipients = "owner@personalopshub.vn,cfo@personalopshub.vn",
                    IncludedMetricsJson = JsonSerializer.Serialize(new[] { "YtdGrossRevenueVnd", "TaxThreshold1BnPct", "NetCumulativeSavingsVnd" }),
                    IsEnabled = true,
                    LastSentAtUtc = now.AddHours(-12),
                    NextRunAtUtc = now.AddHours(12),
                    LastStatus = "Sent",
                    LastDigestSummary = "Doanh thu YTD chạm 72.4% ngưỡng 1 tỷ NĐ 141/2026 · Dự phòng thuế đạt 94%.",
                    CreatedAtUtc = now.AddDays(-10),
                    UpdatedAtUtc = now.AddHours(-12)
                },
                new ReportPulseSubscription
                {
                    PulseCode = "PULSE-HR-PAYOUT-MONTHLY",
                    Name = "Tổng hợp Ca trực & Chốt chi trả Cộng tác viên cuối tháng",
                    ReportScope = "HrOps",
                    Schedule = PulseSchedule.Monthly,
                    RunHourUtc = 2,
                    DayOfWeekOrMonth = 25,
                    Channel = "Webhook",
                    Recipients = "https://ops-hooks.internal.local/hr-digest",
                    IncludedMetricsJson = JsonSerializer.Serialize(new[] { "PendingPayoutLocks", "OvertimeHoursYtd", "PendingLeaveRequests" }),
                    IsEnabled = true,
                    LastSentAtUtc = now.AddDays(-15),
                    NextRunAtUtc = now.AddDays(15),
                    LastStatus = "DryRun",
                    LastDigestSummary = "Đã tổng hợp 3 phiếu chi trả cộng tác viên, 0 xung đột ca trực.",
                    CreatedAtUtc = now.AddDays(-20),
                    UpdatedAtUtc = now.AddDays(-15)
                }
            );
        }

        if (!await db.ThresholdAlertRules.AnyAsync(ct))
        {
            db.ThresholdAlertRules.AddRange(
                new ThresholdAlertRule
                {
                    RuleCode = "BI-RUNWAY-6M",
                    RuleName = "Cảnh báo Runway tài chính dưới 6 tháng",
                    MetricKey = "RunwayMonths",
                    Operator = "LT",
                    ThresholdValue = 6m,
                    Severity = "Critical",
                    Channel = "InApp",
                    Recipients = "owner@personalopshub.vn",
                    CooldownMinutes = 120,
                    IsEnabled = true,
                    LastEvalValue = 8.4m,
                    LastEvalAtUtc = now.AddMinutes(-30),
                    Description = "Kích hoạt ngay khi số tháng dự phòng tiền mặt giảm xuống dưới 6.0 tháng.",
                    CreatedAtUtc = now.AddDays(-12),
                    UpdatedAtUtc = now.AddMinutes(-30)
                },
                new ThresholdAlertRule
                {
                    RuleCode = "BI-TAX-YTD-850M",
                    RuleName = "Ngưỡng doanh thu HKD 2026 chạm 850 triệu",
                    MetricKey = "YtdGrossRevenueVnd",
                    Operator = "GTE",
                    ThresholdValue = 850_000_000m,
                    Severity = "Warning",
                    Channel = "Email",
                    Recipients = "owner@personalopshub.vn",
                    CooldownMinutes = 360,
                    IsEnabled = true,
                    LastEvalValue = 710_000_000m,
                    LastEvalAtUtc = now.AddMinutes(-30),
                    Description = "Cảnh báo sớm khi doanh thu lũy kế tiệm cận mốc 1 tỷ VND/năm (NĐ 141/2026).",
                    CreatedAtUtc = now.AddDays(-10),
                    UpdatedAtUtc = now.AddMinutes(-30)
                },
                new ThresholdAlertRule
                {
                    RuleCode = "BI-JOB-FAIL-15PCT",
                    RuleName = "Tỷ lệ lỗi Job tự động vượt 15%",
                    MetricKey = "JobFailureRatePct",
                    Operator = "GT",
                    ThresholdValue = 15m,
                    Severity = "Critical",
                    Channel = "InApp",
                    Recipients = "ops@personalopshub.vn",
                    CooldownMinutes = 60,
                    IsEnabled = true,
                    LastEvalValue = 0m,
                    LastEvalAtUtc = now.AddMinutes(-30),
                    Description = "Theo dõi 30 lượt chạy Job gần nhất để phát hiện đứt API nguồn hoặc timeout.",
                    CreatedAtUtc = now.AddDays(-8),
                    UpdatedAtUtc = now.AddMinutes(-30)
                },
                new ThresholdAlertRule
                {
                    RuleCode = "BI-PENDING-PAYOUT-LOCK",
                    RuleName = "Có lô chi trả đang chờ phê duyệt HR/CFO",
                    MetricKey = "PendingPayoutLocks",
                    Operator = "GTE",
                    ThresholdValue = 1m,
                    Severity = "Info",
                    Channel = "InApp",
                    Recipients = "cfo@personalopshub.vn",
                    CooldownMinutes = 240,
                    IsEnabled = true,
                    LastEvalValue = 1m,
                    LastEvalAtUtc = now.AddMinutes(-30),
                    LastTriggeredAtUtc = now.AddHours(-2),
                    Description = "Nhắc nhở duyệt khóa 3 bước (submit-lock -> approve-hr -> approve-cfo) trước ngày 05.",
                    CreatedAtUtc = now.AddDays(-5),
                    UpdatedAtUtc = now.AddMinutes(-30)
                }
            );
        }

        if (!await db.ThresholdAlertEvents.AnyAsync(ct))
        {
            db.ThresholdAlertEvents.AddRange(
                new ThresholdAlertEvent
                {
                    EventType = "PulseDigestSent",
                    RuleOrPulseCode = "PULSE-EXEC-WEEKLY",
                    Title = "Gửi bản tin định kỳ: Báo cáo Điều hành Tổng hợp Thứ 2",
                    MetricKey = "RunwayMonths",
                    ObservedValue = 8.4m,
                    ThresholdValue = 6m,
                    Severity = "Info",
                    Channel = "InApp",
                    DeliveryStatus = "Delivered",
                    Message = "Đã phát bản tin tổng hợp hàng tuần thành công qua kênh InApp.",
                    CreatedAtUtc = now.AddDays(-3)
                },
                new ThresholdAlertEvent
                {
                    EventType = "ThresholdTriggered",
                    RuleOrPulseCode = "BI-PENDING-PAYOUT-LOCK",
                    Title = "Cảnh báo ngưỡng: Có lô chi trả đang chờ phê duyệt HR/CFO",
                    MetricKey = "PendingPayoutLocks",
                    ObservedValue = 1m,
                    ThresholdValue = 1m,
                    Severity = "Info",
                    Channel = "InApp",
                    DeliveryStatus = "Delivered",
                    Message = "Phát hiện 1 lô chi trả kỳ hiện tại đang ở trạng thái chờ duyệt HR.",
                    CreatedAtUtc = now.AddHours(-2)
                }
            );
        }

        var year = now.Year;
        if (!await db.MemberLeaveBalances.AnyAsync(ct))
        {
            db.MemberLeaveBalances.AddRange(
                new MemberLeaveBalance
                {
                    MemberCode = "OPS-001",
                    MemberName = "Nguyễn Minh Quân",
                    Email = "quan.nguyen@personalopshub.vn",
                    RoleTitle = "Tech Lead & Automation Ops",
                    Department = "Vận hành Hệ thống",
                    Year = year,
                    AnnualEntitlementDays = 14m,
                    UsedDays = 3m,
                    PendingDays = 1m,
                    RemainingDays = 11m,
                    OvertimeHoursYtd = 18.5m,
                    BaseMonthlyRateVnd = 32_000_000m,
                    UpdatedAtUtc = now
                },
                new MemberLeaveBalance
                {
                    MemberCode = "OPS-002",
                    MemberName = "Trần Hải Yến",
                    Email = "yen.tran@personalopshub.vn",
                    RoleTitle = "Frontend & UI/UX Subcontractor",
                    Department = "Sản phẩm & SPA",
                    Year = year,
                    AnnualEntitlementDays = 12m,
                    UsedDays = 2m,
                    PendingDays = 0m,
                    RemainingDays = 10m,
                    OvertimeHoursYtd = 12m,
                    BaseMonthlyRateVnd = 22_000_000m,
                    UpdatedAtUtc = now
                },
                new MemberLeaveBalance
                {
                    MemberCode = "OPS-003",
                    MemberName = "Lê Quốc Đạt",
                    Email = "dat.le@personalopshub.vn",
                    RoleTitle = "E-Commerce & Sourcing Ops",
                    Department = "TMĐT & Kho vận",
                    Year = year,
                    AnnualEntitlementDays = 12m,
                    UsedDays = 4m,
                    PendingDays = 2m,
                    RemainingDays = 8m,
                    OvertimeHoursYtd = 24m,
                    BaseMonthlyRateVnd = 18_000_000m,
                    UpdatedAtUtc = now
                }
            );
        }

        var baseDay = new DateTime(now.Year, now.Month, now.Day, 0, 0, 0, DateTimeKind.Utc).AddDays(1);
        if (!await db.SubcontractorShifts.AnyAsync(ct))
        {
            db.SubcontractorShifts.AddRange(
                new SubcontractorShift
                {
                    ShiftCode = "SHF-2026-001",
                    MemberCode = "OPS-001",
                    MemberName = "Nguyễn Minh Quân",
                    ProjectCode = "DEAL-FINTECH-VN",
                    StartUtc = baseDay.AddHours(1),
                    EndUtc = baseDay.AddHours(9),
                    ShiftType = "Regular",
                    Status = "Scheduled",
                    HasConflict = false,
                    Notes = "Ca trực triển khai API & giám sát webhook buổi sáng.",
                    CreatedAtUtc = now.AddDays(-2)
                },
                new SubcontractorShift
                {
                    ShiftCode = "SHF-2026-002",
                    MemberCode = "OPS-002",
                    MemberName = "Trần Hải Yến",
                    ProjectCode = "VINACORE-SPA",
                    StartUtc = baseDay.AddHours(2),
                    EndUtc = baseDay.AddHours(10),
                    ShiftType = "Regular",
                    Status = "Scheduled",
                    HasConflict = false,
                    Notes = "Tối ưu responsive UI & test Playwright.",
                    CreatedAtUtc = now.AddDays(-2)
                },
                new SubcontractorShift
                {
                    ShiftCode = "SHF-2026-003",
                    MemberCode = "OPS-003",
                    MemberName = "Lê Quốc Đạt",
                    ProjectCode = "ECOM-MEGA-LIVE",
                    StartUtc = baseDay.AddDays(1).AddHours(11),
                    EndUtc = baseDay.AddDays(1).AddHours(15),
                    ShiftType = "Overtime",
                    Status = "Scheduled",
                    HasConflict = false,
                    Notes = "Ca tăng cường phiên Live TikTok Shop tối.",
                    CreatedAtUtc = now.AddDays(-1)
                }
            );
        }

        if (!await db.LeaveOvertimeRequests.AnyAsync(ct))
        {
            db.LeaveOvertimeRequests.AddRange(
                new LeaveOvertimeRequest
                {
                    RequestCode = "LR-2026-001",
                    MemberCode = "OPS-001",
                    MemberName = "Nguyễn Minh Quân",
                    Email = "quan.nguyen@personalopshub.vn",
                    RequestType = "AnnualLeave",
                    StartUtc = baseDay.AddDays(4).AddHours(1),
                    EndUtc = baseDay.AddDays(4).AddHours(9),
                    DaysRequested = 1m,
                    HoursRequested = 8m,
                    Reason = "Giải quyết thủ tục gia đình tại Hà Nội",
                    ApprovalStage = "Submitted",
                    CurrentStep = 1,
                    SubmittedBy = "quan.nguyen@personalopshub.vn",
                    SubmittedAtUtc = now.AddHours(-6),
                    ApprovalTrailJson = JsonSerializer.Serialize(new[]
                    {
                        new { step = "Submitted", actor = "quan.nguyen@personalopshub.vn", atUtc = now.AddHours(-6), comment = "Gửi đơn xin nghỉ phép năm 1 ngày" }
                    }),
                    CreatedAtUtc = now.AddHours(-6),
                    UpdatedAtUtc = now.AddHours(-6)
                },
                new LeaveOvertimeRequest
                {
                    RequestCode = "LR-2026-002",
                    MemberCode = "OPS-003",
                    MemberName = "Lê Quốc Đạt",
                    Email = "dat.le@personalopshub.vn",
                    RequestType = "Overtime",
                    StartUtc = baseDay.AddDays(2).AddHours(12),
                    EndUtc = baseDay.AddDays(2).AddHours(16),
                    DaysRequested = 0m,
                    HoursRequested = 4m,
                    Reason = "Đóng gói & đối soát đơn hàng chiến dịch Flash Sale 20h-24h",
                    ApprovalStage = "HrApproved",
                    CurrentStep = 2,
                    SubmittedBy = "dat.le@personalopshub.vn",
                    SubmittedAtUtc = now.AddDays(-1),
                    HrApprovedBy = "hr@personalopshub.vn",
                    HrApprovedAtUtc = now.AddHours(-4),
                    ApprovalTrailJson = JsonSerializer.Serialize(new[]
                    {
                        new { step = "Submitted", actor = "dat.le@personalopshub.vn", atUtc = now.AddDays(-1), comment = "Đăng ký OT 4 giờ" },
                        new { step = "HrApproved", actor = "hr@personalopshub.vn", atUtc = now.AddHours(-4), comment = "HR xác nhận lịch tăng ca hợp lệ" }
                    }),
                    CreatedAtUtc = now.AddDays(-1),
                    UpdatedAtUtc = now.AddHours(-4)
                },
                new LeaveOvertimeRequest
                {
                    RequestCode = "LR-2026-003",
                    MemberCode = "OPS-002",
                    MemberName = "Trần Hải Yến",
                    Email = "yen.tran@personalopshub.vn",
                    RequestType = "AnnualLeave",
                    StartUtc = now.AddDays(-10),
                    EndUtc = now.AddDays(-8),
                    DaysRequested = 2m,
                    HoursRequested = 16m,
                    Reason = "Nghỉ phép cá nhân định kỳ",
                    ApprovalStage = "Approved",
                    CurrentStep = 3,
                    SubmittedBy = "yen.tran@personalopshub.vn",
                    SubmittedAtUtc = now.AddDays(-14),
                    HrApprovedBy = "hr@personalopshub.vn",
                    HrApprovedAtUtc = now.AddDays(-13),
                    CfoApprovedBy = "cfo@personalopshub.vn",
                    CfoApprovedAtUtc = now.AddDays(-12),
                    ApprovalTrailJson = JsonSerializer.Serialize(new[]
                    {
                        new { step = "Submitted", actor = "yen.tran@personalopshub.vn", atUtc = now.AddDays(-14), comment = "Xin nghỉ 2 ngày phép" },
                        new { step = "HrApproved", actor = "hr@personalopshub.vn", atUtc = now.AddDays(-13), comment = "Đủ quỹ phép năm" },
                        new { step = "Approved", actor = "cfo@personalopshub.vn", atUtc = now.AddDays(-12), comment = "Phê duyệt chính thức" }
                    }),
                    CreatedAtUtc = now.AddDays(-14),
                    UpdatedAtUtc = now.AddDays(-12)
                }
            );
        }

        if (!await db.PayoutLockBatches.AnyAsync(ct))
        {
            var prevMonth = now.AddMonths(-1).ToString("yyyy-MM");
            var currMonth = now.ToString("yyyy-MM");

            var lockedHashPayload = $"PAY-{prevMonth}|74750000|3";
            var lockedSha = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lockedHashPayload))).ToLowerInvariant();

            var lockedBatch = new PayoutLockBatch
            {
                BatchCode = $"PAY-{prevMonth.Replace("-", "")}",
                PeriodMonth = prevMonth,
                Title = $"Kỳ quyết toán & chi trả Cộng tác viên tháng {prevMonth}",
                MemberCount = 3,
                TotalGrossVnd = 78_600_000m,
                TotalOvertimeVnd = 4_600_000m,
                TotalTaxWithheldVnd = 7_860_000m,
                TotalNetPayoutVnd = 70_740_000m,
                LockState = "Locked",
                IsImmutable = true,
                SubmittedBy = "ops@personalopshub.vn",
                SubmittedAtUtc = now.AddDays(-20),
                HrApprovedBy = "hr@personalopshub.vn",
                HrApprovedAtUtc = now.AddDays(-19),
                CfoApprovedBy = "cfo@personalopshub.vn",
                CfoApprovedAtUtc = now.AddDays(-18),
                LockedAtUtc = now.AddDays(-18),
                ContentSha256 = lockedSha,
                ApprovalTrailJson = JsonSerializer.Serialize(new[]
                {
                    new { step = "submit-lock", actor = "ops@personalopshub.vn", atUtc = now.AddDays(-20), comment = "Chốt bảng công & đề nghị khóa chi trả" },
                    new { step = "approve-hr", actor = "hr@personalopshub.vn", atUtc = now.AddDays(-19), comment = "HR kiểm tra đủ công, nghỉ phép & OT" },
                    new { step = "approve-cfo", actor = "cfo@personalopshub.vn", atUtc = now.AddDays(-18), comment = "CFO phê duyệt khóa bất biến & giải ngân" }
                }),
                Notes = "Kỳ chi trả đã khóa sổ vĩnh viễn theo quy trình 3 bước.",
                CreatedAtUtc = now.AddDays(-21),
                UpdatedAtUtc = now.AddDays(-18)
            };

            var pendingBatch = new PayoutLockBatch
            {
                BatchCode = $"PAY-{currMonth.Replace("-", "")}",
                PeriodMonth = currMonth,
                Title = $"Kỳ quyết toán & chi trả Cộng tác viên tháng {currMonth}",
                MemberCount = 3,
                TotalGrossVnd = 76_850_000m,
                TotalOvertimeVnd = 3_850_000m,
                TotalTaxWithheldVnd = 7_685_000m,
                TotalNetPayoutVnd = 69_165_000m,
                LockState = "PendingHr",
                IsImmutable = false,
                SubmittedBy = "ops@personalopshub.vn",
                SubmittedAtUtc = now.AddHours(-5),
                ApprovalTrailJson = JsonSerializer.Serialize(new[]
                {
                    new { step = "submit-lock", actor = "ops@personalopshub.vn", atUtc = now.AddHours(-5), comment = "Đã tổng hợp công tháng hiện tại, trình HR duyệt" }
                }),
                Notes = "Đang chờ bước approve-hr -> approve-cfo.",
                CreatedAtUtc = now.AddHours(-6),
                UpdatedAtUtc = now.AddHours(-5)
            };

            db.PayoutLockBatches.AddRange(lockedBatch, pendingBatch);
            await db.SaveChangesAsync(ct);

            db.SubcontractorPayslips.AddRange(
                new SubcontractorPayslip
                {
                    PayslipCode = $"PS-{prevMonth.Replace("-", "")}-001",
                    BatchId = lockedBatch.Id,
                    MemberCode = "OPS-001",
                    MemberName = "Nguyễn Minh Quân",
                    Email = "quan.nguyen@personalopshub.vn",
                    PeriodMonth = prevMonth,
                    WorkingDays = 22m,
                    OvertimeHours = 8m,
                    BasePayVnd = 32_000_000m,
                    OvertimePayVnd = 2_000_000m,
                    BonusVnd = 1_500_000m,
                    TaxWithheldVnd = 3_550_000m,
                    NetPayoutVnd = 31_950_000m,
                    PayoutStatus = "Paid",
                    IsLocked = true,
                    PaidAtUtc = now.AddDays(-17),
                    CreatedAtUtc = now.AddDays(-20)
                },
                new SubcontractorPayslip
                {
                    PayslipCode = $"PS-{prevMonth.Replace("-", "")}-002",
                    BatchId = lockedBatch.Id,
                    MemberCode = "OPS-002",
                    MemberName = "Trần Hải Yến",
                    Email = "yen.tran@personalopshub.vn",
                    PeriodMonth = prevMonth,
                    WorkingDays = 21m,
                    OvertimeHours = 4m,
                    BasePayVnd = 21_000_000m,
                    OvertimePayVnd = 800_000m,
                    BonusVnd = 500_000m,
                    TaxWithheldVnd = 2_230_000m,
                    NetPayoutVnd = 20_070_000m,
                    PayoutStatus = "Paid",
                    IsLocked = true,
                    PaidAtUtc = now.AddDays(-17),
                    CreatedAtUtc = now.AddDays(-20)
                },
                new SubcontractorPayslip
                {
                    PayslipCode = $"PS-{prevMonth.Replace("-", "")}-003",
                    BatchId = lockedBatch.Id,
                    MemberCode = "OPS-003",
                    MemberName = "Lê Quốc Đạt",
                    Email = "dat.le@personalopshub.vn",
                    PeriodMonth = prevMonth,
                    WorkingDays = 22m,
                    OvertimeHours = 12m,
                    BasePayVnd = 18_000_000m,
                    OvertimePayVnd = 1_800_000m,
                    BonusVnd = 1_000_000m,
                    TaxWithheldVnd = 2_080_000m,
                    NetPayoutVnd = 18_720_000m,
                    PayoutStatus = "Paid",
                    IsLocked = true,
                    PaidAtUtc = now.AddDays(-17),
                    CreatedAtUtc = now.AddDays(-20)
                },
                new SubcontractorPayslip
                {
                    PayslipCode = $"PS-{currMonth.Replace("-", "")}-001",
                    BatchId = pendingBatch.Id,
                    MemberCode = "OPS-001",
                    MemberName = "Nguyễn Minh Quân",
                    Email = "quan.nguyen@personalopshub.vn",
                    PeriodMonth = currMonth,
                    WorkingDays = 22m,
                    OvertimeHours = 6m,
                    BasePayVnd = 32_000_000m,
                    OvertimePayVnd = 1_500_000m,
                    BonusVnd = 1_000_000m,
                    TaxWithheldVnd = 3_450_000m,
                    NetPayoutVnd = 31_050_000m,
                    PayoutStatus = "PendingApproval",
                    IsLocked = false,
                    CreatedAtUtc = now.AddHours(-5)
                },
                new SubcontractorPayslip
                {
                    PayslipCode = $"PS-{currMonth.Replace("-", "")}-002",
                    BatchId = pendingBatch.Id,
                    MemberCode = "OPS-002",
                    MemberName = "Trần Hải Yến",
                    Email = "yen.tran@personalopshub.vn",
                    PeriodMonth = currMonth,
                    WorkingDays = 22m,
                    OvertimeHours = 4m,
                    BasePayVnd = 22_000_000m,
                    OvertimePayVnd = 850_000m,
                    BonusVnd = 0m,
                    TaxWithheldVnd = 2_285_000m,
                    NetPayoutVnd = 20_565_000m,
                    PayoutStatus = "PendingApproval",
                    IsLocked = false,
                    CreatedAtUtc = now.AddHours(-5)
                },
                new SubcontractorPayslip
                {
                    PayslipCode = $"PS-{currMonth.Replace("-", "")}-003",
                    BatchId = pendingBatch.Id,
                    MemberCode = "OPS-003",
                    MemberName = "Lê Quốc Đạt",
                    Email = "dat.le@personalopshub.vn",
                    PeriodMonth = currMonth,
                    WorkingDays = 22m,
                    OvertimeHours = 10m,
                    BasePayVnd = 18_000_000m,
                    OvertimePayVnd = 1_500_000m,
                    BonusVnd = 0m,
                    TaxWithheldVnd = 1_950_000m,
                    NetPayoutVnd = 17_550_000m,
                    PayoutStatus = "PendingApproval",
                    IsLocked = false,
                    CreatedAtUtc = now.AddHours(-5)
                }
            );
        }

        await db.SaveChangesAsync(ct);
    }
}
