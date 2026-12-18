import React, { useEffect, useState } from 'react';
import DetailDrawer from './DetailDrawer';
import Icon from './Icons';

const TRIGGER_OPTIONS = [
  { value: 'LeadIdleSla', label: 'Quá hạn SLA không tương tác (LeadIdleSla)' },
  { value: 'LeadCreated', label: 'Khi phát hiện / tạo mới DN B2B (LeadCreated)' },
  { value: 'LeadStageChanged', label: 'Khi chuyển giai đoạn phễu (LeadStageChanged)' },
  { value: 'DripNoReply', label: 'Chuỗi Drip chưa phản hồi (DripNoReply)' },
  { value: 'HighValueDeal', label: 'Cơ hội giá trị cao (HighValueDeal)' }
];

const CONDITION_FIELDS = [
  { value: 'tier', label: 'Hạng tiềm năng (Hot/Warm/Cold)' },
  { value: 'stage', label: 'Giai đoạn phễu (new/contacted/quoted...)' },
  { value: 'aiScore', label: 'Điểm AI (0-100)' },
  { value: 'idleHours', label: 'Số giờ chờ không tương tác' },
  { value: 'estimatedDealVnd', label: 'Giá trị cơ hội (VNĐ)' },
  { value: 'industry', label: 'Ngành nghề' },
  { value: 'province', label: 'Tỉnh / Thành phố' },
  { value: 'syncedToCrm', label: 'Đã đồng bộ CRM (true/false)' },
  { value: 'hasEmail', label: 'Có Email công khai (true/false)' }
];

const OP_OPTIONS = [
  { value: 'eq', label: 'Bằng (=)' },
  { value: 'neq', label: 'Khác (!=)' },
  { value: 'gte', label: 'Lớn hơn hoặc bằng (>=)' },
  { value: 'gt', label: 'Lớn hơn (>)' },
  { value: 'lte', label: 'Nhỏ hơn hoặc bằng (<=)' },
  { value: 'lt', label: 'Nhỏ hơn (<)' },
  { value: 'contains', label: 'Chứa chuỗi' }
];

const ACTION_TYPES = [
  { value: 'escalate_sla', label: 'Leo thang cảnh báo SLA' },
  { value: 'notify_in_app', label: 'Gửi thông báo / Ghi chú khẩn' },
  { value: 'sync_crm', label: 'Đồng bộ sang MiniCSKH / MiniDMS' },
  { value: 'set_stage', label: 'Chuyển giai đoạn phễu' },
  { value: 'assign_tag', label: 'Gắn nhãn ưu tiên vào hồ sơ' },
  { value: 'create_note', label: 'Tạo ghi chú nhắc việc' },
  { value: 'enroll_drip', label: 'Đề xuất đưa vào Chuỗi Drip' }
];

const EMPTY_FORM = {
  name: '',
  triggerEvent: 'LeadIdleSla',
  priority: 10,
  isActive: true,
  description: '',
  conditions: [{ field: 'tier', op: 'eq', value: 'Hot' }],
  actions: [{ type: 'escalate_sla', target: 'SalesLead', value: 'Vượt SLA cần liên hệ ngay' }]
};

export default function ConditionActionBuilderDrawer({
  open,
  rule = null,
  saving = false,
  onClose,
  onSave
}) {
  const [form, setForm] = useState(EMPTY_FORM);

  useEffect(() => {
    if (!open) return;
    if (rule) {
      setForm({
        name: rule.name || '',
        triggerEvent: rule.triggerEvent || 'LeadIdleSla',
        priority: Number(rule.priority || 10),
        isActive: rule.isActive !== false,
        description: rule.description || '',
        conditions: Array.isArray(rule.conditions) && rule.conditions.length > 0
          ? rule.conditions.map((c) => ({ field: c.field || 'tier', op: c.op || 'eq', value: String(c.value ?? '') }))
          : [{ field: 'tier', op: 'eq', value: 'Hot' }],
        actions: Array.isArray(rule.actions) && rule.actions.length > 0
          ? rule.actions.map((a) => ({ type: a.type || 'escalate_sla', target: a.target || '', value: a.value || '' }))
          : [{ type: 'escalate_sla', target: 'SalesLead', value: '' }]
      });
    } else {
      setForm(EMPTY_FORM);
    }
  }, [open, rule]);

  const updateCondition = (idx, patch) => {
    setForm((prev) => ({
      ...prev,
      conditions: prev.conditions.map((c, i) => (i === idx ? { ...c, ...patch } : c))
    }));
  };

  const addCondition = () => {
    setForm((prev) => ({
      ...prev,
      conditions: [...prev.conditions, { field: 'aiScore', op: 'gte', value: '75' }]
    }));
  };

  const removeCondition = (idx) => {
    setForm((prev) => ({
      ...prev,
      conditions: prev.conditions.filter((_, i) => i !== idx)
    }));
  };

  const updateAction = (idx, patch) => {
    setForm((prev) => ({
      ...prev,
      actions: prev.actions.map((a, i) => (i === idx ? { ...a, ...patch } : a))
    }));
  };

  const addAction = () => {
    setForm((prev) => ({
      ...prev,
      actions: [...prev.actions, { type: 'notify_in_app', target: 'SalesLead', value: '' }]
    }));
  };

  const removeAction = (idx) => {
    setForm((prev) => ({
      ...prev,
      actions: prev.actions.filter((_, i) => i !== idx)
    }));
  };

  const handleSubmit = async (e) => {
    e.preventDefault();
    if (!form.name.trim() || saving) return;
    await onSave?.({
      id: rule?.id,
      name: form.name.trim(),
      triggerEvent: form.triggerEvent,
      priority: Math.max(1, Math.min(999, Number(form.priority || 10))),
      isActive: Boolean(form.isActive),
      description: form.description.trim(),
      conditions: form.conditions.filter((c) => c.field),
      actions: form.actions.filter((a) => a.type)
    });
  };

  return (
    <DetailDrawer
      open={open}
      onClose={() => { if (!saving) onClose?.(); }}
      size="lg"
      eyebrow={rule ? `Quy tắc #${rule.id}` : 'Tạo mới quy tắc tự động'}
      title={rule ? `Chỉnh sửa: ${rule.name}` : 'Thiết lập Quy tắc Điều kiện & Hành động SLA'}
      subtitle="Xây dựng điều kiện IF (AND) và chuỗi hành động THEN chạy tự động hoặc kiểm thử Dry-Run."
    >
      <form onSubmit={handleSubmit} style={{ display: 'flex', flexDirection: 'column', gap: 14 }} data-testid="automation-rule-builder-form">
        <div className="drawer-section">
          <div className="drawer-section-title">1. Thông tin chung &amp; Sự kiện kích hoạt</div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
            <div>
              <label htmlFor="auto-rule-name">Tên quy tắc *</label>
              <input
                id="auto-rule-name"
                type="text"
                required
                value={form.name}
                onChange={(e) => setForm((p) => ({ ...p, name: e.target.value }))}
                placeholder="VD: Cảnh báo SLA Lead Nóng quá 24h chưa tiếp cận"
              />
            </div>

            <div className="angle-grid-2">
              <div>
                <label htmlFor="auto-rule-trigger">Sự kiện kích hoạt (Trigger)</label>
                <select
                  id="auto-rule-trigger"
                  value={form.triggerEvent}
                  onChange={(e) => setForm((p) => ({ ...p, triggerEvent: e.target.value }))}
                >
                  {TRIGGER_OPTIONS.map((t) => (
                    <option key={t.value} value={t.value}>{t.label}</option>
                  ))}
                </select>
              </div>
              <div>
                <label htmlFor="auto-rule-priority">Độ ưu tiên (1 = cao nhất)</label>
                <input
                  id="auto-rule-priority"
                  type="number"
                  min={1}
                  max={999}
                  value={form.priority}
                  onChange={(e) => setForm((p) => ({ ...p, priority: Number(e.target.value || 10) }))}
                />
              </div>
            </div>

            <div>
              <label htmlFor="auto-rule-desc">Mô tả nghiệp vụ</label>
              <textarea
                id="auto-rule-desc"
                rows={2}
                value={form.description}
                onChange={(e) => setForm((p) => ({ ...p, description: e.target.value }))}
                placeholder="Giải thích mục đích và phạm vi áp dụng quy tắc..."
              />
            </div>

            <label className="row" style={{ gap: 8, cursor: 'pointer', margin: 0 }}>
              <input
                type="checkbox"
                className="b2b-checkbox"
                checked={form.isActive}
                onChange={(e) => setForm((p) => ({ ...p, isActive: e.target.checked }))}
              />
              <span style={{ fontWeight: 700 }}>Kích hoạt quy tắc ngay sau khi lưu</span>
            </label>
          </div>
        </div>

        <div className="drawer-section">
          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
            <div className="drawer-section-title" style={{ margin: 0 }}>2. Điều kiện lọc (IF — khớp tất cả)</div>
            <button type="button" className="btn ghost xs" onClick={addCondition} data-testid="add-condition-btn">
              <Icon name="plus" size={13} />
              <span>Thêm điều kiện</span>
            </button>
          </div>

          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            {form.conditions.map((cond, idx) => (
              <div key={idx} className="b2b-builder-row">
                <select
                  aria-label={`Trường điều kiện ${idx + 1}`}
                  value={cond.field}
                  onChange={(e) => updateCondition(idx, { field: e.target.value })}
                >
                  {CONDITION_FIELDS.map((f) => (
                    <option key={f.value} value={f.value}>{f.label}</option>
                  ))}
                </select>
                <select
                  aria-label={`Toán tử điều kiện ${idx + 1}`}
                  value={cond.op}
                  onChange={(e) => updateCondition(idx, { op: e.target.value })}
                >
                  {OP_OPTIONS.map((o) => (
                    <option key={o.value} value={o.value}>{o.label}</option>
                  ))}
                </select>
                <input
                  type="text"
                  aria-label={`Giá trị điều kiện ${idx + 1}`}
                  value={cond.value}
                  onChange={(e) => updateCondition(idx, { value: e.target.value })}
                  placeholder="Giá trị so sánh..."
                />
                <button
                  type="button"
                  className="btn danger-ghost xs"
                  onClick={() => removeCondition(idx)}
                  disabled={form.conditions.length <= 1}
                  title="Xóa điều kiện"
                >
                  <Icon name="trash" size={13} />
                </button>
              </div>
            ))}
          </div>
        </div>

        <div className="drawer-section">
          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
            <div className="drawer-section-title" style={{ margin: 0 }}>3. Chuỗi hành động (THEN)</div>
            <button type="button" className="btn ghost xs" onClick={addAction} data-testid="add-action-btn">
              <Icon name="plus" size={13} />
              <span>Thêm hành động</span>
            </button>
          </div>

          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            {form.actions.map((act, idx) => (
              <div key={idx} className="b2b-builder-row">
                <select
                  aria-label={`Loại hành động ${idx + 1}`}
                  value={act.type}
                  onChange={(e) => updateAction(idx, { type: e.target.value })}
                >
                  {ACTION_TYPES.map((a) => (
                    <option key={a.value} value={a.value}>{a.label}</option>
                  ))}
                </select>
                <input
                  type="text"
                  aria-label={`Đối tượng nhận ${idx + 1}`}
                  value={act.target}
                  onChange={(e) => updateAction(idx, { target: e.target.value })}
                  placeholder="Đích (VD: SalesLead / MiniCSKH)"
                />
                <input
                  type="text"
                  aria-label={`Tham số hành động ${idx + 1}`}
                  value={act.value}
                  onChange={(e) => updateAction(idx, { value: e.target.value })}
                  placeholder="Nội dung / Stage / Tag..."
                />
                <button
                  type="button"
                  className="btn danger-ghost xs"
                  onClick={() => removeAction(idx)}
                  disabled={form.actions.length <= 1}
                  title="Xóa hành động"
                >
                  <Icon name="trash" size={13} />
                </button>
              </div>
            ))}
          </div>
        </div>

        <div className="row" style={{ justifyContent: 'flex-end', gap: 8 }}>
          <button type="button" className="btn gray sm" disabled={saving} onClick={onClose}>
            Hủy
          </button>
          <button type="submit" className="btn sm" disabled={saving} data-testid="save-automation-rule-btn">
            <Icon name="checkCircle" size={14} />
            <span>{saving ? 'Đang lưu...' : (rule ? 'Cập nhật quy tắc' : 'Tạo quy tắc mới')}</span>
          </button>
        </div>
      </form>
    </DetailDrawer>
  );
}
