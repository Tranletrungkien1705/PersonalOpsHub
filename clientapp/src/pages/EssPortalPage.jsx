import React, { useEffect, useState } from 'react';
import Icon from '../components/Icons';
import KpiCard from '../components/KpiCard';
import PayrollApprovalGate from '../components/hr/PayrollApprovalGate';
import ShiftConflictAlert from '../components/hr/ShiftConflictAlert';
import LeaveApprovalQueue from '../components/hr/LeaveApprovalQueue';
import { api, fmtDate, fmtMoney } from '../api/client';
import { useVinaPageExport } from '../vinacore-ui';

export default function EssPortalPage({ notify, onAnyChange }) {
  const [selectedMember, setSelectedMember] = useState('OPS-001');
  const [essPayslips, setEssPayslips] = useState({ member: null, members: [], items: [], totalNetPayoutVnd: 0, totalTaxWithheldVnd: 0 });
  const [essLeave, setEssLeave] = useState({ member: null, members: [], requests: [], shifts: [] });
  const [allRequests, setAllRequests] = useState([]);
  const [allShifts, setAllShifts] = useState([]);
  const [payoutBatches, setPayoutBatches] = useState([]);
  const [activeSection, setActiveSection] = useState('ess');

  async function loadAll(memberCode = selectedMember) {
    try {
      const [ps, lv, reqRes, shfRes, payRes] = await Promise.all([
        api.hr.essPayslips({ memberCode }),
        api.hr.essLeaveBalance({ memberCode }),
        api.hr.leaveRequests(),
        api.hr.shifts(),
        api.hr.payoutLocks()
      ]);
      setEssPayslips(ps || { member: null, members: [], items: [] });
      setEssLeave(lv || { member: null, members: [], requests: [], shifts: [] });
      setAllRequests(reqRes?.items || []);
      setAllShifts(shfRes?.items || []);
      setPayoutBatches(payRes?.items || []);
    } catch (err) {
      notify?.(err.message, 'err');
    }
  }

  useEffect(() => {
    loadAll(selectedMember);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [selectedMember]);

  useVinaPageExport(() => {
    const today = new Date().toISOString().slice(0, 10).replace(/-/g, '');
    const slips = essPayslips.items || [];
    const payload = {
      title: `Cổng ESS & Chi trả Cộng tác viên (${essPayslips.member?.memberName || selectedMember})`,
      subtitle: `Phiếu chi trả: ${slips.length} · Tổng thực nhận: ${fmtMoney(essPayslips.totalNetPayoutVnd)}`,
      columns: ['Mã phiếu', 'Kỳ tháng', 'Thành viên', 'Ngày công', 'Giờ OT', 'Thuế', 'Thực nhận', 'Trạng thái'],
      rows: slips.map((s) => [s.payslipCode, s.periodMonth, s.memberName, s.workingDays, s.overtimeHours, s.taxWithheldVnd, s.netPayoutVnd, s.payoutStatus])
    };
    return {
      title: payload.title,
      onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_ESS_Payslips_${today}.xlsx` }),
      onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_ESS_Payslips_${today}.pdf` })
    };
  }, [essPayslips, selectedMember]);

  const members = essPayslips.members?.length ? essPayslips.members : (essLeave.members || []);
  const profile = essLeave.member || essPayslips.member;

  async function refreshEverything() {
    await loadAll(selectedMember);
    onAnyChange?.();
  }

  return (
    <div data-view="ess-portal">
      <div className="view-header">
        <div>
          <h1 className="view-title">
            <Icon name="users" size={20} />
            <span>Cổng Nhân sự ESS · Nghỉ phép, Ca trực &amp; Khóa Chi trả 3 Bước</span>
          </h1>
          <p className="view-subtitle">
            Tra cứu quỹ phép, phiếu chi trả cá nhân (/ess), kiểm tra xung đột ca trực và phê duyệt khóa sổ lương 3 bước bất biến.
          </p>
        </div>
        <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
          <label htmlFor="ess-member-select" style={{ margin: 0 }}>Hồ sơ thành viên:</label>
          <select
            id="ess-member-select"
            value={selectedMember}
            onChange={(e) => setSelectedMember(e.target.value)}
            style={{ width: 'auto' }}
          >
            {members.map((m) => (
              <option key={m.memberCode} value={m.memberCode}>{m.memberCode} · {m.memberName}</option>
            ))}
          </select>
        </div>
      </div>

      <div className="pill-tabs">
        <button type="button" className={`pill-tab ${activeSection === 'ess' ? 'active' : ''}`} onClick={() => setActiveSection('ess')}>
          Cổng ESS Cá nhân
        </button>
        <button type="button" className={`pill-tab ${activeSection === 'payout' ? 'active' : ''}`} onClick={() => setActiveSection('payout')}>
          Khóa Chi trả 3 Bước ({payoutBatches.length})
        </button>
        <button type="button" className={`pill-tab ${activeSection === 'leave' ? 'active' : ''}`} onClick={() => setActiveSection('leave')}>
          Hàng đợi Nghỉ phép &amp; OT ({allRequests.length})
        </button>
        <button type="button" className={`pill-tab ${activeSection === 'shifts' ? 'active' : ''}`} onClick={() => setActiveSection('shifts')}>
          Lịch Ca &amp; Xung đột ({allShifts.length})
        </button>
      </div>

      <div className="kpi-grid">
        <KpiCard
          label="Phép năm còn lại"
          value={`${Number(profile?.remainingDays ?? 0).toFixed(1)} / ${Number(profile?.annualEntitlementDays ?? 12).toFixed(1)} ngày`}
          sub={`Đã dùng ${Number(profile?.usedDays ?? 0).toFixed(1)} · Chờ duyệt ${Number(profile?.pendingDays ?? 0).toFixed(1)}`}
          iconName="checkCircle"
          tone="primary"
        />
        <KpiCard
          label="Giờ Tăng ca lũy kế YTD"
          value={`${Number(profile?.overtimeHoursYtd ?? 0).toFixed(1)} giờ`}
          sub={profile?.roleTitle || 'Cộng tác viên'}
          iconName="clock"
          tone="info"
        />
        <KpiCard
          label="Tổng thực nhận ESS"
          value={fmtMoney(essPayslips.totalNetPayoutVnd)}
          sub={`Thuế đã khấu trừ: ${fmtMoney(essPayslips.totalTaxWithheldVnd)}`}
          iconName="wallet"
          tone="ok"
        />
        <KpiCard
          label="Kỳ lương đã khóa bất biến"
          value={payoutBatches.filter((b) => b.batch?.isImmutable).length}
          sub={`Tổng ${payoutBatches.length} kỳ quyết toán`}
          iconName="lock"
          tone="warn"
        />
      </div>

      {activeSection === 'ess' && (
        <>
          <div className="card">
            <div className="card-header">
              <h2 className="card-title">
                <Icon name="wallet" size={16} />
                <span>Phiếu Chi trả / Bảng lương của {profile?.memberName || selectedMember}</span>
              </h2>
            </div>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Mã phiếu</th>
                    <th>Kỳ tháng</th>
                    <th className="right">Ngày công</th>
                    <th className="right">Giờ OT</th>
                    <th className="right">Lương cơ bản</th>
                    <th className="right">OT + Thưởng</th>
                    <th className="right">Thuế</th>
                    <th className="right">Thực nhận</th>
                    <th>Trạng thái</th>
                  </tr>
                </thead>
                <tbody>
                  {(essPayslips.items || []).length === 0 ? (
                    <tr>
                      <td colSpan={9} className="center muted">Chưa có phiếu chi trả nào.</td>
                    </tr>
                  ) : (
                    essPayslips.items.map((p) => (
                      <tr key={p.id}>
                        <td className="mono">{p.payslipCode}</td>
                        <td className="mono">{p.periodMonth}</td>
                        <td className="right mono">{p.workingDays}</td>
                        <td className="right mono">{p.overtimeHours}h</td>
                        <td className="right mono">{fmtMoney(p.basePayVnd)}</td>
                        <td className="right mono">{fmtMoney(Number(p.overtimePayVnd) + Number(p.bonusVnd))}</td>
                        <td className="right mono">{fmtMoney(p.taxWithheldVnd)}</td>
                        <td className="right mono" style={{ fontWeight: 700 }}>{fmtMoney(p.netPayoutVnd)}</td>
                        <td>
                          <span className={`badge ${p.isLocked ? 'success' : 'warning'}`}>
                            {p.payoutStatus} {p.paidAtUtc ? `(${fmtDate(p.paidAtUtc)})` : ''}
                          </span>
                        </td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          </div>

          <LeaveApprovalQueue
            requests={essLeave.requests || []}
            members={members}
            notify={notify}
            onRefresh={refreshEverything}
          />
        </>
      )}

      {activeSection === 'payout' && (
        <PayrollApprovalGate
          batches={payoutBatches}
          members={members}
          notify={notify}
          onRefresh={refreshEverything}
        />
      )}

      {activeSection === 'leave' && (
        <LeaveApprovalQueue
          requests={allRequests}
          members={members}
          notify={notify}
          onRefresh={refreshEverything}
        />
      )}

      {activeSection === 'shifts' && (
        <ShiftConflictAlert
          shifts={allShifts}
          members={members}
          notify={notify}
          onRefresh={refreshEverything}
        />
      )}
    </div>
  );
}
