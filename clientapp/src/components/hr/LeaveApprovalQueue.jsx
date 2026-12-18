import React, { useState } from 'react';
import Icon from '../Icons';
import { api, fmtDate } from '../../api/client';

const STAGE_BADGE = {
  Draft: 'secondary',
  Submitted: 'info',
  HrApproved: 'warning',
  Approved: 'success',
  Rejected: 'danger'
};

export default function LeaveApprovalQueue({ requests = [], members = [], notify, onRefresh }) {
  const defaultDay = new Date(Date.now() + 3 * 86400000).toISOString().slice(0, 10);
  const [busyId, setBusyId] = useState('');
  const [formOpen, setFormOpen] = useState(false);
  const [form, setForm] = useState({
    memberCode: members[0]?.memberCode || 'OPS-001',
    requestType: 'AnnualLeave',
    startUtc: `${defaultDay}T01:00`,
    endUtc: `${defaultDay}T09:00`,
    daysRequested: 1,
    hoursRequested: 8,
    reason: ''
  });

  function toIsoUtc(localVal) {
    if (!localVal) return new Date().toISOString();
    return localVal.endsWith('Z') ? localVal : `${localVal}:00Z`;
  }

  async function handleAdvance(reqItem, action) {
    setBusyId(`${reqItem.id}-${action}`);
    try {
      await api.hr.advanceLeaveApproval(reqItem.id, {
        action,
        comment: action === 'reject' ? 'Từ chối từ hàng đợi duyệt' : `Xác nhận bước ${action}`
      });
      notify?.(`Đã xử lý "${action}" cho đơn ${reqItem.requestCode}.`, 'ok');
      await onRefresh?.();
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setBusyId('');
    }
  }

  async function handleCreate(e) {
    e.preventDefault();
    setBusyId('create');
    try {
      await api.hr.createLeaveRequest({
        ...form,
        startUtc: toIsoUtc(form.startUtc),
        endUtc: toIsoUtc(form.endUtc),
        daysRequested: Number(form.daysRequested),
        hoursRequested: Number(form.hoursRequested),
        autoSubmit: true
      });
      setFormOpen(false);
      setForm({ ...form, reason: '' });
      notify?.('Đã tạo & gửi duyệt đơn mới.', 'ok');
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
          <Icon name="listChecks" size={16} />
          <span>Hàng đợi Duyệt Nghỉ phép &amp; Tăng ca Đa bước ({requests.length})</span>
        </h2>
        <button type="button" className="btn xs" onClick={() => setFormOpen((v) => !v)}>
          <Icon name="plus" size={13} />
          <span>{formOpen ? 'Đóng' : 'Tạo đơn Nghỉ / OT'}</span>
        </button>
      </div>

      {formOpen && (
        <form onSubmit={handleCreate} className="filter-bar" style={{ marginBottom: 12 }}>
          <div className="f-item">
            <label htmlFor="lv-member">Thành viên</label>
            <select
              id="lv-member"
              value={form.memberCode}
              onChange={(e) => setForm({ ...form, memberCode: e.target.value })}
            >
              {members.map((m) => (
                <option key={m.memberCode} value={m.memberCode}>{m.memberCode} · {m.memberName}</option>
              ))}
            </select>
          </div>
          <div className="f-item">
            <label htmlFor="lv-type">Loại đơn</label>
            <select
              id="lv-type"
              value={form.requestType}
              onChange={(e) => setForm({ ...form, requestType: e.target.value })}
            >
              <option value="AnnualLeave">Nghỉ phép năm</option>
              <option value="SickLeave">Nghỉ ốm</option>
              <option value="Overtime">Đăng ký Tăng ca (OT)</option>
              <option value="CompOff">Nghỉ bù</option>
            </select>
          </div>
          <div className="f-item">
            <label htmlFor="lv-start">Từ (UTC)</label>
            <input id="lv-start" type="datetime-local" value={form.startUtc} onChange={(e) => setForm({ ...form, startUtc: e.target.value })} required />
          </div>
          <div className="f-item">
            <label htmlFor="lv-end">Đến (UTC)</label>
            <input id="lv-end" type="datetime-local" value={form.endUtc} onChange={(e) => setForm({ ...form, endUtc: e.target.value })} required />
          </div>
          <div className="f-item">
            <label htmlFor="lv-days">Số ngày / Giờ</label>
            <div className="row" style={{ gap: 4 }}>
              <input id="lv-days" type="number" step="0.5" min="0" value={form.daysRequested} onChange={(e) => setForm({ ...form, daysRequested: e.target.value })} title="Số ngày" />
              <input aria-label="Số giờ" type="number" step="0.5" min="0" value={form.hoursRequested} onChange={(e) => setForm({ ...form, hoursRequested: e.target.value })} title="Số giờ" />
            </div>
          </div>
          <div className="f-item" style={{ flex: 2 }}>
            <label htmlFor="lv-reason">Lý do</label>
            <input id="lv-reason" required value={form.reason} onChange={(e) => setForm({ ...form, reason: e.target.value })} placeholder="Mô tả lý do nghỉ / tăng ca..." />
          </div>
          <button type="submit" className="btn" disabled={busyId === 'create'}>
            {busyId === 'create' ? 'Đang gửi...' : 'Gửi duyệt'}
          </button>
        </form>
      )}

      <div className="table-wrap">
        <table>
          <thead>
            <tr>
              <th>Mã đơn</th>
              <th>Thành viên</th>
              <th>Loại</th>
              <th>Khoảng thời gian</th>
              <th className="right">Ngày / Giờ</th>
              <th>Lý do</th>
              <th>Trạng thái</th>
              <th className="right">Duyệt bước tiếp</th>
            </tr>
          </thead>
          <tbody>
            {requests.length === 0 ? (
              <tr>
                <td colSpan={8} className="center muted">Chưa có đơn nghỉ phép hoặc tăng ca nào.</td>
              </tr>
            ) : (
              requests.map((r) => (
                <tr key={r.id}>
                  <td className="mono">{r.requestCode}</td>
                  <td><strong>{r.memberName}</strong> <span className="muted mono">({r.memberCode})</span></td>
                  <td><span className="badge info">{r.requestType}</span></td>
                  <td className="mono">{fmtDate(r.startUtc)} → {fmtDate(r.endUtc)}</td>
                  <td className="right mono">{r.daysRequested}d / {r.hoursRequested}h</td>
                  <td>{r.reason}</td>
                  <td><span className={`badge ${STAGE_BADGE[r.approvalStage] || 'secondary'}`}>{r.approvalStage}</span></td>
                  <td className="right">
                    <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                      {r.approvalStage === 'Draft' && (
                        <button type="button" className="btn xs" disabled={Boolean(busyId)} onClick={() => handleAdvance(r, 'submit')}>
                          Gửi duyệt
                        </button>
                      )}
                      {r.approvalStage === 'Submitted' && (
                        <button type="button" className="btn xs" disabled={Boolean(busyId)} onClick={() => handleAdvance(r, 'approve-hr')}>
                          HR Duyệt
                        </button>
                      )}
                      {r.approvalStage === 'HrApproved' && (
                        <button type="button" className="btn xs" disabled={Boolean(busyId)} onClick={() => handleAdvance(r, 'approve-cfo')}>
                          CFO Duyệt cuối
                        </button>
                      )}
                      {(r.approvalStage === 'Submitted' || r.approvalStage === 'HrApproved') && (
                        <button type="button" className="btn danger-ghost xs" disabled={Boolean(busyId)} onClick={() => handleAdvance(r, 'reject')}>
                          Từ chối
                        </button>
                      )}
                    </div>
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}
