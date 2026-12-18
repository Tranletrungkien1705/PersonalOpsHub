import React, { useState } from 'react';
import KpiCard from '../components/KpiCard';
import Icon from '../components/Icons';
import { ChannelRevenueChart, JobWorkflowSparkBars } from '../components/MiniCharts';
import SubscribePulseModal from '../components/bi/SubscribePulseModal';
import DrilldownDrawer from '../components/bi/DrilldownDrawer';
import ShareSnapshotModal from '../components/bi/ShareSnapshotModal';
import CrossFilterBreadcrumb from '../components/bi/CrossFilterBreadcrumb';
import SaveViewPopover from '../components/bi/SaveViewPopover';
import { api, fmtDate, fmtMoney } from '../api/client';
import { VinaWorkflowMap, useVinaPageExport } from '../vinacore-ui';
import { formatJsonPretty, normalizeStepResult, parseJsonArraySafe } from '../utils/safety';

export default function DashboardPage({ subView, data, onRefresh, onNavigate, notify }) {
  const [busyKey, setBusyKey] = useState('');
  const [consoleOutput, setConsoleOutput] = useState(null);
  const [runHistory, setRunHistory] = useState([]);
  const [pulseModalOpen, setPulseModalOpen] = useState(false);
  const [snapshotModalOpen, setSnapshotModalOpen] = useState(false);
  const [drilldownState, setDrilldownState] = useState({ open: false, metric: 'revenue', dimension: 'channel', value: '' });
  const [crossFilter, setCrossFilter] = useState(null);

  useVinaPageExport(() => {
    const today = new Date().toISOString().slice(0, 10).replace(/-/g, '');
    const kpiSnapshot = data?.kpis || {};
    if (subView === 'launchpad') {
      const launchRows = [
        ...(data?.jobsQuickList || []).map((j) => ['Job Tự động', j.code || j.id, j.name, j.scheduleCron || '—', j.isEnabled ? 'Đang bật' : 'Tạm tắt']),
        ...(data?.workflowsQuickList || []).map((w) => ['Workflow TMĐT', w.code || w.id, w.name, w.channel || 'Đa kênh', w.isEnabled ? 'Đang bật' : 'Tạm tắt'])
      ];
      const payload = {
        title: 'Chạy nhanh 1 chạm (Operations Launchpad)',
        subtitle: `Jobs: ${(data?.jobsQuickList || []).length} · Workflows: ${(data?.workflowsQuickList || []).length}`,
        columns: ['Phân loại', 'Mã', 'Tên tác vụ / Pipeline', 'Lịch / Kênh', 'Trạng thái'],
        rows: launchRows
      };
      return {
        title: payload.title,
        onExportExcel: data && !data.warmingUp ? () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_Launchpad_${today}.xlsx` }) : null,
        onExportPdf: data && !data.warmingUp ? () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_Launchpad_${today}.pdf` }) : null
      };
    }
    const chRows = (data?.channelStats || []).map((c) => ['Kênh TMĐT', c.channel, c.ordersCount ?? 0, c.revenue ?? 0, c.netProfit ?? 0]);
    const kpiRows = [
      ['KPI', 'Tổng doanh thu TMĐT', kpiSnapshot.totalRevenue ?? 0, kpiSnapshot.totalNetProfit ?? 0, `Biên TB ${kpiSnapshot.avgMargin ?? 0}%`],
      ['KPI', 'Job tự động bật', `${kpiSnapshot.activeJobs ?? 0}/${kpiSnapshot.totalJobs ?? 0}`, kpiSnapshot.totalJobRuns ?? 0, 'Scheduler Live'],
      ['KPI', 'Cơ hội Part-time', kpiSnapshot.totalLeads ?? 0, kpiSnapshot.highMatchLeads ?? 0, 'Radar Remote']
    ];
    const payload = {
      title: 'Bảng điều khiển Tổng quan PersonalOps Hub',
      subtitle: `Doanh thu TMĐT: ${fmtMoney(kpiSnapshot.totalRevenue)} · Lãi ròng: ${fmtMoney(kpiSnapshot.totalNetProfit)} · Jobs: ${kpiSnapshot.activeJobs ?? 0}/${kpiSnapshot.totalJobs ?? 0}`,
      columns: ['Nhóm chỉ số', 'Chỉ tiêu / Kênh', 'Giá trị / Đơn', 'Lãi ròng / Lượt', 'Ghi chú / Biên'],
      rows: [...kpiRows, ...chRows]
    };
    return {
      title: payload.title,
      onExportExcel: data && !data.warmingUp ? () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_TongQuan_${today}.xlsx` }) : null,
      onExportPdf: data && !data.warmingUp ? () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_TongQuan_${today}.pdf` }) : null
    };
  }, [subView, data]);

  if (!data || data.warmingUp) {
    return (
      <div className="card">
        <div className="row">
          <Icon name="refresh" size={16} />
          <span>
            {data?.warmingUp
              ? 'Cơ sở dữ liệu đang khởi động (DB Warmup), hệ thống tự đồng bộ ngay khi sẵn sàng...'
              : 'Đang tải dữ liệu Trung tâm Điều hành...'}
          </span>
        </div>
      </div>
    );
  }

  const {
    kpis = {},
    channelStats = [],
    recentJobLogs = [],
    recentWorkflowLogs = [],
    topLeads = [],
    macroSnapshots = [],
    pinnedNotes = [],
    jobsQuickList = [],
    workflowsQuickList = []
  } = data;

  function recordConsoleRun(entry) {
    setConsoleOutput(entry);
    setRunHistory((prev) => [entry, ...prev].slice(0, 6));
  }

  async function quickRunJob(job) {
    setBusyKey(`job-${job.id}`);
    const t0 = performance.now();
    try {
      const res = await api.runJob(job.id);
      const log = res?.log || {};
      const latency = log.durationMs ?? Math.round(performance.now() - t0);
      const entry = {
        kind: 'Job Tự động',
        name: job.name,
        status: log.status || 'Success',
        durationMs: latency,
        timestamp: log.startedAt || new Date().toISOString(),
        summary: log.summary || 'Hoàn tất thực thi',
        steps: [],
        payload: formatJsonPretty(log.detailJson || res)
      };
      recordConsoleRun(entry);
      notify(`Đã chạy "${job.name}": ${entry.summary}`, entry.status === 'Failed' ? 'err' : 'ok');
      await onRefresh();
    } catch (err) {
      recordConsoleRun({
        kind: 'Job Tự động',
        name: job.name,
        status: 'Failed',
        durationMs: Math.round(performance.now() - t0),
        timestamp: new Date().toISOString(),
        summary: err.message,
        steps: [],
        payload: JSON.stringify({ error: err.message }, null, 2)
      });
      notify(err.message, 'err');
    } finally {
      setBusyKey('');
    }
  }

  async function quickRunWorkflow(wf) {
    setBusyKey(`wf-${wf.id}`);
    const t0 = performance.now();
    try {
      const res = await api.executeWorkflow(wf.id);
      const log = res?.log || {};
      const stepResults = parseJsonArraySafe(log.stepResultsJson).map(normalizeStepResult);
      const latency = log.durationMs ?? Math.round(performance.now() - t0);
      const entry = {
        kind: 'Workflow TMĐT',
        name: wf.name,
        status: log.status || 'Success',
        durationMs: latency,
        timestamp: log.startedAt || new Date().toISOString(),
        summary: log.summary || 'Hoàn tất pipeline',
        steps: stepResults,
        payload: formatJsonPretty(log.stepResultsJson || res)
      };
      recordConsoleRun(entry);
      notify(`Workflow "${wf.name}": ${entry.summary}`, entry.status === 'Failed' ? 'err' : 'ok');
      await onRefresh();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setBusyKey('');
    }
  }

  async function quickScanLeads() {
    setBusyKey('scan-leads');
    const t0 = performance.now();
    try {
      const res = await api.scanLeads('.NET,C#,React,Fullstack,Remote,Part-time');
      const latency = Math.round(performance.now() - t0);
      const summary = `Quét xong ${res.totalScanned} tin (${res.sourceSummary}), lưu mới ${res.addedCount} cơ hội.`;
      recordConsoleRun({
        kind: 'Radar Việc làm',
        name: 'Quét việc Part-time / Remote trực tiếp',
        status: 'Success',
        durationMs: latency,
        timestamp: new Date().toISOString(),
        summary,
        steps: [],
        payload: JSON.stringify(res, null, 2)
      });
      notify(summary, 'ok');
      await onRefresh();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setBusyKey('');
    }
  }

  if (subView === 'launchpad') {
    const activeJobs = jobsQuickList.filter((j) => j.isEnabled);
    const activeWorkflows = workflowsQuickList.filter((w) => w.isEnabled);

    return (
      <div data-view="launchpad">
        <div className="view-header">
          <div>
            <h1 className="view-title">
              <Icon name="zap" size={20} />
              <span>Chạy nhanh 1 chạm (Operations Launchpad)</span>
            </h1>
            <p className="view-subtitle">
              Kích hoạt tức thời các Job tự động và Pipeline Workflow TMĐT — theo dõi độ trễ và kết quả trực tiếp bên phải.
            </p>
          </div>
          <div className="row">
            <button
              type="button"
              className="btn"
              disabled={busyKey === 'scan-leads'}
              onClick={quickScanLeads}
            >
              <Icon name="target" size={15} />
              <span>{busyKey === 'scan-leads' ? 'Đang quét Radar...' : 'Quét việc Part-time ngay'}</span>
            </button>
            <button type="button" className="btn ghost" onClick={() => onNavigate('jobs', 'logs')}>
              <Icon name="history" size={15} />
              <span>Lịch sử Job</span>
            </button>
          </div>
        </div>

        <div className="launchpad-grid">
          <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="clock" size={16} />
                  <span>Job Cá nhân đang kích hoạt ({activeJobs.length})</span>
                </h2>
                <button type="button" className="btn ghost xs" onClick={() => onNavigate('jobs', 'scheduler')}>
                  Quản lý Job
                </button>
              </div>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                {activeJobs.map((j) => (
                  <div key={j.id} className="launch-item">
                    <div style={{ minWidth: 0, flex: 1 }}>
                      <div style={{ fontWeight: 700, fontSize: 13 }}>{j.name}</div>
                      <div className="muted" style={{ fontSize: 11.5 }}>
                        <span className="mono">{j.code}</span> · {j.scheduleCron} · {j.totalRuns} lượt · Gần nhất: {fmtDate(j.lastRunAt)}
                      </div>
                    </div>
                    <button
                      type="button"
                      className="btn sm"
                      disabled={busyKey === `job-${j.id}`}
                      onClick={() => quickRunJob(j)}
                    >
                      <Icon name="play" size={13} />
                      <span>{busyKey === `job-${j.id}` ? 'Đang chạy...' : 'Chạy ngay'}</span>
                    </button>
                  </div>
                ))}
              </div>
            </div>

            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="gitBranch" size={16} />
                  <span>Workflow TMĐT đang kích hoạt ({activeWorkflows.length})</span>
                </h2>
                <button type="button" className="btn ghost xs" onClick={() => onNavigate('workflows', 'studio')}>
                  Mở Studio
                </button>
              </div>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                {activeWorkflows.map((wf) => (
                  <div key={wf.id} className="launch-item">
                    <div style={{ minWidth: 0, flex: 1 }}>
                      <div style={{ fontWeight: 700, fontSize: 13 }}>{wf.name}</div>
                      <div className="muted" style={{ fontSize: 11.5 }}>
                        {wf.channel} · {wf.triggerName} · {wf.totalRuns} lần chạy
                      </div>
                    </div>
                    <button
                      type="button"
                      className="btn ghost sm"
                      disabled={busyKey === `wf-${wf.id}`}
                      onClick={() => quickRunWorkflow(wf)}
                    >
                      <Icon name="play" size={13} />
                      <span>{busyKey === `wf-${wf.id}` ? 'Đang chạy...' : 'Chạy ngay'}</span>
                    </button>
                  </div>
                ))}
              </div>
            </div>
          </div>

          <div className="console-card" aria-live="polite">
            <div className="console-head">
              <div className="row" style={{ gap: 8 }}>
                <Icon name="terminal" size={16} />
                <strong style={{ fontSize: 13.5, color: '#f8fafc' }}>Live Execution Output Console</strong>
              </div>
              {consoleOutput ? (
                <span className={`badge ${consoleOutput.status === 'Failed' ? 'danger' : 'success'}`}>
                  {consoleOutput.status} · {consoleOutput.durationMs} ms
                </span>
              ) : (
                <span className="badge secondary">Sẵn sàng nhận lệnh</span>
              )}
            </div>

            <div className="console-body">
              {!consoleOutput ? (
                <div style={{ color: '#94a3b8', lineHeight: 1.6 }}>
                  <div style={{ fontWeight: 600, color: '#e2e8f0', marginBottom: 4 }}>
                    Chưa có tác vụ nào được kích hoạt trong phiên này.
                  </div>
                  Nhấn nút <strong>Chạy ngay</strong> bên trái để thực thi Job hoặc Workflow và xem kết quả step trace, thời gian xử lý (ms) cùng payload phản hồi tại đây.
                </div>
              ) : (
                <>
                  <div style={{ borderBottom: '1px solid #1e293b', paddingBottom: 10 }}>
                    <div style={{ fontSize: 11, color: '#5eead4', fontWeight: 700, textTransform: 'uppercase' }}>
                      {consoleOutput.kind} · {fmtDate(consoleOutput.timestamp)}
                    </div>
                    <div style={{ fontSize: 14.5, fontWeight: 700, color: '#fff', marginTop: 2 }}>
                      {consoleOutput.name}
                    </div>
                    <div style={{ color: '#cbd5e1', marginTop: 4 }}>{consoleOutput.summary}</div>
                  </div>

                  {consoleOutput.steps?.length > 0 && (
                    <div>
                      <div style={{ fontSize: 11, fontWeight: 700, color: '#94a3b8', textTransform: 'uppercase', marginBottom: 6 }}>
                        Trace từng bước ({consoleOutput.steps.length} bước)
                      </div>
                      <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                        {consoleOutput.steps.map((st, idx) => (
                          <div
                            key={`${st.order}-${idx}`}
                            style={{
                              padding: '8px 10px',
                              borderRadius: 8,
                              background: '#020617',
                              border: '1px solid #1e293b'
                            }}
                          >
                            <div className="row" style={{ justifyContent: 'space-between' }}>
                              <strong style={{ color: '#f8fafc', fontSize: 12.2 }}>
                                #{st.order} {st.title}
                              </strong>
                              <span className="badge success">{st.status}</span>
                            </div>
                            {st.output && (
                              <div style={{ color: '#94a3b8', fontSize: 11.5, marginTop: 3 }}>{st.output}</div>
                            )}
                          </div>
                        ))}
                      </div>
                    </div>
                  )}

                  <div>
                    <div style={{ fontSize: 11, fontWeight: 700, color: '#94a3b8', textTransform: 'uppercase', marginBottom: 6 }}>
                      Raw Execution Payload
                    </div>
                    <pre className="console-pre">{consoleOutput.payload}</pre>
                  </div>
                </>
              )}

              {runHistory.length > 1 && (
                <div style={{ borderTop: '1px solid #1e293b', paddingTop: 10 }}>
                  <div style={{ fontSize: 11, fontWeight: 700, color: '#94a3b8', textTransform: 'uppercase', marginBottom: 6 }}>
                    Lượt chạy trong phiên ({runHistory.length})
                  </div>
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 5 }}>
                    {runHistory.map((item, i) => (
                      <button
                        key={`${item.name}-${i}`}
                        type="button"
                        onClick={() => setConsoleOutput(item)}
                        style={{
                          textAlign: 'left',
                          background: '#0b1120',
                          border: '1px solid #1e293b',
                          borderRadius: 7,
                          padding: '6px 9px',
                          color: '#cbd5e1',
                          cursor: 'pointer',
                          display: 'flex',
                          justifyContent: 'space-between',
                          fontSize: 11.5
                        }}
                      >
                        <span>{item.name}</span>
                        <span className="mono">{item.durationMs} ms</span>
                      </button>
                    ))}
                  </div>
                </div>
              )}
            </div>
          </div>
        </div>
      </div>
    );
  }

  const adminSteps = [
    {
      id: 'po-b1-compare',
      stepNo: 1,
      phase: 'input',
      title: 'So sánh Giá vốn 1688/Taobao vs Sàn VN',
      subtitle: 'Đối chiếu đa nguồn giá xưởng 1688, TikTok Shop & Tổng kho VN',
      role: 'Sourcing',
      count: kpis.suppliersCount || 117,
      countLabel: 'NCC',
      status: 'ok',
      action: () => onNavigate('sourcing', 'suppliers')
    },
    {
      id: 'po-b2-red-ocean',
      stepNo: 2,
      phase: 'approve',
      title: 'Lọc Bẫy Đại Dương Đỏ & Chọn NCC',
      subtitle: 'Loại bỏ bẫy giá vốn & chốt NCC biên ròng >= 15%',
      role: 'Quản lý',
      countLabel: 'Chọn NCC',
      status: 'ok',
      _defaultRoute: '/sourcing/arbitrage',
      passLabel: 'Đặt hàng & Nhập kho TQ–VN',
      passRoute: '/sourcing/pnl-ledger',
      failLabel: 'Quay lại So sánh 1688',
      failRoute: '/sourcing/suppliers',
      action: () => onNavigate('sourcing', 'arbitrage')
    },
    {
      id: 'po-b3-inbound',
      stepNo: 3,
      phase: 'process',
      title: 'Đặt hàng, Vận chuyển TQ–VN & Nhập kho',
      subtitle: 'Quản lý lô vận chuyển TQ–VN, C/O & nhập kho tồn thực',
      role: 'Kho vận',
      count: kpis.lowStockCount ?? 0,
      countLabel: 'tồn thấp',
      status: Number(kpis.lowStockCount || 0) > 0 ? 'warn' : 'ok',
      _defaultRoute: '/sourcing/pnl-ledger',
      passLabel: 'Vận hành Bán hàng & COD',
      passRoute: '/workflows/orders',
      failLabel: 'Cảnh báo Tồn kho & Rủi ro',
      failRoute: '/finance/alert-rules',
      action: () => onNavigate('sourcing', 'pnl-ledger')
    },
    {
      id: 'po-b4-cod',
      stepNo: 4,
      phase: 'process',
      title: 'Vận hành Bán hàng & Theo dõi Đơn COD',
      subtitle: 'Xử lý đơn hàng đa kênh & kiểm soát đơn hoàn COD',
      role: 'Bán hàng',
      count: kpis.pendingOrders ?? 0,
      countLabel: 'đơn chờ',
      status: Number(kpis.pendingOrders || 0) > 0 ? 'warn' : 'ok',
      _defaultRoute: '/workflows/orders',
      passLabel: 'Hóa đơn TT78/Hilo & Thuế',
      passRoute: '/sourcing/pnl-ledger',
      failLabel: 'Kiểm soát Lãi SKU & Hoàn COD',
      failRoute: '/workflows/sku-profit',
      action: () => onNavigate('workflows', 'orders')
    },
    {
      id: 'po-b5-tt78',
      stepNo: 5,
      phase: 'finance',
      title: 'Hóa đơn TT78/Hilo & Thuế 2026',
      subtitle: 'Xuất XML TT78 2.1.0, chữ ký XAdES-BES & tính thuế HKD/DN 2026',
      role: 'Kế toán',
      countLabel: 'TT78/Hilo',
      status: 'ok',
      _defaultRoute: '/sourcing/pnl-ledger',
      passLabel: 'Đối soát 6 Hũ Dòng tiền',
      passRoute: '/finance/cashflow-bi',
      failLabel: 'Nhật ký Luồng & Xử lý lỗi',
      failRoute: '/workflows/wf-logs',
      action: () => onNavigate('sourcing', 'pnl-ledger')
    },
    {
      id: 'po-b6-sixjars',
      stepNo: 6,
      phase: 'finance',
      title: 'Đối soát 6 Hũ Dòng tiền & P&L',
      subtitle: 'Theo dõi thu chi 6 Hũ, Runway & dòng tiền ròng đa nguồn',
      role: 'Tài chính',
      count: kpis.cashflowCount ?? 0,
      countLabel: 'bút toán',
      status: 'ok',
      action: () => onNavigate('finance', 'cashflow-bi')
    },
    {
      id: 'po-b7-risk',
      stepNo: 7,
      phase: 'done',
      title: 'Báo cáo Biên ròng & Quản trị Rủi ro',
      subtitle: 'Tổng hợp biên ròng, cảnh báo SLA & xuất báo cáo điều hành',
      role: 'Chủ shop',
      count: `${kpis.avgMargin ?? 0}%`,
      countLabel: 'biên TB',
      status: 'ok',
      action: () => onNavigate('workflows', 'sku-profit')
    }
  ];

  return (
    <div data-view="overview">
      <VinaWorkflowMap
        title="Luồng Sourcing 1688, Vận hành & Dòng tiền 6 Hũ (7 Bước)"
        subtitle="Từ So sánh Giá vốn → Lọc Bẫy Đỏ → Nhập kho TQ–VN → Đơn COD → Hóa đơn TT78/Hilo → Đối soát 6 Hũ → Báo cáo Biên ròng."
        steps={adminSteps}
        activeStepId="po-b7-risk"
        onSelectStep={(step) => {
          if (step?.route && step.route !== step._defaultRoute) {
            const [tab, sub] = String(step.route).replace(/^\//, '').split('/');
            if (tab) {
              onNavigate(tab, sub);
              return;
            }
          }
          step?.action?.();
        }}
      />

      <div className="view-header">
        <div>
          <h1 className="view-title">
            <Icon name="dashboard" size={20} />
            <span>Bảng điều khiển Tổng quan (Command Overview)</span>
          </h1>
          <p className="view-subtitle">
            Theo dõi toàn cảnh KPI tự động hóa, doanh thu &amp; lãi ròng TMĐT, cảnh báo tồn kho và cơ hội việc làm.
          </p>
        </div>
          <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
          <SaveViewPopover
            screenKey="dashboard-overview"
            currentFilters={{ crossFilter }}
            onApplyView={(f) => setCrossFilter(f?.crossFilter || null)}
            notify={notify}
          />
          <button type="button" className="btn ghost" onClick={() => setPulseModalOpen(true)}>
            <Icon name="mail" size={15} />
            <span>Đăng ký Pulse</span>
          </button>
          <button type="button" className="btn ghost" onClick={() => setSnapshotModalOpen(true)}>
            <Icon name="lock" size={15} />
            <span>Chia sẻ Snapshot</span>
          </button>
          <button type="button" className="btn ghost" onClick={() => onNavigate('finance', 'cashflow-bi')}>
            <Icon name="wallet" size={15} />
            <span>Cashflow &amp; Runway</span>
          </button>
          <button type="button" className="btn" onClick={() => onNavigate('dashboard', 'launchpad')}>
            <Icon name="zap" size={15} />
            <span>Mở Chạy nhanh 1 chạm</span>
          </button>
          <button type="button" className="btn ghost" onClick={() => onNavigate('workflows', 'studio')}>
            <Icon name="gitBranch" size={15} />
            <span>Studio Workflow</span>
          </button>
        </div>
      </div>

      <CrossFilterBreadcrumb
        crossFilter={crossFilter}
        onClear={() => setCrossFilter(null)}
        onOpenDrilldown={(cf) => setDrilldownState({ open: true, metric: cf.metric, dimension: cf.dimension, value: cf.value })}
      />

      <div className="kpi-grid">
        <KpiCard
          label="Job tự động đang bật"
          value={`${kpis.activeJobs ?? 0}/${kpis.totalJobs ?? 0}`}
          sub={`Tổng ${kpis.totalJobRuns ?? 0} lượt thực thi`}
          delta="Scheduler Live"
          iconName="zap"
          tone="brand"
        />
        <KpiCard
          label="Cơ hội Part-time phù hợp"
          value={kpis.totalLeads ?? 0}
          sub={`${kpis.highMatchLeads ?? 0} tin khớp >= 85%`}
          delta="Radar Remote"
          iconName="target"
          tone="info"
        />
        <KpiCard
          label="Doanh thu TMĐT hợp lệ"
          value={fmtMoney(kpis.totalRevenue)}
          sub={`Lãi ròng: ${fmtMoney(kpis.totalNetProfit)}`}
          delta={`Biên TB ${kpis.avgMargin ?? 0}%`}
          iconName="wallet"
          tone="ok"
        />
        <KpiCard
          label="Workflow & Tồn kho"
          value={`${kpis.activeWorkflows ?? 0} luồng`}
          sub={`${kpis.pendingOrders ?? 0} đơn chờ · ${kpis.lowStockCount ?? 0} SKU tồn thấp`}
          delta={`${kpis.totalWorkflowRuns ?? 0} lần chạy`}
          iconName="gitBranch"
          tone={kpis.lowStockCount > 0 ? 'warn' : 'brand'}
        />
      </div>

      <div className="dash-grid-2">
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">
              <Icon name="barChart" size={16} />
              <span>Doanh thu &amp; Lãi ròng theo kênh TMĐT</span>
            </h2>
            <button type="button" className="btn ghost xs" onClick={() => onNavigate('workflows', 'sku-profit')}>
              Xem SKU &amp; Lãi ròng
            </button>
          </div>
          <ChannelRevenueChart
            channelStats={channelStats}
            activeChannel={crossFilter?.dimension === 'channel' ? crossFilter.value : ''}
            onSelectChannel={(ch) => setDrilldownState({ open: true, metric: 'revenue', dimension: 'channel', value: ch })}
          />
          <div style={{ marginTop: 14, paddingTop: 12, borderTop: '1px solid #f1f5f9' }}>
            <JobWorkflowSparkBars
              jobs={jobsQuickList}
              workflows={workflowsQuickList}
              onSelectBar={({ kind, item }) => setDrilldownState({
                open: true,
                metric: 'jobRuns',
                dimension: 'jobStatus',
                value: kind === 'job' ? item.name : ''
              })}
            />
          </div>
        </div>

        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">
              <Icon name="alertTriangle" size={16} />
              <span>Cảnh báo Vận hành &amp; Trạng thái Live</span>
            </h2>
            <button type="button" className="btn ghost xs" onClick={() => onNavigate('workflows', 'orders')}>
              Xử lý đơn
            </button>
          </div>

          <div style={{ display: 'flex', flexDirection: 'column', gap: 9 }}>
            <div className="launch-item" style={{ background: kpis.lowStockCount > 0 ? 'var(--warn-bg)' : 'var(--ok-bg)', borderColor: kpis.lowStockCount > 0 ? 'var(--warn-border)' : 'var(--ok-border)' }}>
              <div>
                <div style={{ fontWeight: 700, fontSize: 13 }}>
                  {kpis.lowStockCount > 0 ? `${kpis.lowStockCount} SKU dưới ngưỡng tồn an toàn` : 'Tồn kho SKU đang ở mức an toàn'}
                </div>
                <div className="muted" style={{ fontSize: 11.8 }}>
                  {kpis.pendingOrders ?? 0} đơn hàng đang chờ xử lý / đóng gói đa kênh
                </div>
              </div>
              <button type="button" className="btn ghost xs" onClick={() => onNavigate('workflows', 'sku-profit')}>
                Kiểm tra SKU
              </button>
            </div>

            {recentJobLogs.slice(0, 2).map((log) => (
              <div key={`jlog-${log.id}`} className="launch-item">
                <div style={{ minWidth: 0, flex: 1 }}>
                  <div className="row" style={{ gap: 6 }}>
                    <span className={`badge ${log.status === 'Success' ? 'success' : log.status === 'Warning' ? 'warning' : 'danger'}`}>
                      {log.status}
                    </span>
                    <strong style={{ fontSize: 12.6 }}>{log.jobName}</strong>
                  </div>
                  <div className="muted" style={{ fontSize: 11.5, marginTop: 3 }}>{log.summary}</div>
                </div>
                <span className="mono muted" style={{ fontSize: 11 }}>{fmtDate(log.startedAt)}</span>
              </div>
            ))}

            {recentWorkflowLogs.slice(0, 2).map((wlog) => (
              <div key={`wlog-${wlog.id}`} className="launch-item">
                <div style={{ minWidth: 0, flex: 1 }}>
                  <div className="row" style={{ gap: 6 }}>
                    <span className="badge primary">{wlog.stepsSucceeded}/{wlog.stepsTotal} bước</span>
                    <strong style={{ fontSize: 12.6 }}>{wlog.workflowName}</strong>
                  </div>
                  <div className="muted" style={{ fontSize: 11.5, marginTop: 3 }}>{wlog.summary}</div>
                </div>
                <span className="mono muted" style={{ fontSize: 11 }}>{fmtDate(wlog.startedAt)}</span>
              </div>
            ))}
          </div>
        </div>
      </div>

      <div className="dash-grid-3" style={{ marginBottom: 0 }}>
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">
              <Icon name="briefcase" size={16} />
              <span>Top Việc Part-time / Remote</span>
            </h2>
            <button type="button" className="btn ghost xs" onClick={() => onNavigate('parttime-email', 'job-radar')}>
              Mở Radar
            </button>
          </div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            {topLeads.map((l) => (
              <div key={l.id} style={{ padding: '9px 11px', borderRadius: 9, border: '1px solid var(--border)', background: 'var(--surface-subtle)' }}>
                <div className="row" style={{ justifyContent: 'space-between', flexWrap: 'nowrap' }}>
                  <strong style={{ fontSize: 12.6 }}>{l.title}</strong>
                  <span className="badge success">{l.matchScore}%</span>
                </div>
                <div className="muted" style={{ fontSize: 11.5, marginTop: 3 }}>
                  {l.company} · {l.salaryRate}
                </div>
              </div>
            ))}
          </div>
        </div>

        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">
              <Icon name="globe" size={16} />
              <span>Nhịp đập Kinh tế Vĩ mô</span>
            </h2>
            <button type="button" className="btn ghost xs" onClick={() => onNavigate('jobs', 'macro')}>
              Chi tiết
            </button>
          </div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            {macroSnapshots.map((m) => (
              <div key={m.id} style={{ padding: '9px 11px', borderRadius: 9, border: '1px solid var(--border)', background: 'var(--surface-subtle)' }}>
                <div className="row" style={{ justifyContent: 'space-between' }}>
                  <span style={{ fontWeight: 700, fontSize: 12.5 }}>{m.countryCode} · {m.indicatorCode}</span>
                  <span className="badge info mono">{m.value} {m.unit}</span>
                </div>
                <div className="muted" style={{ fontSize: 11.5, marginTop: 3 }}>{m.summary}</div>
              </div>
            ))}
          </div>
        </div>

        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">
              <Icon name="pin" size={16} />
              <span>Ghi chú &amp; Checklist ghim</span>
            </h2>
            <button type="button" className="btn ghost xs" onClick={() => onNavigate('utilities', 'notes')}>
              Quản lý
            </button>
          </div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            {pinnedNotes.map((n) => (
              <div key={n.id} style={{ padding: '9px 11px', borderRadius: 9, border: '1px solid var(--brand-border)', background: 'var(--brand-soft)' }}>
                <div className="row" style={{ justifyContent: 'space-between' }}>
                  <strong style={{ fontSize: 12.5, color: 'var(--brand)' }}>{n.title}</strong>
                  <span className="badge secondary">{n.category}</span>
                </div>
                <div style={{ fontSize: 11.8, color: 'var(--text-secondary)', marginTop: 4, whiteSpace: 'pre-line' }}>
                  {n.content.length > 130 ? `${n.content.slice(0, 130)}...` : n.content}
                </div>
              </div>
            ))}
          </div>
        </div>
      </div>

      <SubscribePulseModal
        open={pulseModalOpen}
        onClose={() => setPulseModalOpen(false)}
        defaultScope="ExecutiveOverview"
        notify={notify}
        onSaved={() => onRefresh?.()}
      />

      <ShareSnapshotModal
        open={snapshotModalOpen}
        onClose={() => setSnapshotModalOpen(false)}
        defaultTitle="Ảnh chụp Tổng quan PersonalOps Hub"
        scope="dashboard"
        filters={{ subView, crossFilter }}
        payload={{ kpis, channelStats }}
        notify={notify}
      />

      <DrilldownDrawer
        open={drilldownState.open}
        onClose={() => setDrilldownState((s) => ({ ...s, open: false }))}
        metric={drilldownState.metric}
        dimension={drilldownState.dimension}
        value={drilldownState.value}
        onSelectCrossFilter={(cf) => setCrossFilter(cf)}
        notify={notify}
      />
    </div>
  );
}
