import React, { useCallback, useEffect, useMemo, useState } from 'react';
import Icon, { getStepActionIcon } from '../components/Icons';
import KpiCard from '../components/KpiCard';
import { api, fmtDate, fmtMoney } from '../api/client';
import { normalizeStepResult, normalizeWorkflowStep, parseJsonArraySafe } from '../utils/safety';
import { useVinaPageExport } from '../vinacore-ui';

const ACTION_TYPES = ['InventoryCheck', 'PackingSlip', 'Notify', 'TaxInvoice', 'Webhook', 'EmailFollowup', 'MarginGuard'];
const ORDER_STATUSES = ['Mới', 'Đang đóng gói', 'Đang giao', 'Hoàn tất', 'CSKH', 'Hoàn/Hủy'];

const PIPELINE_STAGES = [
  { code: 'Lead', label: 'Lead / Mục tiêu', tone: 'secondary', pct: 10 },
  { code: 'Applied', label: 'Applied (Đã nộp)', tone: 'info', pct: 25 },
  { code: 'Interview', label: 'Interview (Phỏng vấn)', tone: 'warning', pct: 45 },
  { code: 'ActiveContract', label: 'ActiveContract (Đang chạy)', tone: 'primary', pct: 70 },
  { code: 'Invoiced', label: 'Invoiced (Xuất HĐ)', tone: 'info', pct: 90 },
  { code: 'Paid', label: 'Paid (Đã thu tiền)', tone: 'success', pct: 100 }
];

/* ============================================================================
   1. /workflows/:code — Full-Page Multi-Step Workflow Builder + Live Trace + Linked Orders
   ============================================================================ */
export function WorkflowDetailPage({ workflowCode, onBack, notify, onAnyChange }) {
  const [wf, setWf] = useState(null);
  const [form, setForm] = useState(null);
  const [steps, setSteps] = useState([]);
  const [logs, setLogs] = useState([]);
  const [orders, setOrders] = useState([]);
  const [liveTrace, setLiveTrace] = useState(null);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [executing, setExecuting] = useState(false);

  const decoded = decodeURIComponent(workflowCode || '').trim();

  const load = useCallback(async () => {
    setLoading(true);
    try {
      const [wfs, allLogs, allOrders] = await Promise.all([
        api.getWorkflows(),
        api.getWorkflowLogs(60),
        api.getOrders('', 'Tất cả', 'Tất cả')
      ]);
      const found = (wfs || []).find(
        (x) => String(x.code || '').toLowerCase() === decoded.toLowerCase() || String(x.id) === decoded
      );
      setWf(found || null);
      if (found) {
        const parsedSteps = parseJsonArraySafe(found.stepsJson).map(normalizeWorkflowStep);
        setSteps(parsedSteps.length > 0 ? parsedSteps : [{ order: 1, title: 'Kiểm tra tồn kho SKU', actionType: 'InventoryCheck', detail: '' }]);
        setForm({
          code: found.code,
          name: found.name,
          channel: found.channel || 'Đa kênh',
          triggerName: found.triggerName || '',
          conditionExpression: found.conditionExpression || '',
          description: found.description || '',
          isEnabled: Boolean(found.isEnabled)
        });
        const wfLogs = (allLogs || []).filter(
          (l) => l.workflowId === found.id || String(l.workflowCode || '').toLowerCase() === String(found.code || '').toLowerCase() || l.workflowName === found.name
        );
        setLogs(wfLogs);
        if (wfLogs.length > 0) setLiveTrace((cur) => cur || wfLogs[0]);
        const linked = (allOrders || []).filter(
          (o) => !found.channel || found.channel === 'Đa kênh' || String(o.channel || '').toLowerCase() === String(found.channel || '').toLowerCase()
        );
        setOrders(linked);
      }
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setLoading(false);
    }
  }, [decoded, notify]);

  useEffect(() => { load(); }, [load]);

  useVinaPageExport(() => {
    if (!wf) return null;
    const today = new Date().toISOString().slice(0, 10).replace(/-/g, '');
    const payload = {
      title: `Pipeline Workflow ${wf.code} — ${wf.name}`,
      subtitle: `Kênh: ${wf.channel} · ${steps.length} bước tự động · ${logs.length} lần chạy`,
      columns: ['STT', 'Tên bước', 'Loại hành động', 'Chi tiết xử lý'],
      rows: steps.map((s, idx) => [idx + 1, s.title, s.actionType, s.detail || ''])
    };
    return {
      title: payload.title,
      onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_Workflow_${wf.code}_${today}.xlsx` }),
      onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_Workflow_${wf.code}_${today}.pdf` })
    };
  }, [wf, steps, logs.length]);

  async function handleSave() {
    if (!wf || !form) return;
    setSaving(true);
    try {
      const normalizedJson = JSON.stringify(
        steps.map((s, i) => ({
          Order: i + 1,
          Title: s.title || `Bước ${i + 1}`,
          ActionType: s.actionType || 'Notify',
          Detail: s.detail || ''
        })),
        null,
        2
      );
      await api.updateWorkflow(wf.id, {
        ...form,
        stepsJson: normalizedJson
      });
      notify(`Đã lưu cấu hình ${steps.length} bước cho Workflow ${wf.code}!`, 'ok');
      await load();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setSaving(false);
    }
  }

  async function handleExecute() {
    if (!wf) return;
    setExecuting(true);
    try {
      const res = await api.executeWorkflow(wf.id);
      if (res?.log) setLiveTrace(res.log);
      notify(`Đã thực thi "${wf.name}": ${res?.log?.summary || 'Hoàn tất'}`, 'ok');
      await load();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setExecuting(false);
    }
  }

  async function handleToggle() {
    if (!wf) return;
    try {
      await api.toggleWorkflow(wf.id);
      notify(`Đã ${wf.isEnabled ? 'tạm dừng' : 'bật'} workflow "${wf.name}".`, 'ok');
      await load();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleOrderStatus(order, status) {
    try {
      await api.updateOrderStatus(order.id, { status });
      notify(`Đơn ${order.orderCode} -> ${status}`, 'ok');
      await load();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  function moveStep(idx, delta) {
    const target = idx + delta;
    if (target < 0 || target >= steps.length) return;
    setSteps((prev) => {
      const copy = [...prev];
      const [item] = copy.splice(idx, 1);
      copy.splice(target, 0, item);
      return copy.map((s, i) => ({ ...s, order: i + 1 }));
    });
  }

  if (loading && !wf) return <div className="card muted">Đang tải không gian Workflow Builder ({decoded})…</div>;
  if (!wf || !form) {
    return (
      <div className="card">
        <p style={{ color: 'var(--err)', fontWeight: 600 }}>Không tìm thấy Workflow với mã &quot;{decoded}&quot;.</p>
        <button type="button" className="btn sm" onClick={onBack}>← Quay lại Studio Workflow TMĐT</button>
      </div>
    );
  }

  const traceSteps = liveTrace ? parseJsonArraySafe(liveTrace.stepResultsJson).map(normalizeStepResult) : [];

  return (
    <div data-view="workflow-detail">
      <div className="card" style={{ marginBottom: 14 }}>
        <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 12, flexWrap: 'wrap' }}>
          <div style={{ flex: '1 1 360px', minWidth: 0 }}>
            <button type="button" className="btn ghost xs" style={{ marginBottom: 8 }} onClick={onBack}>
              ← Quay lại Studio Workflow TMĐT
            </button>
            <div className="row" style={{ gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
              <h1 className="view-title" style={{ margin: 0, fontSize: 20 }}>
                <Icon name="gitBranch" size={20} />
                <span>{wf.code} — {wf.name}</span>
              </h1>
              <span className="badge info">{wf.channel}</span>
              <span className={`badge ${wf.isEnabled ? 'success' : 'secondary'}`}>{wf.isEnabled ? 'Đang bật' : 'Tạm dừng'}</span>
            </div>
            <div className="muted" style={{ marginTop: 4 }}>{wf.description}</div>
          </div>
          <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
            <button type="button" className="btn ghost sm" onClick={handleToggle}>
              {wf.isEnabled ? 'Tạm dừng' : 'Kích hoạt'}
            </button>
            <button type="button" className="btn ghost sm" disabled={executing} onClick={handleExecute}>
              <Icon name="play" size={14} />
              <span>{executing ? 'Đang mô phỏng...' : 'Chạy thử & Ghi Trace'}</span>
            </button>
            <button type="button" className="btn sm" disabled={saving} onClick={handleSave}>
              <Icon name="checkCircle" size={14} />
              <span>{saving ? 'Đang lưu...' : 'Lưu Pipeline'}</span>
            </button>
          </div>
        </div>
      </div>

      <div className="kpi-grid">
        <KpiCard label="Số bước Pipeline" value={`${steps.length} bước`} sub={`Trigger: ${form.triggerName || 'Event'}`} delta="Multi-Step" iconName="gitBranch" tone="brand" />
        <KpiCard label="Tổng lượt thực thi" value={`${wf.totalRuns ?? logs.length} lần`} sub={`Gần nhất: ${fmtDate(wf.lastRunAt)}`} delta={wf.isEnabled ? 'Active' : 'Paused'} iconName="zap" tone="ok" />
        <KpiCard label="Trace gần nhất" value={liveTrace ? `${liveTrace.durationMs} ms` : '—'} sub={liveTrace ? `${liveTrace.stepsSucceeded}/${liveTrace.stepsTotal} bước OK` : 'Chưa chạy thử'} delta={liveTrace?.status || 'Ready'} iconName="listChecks" tone="info" />
        <KpiCard label="Đơn hàng liên kết kênh" value={`${orders.length} đơn`} sub={`Kênh áp dụng: ${wf.channel}`} delta="Live Sync" iconName="shoppingBag" tone="brand" />
      </div>

      {/* Visual Pipeline Strip */}
      <div className="card">
        <div className="card-header">
          <h2 className="card-title"><Icon name="zap" size={16} /><span>Sơ đồ Luồng Thực thi Trực quan (Trigger → {steps.length} Bước)</span></h2>
        </div>
        <div className="wf-pipeline">
          <div className="wf-node trigger">
            <div className="wf-node-head">
              <span className="wf-step-num"><Icon name="zap" size={12} /><span>Trigger</span></span>
              <span className="wf-action-badge">Event</span>
            </div>
            <div className="wf-node-title">{form.triggerName}</div>
            <div className="wf-node-desc mono">{form.conditionExpression}</div>
          </div>
          {steps.map((s, idx) => (
            <React.Fragment key={`vis-${idx}`}>
              <div className="wf-arrow" aria-hidden="true"><Icon name="arrowRight" size={16} /></div>
              <div className="wf-step">
                <div className="wf-node-head">
                  <span className="wf-step-num"><Icon name={getStepActionIcon(s.actionType)} size={12} /><span>Bước {idx + 1}</span></span>
                  <span className="wf-action-badge">{s.actionType}</span>
                </div>
                <div className="wf-node-title">{s.title}</div>
                <div className="wf-node-desc">{s.detail}</div>
              </div>
            </React.Fragment>
          ))}
        </div>
      </div>

      {/* Builder + Live Simulation Trace */}
      <div className="dash-grid-2">
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title"><Icon name="edit" size={16} /><span>Multi-Step Workflow Builder</span></h2>
            <button
              type="button"
              className="btn ghost xs"
              onClick={() => setSteps((p) => [...p, { order: p.length + 1, title: `Bước xử lý ${p.length + 1}`, actionType: 'Notify', detail: '' }])}
            >
              <Icon name="plus" size={13} /> <span>Thêm bước</span>
            </button>
          </div>
          <div className="form-grid" style={{ marginBottom: 12 }}>
            <div><label>Tên Workflow</label><input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} /></div>
            <div>
              <label>Kênh áp dụng</label>
              <select value={form.channel} onChange={(e) => setForm({ ...form, channel: e.target.value })}>
                {['Đa kênh', 'Shopee', 'TikTok Shop', 'Website', 'Zalo'].map((c) => <option key={c} value={c}>{c}</option>)}
              </select>
            </div>
            <div><label>Sự kiện kích hoạt (Trigger)</label><input value={form.triggerName} onChange={(e) => setForm({ ...form, triggerName: e.target.value })} /></div>
            <div><label>Biểu thức điều kiện</label><input className="mono" value={form.conditionExpression} onChange={(e) => setForm({ ...form, conditionExpression: e.target.value })} /></div>
            <div style={{ gridColumn: '1 / -1' }}><label>Mô tả nghiệp vụ</label><input value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} /></div>
          </div>

          <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
            {steps.map((s, idx) => (
              <div key={idx} style={{ border: '1px solid var(--border)', borderRadius: 10, padding: 10, background: '#fafbfd' }}>
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
                  <span className="badge primary">Bước {idx + 1}</span>
                  <div className="row" style={{ gap: 4 }}>
                    <button type="button" className="btn ghost xs" disabled={idx === 0} onClick={() => moveStep(idx, -1)}>↑</button>
                    <button type="button" className="btn ghost xs" disabled={idx === steps.length - 1} onClick={() => moveStep(idx, 1)}>↓</button>
                    <button type="button" className="btn danger-ghost xs" disabled={steps.length <= 1} onClick={() => setSteps((p) => p.filter((_, i) => i !== idx))}>Xóa</button>
                  </div>
                </div>
                <div className="form-grid">
                  <div>
                    <label>Tiêu đề bước</label>
                    <input value={s.title} onChange={(e) => setSteps((p) => p.map((x, i) => (i === idx ? { ...x, title: e.target.value } : x)))} />
                  </div>
                  <div>
                    <label>Action Type</label>
                    <select value={s.actionType} onChange={(e) => setSteps((p) => p.map((x, i) => (i === idx ? { ...x, actionType: e.target.value } : x)))}>
                      {Array.from(new Set([...ACTION_TYPES, s.actionType].filter(Boolean))).map((t) => <option key={t} value={t}>{t}</option>)}
                    </select>
                  </div>
                  <div style={{ gridColumn: '1 / -1' }}>
                    <label>Chi tiết thực thi</label>
                    <input value={s.detail} onChange={(e) => setSteps((p) => p.map((x, i) => (i === idx ? { ...x, detail: e.target.value } : x)))} />
                  </div>
                </div>
              </div>
            ))}
          </div>
        </div>

        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title"><Icon name="listChecks" size={16} /><span>Live Simulation Trace &amp; Nhật ký ({logs.length})</span></h2>
            <button type="button" className="btn xs" disabled={executing} onClick={handleExecute}>
              <Icon name="play" size={12} /> <span>Chạy mô phỏng</span>
            </button>
          </div>
          {liveTrace ? (
            <div style={{ background: 'var(--ok-bg)', border: '1px solid var(--ok-border)', borderRadius: 10, padding: 12, marginBottom: 14 }}>
              <div className="row" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
                <strong>Trace #{liveTrace.id} · {liveTrace.status}</strong>
                <span className="badge success mono">{liveTrace.durationMs} ms · {liveTrace.stepsSucceeded}/{liveTrace.stepsTotal} bước</span>
              </div>
              <div style={{ fontSize: 12.5, marginBottom: 8 }}>{liveTrace.summary}</div>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                {traceSteps.map((sr, i) => (
                  <div key={i} style={{ background: '#fff', border: '1px solid var(--border)', borderRadius: 8, padding: '7px 10px', display: 'flex', justifyContent: 'space-between', gap: 8 }}>
                    <div>
                      <strong>Bước {sr.order}: {sr.title}</strong>
                      {sr.detail && <div className="muted" style={{ fontSize: 11.5 }}>{sr.detail}</div>}
                    </div>
                    <span className="badge success">{sr.status}</span>
                  </div>
                ))}
              </div>
            </div>
          ) : (
            <div className="muted" style={{ padding: 14, background: '#f8fafc', borderRadius: 8, marginBottom: 14 }}>
              Nhấn <strong>Chạy mô phỏng</strong> để tạo Live Simulation Trace từng bước cho Pipeline này.
            </div>
          )}

          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead><tr><th>Thời gian</th><th>Trạng thái</th><th className="right">Bước OK</th><th className="right">ms</th><th>Tóm tắt</th></tr></thead>
              <tbody>
                {logs.slice(0, 10).map((l) => (
                  <tr key={l.id} className="row-clickable" data-no-row-detail="true" onClick={() => setLiveTrace(l)}>
                    <td className="mono" style={{ fontSize: 11.5 }}>{fmtDate(l.startedAt)}</td>
                    <td><span className={`badge ${l.status === 'Success' || l.status === 'Thành công' ? 'success' : 'warning'}`}>{l.status}</span></td>
                    <td className="right mono">{l.stepsSucceeded}/{l.stepsTotal}</td>
                    <td className="right mono">{l.durationMs}</td>
                    <td style={{ fontSize: 12 }}>{l.summary}</td>
                  </tr>
                ))}
                {logs.length === 0 && <tr><td colSpan={5} className="muted" style={{ textAlign: 'center', padding: 14 }}>Chưa có lịch sử chạy.</td></tr>}
              </tbody>
            </table>
          </div>
        </div>
      </div>

      {/* Linked Orders */}
      <div className="card" style={{ marginTop: 14 }}>
        <div className="card-header">
          <h2 className="card-title"><Icon name="shoppingBag" size={16} /><span>Đơn hàng Đa kênh liên kết ({orders.length})</span></h2>
        </div>
        <div className="table-wrap">
          <table data-no-row-detail="true">
            <thead><tr><th>Mã đơn</th><th>Kênh</th><th>Khách hàng</th><th>SKU × SL</th><th className="right">Doanh thu</th><th className="right">Lãi ròng</th><th>Chuyển trạng thái</th></tr></thead>
            <tbody>
              {orders.slice(0, 15).map((o) => (
                <tr key={o.id}>
                  <td className="mono"><strong>{o.orderCode}</strong></td>
                  <td><span className="badge info">{o.channel}</span></td>
                  <td>{o.customerName}</td>
                  <td className="mono">{o.productSku} × {o.quantity}</td>
                  <td className="right mono">{fmtMoney(o.totalRevenue)}</td>
                  <td className="right mono" style={{ fontWeight: 700, color: (o.netProfit || 0) >= 0 ? 'var(--ok)' : 'var(--err)' }}>{fmtMoney(o.netProfit)}</td>
                  <td>
                    <select value={o.status} onChange={(e) => handleOrderStatus(o, e.target.value)} style={{ padding: '4px 6px', fontSize: 12 }}>
                      {ORDER_STATUSES.map((st) => <option key={st} value={st}>{st}</option>)}
                    </select>
                  </td>
                </tr>
              ))}
              {orders.length === 0 && <tr><td colSpan={7} className="muted" style={{ textAlign: 'center', padding: 14 }}>Chưa có đơn hàng nào thuộc kênh {wf.channel}.</td></tr>}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}

/* ============================================================================
   2. /finance/deals/:id — Full-Page Contract + Milestones + Cashflow & Tax Reserve
   ============================================================================ */
export function FinanceDealDetailPage({ dealId, onBack, notify, onAnyChange }) {
  const [deal, setDeal] = useState(null);
  const [form, setForm] = useState(null);
  const [cashflows, setCashflows] = useState([]);
  const [biReport, setBiReport] = useState(null);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [quickCf, setQuickCf] = useState({
    entryType: 'Income',
    title: '',
    originalAmount: 10000000,
    taxWithheldVnd: 700000
  });

  const decoded = decodeURIComponent(dealId || '').trim();

  const load = useCallback(async () => {
    setLoading(true);
    try {
      const [dealsRes, cfRes, biRes] = await Promise.all([
        api.getPipelineDeals({ page: 1, pageSize: 100 }),
        api.getCashflow({ page: 1, pageSize: 100 }),
        api.getCashflowBiReport().catch(() => null)
      ]);
      const found = (dealsRes?.items || []).find(
        (d) => String(d.id) === decoded || String(d.dealCode || '').toLowerCase() === decoded.toLowerCase()
      );
      setDeal(found || null);
      setBiReport(biRes || null);
      if (found) {
        setForm({
          dealCode: found.dealCode,
          projectTitle: found.projectTitle,
          clientName: found.clientName,
          platformSource: found.platformSource || 'Direct',
          pipelineStage: found.pipelineStage,
          billingModel: found.billingModel || 'Hourly',
          currency: found.currency || 'USD',
          hourlyOrFixedRate: found.hourlyOrFixedRate,
          estimatedHours: found.estimatedHours,
          fxRateToVnd: found.fxRateToVnd || 25450,
          invoicedAmountVnd: found.invoicedAmountVnd || 0,
          paidAmountVnd: found.paidAmountVnd || 0,
          invoiceNumber: found.invoiceNumber || '',
          notes: found.notes || ''
        });
        setQuickCf({
          entryType: 'Income',
          title: `Thanh toán đợt hợp đồng ${found.dealCode} — ${found.clientName}`,
          originalAmount: Math.max(0, Math.round((found.contractValueVnd || 0) - (found.paidAmountVnd || 0))) || 10000000,
          taxWithheldVnd: Math.round(((found.contractValueVnd || 10000000) * 0.07))
        });
        const linked = (cfRes?.items || []).filter(
          (c) =>
            String(c.linkedReferenceCode || '').toLowerCase() === String(found.dealCode || '').toLowerCase() ||
            String(c.counterparty || '').toLowerCase().includes(String(found.clientName || '').toLowerCase())
        );
        setCashflows(linked);
      }
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setLoading(false);
    }
  }, [decoded, notify]);

  useEffect(() => { load(); }, [load]);

  useVinaPageExport(() => {
    if (!deal) return null;
    const today = new Date().toISOString().slice(0, 10).replace(/-/g, '');
    const payload = {
      title: `Hồ sơ Hợp đồng ${deal.dealCode} — ${deal.projectTitle}`,
      subtitle: `Khách hàng: ${deal.clientName} · Chặng: ${deal.pipelineStage}`,
      columns: ['Ngày', 'Mã bút toán', 'Nội dung', 'Loại', 'Số tiền (VND)', 'Thuế khấu trừ'],
      rows: cashflows.map((c) => [fmtDate(c.occurredDate), c.entryCode, c.title, c.entryType, c.amountVnd || 0, c.taxWithheldVnd || 0])
    };
    return {
      title: payload.title,
      onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_Deal_${deal.dealCode}_${today}.xlsx` }),
      onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_Deal_${deal.dealCode}_${today}.pdf` })
    };
  }, [deal, cashflows]);

  async function saveDeal() {
    if (!deal || !form) return;
    setSaving(true);
    try {
      await api.updatePipelineDeal(deal.id, {
        ...form,
        hourlyOrFixedRate: Number(form.hourlyOrFixedRate || 0),
        estimatedHours: Number(form.estimatedHours || 0),
        fxRateToVnd: Number(form.fxRateToVnd || 1),
        invoicedAmountVnd: Number(form.invoicedAmountVnd || 0),
        paidAmountVnd: Number(form.paidAmountVnd || 0)
      });
      notify(`Đã lưu hợp đồng ${deal.dealCode}!`, 'ok');
      await load();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setSaving(false);
    }
  }

  async function advanceStage(nextStage) {
    if (!deal) return;
    try {
      const res = await api.advancePipelineStage(deal.id, { pipelineStage: nextStage, syncToCashflow: true });
      notify(
        res?.cashflowSynced
          ? `Hợp đồng ${deal.dealCode} -> ${nextStage} (đã đồng bộ Cashflow & Dự phòng thuế 7%!).`
          : `Đã chuyển ${deal.dealCode} sang chặng ${nextStage}.`,
        'ok'
      );
      await load();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function recordCashflowEntry() {
    if (!deal) return;
    try {
      const amt = Number(quickCf.originalAmount || 0);
      await api.createCashflow({
        entryCode: `CF-${deal.dealCode}-${Date.now().toString().slice(-4)}`,
        occurredDate: new Date().toISOString(),
        entryType: quickCf.entryType,
        sourceCategory: quickCf.entryType === 'TaxReserve' ? 'TaxReserve2026' : 'PartTimeFreelance',
        title: quickCf.title || `Thu tiền hợp đồng ${deal.dealCode}`,
        counterparty: deal.clientName,
        currency: 'VND',
        originalAmount: amt,
        fxRateToVnd: 1,
        taxWithheldVnd: Number(quickCf.taxWithheldVnd || 0),
        isTaxDeductible: quickCf.entryType === 'TaxReserve',
        linkedReferenceCode: deal.dealCode,
        notes: `Ghi nhận từ không gian hợp đồng ${deal.dealCode}`
      });
      notify(`Đã ghi nhận bút toán ${quickCf.entryType} cho ${deal.dealCode}!`, 'ok');
      await load();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  if (loading && !deal) return <div className="card muted">Đang tải hồ sơ hợp đồng ({decoded})…</div>;
  if (!deal || !form) {
    return (
      <div className="card">
        <p style={{ color: 'var(--err)', fontWeight: 600 }}>Không tìm thấy hợp đồng &quot;{decoded}&quot;.</p>
        <button type="button" className="btn sm" onClick={onBack}>← Quay lại Pipeline Hợp đồng</button>
      </div>
    );
  }

  const stageIdx = Math.max(0, PIPELINE_STAGES.findIndex((s) => s.code === deal.pipelineStage));
  const nextStageObj = PIPELINE_STAGES[stageIdx + 1] || null;
  const computedContractVnd =
    (form.billingModel === 'Fixed' ? Number(form.hourlyOrFixedRate || 0) : Number(form.hourlyOrFixedRate || 0) * Number(form.estimatedHours || 0)) *
    (form.currency === 'VND' ? 1 : Number(form.fxRateToVnd || 1));
  const paidPct = deal.contractValueVnd > 0 ? Math.min(100, Math.round((deal.paidAmountVnd / deal.contractValueVnd) * 100)) : 0;

  return (
    <div data-view="finance-deal-detail">
      <div className="card" style={{ marginBottom: 14 }}>
        <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 12, flexWrap: 'wrap' }}>
          <div style={{ flex: '1 1 360px', minWidth: 0 }}>
            <button type="button" className="btn ghost xs" style={{ marginBottom: 8 }} onClick={onBack}>
              ← Quay lại Pipeline Hợp đồng 6 Chặng
            </button>
            <div className="row" style={{ gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
              <h1 className="view-title" style={{ margin: 0, fontSize: 20 }}>
                <Icon name="briefcase" size={20} />
                <span>{deal.dealCode} — {deal.projectTitle}</span>
              </h1>
              <span className="badge info">{deal.platformSource}</span>
              <span className={`badge ${PIPELINE_STAGES[stageIdx]?.tone || 'primary'}`}>{deal.pipelineStage}</span>
            </div>
            <div className="muted" style={{ marginTop: 4 }}>
              Khách hàng: <strong>{deal.clientName}</strong> · Mô hình: {deal.billingModel} ({deal.hourlyOrFixedRate} {deal.currency} × {deal.estimatedHours}h) · Invoice: {deal.invoiceNumber || 'Chưa xuất'}{deal.invoiceNumber === `INV-${deal.dealCode}` && ' (Mã nội bộ)'}
            </div>
          </div>
          <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
            {nextStageObj && (
              <button type="button" className="btn ghost sm" onClick={() => advanceStage(nextStageObj.code)}>
                <Icon name="arrowRight" size={14} />
                <span>Chuyển chặng → {nextStageObj.code}</span>
              </button>
            )}
            <button type="button" className="btn sm" disabled={saving} onClick={saveDeal}>
              <Icon name="checkCircle" size={14} />
              <span>{saving ? 'Đang lưu...' : 'Lưu hợp đồng'}</span>
            </button>
          </div>
        </div>
      </div>

      {/* 6-Stage Milestones Bar */}
      <div className="card" style={{ marginBottom: 14 }}>
        <div className="card-header">
          <h2 className="card-title"><Icon name="listChecks" size={16} /><span>Tiến độ 6 Chặng Milestone (Lead → Paid &amp; Tự động trích Quỹ Thuế 7%)</span></h2>
        </div>
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(150px, 1fr))', gap: 8 }}>
          {PIPELINE_STAGES.map((st, idx) => {
            const done = idx < stageIdx;
            const current = idx === stageIdx;
            return (
              <button
                key={st.code}
                type="button"
                onClick={() => advanceStage(st.code)}
                style={{
                  textAlign: 'left',
                  padding: '10px 12px',
                  borderRadius: 10,
                  cursor: 'pointer',
                  border: current ? '2px solid var(--brand)' : done ? '1px solid var(--ok-border)' : '1px solid var(--border)',
                  background: current ? 'var(--brand-soft)' : done ? 'var(--ok-bg)' : '#fff'
                }}
              >
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
                  <span className={`badge ${done ? 'success' : st.tone}`}>{idx + 1}. {st.code}</span>
                  {done && <strong style={{ color: 'var(--ok)' }}>✓</strong>}
                </div>
                <div style={{ fontSize: 12, fontWeight: 600 }}>{st.label}</div>
                <div className="muted mono" style={{ fontSize: 11 }}>Tiến độ {st.pct}%</div>
              </button>
            );
          })}
        </div>
      </div>

      <div className="kpi-grid">
        <KpiCard label="Giá trị Hợp đồng (VND)" value={fmtMoney(deal.contractValueVnd)} sub={`${deal.hourlyOrFixedRate} ${deal.currency} · FX ${Number(deal.fxRateToVnd || 1).toLocaleString('vi-VN')}`} delta={deal.billingModel} iconName="briefcase" tone="brand" />
        <KpiCard label="Đã xuất Invoice" value={fmtMoney(deal.invoicedAmountVnd)} sub={`Số HĐ: ${deal.invoiceNumber || 'Chưa phát hành'}${deal.invoiceNumber === `INV-${deal.dealCode}` ? ' (Mã nội bộ)' : ''}`} delta="Invoiced" iconName="stickyNote" tone="info" />
        <KpiCard label="Đã thực thu (Paid)" value={fmtMoney(deal.paidAmountVnd)} sub={`Hoàn tất ${paidPct}% giá trị hợp đồng`} delta={`${paidPct}%`} iconName="wallet" tone="ok" />
        <KpiCard label="Quỹ dự phòng Thuế 7%" value={fmtMoney(deal.taxReserve7PctVnd)} sub="5% GTGT + 2% TNCN / NĐ 141-2026" delta="Tax 7%" iconName="calculator" tone="warn" />
      </div>

      <div className="dash-grid-2">
        {/* Contract Details Form */}
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title"><Icon name="edit" size={16} /><span>Chi tiết Hợp đồng &amp; Định giá FX</span></h2>
            <span className="badge primary mono">Dự tính: {fmtMoney(computedContractVnd)}</span>
          </div>
          <div className="form-grid">
            <div><label>Mã hợp đồng</label><input value={form.dealCode} onChange={(e) => setForm({ ...form, dealCode: e.target.value })} /></div>
            <div><label>Nguồn nền tảng</label><input value={form.platformSource} onChange={(e) => setForm({ ...form, platformSource: e.target.value })} /></div>
            <div style={{ gridColumn: '1 / -1' }}><label>Tên dự án / Hợp đồng</label><input value={form.projectTitle} onChange={(e) => setForm({ ...form, projectTitle: e.target.value })} /></div>
            <div><label>Khách hàng</label><input value={form.clientName} onChange={(e) => setForm({ ...form, clientName: e.target.value })} /></div>
            <div>
              <label>Mô hình tính phí</label>
              <select value={form.billingModel} onChange={(e) => setForm({ ...form, billingModel: e.target.value })}>
                <option value="Hourly">Hourly (Theo giờ)</option>
                <option value="Fixed">Fixed (Trọn gói)</option>
                <option value="Retainer">Retainer (Theo tháng)</option>
              </select>
            </div>
            <div>
              <label>Tiền tệ</label>
              <select value={form.currency} onChange={(e) => setForm({ ...form, currency: e.target.value, fxRateToVnd: e.target.value === 'VND' ? 1 : form.fxRateToVnd })}>
                <option value="USD">USD</option>
                <option value="VND">VND</option>
                <option value="EUR">EUR</option>
                <option value="SGD">SGD</option>
              </select>
            </div>
            <div><label>Đơn giá ({form.currency})</label><input type="number" value={form.hourlyOrFixedRate} onChange={(e) => setForm({ ...form, hourlyOrFixedRate: e.target.value })} /></div>
            <div><label>Số giờ ước tính</label><input type="number" value={form.estimatedHours} onChange={(e) => setForm({ ...form, estimatedHours: e.target.value })} /></div>
            <div><label>Tỷ giá FX → VND</label><input type="number" value={form.fxRateToVnd} onChange={(e) => setForm({ ...form, fxRateToVnd: e.target.value })} /></div>
            <div><label>Đã xuất Invoice (VND)</label><input type="number" value={form.invoicedAmountVnd} onChange={(e) => setForm({ ...form, invoicedAmountVnd: e.target.value })} /></div>
            <div><label>Đã thực thu (VND)</label><input type="number" value={form.paidAmountVnd} onChange={(e) => setForm({ ...form, paidAmountVnd: e.target.value })} /></div>
            <div><label>Số Invoice</label><input value={form.invoiceNumber} onChange={(e) => setForm({ ...form, invoiceNumber: e.target.value })} placeholder="INV-2026-001" /></div>
            <div style={{ gridColumn: '1 / -1' }}><label>Ghi chú hợp đồng &amp; điều khoản bàn giao</label><textarea rows={3} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} /></div>
          </div>
          <div style={{ marginTop: 12 }}>
            <button type="button" className="btn sm" disabled={saving} onClick={saveDeal}>{saving ? 'Đang lưu...' : 'Lưu cập nhật Hợp đồng'}</button>
          </div>
        </div>

        {/* Cashflow & Tax Reserve Panel */}
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title"><Icon name="wallet" size={16} /><span>Đối soát Cashflow &amp; Quỹ Thuế 7% ({cashflows.length} bút toán)</span></h2>
          </div>

          {biReport && (
            <div style={{ background: '#f8fafc', border: '1px solid var(--border)', borderRadius: 10, padding: 10, marginBottom: 12 }}>
              <div className="row" style={{ justifyContent: 'space-between', fontSize: 12 }}>
                <span>Ngưỡng doanh thu HKD 1 tỷ (NĐ 141/2026)</span>
                <strong className="mono">{biReport.taxThreshold1BnPct}% ({fmtMoney(biReport.ytdGrossRevenueVnd)})</strong>
              </div>
              <div style={{ height: 8, background: '#e2e8f0', borderRadius: 99, overflow: 'hidden', marginTop: 6 }}>
                <div style={{ width: `${Math.min(100, biReport.taxThreshold1BnPct || 0)}%`, height: '100%', background: (biReport.taxThreshold1BnPct || 0) >= 85 ? '#d97706' : '#0f766e' }} />
              </div>
            </div>
          )}

          <div style={{ background: 'var(--brand-soft)', border: '1px solid var(--brand-border)', borderRadius: 10, padding: 12, marginBottom: 12 }}>
            <div style={{ fontWeight: 700, marginBottom: 8 }}>Ghi nhận nhanh Thu tiền / Trích Quỹ Thuế vào Cashflow</div>
            <div className="form-grid">
              <div>
                <label>Loại bút toán</label>
                <select value={quickCf.entryType} onChange={(e) => setQuickCf({ ...quickCf, entryType: e.target.value })}>
                  <option value="Income">Income (Thực thu hợp đồng)</option>
                  <option value="TaxReserve">TaxReserve (Trích quỹ thuế 7%)</option>
                </select>
              </div>
              <div><label>Số tiền (VND)</label><input type="number" value={quickCf.originalAmount} onChange={(e) => setQuickCf({ ...quickCf, originalAmount: e.target.value })} /></div>
              <div style={{ gridColumn: '1 / -1' }}><label>Nội dung bút toán</label><input value={quickCf.title} onChange={(e) => setQuickCf({ ...quickCf, title: e.target.value })} /></div>
            </div>
            <div style={{ marginTop: 10 }}>
              <button type="button" className="btn sm" onClick={recordCashflowEntry}>Ghi sổ Cashflow</button>
            </div>
          </div>

          <div className="table-wrap">
            <table data-no-row-detail="true">
              <thead><tr><th>Ngày</th><th>Mã GD</th><th>Nội dung</th><th>Loại</th><th className="right">Số tiền (VND)</th></tr></thead>
              <tbody>
                {cashflows.map((c) => (
                  <tr key={c.id}>
                    <td className="mono">{fmtDate(c.occurredDate)}</td>
                    <td className="mono"><strong>{c.entryCode}</strong></td>
                    <td>{c.title}</td>
                    <td><span className={`badge ${c.entryType === 'Income' ? 'success' : c.entryType === 'TaxReserve' ? 'warning' : 'danger'}`}>{c.entryType}</span></td>
                    <td className="right mono" style={{ fontWeight: 700 }}>{fmtMoney(c.amountVnd)}</td>
                  </tr>
                ))}
                {cashflows.length === 0 && <tr><td colSpan={5} className="muted" style={{ textAlign: 'center', padding: 14 }}>Chưa có bút toán Cashflow liên kết với {deal.dealCode}.</td></tr>}
              </tbody>
            </table>
          </div>
        </div>
      </div>
    </div>
  );
}
