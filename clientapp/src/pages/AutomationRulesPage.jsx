import React, { useCallback, useEffect, useMemo, useState } from 'react';
import Icon from '../components/Icons';
import KpiCard from '../components/KpiCard';
import PaginationBar from '../components/PaginationBar';
import ConditionActionBuilderDrawer from '../components/ConditionActionBuilderDrawer';
import { api, fmtDate, fmtMoney } from '../api/client';
import { VinaSavedViewsBar, useVinaPageExport } from '../vinacore-ui';

const TRIGGER_LABELS = {
  LeadIdleSla: 'Quá hạn SLA không tương tác',
  LeadCreated: 'Khi tạo / phát hiện DN B2B',
  LeadStageChanged: 'Khi chuyển giai đoạn',
  DripNoReply: 'Chuỗi Drip chưa phản hồi',
  HighValueDeal: 'Cơ hội giá trị cao',
  SlaBreach: 'Vi phạm ngưỡng SLA'
};

const DEFAULT_SAVED_VIEWS = [
  { id: 'ar-active', name: 'Đang kích hoạt', filters: { status: 'active' }, isPinned: true },
  { id: 'ar-sla', name: 'Quy tắc SLA quá hạn', filters: { trigger: 'LeadIdleSla' }, isPinned: true },
  { id: 'ar-lead', name: 'Quy tắc Lead mới', filters: { trigger: 'LeadCreated' }, isPinned: false }
];

export default function AutomationRulesPage({ notify, onAnyChange }) {
  const [subTab, setSubTab] = useState('rules'); // rules | sla | logs
  const [rules, setRules] = useState([]);
  const [slaPolicies, setSlaPolicies] = useState([]);
  const [slaBreaches, setSlaBreaches] = useState([]);
  const [logs, setLogs] = useState([]);
  const [loading, setLoading] = useState(true);

  const [filterQ, setFilterQ] = useState('');
  const [filterTrigger, setFilterTrigger] = useState('Tất cả');
  const [filterStatus, setFilterStatus] = useState('all');
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(15);

  const [builderOpen, setBuilderOpen] = useState(false);
  const [editingRule, setEditingRule] = useState(null);
  const [savingRule, setSavingRule] = useState(false);

  const [busyId, setBusyId] = useState(null);
  const [dryRunResult, setDryRunResult] = useState(null);
  const [slaBusy, setSlaBusy] = useState(false);

  const [slaModalOpen, setSlaModalOpen] = useState(false);
  const [slaForm, setSlaForm] = useState({
    policyName: '',
    thresholdHours: 24,
    escalationLevel: 1,
    escalateToRole: 'SalesLead',
    notifyChannel: 'InApp',
    targetStage: 'new'
  });

  const loadAll = useCallback(async (silent = false) => {
    if (!silent) setLoading(true);
    try {
      const [rulesRes, polRes, escRes, logsRes] = await Promise.all([
        api.automationRules.list(),
        api.automationRules.slaPolicies(),
        api.automationRules.slaEscalations(0),
        api.automationRules.logs({ limit: 80 })
      ]);
      setRules(Array.isArray(rulesRes) ? rulesRes : []);
      setSlaPolicies(Array.isArray(polRes) ? polRes : []);
      setSlaBreaches(Array.isArray(escRes?.breaches) ? escRes.breaches : []);
      setLogs(Array.isArray(logsRes) ? logsRes : []);
    } catch (err) {
      notify?.(err?.message || 'Không tải được dữ liệu Quy tắc Tự động hóa & SLA.', 'err');
    } finally {
      if (!silent) setLoading(false);
    }
  }, [notify]);

  useEffect(() => {
    loadAll();
  }, [loadAll]);

  const filteredRules = useMemo(() => {
    const q = filterQ.trim().toLowerCase();
    return rules.filter((r) => {
      if (filterTrigger !== 'Tất cả' && r.triggerEvent !== filterTrigger) return false;
      if (filterStatus === 'active' && !r.isActive) return false;
      if (filterStatus === 'inactive' && r.isActive) return false;
      if (q) {
        const hay = `${r.name} ${r.description} ${r.triggerEvent}`.toLowerCase();
        if (!hay.includes(q)) return false;
      }
      return true;
    });
  }, [rules, filterQ, filterTrigger, filterStatus]);

  const pagedRules = useMemo(() => {
    const start = (page - 1) * pageSize;
    return filteredRules.slice(start, start + pageSize);
  }, [filteredRules, page, pageSize]);

  useEffect(() => {
    setPage(1);
  }, [filterQ, filterTrigger, filterStatus]);

  const exportPayload = useMemo(() => {
    if (subTab === 'sla') {
      return {
        title: 'Chính sách Leo thang SLA B2B CRM',
        fileName: 'VinaCore_ChinhSach_SLA_Escalation',
        columns: ['ID', 'Tên chính sách', 'Ngưỡng (giờ)', 'Cấp leo thang', 'Chuyển tới vai trò', 'Kênh báo', 'Giai đoạn', 'Trạng thái'],
        rows: slaPolicies.map((p) => [
          String(p.id),
          p.policyName,
          String(p.thresholdHours),
          `Cấp ${p.escalationLevel}`,
          p.escalateToRole,
          p.notifyChannel,
          p.targetStage,
          p.isActive ? 'Đang bật' : 'Tạm tắt'
        ])
      };
    }
    if (subTab === 'logs') {
      return {
        title: 'Nhật ký Thực thi Quy tắc Tự động hóa & SLA',
        fileName: 'VinaCore_NhatKy_Automation_SLA',
        columns: ['Thời gian', 'Quy tắc', 'Sự kiện', 'Doanh nghiệp', 'Trạng thái', 'Tóm tắt'],
        rows: logs.map((l) => [
          fmtDate(l.executedAtUtc),
          l.ruleName,
          l.triggerEvent,
          l.entityLabel || '—',
          l.status,
          l.summary
        ])
      };
    }
    return {
      title: 'Danh sách Quy tắc Tự động hóa CRM & SLA',
      fileName: 'VinaCore_QuyTac_Automation_SLA',
      columns: ['Ưu tiên', 'Tên quy tắc', 'Sự kiện', 'Điều kiện', 'Hành động', 'Lượt chạy', 'Trạng thái'],
      rows: filteredRules.map((r) => [
        String(r.priority),
        r.name,
        TRIGGER_LABELS[r.triggerEvent] || r.triggerEvent,
        (r.conditions || []).map((c) => `${c.field} ${c.op} ${c.value}`).join(' & '),
        (r.actions || []).map((a) => `${a.type}(${a.target || a.value})`).join(' -> '),
        String(r.executionCount || 0),
        r.isActive ? 'Đang bật' : 'Tạm tắt'
      ])
    };
  }, [subTab, filteredRules, slaPolicies, logs]);

  useVinaPageExport({
    title: exportPayload.title,
    onExportExcel: () => api.export.tableXlsx({ ...exportPayload, fileName: `${exportPayload.fileName}.xlsx` }),
    onExportPdf: () => api.export.tablePdf({ ...exportPayload, fileName: `${exportPayload.fileName}.pdf` })
  });

  async function handleSaveRule(payload) {
    setSavingRule(true);
    try {
      if (payload.id) {
        await api.automationRules.update(payload.id, payload);
        notify?.(`Đã cập nhật quy tắc "${payload.name}".`, 'ok');
      } else {
        await api.automationRules.create(payload);
        notify?.(`Đã tạo quy tắc tự động "${payload.name}".`, 'ok');
      }
      setBuilderOpen(false);
      setEditingRule(null);
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Lưu quy tắc tự động hóa thất bại.', 'err');
    } finally {
      setSavingRule(false);
    }
  }

  async function handleToggleRule(rule) {
    setBusyId(rule.id);
    try {
      const updated = await api.automationRules.toggle(rule.id);
      setRules((prev) => prev.map((r) => (r.id === rule.id ? updated : r)));
      notify?.(updated.isActive ? `Đã bật "${rule.name}".` : `Đã tạm tắt "${rule.name}".`, 'ok');
    } catch (err) {
      notify?.(err?.message || 'Không thể đổi trạng thái quy tắc.', 'err');
    } finally {
      setBusyId(null);
    }
  }

  async function handleDryRun(rule) {
    setBusyId(rule.id);
    try {
      const res = await api.automationRules.dryRun(rule.id);
      setDryRunResult(res);
      notify?.(res.message || 'Đã chạy mô phỏng Dry-Run.', 'ok');
    } catch (err) {
      notify?.(err?.message || 'Chạy thử Dry-Run thất bại.', 'err');
    } finally {
      setBusyId(null);
    }
  }

  async function handleRunNow(rule) {
    setBusyId(rule.id);
    try {
      const res = await api.automationRules.runNow(rule.id);
      notify?.(res.message || `Đã chạy quy tắc "${rule.name}".`, 'ok');
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Thực thi quy tắc thất bại.', 'err');
    } finally {
      setBusyId(null);
    }
  }

  async function handleDeleteRule(rule) {
    if (!window.confirm(`Xóa quy tắc "${rule.name}"?`)) return;
    try {
      await api.automationRules.remove(rule.id);
      setRules((prev) => prev.filter((r) => r.id !== rule.id));
      notify?.(`Đã xóa quy tắc "${rule.name}".`, 'ok');
    } catch (err) {
      notify?.(err?.message || 'Xóa quy tắc thất bại.', 'err');
    }
  }

  async function handleTriggerSlaCheck(policyId = 0) {
    setSlaBusy(true);
    try {
      const res = await api.automationRules.triggerSlaEscalation(policyId, { evaluateNow: true });
      notify?.(res.message || 'Đã kiểm tra vi phạm SLA.', 'ok');
      await loadAll(true);
    } catch (err) {
      notify?.(err?.message || 'Kiểm tra leo thang SLA thất bại.', 'err');
    } finally {
      setSlaBusy(false);
    }
  }

  async function handleCreateSlaPolicy(e) {
    e.preventDefault();
    if (!slaForm.policyName.trim() || slaBusy) return;
    setSlaBusy(true);
    try {
      const res = await api.automationRules.triggerSlaEscalation(0, {
        ...slaForm,
        thresholdHours: Number(slaForm.thresholdHours || 24),
        escalationLevel: Number(slaForm.escalationLevel || 1),
        evaluateNow: true
      });
      setSlaModalOpen(false);
      setSlaForm({
        policyName: '',
        thresholdHours: 24,
        escalationLevel: 1,
        escalateToRole: 'SalesLead',
        notifyChannel: 'InApp',
        targetStage: 'new'
      });
      notify?.(res.message || 'Đã tạo chính sách leo thang SLA.', 'ok');
      await loadAll(true);
    } catch (err) {
      notify?.(err?.message || 'Tạo chính sách SLA thất bại.', 'err');
    } finally {
      setSlaBusy(false);
    }
  }

  const activeCount = rules.filter((r) => r.isActive).length;
  const totalRuns = rules.reduce((s, r) => s + Number(r.executionCount || 0), 0);

  return (
    <div className="b2b-wrap" data-testid="automation-rules-page">
      <div className="view-header">
        <div>
          <h1 className="view-title">
            <Icon name="zap" size={20} />
            <span>Quy tắc Tự động hóa CRM &amp; Leo thang SLA</span>
          </h1>
          <p className="view-subtitle">
            Thiết lập điều kiện IF/THEN, kiểm thử Dry-Run an toàn trước khi kích hoạt và giám sát cảnh báo vi phạm SLA B2B theo thời gian thực.
          </p>
        </div>
        <div className="row" style={{ gap: 8 }}>
          <button
            type="button"
            className="btn ghost sm"
            disabled={slaBusy}
            onClick={() => handleTriggerSlaCheck(0)}
            data-testid="sla-check-now-btn"
          >
            <Icon name="alertTriangle" size={14} />
            <span>{slaBusy ? 'Đang quét SLA...' : 'Quét SLA ngay'}</span>
          </button>
          <button
            type="button"
            className="btn sm"
            onClick={() => { setEditingRule(null); setBuilderOpen(true); }}
            data-testid="new-automation-rule-btn"
          >
            <Icon name="plus" size={14} />
            <span>Tạo quy tắc mới</span>
          </button>
        </div>
      </div>

      <div className="kpi-grid">
        <KpiCard label="Tổng quy tắc tự động" value={`${rules.length}`} sub={`Đang bật: ${activeCount} quy tắc`} iconName="zap" tone="brand" />
        <KpiCard label="Tổng lượt thực thi" value={`${totalRuns}`} sub="Đã ghi nhận Automation Log" iconName="checkCircle" tone="ok" />
        <KpiCard label="Chính sách leo thang SLA" value={`${slaPolicies.length}`} sub={`Đang vi phạm hiện tại: ${slaBreaches.length}`} iconName="alertTriangle" tone="warn" />
        <KpiCard label="Nhật ký vận hành SLA" value={`${logs.length}`} sub="Gần nhất từ Background Worker" iconName="history" tone="info" />
      </div>

      <div className="b2b-tabs-bar" role="tablist">
        <button
          type="button"
          role="tab"
          aria-selected={subTab === 'rules'}
          className={`b2b-tab-btn${subTab === 'rules' ? ' active' : ''}`}
          onClick={() => setSubTab('rules')}
        >
          <Icon name="zap" size={14} />
          <span>Quy tắc Tự động hóa ({rules.length})</span>
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={subTab === 'sla'}
          className={`b2b-tab-btn${subTab === 'sla' ? ' active' : ''}`}
          onClick={() => setSubTab('sla')}
        >
          <Icon name="alertTriangle" size={14} />
          <span>Chính sách Leo thang SLA ({slaPolicies.length})</span>
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={subTab === 'logs'}
          className={`b2b-tab-btn${subTab === 'logs' ? ' active' : ''}`}
          onClick={() => setSubTab('logs')}
        >
          <Icon name="history" size={14} />
          <span>Nhật ký Thực thi ({logs.length})</span>
        </button>
      </div>

      {subTab === 'rules' && (
        <div className="card">
          <div style={{ marginBottom: 10 }}>
            <VinaSavedViewsBar
              appCode="PersonalOpsHub"
              screenKey="automation-rules"
              defaultViews={DEFAULT_SAVED_VIEWS}
              currentFilters={{
                trigger: filterTrigger === 'Tất cả' ? '' : filterTrigger,
                status: filterStatus === 'all' ? '' : filterStatus
              }}
              onApplyView={(f) => {
                setFilterTrigger(f?.trigger || 'Tất cả');
                setFilterStatus(f?.status || 'all');
              }}
              onResetFilters={() => {
                setFilterQ('');
                setFilterTrigger('Tất cả');
                setFilterStatus('all');
              }}
            />
          </div>

          <div className="filter-bar">
            <div className="f-item" style={{ flex: 2 }}>
              <label htmlFor="auto-filter-q">Tìm tên quy tắc hoặc mô tả</label>
              <input
                id="auto-filter-q"
                type="text"
                value={filterQ}
                onChange={(e) => setFilterQ(e.target.value)}
                placeholder="Gõ tên quy tắc, SLA, MiniCSKH..."
              />
            </div>
            <div className="f-item">
              <label htmlFor="auto-filter-trigger">Sự kiện kích hoạt</label>
              <select id="auto-filter-trigger" value={filterTrigger} onChange={(e) => setFilterTrigger(e.target.value)}>
                <option value="Tất cả">Tất cả sự kiện</option>
                {Object.entries(TRIGGER_LABELS).map(([k, lbl]) => (
                  <option key={k} value={k}>{lbl}</option>
                ))}
              </select>
            </div>
            <div className="f-item">
              <label htmlFor="auto-filter-status">Trạng thái</label>
              <select id="auto-filter-status" value={filterStatus} onChange={(e) => setFilterStatus(e.target.value)}>
                <option value="all">Tất cả</option>
                <option value="active">Đang bật</option>
                <option value="inactive">Đang tắt</option>
              </select>
            </div>
          </div>

          {loading ? (
            <div className="muted">Đang tải danh sách quy tắc...</div>
          ) : (
            <>
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th className="center">Ưu tiên</th>
                      <th>Quy tắc &amp; Mô tả</th>
                      <th>Sự kiện Trigger</th>
                      <th>Điều kiện IF</th>
                      <th>Hành động THEN</th>
                      <th className="center">Lượt chạy</th>
                      <th className="center">Trạng thái</th>
                      <th className="right">Thao tác</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedRules.map((r) => (
                      <tr key={r.id} data-testid={`automation-rule-row-${r.id}`}>
                        <td className="center mono"><strong>P{r.priority}</strong></td>
                        <td>
                          <div style={{ fontWeight: 700 }}>{r.name}</div>
                          {r.description && <div className="muted" style={{ fontSize: 11.5 }}>{r.description}</div>}
                        </td>
                        <td>
                          <span className="badge info">{TRIGGER_LABELS[r.triggerEvent] || r.triggerEvent}</span>
                        </td>
                        <td>
                          <div className="b2b-gap-list">
                            {(r.conditions || []).map((c, idx) => (
                              <span key={idx} className="pill" style={{ fontSize: 11 }}>
                                {c.field} {c.op} <strong>{c.value}</strong>
                              </span>
                            ))}
                          </div>
                        </td>
                        <td>
                          <div className="b2b-gap-list">
                            {(r.actions || []).map((a, idx) => (
                              <span key={idx} className="b2b-app-chip" style={{ fontSize: 11 }}>
                                {a.type}: {a.target || a.value}
                              </span>
                            ))}
                          </div>
                        </td>
                        <td className="center tnum">
                          <strong>{r.executionCount || 0}</strong>
                          <div className="muted" style={{ fontSize: 10.5 }}>{r.lastRunUtc ? fmtDate(r.lastRunUtc) : 'Chưa chạy'}</div>
                        </td>
                        <td className="center">
                          <button
                            type="button"
                            className={`badge ${r.isActive ? 'success' : 'secondary'}`}
                            style={{ cursor: 'pointer', border: 'none' }}
                            disabled={busyId === r.id}
                            onClick={() => handleToggleRule(r)}
                            title="Bấm để bật / tắt quy tắc"
                          >
                            {r.isActive ? 'Đang bật' : 'Tạm tắt'}
                          </button>
                        </td>
                        <td className="right">
                          <div className="row" style={{ justifyContent: 'flex-end', gap: 4, flexWrap: 'wrap' }}>
                            <button
                              type="button"
                              className="btn ghost xs"
                              disabled={busyId === r.id}
                              onClick={() => handleDryRun(r)}
                              data-testid={`automation-dry-run-btn-${r.id}`}
                              title="Chạy mô phỏng không ghi thay đổi DB"
                            >
                              <Icon name="play" size={13} />
                              <span>Dry-Run</span>
                            </button>
                            <button
                              type="button"
                              className="btn xs"
                              disabled={busyId === r.id}
                              onClick={() => handleRunNow(r)}
                              title="Thực thi quy tắc ngay"
                            >
                              <span>Chạy thật</span>
                            </button>
                            <button
                              type="button"
                              className="btn ghost xs"
                              onClick={() => { setEditingRule(r); setBuilderOpen(true); }}
                              title="Sửa điều kiện & hành động"
                            >
                              <Icon name="edit" size={13} />
                            </button>
                            <button
                              type="button"
                              className="btn danger-ghost xs"
                              onClick={() => handleDeleteRule(r)}
                              title="Xóa quy tắc"
                            >
                              <Icon name="trash" size={13} />
                            </button>
                          </div>
                        </td>
                      </tr>
                    ))}
                    {pagedRules.length === 0 && (
                      <tr>
                        <td colSpan={8} className="center muted" style={{ padding: 20 }}>
                          Không có quy tắc nào khớp bộ lọc.
                        </td>
                      </tr>
                    )}
                  </tbody>
                </table>
              </div>

              <PaginationBar
                page={page}
                pageSize={pageSize}
                totalItems={filteredRules.length}
                onPageChange={setPage}
                onPageSizeChange={(sz) => { setPageSize(sz); setPage(1); }}
                itemLabel="quy tắc"
              />
            </>
          )}
        </div>
      )}

      {subTab === 'sla' && (
        <>
          <div className="card">
            <div className="card-header">
              <h2 className="card-title">
                <Icon name="alertTriangle" size={16} />
                <span>Chính sách Leo thang Vi phạm SLA theo Chặng</span>
              </h2>
              <button type="button" className="btn sm" onClick={() => setSlaModalOpen(true)}>
                <Icon name="plus" size={14} />
                <span>Thêm chính sách SLA</span>
              </button>
            </div>

            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Tên chính sách SLA</th>
                    <th>Giai đoạn áp dụng</th>
                    <th className="center">Ngưỡng SLA</th>
                    <th className="center">Cấp leo thang</th>
                    <th>Chuyển tới vai trò</th>
                    <th>Kênh thông báo</th>
                    <th className="right">Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {slaPolicies.map((p) => (
                    <tr key={p.id}>
                      <td style={{ fontWeight: 700 }}>{p.policyName}</td>
                      <td><span className="pill">{p.targetStage}</span></td>
                      <td className="center tnum"><strong>{p.thresholdHours} giờ</strong></td>
                      <td className="center"><span className="badge warning">Cấp {p.escalationLevel}</span></td>
                      <td><strong>{p.escalateToRole}</strong></td>
                      <td>{p.notifyChannel}</td>
                      <td className="right">
                        <button
                          type="button"
                          className="btn ghost xs"
                          disabled={slaBusy}
                          onClick={() => handleTriggerSlaCheck(p.id)}
                        >
                          <Icon name="zap" size={13} />
                          <span>Kiểm tra &amp; Leo thang</span>
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>

          <div className="card">
            <div className="card-header">
              <h2 className="card-title">
                <Icon name="clock" size={16} />
                <span>Hồ sơ Doanh nghiệp B2B đang vượt ngưỡng SLA ({slaBreaches.length})</span>
              </h2>
            </div>
            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Doanh nghiệp</th>
                    <th>Hạng / Giai đoạn</th>
                    <th className="center">Đã chờ</th>
                    <th className="center">Ngưỡng SLA</th>
                    <th>Chính sách &amp; Cấp leo thang</th>
                  </tr>
                </thead>
                <tbody>
                  {slaBreaches.slice(0, 20).map((b, idx) => (
                    <tr key={`${b.policyId}-${b.leadId}-${idx}`}>
                      <td style={{ fontWeight: 700 }}>{b.companyName}</td>
                      <td>{b.tier} · <span className="pill">{b.stage}</span></td>
                      <td className="center tnum"><span className="badge danger">{b.idleHours}h</span></td>
                      <td className="center tnum">{b.thresholdHours}h</td>
                      <td>{b.policyName} → <strong>Cấp {b.escalationLevel} ({b.escalateToRole})</strong></td>
                    </tr>
                  ))}
                  {slaBreaches.length === 0 && (
                    <tr>
                      <td colSpan={5} className="center muted" style={{ padding: 18 }}>
                        Hiện chưa có hồ sơ nào vượt ngưỡng SLA.
                      </td>
                    </tr>
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </>
      )}

      {subTab === 'logs' && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">
              <Icon name="history" size={16} />
              <span>Nhật ký Thực thi Quy tắc &amp; Cảnh báo SLA</span>
            </h2>
          </div>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Thời gian</th>
                  <th>Quy tắc / Chính sách</th>
                  <th>Sự kiện</th>
                  <th>Doanh nghiệp</th>
                  <th>Trạng thái</th>
                  <th>Tóm tắt hành động</th>
                </tr>
              </thead>
              <tbody>
                {logs.map((l) => (
                  <tr key={l.id}>
                    <td className="mono" style={{ fontSize: 11.5 }}>{fmtDate(l.executedAtUtc)}</td>
                    <td style={{ fontWeight: 700 }}>{l.ruleName}</td>
                    <td><span className="pill">{l.triggerEvent}</span></td>
                    <td>{l.entityLabel || '—'}</td>
                    <td>
                      <span className={`badge ${l.status === 'Escalated' ? 'warning' : 'success'}`}>
                        {l.status}
                      </span>
                    </td>
                    <td style={{ fontSize: 12 }}>{l.summary}</td>
                  </tr>
                ))}
                {logs.length === 0 && (
                  <tr>
                    <td colSpan={6} className="center muted" style={{ padding: 18 }}>
                      Chưa có nhật ký thực thi nào. Hãy bấm Dry-Run hoặc Quét SLA ngay.
                    </td>
                  </tr>
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}

      <ConditionActionBuilderDrawer
        open={builderOpen}
        rule={editingRule}
        saving={savingRule}
        onClose={() => { setBuilderOpen(false); setEditingRule(null); }}
        onSave={handleSaveRule}
      />

      {/* Dry-Run Preview Modal */}
      {dryRunResult && (
        <div className="vc-modal-backdrop" role="presentation" onClick={() => setDryRunResult(null)}>
          <div
            className="vc-modal b2b-pitch-modal"
            role="dialog"
            aria-modal="true"
            aria-label="Kết quả mô phỏng Dry-Run"
            data-testid="automation-dry-run-modal"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
              <div>
                <h3 style={{ margin: 0, fontSize: 16, fontWeight: 800 }}>
                  Mô phỏng Dry-Run · {dryRunResult.ruleName}
                </h3>
                <div className="muted" style={{ fontSize: 12 }}>
                  Khớp {dryRunResult.matchedCount} / {dryRunResult.totalEvaluated} doanh nghiệp (Không thay đổi dữ liệu thật)
                </div>
              </div>
              <button type="button" className="btn gray xs" onClick={() => setDryRunResult(null)}>
                <Icon name="x" size={14} />
              </button>
            </div>

            <div className="b2b-nd13-box" style={{ marginBottom: 10 }}>
              <strong>Hành động dự kiến:</strong> {(dryRunResult.plannedActions || []).join(' · ') || 'Không có'}
            </div>

            <div className="table-wrap" style={{ maxHeight: 300, overflowY: 'auto' }}>
              <table>
                <thead>
                  <tr>
                    <th>Doanh nghiệp</th>
                    <th>Hạng / Giai đoạn</th>
                    <th className="center">Điểm AI</th>
                    <th className="center">Chờ</th>
                    <th className="right">Giá trị dự kiến</th>
                  </tr>
                </thead>
                <tbody>
                  {(dryRunResult.matchedLeads || []).map((m) => (
                    <tr key={m.leadId}>
                      <td style={{ fontWeight: 700 }}>{m.companyName}</td>
                      <td>{m.tier} · {m.stage}</td>
                      <td className="center tnum">{m.aiScore}</td>
                      <td className="center tnum">{m.idleHours}h</td>
                      <td className="right tnum">{fmtMoney(m.estimatedDealVnd)}</td>
                    </tr>
                  ))}
                  {(dryRunResult.matchedLeads || []).length === 0 && (
                    <tr>
                      <td colSpan={5} className="center muted" style={{ padding: 16 }}>
                        Không có doanh nghiệp nào khớp điều kiện ở thời điểm hiện tại.
                      </td>
                    </tr>
                  )}
                </tbody>
              </table>
            </div>

            <div className="row" style={{ justifyContent: 'flex-end', marginTop: 12 }}>
              <button type="button" className="btn sm" onClick={() => setDryRunResult(null)}>
                Đóng kết quả Dry-Run
              </button>
            </div>
          </div>
        </div>
      )}

      {/* Create SLA Escalation Policy Modal */}
      {slaModalOpen && (
        <div className="vc-modal-backdrop" role="presentation" onClick={() => setSlaModalOpen(false)}>
          <div
            className="vc-modal"
            role="dialog"
            aria-modal="true"
            aria-label="Thêm chính sách leo thang SLA"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
              <h3 style={{ margin: 0, fontSize: 16, fontWeight: 800 }}>Thêm Chính sách Leo thang SLA</h3>
              <button type="button" className="btn gray xs" onClick={() => setSlaModalOpen(false)}>
                <Icon name="x" size={14} />
              </button>
            </div>
            <form onSubmit={handleCreateSlaPolicy} style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
              <div>
                <label htmlFor="sla-pol-name">Tên chính sách *</label>
                <input
                  id="sla-pol-name"
                  type="text"
                  required
                  value={slaForm.policyName}
                  onChange={(e) => setSlaForm((p) => ({ ...p, policyName: e.target.value }))}
                  placeholder="VD: Leo thang Lead mới quá 12 giờ"
                />
              </div>
              <div className="angle-grid-2">
                <div>
                  <label htmlFor="sla-pol-hours">Ngưỡng thời gian (giờ)</label>
                  <input
                    id="sla-pol-hours"
                    type="number"
                    min={1}
                    max={8760}
                    value={slaForm.thresholdHours}
                    onChange={(e) => setSlaForm((p) => ({ ...p, thresholdHours: Number(e.target.value || 24) }))}
                  />
                </div>
                <div>
                  <label htmlFor="sla-pol-level">Cấp leo thang (1-5)</label>
                  <input
                    id="sla-pol-level"
                    type="number"
                    min={1}
                    max={5}
                    value={slaForm.escalationLevel}
                    onChange={(e) => setSlaForm((p) => ({ ...p, escalationLevel: Number(e.target.value || 1) }))}
                  />
                </div>
                <div>
                  <label htmlFor="sla-pol-role">Chuyển tới vai trò</label>
                  <input
                    id="sla-pol-role"
                    type="text"
                    value={slaForm.escalateToRole}
                    onChange={(e) => setSlaForm((p) => ({ ...p, escalateToRole: e.target.value }))}
                  />
                </div>
                <div>
                  <label htmlFor="sla-pol-stage">Giai đoạn theo dõi</label>
                  <select
                    id="sla-pol-stage"
                    value={slaForm.targetStage}
                    onChange={(e) => setSlaForm((p) => ({ ...p, targetStage: e.target.value }))}
                  >
                    <option value="new">Mới quét (new)</option>
                    <option value="contacted">Đã tiếp cận (contacted)</option>
                    <option value="consulting">Đang demo (consulting)</option>
                    <option value="quoted">Gửi báo giá (quoted)</option>
                    <option value="all">Tất cả giai đoạn</option>
                  </select>
                </div>
              </div>
              <div className="row" style={{ justifyContent: 'flex-end', gap: 8, marginTop: 6 }}>
                <button type="button" className="btn gray sm" onClick={() => setSlaModalOpen(false)}>Hủy</button>
                <button type="submit" className="btn sm" disabled={slaBusy}>
                  <Icon name="checkCircle" size={14} />
                  <span>{slaBusy ? 'Đang lưu...' : 'Lưu & Kiểm tra SLA'}</span>
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
