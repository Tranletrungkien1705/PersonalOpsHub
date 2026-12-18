import React, { useState } from 'react';
import Icon from '../Icons';
import { api, fmtDate } from '../../api/client';

export default function ShiftConflictAlert({ shifts = [], members = [], notify, onRefresh }) {
  const defaultDay = new Date(Date.now() + 86400000).toISOString().slice(0, 10);
  const [form, setForm] = useState({
    memberCode: members[0]?.memberCode || 'OPS-001',
    projectCode: 'VINACORE-OPS',
    startUtc: `${defaultDay}T01:00`,
    endUtc: `${defaultDay}T09:00`,
    shiftType: 'Regular',
    notes: '',
    rejectOnConflict: false
  });
  const [validation, setValidation] = useState(null);
  const [busy, setBusy] = useState('');

  function toIsoUtc(localVal) {
    if (!localVal) return new Date().toISOString();
    return localVal.endsWith('Z') ? localVal : `${localVal}:00Z`;
  }

  async function handleCheckConflicts() {
    setBusy('check');
    try {
      const res = await api.hr.validateShiftConflicts({
        memberCode: form.memberCode,
        startUtc: toIsoUtc(form.startUtc),
        endUtc: toIsoUtc(form.endUtc)
      });
      setValidation(res);
      if (res.hasConflict) {
        notify?.(`Phát hiện ${res.conflictCount} xung đột lịch trực/nghỉ phép!`, 'err');
      } else {
        notify?.('Lịch ca hợp lệ — 0 xung đột.', 'ok');
      }
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setBusy('');
    }
  }

  async function handleCreateShift(e) {
    e.preventDefault();
    setBusy('create');
    try {
      const res = await api.hr.createShift({
        ...form,
        startUtc: toIsoUtc(form.startUtc),
        endUtc: toIsoUtc(form.endUtc)
      });
      setValidation(res.validation);
      notify?.(
        res.validation?.hasConflict
          ? `Đã xếp ca (kèm cảnh báo ${res.validation.conflictCount} xung đột).`
          : 'Đã xếp ca trực mới thành công.',
        res.validation?.hasConflict ? 'err' : 'ok'
      );
      await onRefresh?.();
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setBusy('');
    }
  }

  return (
    <div className="card">
      <div className="card-header">
        <h2 className="card-title">
          <Icon name="clock" size={16} />
          <span>Lịch Ca trực &amp; Kiểm tra Xung đột Lịch (Shift Conflict Validator)</span>
        </h2>
      </div>

      <form onSubmit={handleCreateShift} className="filter-bar" style={{ marginBottom: 12 }}>
        <div className="f-item">
          <label htmlFor="shf-member">Thành viên</label>
          <select
            id="shf-member"
            value={form.memberCode}
            onChange={(e) => setForm({ ...form, memberCode: e.target.value })}
          >
            {members.map((m) => (
              <option key={m.memberCode} value={m.memberCode}>{m.memberCode} · {m.memberName}</option>
            ))}
          </select>
        </div>

        <div className="f-item">
          <label htmlFor="shf-start">Bắt đầu (UTC)</label>
          <input
            id="shf-start"
            type="datetime-local"
            value={form.startUtc}
            onChange={(e) => setForm({ ...form, startUtc: e.target.value })}
            required
          />
        </div>

        <div className="f-item">
          <label htmlFor="shf-end">Kết thúc (UTC)</label>
          <input
            id="shf-end"
            type="datetime-local"
            value={form.endUtc}
            onChange={(e) => setForm({ ...form, endUtc: e.target.value })}
            required
          />
        </div>

        <div className="f-item">
          <label htmlFor="shf-type">Loại ca</label>
          <select
            id="shf-type"
            value={form.shiftType}
            onChange={(e) => setForm({ ...form, shiftType: e.target.value })}
          >
            <option value="Regular">Regular</option>
            <option value="Overtime">Overtime</option>
            <option value="OnCall">OnCall</option>
          </select>
        </div>

        <div className="f-item">
          <label htmlFor="shf-proj">Mã dự án</label>
          <input
            id="shf-proj"
            value={form.projectCode}
            onChange={(e) => setForm({ ...form, projectCode: e.target.value })}
          />
        </div>

        <div className="row" style={{ gap: 6 }}>
          <button
            type="button"
            className="btn ghost"
            disabled={Boolean(busy)}
            onClick={handleCheckConflicts}
          >
            <Icon name="alertTriangle" size={14} />
            <span>{busy === 'check' ? 'Đang kiểm...' : 'Kiểm tra xung đột'}</span>
          </button>
          <button type="submit" className="btn" disabled={Boolean(busy)}>
            <Icon name="plus" size={14} />
            <span>{busy === 'create' ? 'Đang xếp...' : 'Xếp ca trực'}</span>
          </button>
        </div>
      </form>

      {validation && (
        <div
          className={validation.hasConflict ? 'login-error-alert' : 'login-info-banner'}
          style={{ marginBottom: 12, flexDirection: 'column', alignItems: 'flex-start' }}
        >
          <div className="row" style={{ gap: 6 }}>
            <Icon name={validation.hasConflict ? 'alertTriangle' : 'checkCircle'} size={15} />
            <strong>
              {validation.hasConflict
                ? `Cảnh báo: Phát hiện ${validation.conflictCount} xung đột cho ${validation.memberCode}`
                : `Hợp lệ: Không phát hiện xung đột ca trực hay đơn nghỉ phép cho ${validation.memberCode}.`}
            </strong>
          </div>
          {validation.conflicts?.map((c, idx) => (
            <div key={idx} style={{ fontSize: 12, fontWeight: 500 }}>
              • [{c.severity}] {c.title}: {c.message}
            </div>
          ))}
        </div>
      )}

      <div className="table-wrap">
        <table>
          <thead>
            <tr>
              <th>Mã ca</th>
              <th>Thành viên</th>
              <th>Dự án</th>
              <th>Loại ca</th>
              <th>Bắt đầu (UTC)</th>
              <th>Kết thúc (UTC)</th>
              <th>Xung đột</th>
              <th>Ghi chú</th>
            </tr>
          </thead>
          <tbody>
            {shifts.length === 0 ? (
              <tr>
                <td colSpan={8} className="center muted">Chưa có lịch ca trực nào.</td>
              </tr>
            ) : (
              shifts.map((s) => (
                <tr key={s.id}>
                  <td className="mono">{s.shiftCode}</td>
                  <td><strong>{s.memberName}</strong> <span className="muted mono">({s.memberCode})</span></td>
                  <td className="mono">{s.projectCode}</td>
                  <td><span className="badge info">{s.shiftType}</span></td>
                  <td className="mono">{fmtDate(s.startUtc)}</td>
                  <td className="mono">{fmtDate(s.endUtc)}</td>
                  <td>
                    {s.hasConflict ? (
                      <span className="badge danger" title={s.conflictSummary}>Có xung đột</span>
                    ) : (
                      <span className="badge success">Hợp lệ</span>
                    )}
                  </td>
                  <td className="muted">{s.conflictSummary || s.notes || '—'}</td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}
