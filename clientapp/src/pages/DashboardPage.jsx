import React, { useState } from 'react';
import KpiCard from '../components/KpiCard';
import { ChannelRevenueChart, JobWorkflowSparkBars } from '../components/MiniCharts';
import { api, fmtDate, fmtMoney } from '../api/client';

export default function DashboardPage({ data, onRefresh, onNavigate, notify }) {
  const [busyKey, setBusyKey] = useState('');

  if (!data) {
    return <div className="card">Đang tải dữ liệu Command Dashboard...</div>;
  }

  const { kpis, channelStats, recentJobLogs, recentWorkflowLogs, topLeads, macroSnapshots, pinnedNotes, jobsQuickList, workflowsQuickList } = data;

  async function quickRunJob(job) {
    setBusyKey(`job-${job.id}`);
    try {
      const res = await api.runJob(job.id);
      notify(`Đã chạy "${job.Name || job.name}": ${res.log?.summary || 'Hoàn tất'}`, 'ok');
      await onRefresh();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setBusyKey('');
    }
  }

  async function quickRunWorkflow(wf) {
    setBusyKey(`wf-${wf.id}`);
    try {
      const res = await api.executeWorkflow(wf.id);
      notify(`Workflow "${wf.name}": ${res.log?.summary || 'Thành công'}`, 'ok');
      await onRefresh();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setBusyKey('');
    }
  }

  async function quickScanLeads() {
    setBusyKey('scan-leads');
    try {
      const res = await api.scanLeads('.NET,C#,React,Fullstack,Remote,Part-time');
      notify(`Quét xong ${res.totalScanned} tin (${res.sourceSummary}), lưu mới ${res.addedCount} cơ hội.`, 'ok');
      await onRefresh();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setBusyKey('');
    }
  }

  return (
    <div>
      {/* Hàng KPI Tổng hợp */}
      <div className="kpi-grid">
        <KpiCard
          label="Job tự động đang bật"
          value={`${kpis.activeJobs}/${kpis.totalJobs}`}
          sub={`Tổng ${kpis.totalJobRuns} lượt chạy`}
          delta="Scheduler Live"
          icon="⚡"
        />
        <KpiCard
          label="Cơ hội Part-time phù hợp"
          value={kpis.totalLeads}
          sub={`${kpis.highMatchLeads} tin khớp >= 85%`}
          delta="Radar Remote"
          icon="🎯"
        />
        <KpiCard
          label="Doanh thu TMĐT hợp lệ"
          value={fmtMoney(kpis.totalRevenue)}
          sub={`Lãi ròng: ${fmtMoney(kpis.totalNetProfit)}`}
          delta={`Biên TB ${kpis.avgMargin}%`}
          icon="💰"
        />
        <KpiCard
          label="Workflow & Vận hành"
          value={`${kpis.activeWorkflows} luồng`}
          sub={`${kpis.pendingOrders} đơn chờ xử lý · ${kpis.lowStockCount} SKU tồn thấp`}
          delta={`${kpis.totalWorkflowRuns} lần chạy`}
          icon="⚙️"
        />
      </div>

      {/* Bảng điều khiển chạy nhanh 1-click + Biểu đồ doanh thu kênh */}
      <div className="dash-grid-2">
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">⚡ Điều khiển Chạy nhanh (1-Click Operations)</h2>
            <div className="row">
              <button
                type="button"
                className="btn sm"
                disabled={busyKey === 'scan-leads'}
                onClick={quickScanLeads}
              >
                {busyKey === 'scan-leads' ? 'Đang quét...' : 'Quét việc Part-time ngay'}
              </button>
              <button type="button" className="btn ghost sm" onClick={() => onNavigate('jobs')}>
                Mở Studio Job
              </button>
            </div>
          </div>

          <div className="dash-grid-equal" style={{ marginBottom: 0 }}>
            <div>
              <div className="muted" style={{ fontWeight: 700, marginBottom: 8 }}>JOB TỰ ĐỘNG CÁ NHÂN</div>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 7 }}>
                {(jobsQuickList || []).slice(0, 4).map((j) => (
                  <div
                    key={j.id}
                    style={{
                      display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8,
                      padding: '8px 10px', borderRadius: 9, border: '1px solid var(--border)', background: 'var(--surface-subtle)'
                    }}
                  >
                    <div style={{ minWidth: 0 }}>
                      <div style={{ fontWeight: 600, fontSize: 12.6, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{j.name}</div>
                      <div className="muted" style={{ fontSize: 11 }}>{j.scheduleCron} · {j.totalRuns} lượt</div>
                    </div>
                    <button
                      type="button"
                      className="btn xs"
                      disabled={busyKey === `job-${j.id}`}
                      onClick={() => quickRunJob(j)}
                    >
                      {busyKey === `job-${j.id}` ? '...' : 'Chạy ngay'}
                    </button>
                  </div>
                ))}
              </div>
            </div>

            <div>
              <div className="muted" style={{ fontWeight: 700, marginBottom: 8 }}>WORKFLOW KINH DOANH TMĐT</div>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 7 }}>
                {(workflowsQuickList || []).slice(0, 4).map((wf) => (
                  <div
                    key={wf.id}
                    style={{
                      display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8,
                      padding: '8px 10px', borderRadius: 9, border: '1px solid var(--border)', background: 'var(--surface-subtle)'
                    }}
                  >
                    <div style={{ minWidth: 0 }}>
                      <div style={{ fontWeight: 600, fontSize: 12.6, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>{wf.name}</div>
                      <div className="muted" style={{ fontSize: 11 }}>{wf.channel} · {wf.totalRuns} lần</div>
                    </div>
                    <button
                      type="button"
                      className="btn ghost xs"
                      disabled={busyKey === `wf-${wf.id}`}
                      onClick={() => quickRunWorkflow(wf)}
                    >
                      {busyKey === `wf-${wf.id}` ? '...' : 'Chạy thử'}
                    </button>
                  </div>
                ))}
              </div>
            </div>
          </div>
        </div>

        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">📊 Doanh thu &amp; Lãi ròng theo kênh TMĐT</h2>
            <button type="button" className="btn ghost xs" onClick={() => onNavigate('workflows', 'sku-profit')}>
              Xem SKU &amp; Đơn hàng
            </button>
          </div>
          <ChannelRevenueChart channelStats={channelStats} />
          <div style={{ marginTop: 14, paddingTop: 12, borderTop: '1px solid #f1f5f9' }}>
            <JobWorkflowSparkBars jobs={jobsQuickList} workflows={workflowsQuickList} />
          </div>
        </div>
      </div>

      {/* Hàng 3 cột: Part-time Hot Leads + Kinh tế Vĩ mô + Ghi chú ghim */}
      <div className="dash-grid-3">
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">🎯 Top Việc Part-time / Remote</h2>
            <button type="button" className="btn ghost xs" onClick={() => onNavigate('parttime-email')}>Tất cả</button>
          </div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            {(topLeads || []).map((l) => (
              <div key={l.id} style={{ padding: '8px 10px', borderRadius: 8, border: '1px solid #f1f5f9', background: '#fafbfd' }}>
                <div className="row" style={{ justifyContent: 'space-between' }}>
                  <strong style={{ fontSize: 12.5 }}>{l.title}</strong>
                  <span className="badge success">{l.matchScore}%</span>
                </div>
                <div className="muted" style={{ fontSize: 11.5, marginTop: 2 }}>
                  {l.company} · {l.salaryRate} · <span className="badge primary" style={{ padding: '1px 6px' }}>{l.source}</span>
                </div>
              </div>
            ))}
          </div>
        </div>

        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">🌐 Nhịp đập Kinh tế Vĩ mô</h2>
            <button type="button" className="btn ghost xs" onClick={() => onNavigate('jobs', 'macro')}>Chi tiết</button>
          </div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            {(macroSnapshots || []).map((m) => (
              <div key={m.id} style={{ padding: '8px 10px', borderRadius: 8, border: '1px solid #f1f5f9', background: '#fafbfd' }}>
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
            <h2 className="card-title">📌 Ghi chú &amp; Checklist ghim</h2>
            <button type="button" className="btn ghost xs" onClick={() => onNavigate('utilities', 'notes')}>Quản lý</button>
          </div>
          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            {(pinnedNotes || []).map((n) => (
              <div key={n.id} style={{ padding: '9px 11px', borderRadius: 8, border: '1px solid var(--brand-border)', background: 'var(--brand-soft)' }}>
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

      {/* Nhật ký Job & Workflow gần nhất */}
      <div className="dash-grid-equal" style={{ marginBottom: 0 }}>
        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">🕒 Nhật ký Job gần đây</h2>
            <button type="button" className="btn ghost xs" onClick={() => onNavigate('jobs', 'logs')}>Xem toàn bộ</button>
          </div>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Job</th>
                  <th>Nguồn</th>
                  <th>Trạng thái</th>
                  <th className="right">Thời gian</th>
                </tr>
              </thead>
              <tbody>
                {(recentJobLogs || []).map((log) => (
                  <tr key={log.id}>
                    <td>
                      <div style={{ fontWeight: 600 }}>{log.jobName}</div>
                      <div className="muted" style={{ fontSize: 11.2 }}>{log.summary}</div>
                    </td>
                    <td><span className="badge secondary">{log.trigger}</span></td>
                    <td><span className={`badge ${log.status === 'Success' ? 'success' : log.status === 'Warning' ? 'warning' : 'danger'}`}>{log.status}</span></td>
                    <td className="right mono">{fmtDate(log.startedAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>

        <div className="card" style={{ marginBottom: 0 }}>
          <div className="card-header">
            <h2 className="card-title">🔄 Nhật ký Workflow TMĐT gần đây</h2>
            <button type="button" className="btn ghost xs" onClick={() => onNavigate('workflows', 'wf-logs')}>Xem toàn bộ</button>
          </div>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Workflow</th>
                  <th>Bước</th>
                  <th>Trạng thái</th>
                  <th className="right">Thời gian</th>
                </tr>
              </thead>
              <tbody>
                {(recentWorkflowLogs || []).map((log) => (
                  <tr key={log.id}>
                    <td>
                      <div style={{ fontWeight: 600 }}>{log.workflowName}</div>
                      <div className="muted" style={{ fontSize: 11.2 }}>{log.summary}</div>
                    </td>
                    <td className="mono">{log.stepsSucceeded}/{log.stepsTotal}</td>
                    <td><span className={`badge ${log.status === 'Success' ? 'success' : 'danger'}`}>{log.status}</span></td>
                    <td className="right mono">{fmtDate(log.startedAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      </div>
    </div>
  );
}
