import React, { useEffect, useRef, useState } from 'react';
import Icon from '../Icons';
import { api } from '../../api/client';

const METRICS = [
  { value: 'RunwayMonths', label: 'Runway Tài chính (Tháng)' },
  { value: 'YtdGrossRevenueVnd', label: 'Doanh thu Lũy kế YTD (VND)' },
  { value: 'MonthlyExpenseVnd', label: 'Chi phí Tháng hiện tại (VND)' },
  { value: 'JobFailureRatePct', label: 'Tỷ lệ Lỗi Job Tự động (%)' },
  { value: 'EcomNetProfitVnd', label: 'Lãi ròng TMĐT (VND)' },
  { value: 'PendingPayoutLocks', label: 'Kỳ chi trả đang chờ khóa' },
  { value: 'NetSavingsRatePct', label: 'Tỷ lệ Tiết kiệm ròng (%)' }
];

const OPERATORS = [
  { value: 'LT', label: '< Nhỏ hơn (LT)' },
  { value: 'LTE', label: '<= Nhỏ hơn hoặc bằng (LTE)' },
  { value: 'GT', label: '> Lớn hơn (GT)' },
  { value: 'GTE', label: '>= Lớn hơn hoặc bằng (GTE)' },
  { value: 'EQ', label: '= Bằng (EQ)' }
];

export default function ThresholdAlertModal({ open, onClose, initialRule = null, notify, onSaved }) {
  const backdropDown = useRef(false);
  const [saving, setSaving] = useState(false);
  const [form, setForm] = useState({
    ruleCode: '',
    ruleName: '',
    metricKey: 'RunwayMonths',
    operator: 'LT',
    thresholdValue: 6,
    severity: 'Warning',
    channel: 'InApp',
    recipients: 'owner@personalopshub.vn',
    cooldownMinutes: 60,
    isEnabled: true,
    description: ''
  });

  useEffect(() => {
    if (!open) return;
    if (initialRule) {
      setForm({
        ruleCode: initialRule.ruleCode || '',
        ruleName: initialRule.ruleName || '',
        metricKey: initialRule.metricKey || 'RunwayMonths',
        operator: initialRule.operator || 'LT',
        thresholdValue: Number(initialRule.thresholdValue ?? 6),
        severity: initialRule.severity || 'Warning',
        channel: initialRule.channel || 'InApp',
        recipients: initialRule.recipients || 'owner@personalopshub.vn',
        cooldownMinutes: Number(initialRule.cooldownMinutes ?? 60),
        isEnabled: initialRule.isEnabled !== false,
        description: initialRule.description || ''
      });
    } else {
      setForm({
        ruleCode: '',
        ruleName: '',
        metricKey: 'RunwayMonths',
        operator: 'LT',
        thresholdValue: 6,
        severity: 'Warning',
        channel: 'InApp',
        recipients: 'owner@personalopshub.vn',
        cooldownMinutes: 60,
        isEnabled: true,
        description: ''
      });
    }
  }, [open, initialRule]);

  if (!open) return null;

  async function handleSubmit(e) {
    e.preventDefault();
    if (!form.ruleName.trim()) {
      notify?.('Vui lòng nhập tên quy tắc cảnh báo.', 'err');
      return;
    }
    setSaving(true);
    try {
      const payload = {
        ...form,
        thresholdValue: Number(form.thresholdValue),
        cooldownMinutes: Number(form.cooldownMinutes)
      };
      if (initialRule?.id) {
        await api.bi.updateAlertRule(initialRule.id, payload);
        notify?.('Đã cập nhật quy tắc cảnh báo ngưỡng BI.', 'ok');
      } else {
        await api.bi.createAlertRule(payload);
        notify?.('Đã thêm quy tắc cảnh báo ngưỡng BI mới.', 'ok');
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
      <div className="modal" role="dialog" aria-modal="true" aria-label="Cấu hình Cảnh báo Ngưỡng BI" onClick={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <h2 className="row" style={{ gap: 8 }}>
            <Icon name="alertTriangle" size={17} />
            <span>{initialRule ? 'Cập nhật Cảnh báo Ngưỡng BI' : 'Tạo Quy tắc Cảnh báo Ngưỡng BI'}</span>
          </h2>
          <button type="button" className="btn gray xs" onClick={onClose} aria-label="Đóng">
            <Icon name="x" size={15} />
          </button>
        </div>

        <form onSubmit={handleSubmit}>
          <div className="modal-body">
            <div className="form-grid">
              <div style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="bi-rule-name">Tên quy tắc cảnh báo</label>
                <input
                  id="bi-rule-name"
                  required
                  value={form.ruleName}
                  onChange={(e) => setForm({ ...form, ruleName: e.target.value })}
                  placeholder="VD: Cảnh báo Runway dưới 6 tháng"
                />
              </div>

              <div>
                <label htmlFor="bi-rule-metric">Chỉ số theo dõi</label>
                <select
                  id="bi-rule-metric"
                  value={form.metricKey}
                  onChange={(e) => setForm({ ...form, metricKey: e.target.value })}
                >
                  {METRICS.map((m) => (
                    <option key={m.value} value={m.value}>{m.label}</option>
                  ))}
                </select>
              </div>

              <div>
                <label htmlFor="bi-rule-op">Toán tử so sánh</label>
                <select
                  id="bi-rule-op"
                  value={form.operator}
                  onChange={(e) => setForm({ ...form, operator: e.target.value })}
                >
                  {OPERATORS.map((o) => (
                    <option key={o.value} value={o.value}>{o.label}</option>
                  ))}
                </select>
              </div>

              <div>
                <label htmlFor="bi-rule-threshold">Giá trị ngưỡng</label>
                <input
                  id="bi-rule-threshold"
                  type="number"
                  step="any"
                  required
                  value={form.thresholdValue}
                  onChange={(e) => setForm({ ...form, thresholdValue: e.target.value })}
                />
              </div>

              <div>
                <label htmlFor="bi-rule-severity">Mức độ</label>
                <select
                  id="bi-rule-severity"
                  value={form.severity}
                  onChange={(e) => setForm({ ...form, severity: e.target.value })}
                >
                  <option value="Info">Info</option>
                  <option value="Warning">Warning</option>
                  <option value="Critical">Critical</option>
                </select>
              </div>

              <div>
                <label htmlFor="bi-rule-channel">Kênh thông báo</label>
                <select
                  id="bi-rule-channel"
                  value={form.channel}
                  onChange={(e) => setForm({ ...form, channel: e.target.value })}
                >
                  <option value="InApp">InApp</option>
                  <option value="Email">Email</option>
                  <option value="Webhook">Webhook</option>
                  <option value="Telegram">Telegram</option>
                </select>
              </div>

              <div>
                <label htmlFor="bi-rule-cooldown">Cooldown (phút)</label>
                <input
                  id="bi-rule-cooldown"
                  type="number"
                  min="1"
                  max="10080"
                  value={form.cooldownMinutes}
                  onChange={(e) => setForm({ ...form, cooldownMinutes: e.target.value })}
                />
              </div>

              <div style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="bi-rule-desc">Mô tả / Hướng dẫn xử lý</label>
                <textarea
                  id="bi-rule-desc"
                  rows={2}
                  value={form.description}
                  onChange={(e) => setForm({ ...form, description: e.target.value })}
                  placeholder="Ghi chú hành động khi ngưỡng bị vi phạm..."
                />
              </div>
            </div>
          </div>

          <div className="modal-foot">
            <button type="button" className="btn ghost" onClick={onClose}>Hủy</button>
            <button type="submit" className="btn" disabled={saving}>
              <Icon name="checkCircle" size={14} />
              <span>{saving ? 'Đang lưu...' : (initialRule ? 'Lưu thay đổi' : 'Tạo quy tắc')}</span>
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
