import React, { useState } from 'react';
import Icon from '../Icons';
import { api, fmtDate, fmtMoney } from '../../api/client';

const STATE_META = {
  Draft: { label: 'Nháp (Chưa trình)', tone: 'secondary', step: 0 },
  PendingHr: { label: 'Chờ HR duyệt (submit-lock)', tone: 'info', step: 1 },
  PendingCfo: { label: 'Chờ CFO khóa (approve-hr)', tone: 'warning', step: 2 },
  Locked: { label: 'Đã khóa bất biến (approve-cfo)', tone: 'success', step: 3 },
  Rejected: { label: 'Đã từ chối', tone: 'danger', step: -1 }
};

export default function PayrollApprovalGate({ batches = [], members = [], notify, onRefresh }) {
  const [busyId, setBusyId] = useState('');
  const [expandedId, setExpandedId] = useState(null);
  const [createOpen, setCreateOpen] = useState(false);
  const [commentByBatch, setCommentByBatch] = useState({});
  const [form, setForm] = useState({
    periodMonth: new Date().toISOString().slice(0, 7),
    title: `Kỳ chốt chi trả Cộng tác viên ${new Date().toISOString().slice(0, 7)}`,
    notes: ''
  });

  async function runStep(batchId, action) {
    setBusyId(`${batchId}-${action}`);
    const comment = commentByBatch[batchId] || '';
    try {
      if (action === 'submit-lock') await api.hr.submitPayoutLock(batchId, comment);
      else if (action === 'approve-hr') await api.hr.approveHrPayoutLock(batchId, comment);
      else if (action === 'approve-cfo') await api.hr.approveCfoPayoutLock(batchId, comment);
      else if (action === 'reject') await api.hr.rejectPayoutLock(batchId, comment);
      else if (action === 'delete') await api.hr.deletePayoutLock(batchId);
      notify?.(`Đã thực hiện bước "${action}" thành công.`, 'ok');
      await onRefresh?.();
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setBusyId('');
    }
  }

  async function handleCreateBatch(e) {
    e.preventDefault();
    setBusyId('create');
    try {
      await api.hr.createPayoutLock({
        periodMonth: form.periodMonth,
        title: form.title,
        notes: form.notes,
        lines: members.map((m) => ({
          memberCode: m.memberCode,
          workingDays: 22,
          overtimeHours: 4,
          bonusVnd: 0
        }))
      });
      setCreateOpen(false);
      notify?.('Đã tạo kỳ quyết toán chi trả nháp mới.', 'ok');
      await onRefresh?.();
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setBusyId('');
    }
  }

  return (
    <div className="card">
      <div className="card-header">
        <h2 className="card-title">
          <Icon name="lock" size={16} />
          <span>Cổng Phê duyệt &amp; Khóa Chi trả 3 Bước Bất biến (submit-lock → approve-hr → approve-cfo)</span>
        </h2>
        <button type="button" className="btn xs" onClick={() => setCreateOpen((v) => !v)}>
          <Icon name="plus" size={13} />
          <span>{createOpen ? 'Đóng form' : 'Tạo kỳ quyết toán mới'}</span>
        </button>
      </div>

      {createOpen && (
        <form onSubmit={handleCreateBatch} className="filter-bar" style={{ marginBottom: 14 }}>
          <div className="f-item">
            <label htmlFor="pl-period">Kỳ tháng (yyyy-MM)</label>
            <input
              id="pl-period"
              value={form.periodMonth}
              onChange={(e) => setForm({ ...form, periodMonth: e.target.value })}
              required
            />
          </div>
          <div className="f-item" style={{ flex: 2 }}>
            <label htmlFor="pl-title">Tiêu đề kỳ chi trả</label>
            <input
              id="pl-title"
              value={form.title}
              onChange={(e) => setForm({ ...form, title: e.target.value })}
              required
            />
          </div>
          <div className="f-item">
            <label htmlFor="pl-notes">Ghi chú</label>
            <input
              id="pl-notes"
              value={form.notes}
              onChange={(e) => setForm({ ...form, notes: e.target.value })}
              placeholder="Ghi chú đối soát..."
            />
          </div>
          <button type="submit" className="btn" disabled={busyId === 'create'}>
            {busyId === 'create' ? 'Đang tạo...' : 'Khởi tạo nháp'}
          </button>
        </form>
      )}

      <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
        {batches.length === 0 ? (
          <div className="muted">Chưa có kỳ chi trả nào.</div>
        ) : (
          batches.map(({ batch, payslips = [] }) => {
            const meta = STATE_META[batch.lockState] || STATE_META.Draft;
            const isLocked = Boolean(batch.isImmutable || batch.lockState === 'Locked');
            const isExpanded = expandedId === batch.id;

            return (
              <div
                key={batch.id}
                style={{
                  border: isLocked ? '1px solid var(--ok-border)' : '1px solid var(--border)',
                  borderRadius: 12,
                  padding: '13px 15px',
                  background: isLocked ? '#f8fffc' : '#fff'
                }}
              >
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
                  <div>
                    <div className="row" style={{ gap: 8 }}>
                      <span className="mono" style={{ fontWeight: 700 }}>{batch.batchCode}</span>
                      <span className={`badge ${meta.tone}`}>{meta.label}</span>
                      {isLocked && (
                        <span className="badge success">
                          <Icon name="lock" size={11} />
                          <span>Bất biến (Immutable)</span>
                        </span>
                      )}
                    </div>
                    <div style={{ fontWeight: 700, fontSize: 14, marginTop: 4 }}>{batch.title}</div>
                    <div className="muted" style={{ fontSize: 12 }}>
                      Kỳ {batch.periodMonth} · {batch.memberCount} thành viên · Tổng Gross {fmtMoney(batch.totalGrossVnd)} · Thuế {fmtMoney(batch.totalTaxWithheldVnd)} · <strong>Thực chi {fmtMoney(batch.totalNetPayoutVnd)}</strong>
                    </div>
                  </div>

                  <div className="row" style={{ gap: 6 }}>
                    <button
                      type="button"
                      className="btn ghost xs"
                      onClick={() => setExpandedId(isExpanded ? null : batch.id)}
                    >
                      <Icon name="eye" size={12} />
                      <span>{isExpanded ? 'Ẩn phiếu lương' : `Xem ${payslips.length} phiếu`}</span>
                    </button>
                  </div>
                </div>

                {/* 3-step stepper */}
                <div className="row" style={{ gap: 8, marginBottom: 10, fontSize: 12 }}>
                  <span className={`badge ${meta.step >= 1 ? 'primary' : 'secondary'}`}>
                    1. submit-lock {batch.submittedBy ? `(${batch.submittedBy})` : ''}
                  </span>
                  <span>→</span>
                  <span className={`badge ${meta.step >= 2 ? 'primary' : 'secondary'}`}>
                    2. approve-hr {batch.hrApprovedBy ? `(${batch.hrApprovedBy})` : ''}
                  </span>
                  <span>→</span>
                  <span className={`badge ${meta.step >= 3 ? 'success' : 'secondary'}`}>
                    3. approve-cfo {batch.cfoApprovedBy ? `(${batch.cfoApprovedBy})` : ''}
                  </span>
                  {batch.contentSha256 && (
                    <span className="mono muted" title={batch.contentSha256} style={{ fontSize: 11 }}>
                      SHA256: {batch.contentSha256.slice(0, 14)}…
                    </span>
                  )}
                </div>

                {!isLocked && batch.lockState !== 'Rejected' && (
                  <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
                    <input
                      aria-label={`Ghi chú duyệt ${batch.batchCode}`}
                      placeholder="Ghi chú phê duyệt bước tiếp theo..."
                      value={commentByBatch[batch.id] || ''}
                      onChange={(e) => setCommentByBatch({ ...commentByBatch, [batch.id]: e.target.value })}
                      style={{ maxWidth: 280 }}
                    />
                    {batch.lockState === 'Draft' && (
                      <button
                        type="button"
                        className="btn xs"
                        disabled={Boolean(busyId)}
                        onClick={() => runStep(batch.id, 'submit-lock')}
                      >
                        1. Trình khóa (submit-lock)
                      </button>
                    )}
                    {batch.lockState === 'PendingHr' && (
                      <button
                        type="button"
                        className="btn xs"
                        disabled={Boolean(busyId)}
                        onClick={() => runStep(batch.id, 'approve-hr')}
                      >
                        2. HR Duyệt (approve-hr)
                      </button>
                    )}
                    {batch.lockState === 'PendingCfo' && (
                      <button
                        type="button"
                        className="btn xs"
                        disabled={Boolean(busyId)}
                        onClick={() => runStep(batch.id, 'approve-cfo')}
                      >
                        3. CFO Khóa Bất biến (approve-cfo)
                      </button>
                    )}
                    {(batch.lockState === 'PendingHr' || batch.lockState === 'PendingCfo') && (
                      <button
                        type="button"
                        className="btn danger-ghost xs"
                        disabled={Boolean(busyId)}
                        onClick={() => runStep(batch.id, 'reject')}
                      >
                        Từ chối
                      </button>
                    )}
                    {batch.lockState === 'Draft' && (
                      <button
                        type="button"
                        className="btn danger-ghost xs"
                        disabled={Boolean(busyId)}
                        onClick={() => runStep(batch.id, 'delete')}
                      >
                        Xóa nháp
                      </button>
                    )}
                  </div>
                )}

                {isLocked && (
                  <div className="muted" style={{ fontSize: 11.8 }}>
                    Khóa sổ lúc {fmtDate(batch.lockedAtUtc)} bởi {batch.cfoApprovedBy || 'CFO'} — mọi thao tác sửa/xóa/duyệt lại đều bị khóa vĩnh viễn.
                  </div>
                )}

                {isExpanded && (
                  <div className="table-wrap" style={{ marginTop: 10 }}>
                    <table>
                      <thead>
                        <tr>
                          <th>Mã phiếu</th>
                          <th>Thành viên</th>
                          <th className="right">Ngày công</th>
                          <th className="right">Giờ OT</th>
                          <th className="right">Lương cơ bản</th>
                          <th className="right">OT + Thưởng</th>
                          <th className="right">Thuế khấu trừ</th>
                          <th className="right">Thực nhận</th>
                          <th>Trạng thái</th>
                        </tr>
                      </thead>
                      <tbody>
                        {payslips.map((p) => (
                          <tr key={p.id}>
                            <td className="mono">{p.payslipCode}</td>
                            <td>
                              <strong>{p.memberName}</strong> <span className="muted mono">({p.memberCode})</span>
                            </td>
                            <td className="right mono">{p.workingDays}</td>
                            <td className="right mono">{p.overtimeHours}h</td>
                            <td className="right mono">{fmtMoney(p.basePayVnd)}</td>
                            <td className="right mono">{fmtMoney(Number(p.overtimePayVnd) + Number(p.bonusVnd))}</td>
                            <td className="right mono">{fmtMoney(p.taxWithheldVnd)}</td>
                            <td className="right mono" style={{ fontWeight: 700 }}>{fmtMoney(p.netPayoutVnd)}</td>
                            <td><span className={`badge ${p.isLocked ? 'success' : 'secondary'}`}>{p.payoutStatus}</span></td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                )}
              </div>
            );
          })
        )}
      </div>
    </div>
  );
}
