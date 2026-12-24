import React, { useEffect, useState } from 'react';
import Icon from '../components/Icons';
import SubscribePulseModal from '../components/bi/SubscribePulseModal';
import DrilldownDrawer from '../components/bi/DrilldownDrawer';
import ShareSnapshotModal from '../components/bi/ShareSnapshotModal';
import { api, fmtDate, fmtMoney } from '../api/client';
import { VinaScene } from '../scene/VinaScene.jsx';
import './dashboard.css';
import { useVinaPageExport } from '../vinacore-ui';
import { formatJsonPretty, normalizeStepResult, parseJsonArraySafe } from '../utils/safety';

const num = (v) => Number(v || 0).toLocaleString('vi-VN');
const short = (v) => (v / 1e6).toLocaleString('vi-VN', { maximumFractionDigits: 1 });

export default function DashboardPage({ subView, data, failed, onRefresh, onNavigate, notify }) {
  const [busyKey, setBusyKey] = useState('');
  const [consoleOutput, setConsoleOutput] = useState(null);
  const [runHistory, setRunHistory] = useState([]);
  const [pulseModalOpen, setPulseModalOpen] = useState(false);
  const [snapshotModalOpen, setSnapshotModalOpen] = useState(false);
  const [drilldownState, setDrilldownState] = useState({ open: false, metric: 'revenue', dimension: 'channel', value: '' });
  const [cash, setCash] = useState(null);
  const [cashFailed, setCashFailed] = useState(false);
  const loadCash = () => { setCashFailed(false); api.getCashflowBiReport().then(setCash).catch(() => setCashFailed(true)); };
  useEffect(() => { if (subView !== 'launchpad') loadCash(); }, [subView]);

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
    const chRows = (data?.channelStats || []).map((c) => ['Kênh TMĐT', c.channel, c.orders ?? 0, c.revenue ?? 0, c.netProfit ?? 0]);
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
      <div className="nd nd-wait">
        {failed && !data ? <p role="alert">Không tải được số liệu. <button type="button" className="nd-link" onClick={onRefresh}>Thử lại</button></p>
          : <div className="nd-skel" role="status" aria-label={data?.warmingUp ? 'Cơ sở dữ liệu đang khởi động' : 'Đang tải'} />}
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

  const failedJobs = recentJobLogs.filter((l) => l.status === 'Failed').length;
  const todos = [
    { n: kpis.pendingOrders, text: 'đơn hàng chờ đóng gói', go: ['workflows', 'orders'] },
    { n: kpis.lowStockCount, text: 'mặt hàng sắp hết', go: ['workflows', 'sku-profit'] },
    { n: kpis.overdueDeals, text: 'hợp đồng quá hạn', go: ['finance', 'contract-pipeline'], late: true },
    { n: failedJobs, text: 'tác vụ tự động bị lỗi', go: ['jobs', 'logs'], late: true },
    { n: kpis.highMatchLeads, text: 'việc làm thêm hợp với bạn', go: ['parttime-email', 'job-radar'] }
  ].filter((t) => t.n > 0);
  const today = todos.reduce((n, t) => n + t.n, 0);
  const things = [
    { label: 'Đơn chờ xử lý', note: `${num(kpis.pendingOrders)} đơn`, value: kpis.pendingOrders, go: ['workflows', 'orders'] },
    { label: 'Hàng sắp hết', note: `${num(kpis.lowStockCount)} mặt hàng`, value: kpis.lowStockCount, go: ['workflows', 'sku-profit'] },
    { label: 'Việc làm thêm', note: `${num(kpis.highMatchLeads)} tin hợp với bạn`, value: kpis.highMatchLeads, go: ['parttime-email', 'job-radar'] },
    { label: 'Ghi chú', note: `${num(pinnedNotes.length)} ghi chú gần đây`, value: pinnedNotes.length, go: ['utilities', 'notes'] },
    { label: 'Tác vụ hẹn giờ', note: `${num(kpis.activeJobs)}/${num(kpis.totalJobs)} đang bật${failedJobs ? `, ${failedJobs} lỗi` : ''}`, value: kpis.activeJobs, bad: failedJobs, go: ['jobs', 'scheduler'] },
    { label: 'Quy trình tự chạy', note: `${num(kpis.activeWorkflows)} quy trình, ${num(kpis.totalWorkflowRuns)} lượt`, value: kpis.activeWorkflows, share: workflowsQuickList.length ? kpis.activeWorkflows / workflowsQuickList.length : 0, go: ['workflows', 'studio'] },
    { label: 'Lãi ròng', note: fmtMoney(kpis.totalNetProfit), value: kpis.totalNetProfit, share: kpis.totalRevenue ? (kpis.totalNetProfit / kpis.totalRevenue) * 2.5 : 0, go: ['finance', 'cashflow-bi'] }
  ];
  const logs = [...recentJobLogs.map((l) => ({ id: `j${l.id}`, name: l.jobName, at: l.startedAt, text: l.summary, bad: l.status === 'Failed' })),
    ...recentWorkflowLogs.map((l) => ({ id: `w${l.id}`, name: l.workflowName, at: l.startedAt, text: l.summary, bad: l.stepsSucceeded < l.stepsTotal }))]
    .sort((x, y) => new Date(y.at) - new Date(x.at)).slice(0, 7);
  const months = (cash?.monthlySeries || []).slice(-8);
  const peak = Math.max(1, ...months.flatMap((m) => [m.totalIncomeVnd, m.totalExpenseVnd]));
  const topChannel = Math.max(1, ...channelStats.map((c) => c.revenue));

  return (
    <div data-view="overview" className="nd" data-dash="tran-man">
      <section className="nd-room">
        <VinaScene
          className="nd-scene"
          label="Bàn làm việc ban đêm, mỗi vật trên bàn là một loại việc"
          load={() => import('../scene/desk.js')}
          data={{ rows: things }}
          items={things.map(({ label, note }) => ({ label, note }))}
          onPick={(i) => onNavigate(...things[i].go)}
        />
        <div className="nd-say">
          <h1><b>{num(today)}</b><span>việc cần làm hôm nay</span></h1>
          {todos.length === 0 ? <p>Không còn việc nào đang chờ.</p> : (
            <ul>{todos.slice(0, 4).map((t) => <li key={t.text}><button type="button" className={t.late ? 'late' : ''} onClick={() => onNavigate(...t.go)}><b>{num(t.n)}</b> {t.text}</button></li>)}</ul>
          )}
        </div>
      </section>

      <section className="nd-sheet">
        <div>
          <h2>Thu và chi theo tháng</h2>
          {cashFailed ? <p role="alert">Không tải được dòng tiền. <button type="button" className="nd-link" onClick={loadCash}>Thử lại</button></p>
            : !cash ? <div className="nd-skel" role="status" aria-label="Đang tải" />
              : months.length === 0 ? <p>Chưa có khoản thu chi nào.</p> : (
                <>
                  <ol className="nd-months">{months.map((m) => <li key={m.monthKey} title={`Thu ${fmtMoney(m.totalIncomeVnd)}, chi ${fmtMoney(m.totalExpenseVnd)}`}><b>{short(m.totalIncomeVnd)}</b><div><i style={{ height: `${(m.totalIncomeVnd / peak) * 130}px` }} /><i className="out" style={{ height: `${(m.totalExpenseVnd / peak) * 130}px` }} /></div><span>{m.monthKey.slice(5)}/{m.monthKey.slice(2, 4)}</span></li>)}</ol>
                  <p className="nd-key"><i /> Thu <i className="out" /> Chi, triệu đồng</p>
                </>
              )}
        </div>
        <div>
          <h2>Doanh thu theo kênh</h2>
          {channelStats.length === 0 ? <p>Chưa có đơn hàng nào.</p> : (
            <ul className="nd-ch">{channelStats.slice(0, 6).map((c) => <li key={c.channel}><button type="button" style={{ '--w': c.revenue / topChannel }} onClick={() => setDrilldownState({ open: true, metric: 'revenue', dimension: 'channel', value: c.channel })}><span>{c.channel}</span><b>{fmtMoney(c.revenue)}</b><i /></button></li>)}</ul>
          )}
        </div>
        <div>
          <h2>Vừa chạy xong</h2>
          {logs.length === 0 ? <p>Chưa có tác vụ nào chạy.</p> : (
            <ul className="nd-log">{logs.map((l) => <li key={l.id}><time>{fmtDate(l.at)}</time><strong className={l.bad ? 'bad' : ''}>{l.name}{l.bad ? ' (lỗi)' : ''}</strong><span>{l.text}</span></li>)}</ul>
          )}
          <button type="button" className="nd-link" onClick={() => onNavigate('dashboard', 'launchpad')}>Chạy một tác vụ</button>
        </div>
        <div>
          <h2>Việc làm thêm hợp nhất</h2>
          {topLeads.length === 0 ? <p>Chưa có tin nào.</p> : (
            <ul className="nd-leads">{topLeads.map((l) => <li key={l.id}><b>{l.matchScore}%</b><strong>{l.title}</strong><span>{[l.company, l.salaryRate].filter(Boolean).join(', ')}</span></li>)}</ul>
          )}
          <button type="button" className="nd-link" onClick={() => onNavigate('parttime-email', 'job-radar')}>Xem tất cả tin</button>
        </div>
        <div className="nd-tools">
          <button type="button" className="nd-link" onClick={() => setPulseModalOpen(true)}>Nhận bản tin định kỳ</button>
          <button type="button" className="nd-link" onClick={() => setSnapshotModalOpen(true)}>Chia sẻ ảnh chụp số liệu</button>
        </div>
      </section>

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
        filters={{ subView }}
        payload={{ kpis, channelStats }}
        notify={notify}
      />

      <DrilldownDrawer
        open={drilldownState.open}
        onClose={() => setDrilldownState((s) => ({ ...s, open: false }))}
        metric={drilldownState.metric}
        dimension={drilldownState.dimension}
        value={drilldownState.value}
        notify={notify}
      />
    </div>
  );
}
