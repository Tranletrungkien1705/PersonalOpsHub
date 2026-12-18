import React, { useEffect, useRef, useState } from 'react';
import Icon from '../Icons';
import { api } from '../../api/client';

const SCOPES = [
  { value: 'ExecutiveOverview', label: 'Tổng quan Điều hành (Executive)' },
  { value: 'CashflowBi', label: 'Thu Chi, Runway & Ngưỡng Thuế 2026' },
  { value: 'Pipeline', label: 'Pipeline Hợp đồng & Lãi TMĐT' },
  { value: 'JobsAutomation', label: 'Scheduled Jobs & SLA' },
  { value: 'HrOps', label: 'Nhân sự, Ca trực & Chi trả CTV' }
];

const SCHEDULES = [
  { value: 'Daily', label: 'Hàng ngày (Daily)' },
  { value: 'Weekly', label: 'Hàng tuần (Weekly)' },
  { value: 'Monthly', label: 'Hàng tháng (Monthly)' }
];

const CHANNELS = ['InApp', 'Email', 'Webhook', 'Telegram'];

export default function SubscribePulseModal({
  open,
  onClose,
  initialPulse = null,
  defaultScope = 'ExecutiveOverview',
  notify,
  onSaved
}) {
  const backdropDown = useRef(false);
  const [saving, setSaving] = useState(false);
  const [form, setForm] = useState({
    pulseCode: '',
    name: '',
    reportScope: defaultScope,
    schedule: 'Weekly',
    runHourUtc: 1,
    dayOfWeekOrMonth: 1,
    channel: 'InApp',
    recipients: 'owner@personalopshub.vn',
    isEnabled: true
  });

  useEffect(() => {
    if (!open) return;
    if (initialPulse) {
      setForm({
        pulseCode: initialPulse.pulseCode || '',
        name: initialPulse.name || '',
        reportScope: initialPulse.reportScope || defaultScope,
        schedule: initialPulse.schedule || 'Weekly',
        runHourUtc: Number(initialPulse.runHourUtc ?? 1),
        dayOfWeekOrMonth: Number(initialPulse.dayOfWeekOrMonth ?? 1),
        channel: initialPulse.channel || 'InApp',
        recipients: initialPulse.recipients || 'owner@personalopshub.vn',
        isEnabled: initialPulse.isEnabled !== false
      });
    } else {
      setForm({
        pulseCode: '',
        name: `Bản tin BI ${defaultScope === 'CashflowBi' ? 'Dòng tiền' : 'Tổng quan'}`,
        reportScope: defaultScope,
        schedule: 'Weekly',
        runHourUtc: 1,
        dayOfWeekOrMonth: 1,
        channel: 'InApp',
        recipients: 'owner@personalopshub.vn',
        isEnabled: true
      });
    }
  }, [open, initialPulse, defaultScope]);

  if (!open) return null;

  async function handleSubmit(e) {
    e.preventDefault();
    if (!form.name.trim()) {
      notify?.('Vui lòng nhập tên đăng ký Pulse.', 'err');
      return;
    }
    setSaving(true);
    try {
      const payload = {
        ...form,
        runHourUtc: Number(form.runHourUtc),
        dayOfWeekOrMonth: Number(form.dayOfWeekOrMonth),
        includedMetrics: ['RunwayMonths', 'TotalIncomeVnd', 'EcomNetProfitVnd']
      };
      if (initialPulse?.id) {
        await api.bi.updatePulse(initialPulse.id, payload);
        notify?.('Đã cập nhật lịch gửi báo cáo Pulse.', 'ok');
      } else {
        await api.bi.createPulse(payload);
        notify?.('Đã đăng ký nhận bản tin BI Pulse định kỳ.', 'ok');
      }
      onSaved?.();
      onClose?.();
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setSaving(false);
    }
  }

  return (
    <div
      className="modal-bg"
      role="presentation"
      onMouseDown={(e) => { backdropDown.current = e.target === e.currentTarget; }}
      onClick={(e) => {
        if (backdropDown.current && e.target === e.currentTarget) onClose?.();
        backdropDown.current = false;
      }}
    >
      <div className="modal" role="dialog" aria-modal="true" aria-label="Đăng ký nhận Báo cáo Pulse định kỳ" onClick={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <h2 className="row" style={{ gap: 8 }}>
            <Icon name="mail" size={17} />
            <span>{initialPulse ? 'Chỉnh sửa Đăng ký BI Pulse' : 'Đăng ký Báo cáo Pulse Định kỳ'}</span>
          </h2>
          <button type="button" className="btn gray xs" onClick={onClose} aria-label="Đóng">
            <Icon name="x" size={15} />
          </button>
        </div>

        <form onSubmit={handleSubmit}>
          <div className="modal-body">
            <div className="form-grid">
              <div style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="pulse-name">Tên bản tin định kỳ</label>
                <input
                  id="pulse-name"
                  required
                  value={form.name}
                  onChange={(e) => setForm({ ...form, name: e.target.value })}
                  placeholder="VD: Báo cáo Runway & Dòng tiền thứ 2 hàng tuần"
                />
              </div>

              <div>
                <label htmlFor="pulse-scope">Phạm vi báo cáo BI</label>
                <select
                  id="pulse-scope"
                  value={form.reportScope}
                  onChange={(e) => setForm({ ...form, reportScope: e.target.value })}
                >
                  {SCOPES.map((s) => (
                    <option key={s.value} value={s.value}>{s.label}</option>
                  ))}
                </select>
              </div>

              <div>
                <label htmlFor="pulse-schedule">Chu kỳ gửi (PulseSchedule)</label>
                <select
                  id="pulse-schedule"
                  value={form.schedule}
                  onChange={(e) => setForm({ ...form, schedule: e.target.value })}
                >
                  {SCHEDULES.map((s) => (
                    <option key={s.value} value={s.value}>{s.label}</option>
                  ))}
                </select>
              </div>

              <div>
                <label htmlFor="pulse-hour">Giờ chạy (UTC 0-23)</label>
                <input
                  id="pulse-hour"
                  type="number"
                  min="0"
                  max="23"
                  value={form.runHourUtc}
                  onChange={(e) => setForm({ ...form, runHourUtc: e.target.value })}
                />
              </div>

              {form.schedule !== 'Daily' && (
                <div>
                  <label htmlFor="pulse-day">
                    {form.schedule === 'Weekly' ? 'Thứ trong tuần (0=CN .. 6=T7)' : 'Ngày trong tháng (1..28)'}
                  </label>
                  <input
                    id="pulse-day"
                    type="number"
                    min={form.schedule === 'Weekly' ? 0 : 1}
                    max={form.schedule === 'Weekly' ? 6 : 28}
                    value={form.dayOfWeekOrMonth}
                    onChange={(e) => setForm({ ...form, dayOfWeekOrMonth: e.target.value })}
                  />
                </div>
              )}

              <div>
                <label htmlFor="pulse-channel">Kênh phát</label>
                <select
                  id="pulse-channel"
                  value={form.channel}
                  onChange={(e) => setForm({ ...form, channel: e.target.value })}
                >
                  {CHANNELS.map((c) => (
                    <option key={c} value={c}>{c}</option>
                  ))}
                </select>
              </div>

              <div>
                <label htmlFor="pulse-recipients">Người nhận / Webhook URL</label>
                <input
                  id="pulse-recipients"
                  value={form.recipients}
                  onChange={(e) => setForm({ ...form, recipients: e.target.value })}
                  placeholder="owner@personalopshub.vn"
                />
              </div>

              <div style={{ display: 'flex', alignItems: 'center', gap: 8, paddingTop: 18 }}>
                <input
                  id="pulse-enabled"
                  type="checkbox"
                  checked={form.isEnabled}
                  onChange={(e) => setForm({ ...form, isEnabled: e.target.checked })}
                />
                <label htmlFor="pulse-enabled" style={{ margin: 0, cursor: 'pointer' }}>Kích hoạt tự động theo lịch</label>
              </div>
            </div>
          </div>

          <div className="modal-foot">
            <button type="button" className="btn ghost" onClick={onClose}>Hủy</button>
            <button type="submit" className="btn" disabled={saving}>
              <Icon name="checkCircle" size={14} />
              <span>{saving ? 'Đang lưu...' : (initialPulse ? 'Cập nhật Pulse' : 'Lưu đăng ký Pulse')}</span>
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
