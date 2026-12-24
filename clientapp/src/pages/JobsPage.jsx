import React, { useEffect, useMemo, useRef, useState } from 'react';
import Icon from '../components/Icons';
import DetailDrawer from '../components/DetailDrawer';
import PaginationBar from '../components/PaginationBar';
import DrilldownDrawer from '../components/bi/DrilldownDrawer';
import ShareSnapshotModal from '../components/bi/ShareSnapshotModal';
import CrossFilterBreadcrumb from '../components/bi/CrossFilterBreadcrumb';
import SaveViewPopover from '../components/bi/SaveViewPopover';
import { api, fmtDate } from '../api/client';
import { formatJsonPretty } from '../utils/safety';
import { useVinaPageExport } from '../vinacore-ui';

const JOB_TYPES = [
  { value: 'PartTimeJobHunter', label: 'Quét việc Part-time / Remote' },
  { value: 'CustomerEmailCampaign', label: 'Chiến dịch Email Khách hàng' },
  { value: 'MacroEconomyScan', label: 'Quét Kinh tế Vĩ mô' },
  { value: 'CustomHttpWebhook', label: 'Custom HTTP / Webhook' }
];

const LOG_STATUSES = ['Tất cả', 'Success', 'Warning', 'Failed'];

const EMPTY_JOB = {
  code: '',
  name: '',
  jobType: 'CustomHttpWebhook',
  category: 'Hạ tầng Cloud',
  scheduleCron: 'Mỗi 30 phút',
  intervalMinutes: 30,
  isEnabled: true,
  configJson: '{"url":"https://minisso-pw2f.onrender.com/portal","method":"GET"}'
};

export default function JobsPage({ subView, notify, onAnyChange }) {
  const [jobs, setJobs] = useState([]);
  const [macroJob, setMacroJob] = useState(null);
  const [logs, setLogs] = useState([]);
  const [macros, setMacros] = useState([]);
  const [q, setQ] = useState('');
  const [typeFilter, setTypeFilter] = useState('Tất cả');
  const [logStatusFilter, setLogStatusFilter] = useState('Tất cả');
  const [runningId, setRunningId] = useState(null);
  const [modalOpen, setModalOpen] = useState(false);
  const [editingId, setEditingId] = useState(null);
  const [form, setForm] = useState(EMPTY_JOB);

  const [selectedJob, setSelectedJob] = useState(null);
  const [selectedLog, setSelectedLog] = useState(null);
  const [selectedMacro, setSelectedMacro] = useState(null);

  const [jobsPage, setJobsPage] = useState(1);
  const [jobsPageSize, setJobsPageSize] = useState(15);
  const [logsPage, setLogsPage] = useState(1);
  const [logsPageSize, setLogsPageSize] = useState(15);
  const [macroPage, setMacroPage] = useState(1);
  const [macroPageSize, setMacroPageSize] = useState(15);
  const [snapshotModalOpen, setSnapshotModalOpen] = useState(false);
  const [drilldownState, setDrilldownState] = useState({ open: false, metric: 'jobRuns', dimension: 'jobStatus', value: '' });
  const [crossFilter, setCrossFilter] = useState(null);
  const modalBackdropDown = useRef(false);

  const filteredLogsPreview = useMemo(() =>
    logs.filter((l) => logStatusFilter === 'Tất cả' || l.status === logStatusFilter),
    [logs, logStatusFilter]
  );

  useVinaPageExport(() => {
    const today = new Date().toISOString().slice(0, 10).replace(/-/g, '');
    if (subView === 'logs') {
      const payload = {
        title: 'Lịch sử Thực thi Job Tự động',
        subtitle: `Tổng ${filteredLogsPreview.length} lượt thực thi (${logStatusFilter})`,
        columns: ['Mã Log', 'Tên Job', 'Trạng thái', 'Thời lượng (ms)', 'Bắt đầu', 'Tóm tắt kết quả'],
        rows: filteredLogsPreview.map((l) => [l.id, l.jobName || l.jobCode, l.status, l.durationMs ?? 0, fmtDate(l.startedAt), l.summary || ''])
      };
      return {
        title: payload.title,
        onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_NhatKyJob_${today}.xlsx` }),
        onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_NhatKyJob_${today}.pdf` })
      };
    }
    if (subView === 'macro') {
      const payload = {
        title: 'Chỉ số Kinh tế Vĩ mô (World Bank & MacroFlowAtlas)',
        subtitle: `Tổng ${macros.length} bản ghi chỉ số`,
        columns: ['Quốc gia', 'Năm', 'Chỉ báo', 'Giá trị', 'Nguồn', 'Tóm tắt'],
        rows: macros.map((m) => [m.countryCode, m.year, m.indicatorName || m.indicatorCode, m.value ?? '', m.source || 'World Bank', m.summary || ''])
      };
      return {
        title: payload.title,
        onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_KinhTeViMo_${today}.xlsx` }),
        onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_KinhTeViMo_${today}.pdf` })
      };
    }
    return {
      title: 'Lập lịch & Danh sách Job Cá nhân Tự động',
      onExportExcel: () => api.export.jobsXlsx(),
      onExportPdf: () => api.export.jobsPdf()
    };
  }, [subView, filteredLogsPreview, logStatusFilter, macros]);

  async function loadAll() {
    try {
      const [j, l, m, macroJobs] = await Promise.all([
        api.getJobs(q, typeFilter),
        api.getJobLogs(50),
        api.getMacroSnapshots(),
        api.getJobs('', 'MacroEconomyScan')
      ]);
      setJobs(j || []);
      setLogs(l || []);
      setMacros(m || []);
      setMacroJob((macroJobs || []).find((x) => x.jobType === 'MacroEconomyScan') || null);
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  useEffect(() => {
    setJobsPage(1);
    loadAll();
  }, [typeFilter]);

  useEffect(() => {
    setLogsPage(1);
  }, [logStatusFilter]);

  async function handleRun(job) {
    setRunningId(job.id);
    try {
      const res = await api.runJob(job.id);
      notify(`Job "${job.name}" (${res.log.status}): ${res.log.summary}`, res.log.status === 'Failed' ? 'err' : 'ok');
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setRunningId(null);
    }
  }

  async function handleToggle(job) {
    try {
      const updated = await api.toggleJob(job.id);
      notify(`Đã ${job.isEnabled ? 'tắt' : 'bật'} lịch chạy "${job.name}"`, 'ok');
      if (selectedJob?.id === job.id) setSelectedJob(updated);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  function openCreate() {
    setEditingId(null);
    setForm(EMPTY_JOB);
    setModalOpen(true);
  }

  function openEdit(job) {
    setEditingId(job.id);
    setForm({
      code: job.code,
      name: job.name,
      jobType: job.jobType,
      category: job.category,
      scheduleCron: job.scheduleCron,
      intervalMinutes: job.intervalMinutes,
      isEnabled: job.isEnabled,
      configJson: job.configJson
    });
    setModalOpen(true);
  }

  async function saveJob(e) {
    e.preventDefault();
    try {
      if (editingId) {
        await api.updateJob(editingId, form);
        notify('Đã cập nhật cấu hình Job.', 'ok');
      } else {
        await api.createJob(form);
        notify('Đã tạo Job tự động hóa mới.', 'ok');
      }
      setModalOpen(false);
      setSelectedJob(null);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function deleteJob(job) {
    try {
      await api.deleteJob(job.id);
      notify(`Đã xóa Job "${job.name}".`, 'ok');
      if (selectedJob?.id === job.id) setSelectedJob(null);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  const filteredLogs = useMemo(
    () => logs.filter((l) => logStatusFilter === 'Tất cả' || l.status === logStatusFilter),
    [logs, logStatusFilter]
  );

  const safeJobsPage = Math.min(jobsPage, Math.max(1, Math.ceil(jobs.length / jobsPageSize)));
  const pagedJobs = useMemo(() => {
    const start = (safeJobsPage - 1) * jobsPageSize;
    return jobs.slice(start, start + jobsPageSize);
  }, [jobs, safeJobsPage, jobsPageSize]);

  const safeLogsPage = Math.min(logsPage, Math.max(1, Math.ceil(filteredLogs.length / logsPageSize)));
  const pagedLogs = useMemo(() => {
    const start = (safeLogsPage - 1) * logsPageSize;
    return filteredLogs.slice(start, start + logsPageSize);
  }, [filteredLogs, safeLogsPage, logsPageSize]);

  const safeMacroPage = Math.min(macroPage, Math.max(1, Math.ceil(macros.length / macroPageSize)));
  const pagedMacros = useMemo(() => {
    const start = (safeMacroPage - 1) * macroPageSize;
    return macros.slice(start, start + macroPageSize);
  }, [macros, safeMacroPage, macroPageSize]);

  return (
    <div data-view={subView}>
      {subView === 'scheduler' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="clock" size={20} />
                <span>Lập lịch &amp; Danh sách Job Tự động ({jobs.length})</span>
              </h1>
              <p className="view-subtitle">
                Quản lý bộ lập lịch cá nhân (.NET BackgroundService). Nhấn vào từng dòng để xem chi tiết cấu hình JSON và thao tác nhanh.
              </p>
            </div>
            <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
              <SaveViewPopover
                screenKey="jobs-scheduler"
                currentFilters={{ q, typeFilter }}
                onApplyView={(f) => {
                  if (f?.q !== undefined) setQ(f.q);
                  if (f?.typeFilter !== undefined) setTypeFilter(f.typeFilter);
                }}
                notify={notify}
              />
              <button type="button" className="btn ghost" onClick={() => setDrilldownState({ open: true, metric: 'jobRuns', dimension: 'jobStatus', value: '' })}>
                <Icon name="barChart" size={15} />
                <span>Phân rã lượt chạy</span>
              </button>
              <button type="button" className="btn ghost" onClick={() => setSnapshotModalOpen(true)}>
                <Icon name="lock" size={15} />
                <span>Chia sẻ Snapshot</span>
              </button>
              <button type="button" className="btn" onClick={openCreate}>
                <Icon name="plus" size={15} />
                <span>Tạo Job mới</span>
              </button>
            </div>
          </div>

          <CrossFilterBreadcrumb
            crossFilter={crossFilter}
            onClear={() => {
              setCrossFilter(null);
              setLogStatusFilter('Tất cả');
            }}
            onOpenDrilldown={(cf) => setDrilldownState({ open: true, metric: cf.metric, dimension: cf.dimension, value: cf.value })}
          />

          <div className="card">
            <div className="filter-bar">
              <div className="f-item">
                <label htmlFor="job-search">Tìm theo tên / mã Job</label>
                <input
                  id="job-search"
                  value={q}
                  onChange={(e) => setQ(e.target.value)}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter') {
                      setJobsPage(1);
                      loadAll();
                    }
                  }}
                  placeholder="VD: Part-time, Webhook, Email..."
                />
              </div>
              <div className="f-item" style={{ maxWidth: 260 }}>
                <label htmlFor="job-type-filter">Loại Executor</label>
                <select id="job-type-filter" value={typeFilter} onChange={(e) => setTypeFilter(e.target.value)}>
                  <option value="Tất cả">Tất cả loại Job</option>
                  {JOB_TYPES.map((t) => <option key={t.value} value={t.value}>{t.label}</option>)}
                </select>
              </div>
              <button type="button" className="btn ghost" onClick={() => { setJobsPage(1); loadAll(); }}>
                <Icon name="search" size={14} />
                <span>Lọc</span>
              </button>
            </div>

            <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table>
                  <thead>
                    <tr>
                      <th>Mã &amp; Tên Job</th>
                      <th>Loại Executor</th>
                      <th>Lịch chạy</th>
                      <th>Lần chạy cuối</th>
                      <th>Trạng thái</th>
                      <th className="right">Thao tác</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedJobs.map((j) => (
                    <tr
                      key={j.id}
                      className="row-clickable"
                      onClick={() => setSelectedJob(j)}
                      title="Nhấn để mở Job Detail & Config Drawer"
                    >
                      <td>
                        <div style={{ fontWeight: 700 }}>{j.name}</div>
                        <div className="mono muted" style={{ fontSize: 11.2 }}>{j.code} · {j.category}</div>
                        <div className="muted" style={{ fontSize: 11.5, marginTop: 2 }}>{j.lastSummary}</div>
                      </td>
                      <td><span className="badge info">{j.jobType}</span></td>
                      <td>
                        <div>{j.scheduleCron}</div>
                        <div className="muted" style={{ fontSize: 11 }}>
                          {j.intervalMinutes > 0 ? `${j.intervalMinutes} phút/lần` : 'Thủ công'} · {j.totalRuns} lượt
                        </div>
                      </td>
                      <td className="mono">{fmtDate(j.lastRunAt)}</td>
                      <td>
                        <div className="row">
                          <span className={`badge ${j.lastStatus === 'Success' ? 'success' : j.lastStatus === 'Warning' ? 'warning' : j.lastStatus === 'Failed' ? 'danger' : 'secondary'}`}>
                            {j.lastStatus === 'Running' ? 'Đang chạy' : j.lastStatus}
                          </span>
                          <span className={`badge ${j.isEnabled ? 'primary' : 'secondary'}`}>
                            {j.isEnabled ? 'Bật' : 'Tạm dừng'}
                          </span>
                        </div>
                      </td>
                      <td className="right" onClick={(e) => e.stopPropagation()}>
                        <div className="row" style={{ justifyContent: 'flex-end' }}>
                          <button
                            type="button"
                            className="btn xs"
                            disabled={runningId === j.id}
                            onClick={() => handleRun(j)}
                          >
                            <Icon name="play" size={12} />
                            <span>{runningId === j.id ? 'Đang chạy...' : 'Chạy ngay'}</span>
                          </button>
                          <button type="button" className="btn ghost xs" onClick={() => handleToggle(j)}>
                            {j.isEnabled ? 'Tắt' : 'Bật'}
                          </button>
                          <button type="button" className="btn gray xs" onClick={() => openEdit(j)} aria-label="Sửa Job">
                            <Icon name="edit" size={13} />
                          </button>
                          <button type="button" className="btn gray xs" onClick={() => deleteJob(j)} aria-label="Xóa Job">
                            <Icon name="trash" size={13} />
                          </button>
                        </div>
                      </td>
                    </tr>
                  ))}
                  </tbody>
                </table>
              </div>
              <PaginationBar
                page={safeJobsPage}
                pageSize={jobsPageSize}
                totalItems={jobs.length}
                onPageChange={setJobsPage}
                onPageSizeChange={(next) => {
                  setJobsPageSize(next);
                  setJobsPage(1);
                }}
                itemLabel="Job"
              />
            </div>
          </div>
        </>
      )}

      {subView === 'logs' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="history" size={20} />
                <span>Lịch sử thực thi Job ({filteredLogs.length})</span>
              </h1>
              <p className="view-subtitle">
                Nhấn vào bất kỳ dòng nhật ký nào để mở Execution Payload Inspector và kiểm tra chi tiết JSON trả về.
              </p>
            </div>
            <div className="row">
              <button type="button" className="btn ghost" onClick={loadAll}>
                <Icon name="refresh" size={15} />
                <span>Làm mới nhật ký</span>
              </button>
            </div>
          </div>

          <div className="card">
            <div className="pill-tabs" role="tablist" aria-label="Lọc trạng thái nhật ký">
              {LOG_STATUSES.map((st) => (
                <button
                  key={st}
                  type="button"
                  className={`pill-tab ${logStatusFilter === st ? 'active' : ''}`}
                  onClick={() => setLogStatusFilter(st)}
                >
                  <span>{st}</span>
                  <span className="mono" style={{ opacity: 0.8 }}>
                    {st === 'Tất cả' ? logs.length : logs.filter((l) => l.status === st).length}
                  </span>
                </button>
              ))}
            </div>

            <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table>
                  <thead>
                    <tr>
                      <th>Thời điểm</th>
                      <th>Tên Job</th>
                      <th>Kích hoạt</th>
                      <th>Trạng thái</th>
                      <th className="right">Xử lý</th>
                      <th className="right">Độ trễ</th>
                      <th>Tóm tắt kết quả</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedLogs.map((l) => (
                    <tr
                      key={l.id}
                      className="row-clickable"
                      onClick={() => setSelectedLog(l)}
                      title="Nhấn để mở Execution Payload Inspector"
                    >
                      <td className="mono">{fmtDate(l.startedAt)}</td>
                      <td style={{ fontWeight: 600 }}>{l.jobName}</td>
                      <td><span className="badge secondary">{l.trigger}</span></td>
                      <td>
                        <span className={`badge ${l.status === 'Success' ? 'success' : l.status === 'Warning' ? 'warning' : 'danger'}`}>
                          {l.status}
                        </span>
                      </td>
                      <td className="right mono">{l.itemsProcessed}</td>
                      <td className="right mono">{l.durationMs} ms</td>
                      <td style={{ maxWidth: 420 }}>{l.summary}</td>
                    </tr>
                  ))}
                  {filteredLogs.length === 0 && (
                    <tr>
                      <td colSpan="7" className="center muted" style={{ padding: 24 }}>
                        Không có nhật ký thực thi nào khớp trạng thái "{logStatusFilter}".
                      </td>
                    </tr>
                  )}
                  </tbody>
                </table>
              </div>
              <PaginationBar
                page={safeLogsPage}
                pageSize={logsPageSize}
                totalItems={filteredLogs.length}
                onPageChange={setLogsPage}
                onPageSizeChange={(next) => {
                  setLogsPageSize(next);
                  setLogsPage(1);
                }}
                itemLabel="nhật ký"
              />
            </div>
          </div>
        </>
      )}

      {subView === 'macro' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="globe" size={20} />
                <span>Quét Kinh tế Vĩ mô (World Bank &amp; MacroFlowAtlas)</span>
              </h1>
              <p className="view-subtitle">
                Đồng bộ tự động tăng trưởng GDP (VNM, USA, CHN) từ World Bank Indicators API và sức khỏe dịch vụ MacroFlowAtlas.
              </p>
            </div>
            <button
              type="button"
              className="btn"
              disabled={!macroJob || runningId === macroJob?.id}
              onClick={() => macroJob && handleRun(macroJob)}
            >
              <Icon name="refresh" size={15} />
              <span>{runningId === macroJob?.id ? 'Đang quét dữ liệu...' : 'Quét vĩ mô ngay'}</span>
            </button>
          </div>

          <div className="dash-grid-2" style={{ marginBottom: 16 }}>
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="barChart" size={16} />
                  <span>World Bank Indicators Live</span>
                </h2>
                <span className="badge success">API $0 · Không cần Key</span>
              </div>
              <div className="dash-grid-3" style={{ marginBottom: 0 }}>
                {macros.filter((m) => m.countryCode !== 'GLOBAL').slice(0, 3).map((m) => (
                  <div
                    key={m.id}
                    style={{
                      padding: '12px',
                      borderRadius: 10,
                      border: '1px solid var(--border)',
                      background: 'var(--surface-subtle)'
                    }}
                  >
                    <div className="row" style={{ justifyContent: 'space-between' }}>
                      <span className="badge primary">{m.countryCode}</span>
                      <span className="mono muted" style={{ fontSize: 11 }}>{m.periodLabel}</span>
                    </div>
                    <div className="mono" style={{ fontSize: 22, fontWeight: 800, marginTop: 6, color: 'var(--brand)' }}>
                      {m.value} <span style={{ fontSize: 12, fontWeight: 600 }}>{m.unit}</span>
                    </div>
                    <div className="muted" style={{ fontSize: 11.5, marginTop: 4 }}>{m.summary}</div>
                  </div>
                ))}
              </div>
            </div>

            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="shieldCheck" size={16} />
                  <span>MacroFlowAtlas Scanner Health</span>
                </h2>
                <span className="badge primary">Live Telemetry</span>
              </div>
              {(() => {
                const atlas = macros.find((m) => m.countryCode === 'GLOBAL') || macros[0];
                return atlas ? (
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
                    <div className="row" style={{ justifyContent: 'space-between' }}>
                      <strong style={{ fontSize: 14 }}>{atlas.indicatorCode}</strong>
                      <span className="badge success">{atlas.value} {atlas.unit}</span>
                    </div>
                    <div className="muted">{atlas.summary}</div>
                    <div className="kv-grid">
                      <div>
                        <div className="kv-label">Nguồn dữ liệu</div>
                        <div className="kv-val">{atlas.source}</div>
                      </div>
                      <div>
                        <div className="kv-label">Lần đồng bộ cuối</div>
                        <div className="kv-val mono">{fmtDate(atlas.capturedAt)}</div>
                      </div>
                    </div>
                  </div>
                ) : (
                  <div className="muted">Chưa có dữ liệu đồng bộ MacroFlowAtlas.</div>
                );
              })()}
            </div>
          </div>

          <div className="card">
            <div className="card-header">
              <h2 className="card-title">
                <Icon name="listChecks" size={16} />
                <span>Bảng Snapshots Vĩ mô ({macros.length})</span>
              </h2>
            </div>
            <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table>
                  <thead>
                    <tr>
                      <th>Quốc gia</th>
                      <th>Mã chỉ số</th>
                      <th>Kỳ</th>
                      <th className="right">Giá trị</th>
                      <th>Nguồn</th>
                      <th>Nhận định</th>
                      <th className="right">Cập nhật</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedMacros.map((m) => (
                    <tr
                      key={m.id}
                      className="row-clickable"
                      onClick={() => setSelectedMacro(m)}
                      title="Nhấn để xem chi tiết chỉ số vĩ mô"
                    >
                      <td><span className="badge primary">{m.countryCode}</span></td>
                      <td className="mono">{m.indicatorCode}</td>
                      <td className="mono">{m.periodLabel}</td>
                      <td className="right mono"><strong>{m.value}</strong> {m.unit}</td>
                      <td>{m.source}</td>
                      <td>{m.summary}</td>
                      <td className="right mono">{fmtDate(m.capturedAt)}</td>
                    </tr>
                  ))}
                  </tbody>
                </table>
              </div>
              <PaginationBar
                page={safeMacroPage}
                pageSize={macroPageSize}
                totalItems={macros.length}
                onPageChange={setMacroPage}
                onPageSizeChange={(next) => {
                  setMacroPageSize(next);
                  setMacroPage(1);
                }}
                itemLabel="chỉ số"
              />
            </div>
          </div>
        </>
      )}

      {/* Drawer 1: Job Detail & Config */}
      <DetailDrawer
        open={Boolean(selectedJob)}
        onClose={() => setSelectedJob(null)}
        eyebrow={selectedJob?.code}
        title={selectedJob?.name}
        subtitle={`${selectedJob?.category || ''} · Executor: ${selectedJob?.jobType || ''}`}
        badge={selectedJob && (
          <span className={`badge ${selectedJob.isEnabled ? 'success' : 'secondary'}`}>
            {selectedJob.isEnabled ? 'Đang bật' : 'Tạm dừng'}
          </span>
        )}
        footer={selectedJob && (
          <>
            <button type="button" className="btn ghost sm" onClick={() => handleToggle(selectedJob)}>
              <Icon name="power" size={14} />
              <span>{selectedJob.isEnabled ? 'Tạm dừng' : 'Kích hoạt'}</span>
            </button>
            <button type="button" className="btn ghost sm" onClick={() => { openEdit(selectedJob); setSelectedJob(null); }}>
              <Icon name="edit" size={14} />
              <span>Chỉnh sửa</span>
            </button>
            <button
              type="button"
              className="btn sm"
              disabled={runningId === selectedJob.id}
              onClick={() => handleRun(selectedJob)}
            >
              <Icon name="play" size={14} />
              <span>{runningId === selectedJob.id ? 'Đang chạy...' : 'Chạy ngay'}</span>
            </button>
          </>
        )}
      >
        {selectedJob && (
          <>
            <div className="drawer-section">
              <div className="drawer-section-title">Thông số lập lịch</div>
              <div className="kv-grid">
                <div>
                  <div className="kv-label">Lịch hiển thị</div>
                  <div className="kv-val">{selectedJob.scheduleCron}</div>
                </div>
                <div>
                  <div className="kv-label">Chu kỳ tự động</div>
                  <div className="kv-val mono">{selectedJob.intervalMinutes > 0 ? `${selectedJob.intervalMinutes} phút` : 'Chỉ chạy thủ công'}</div>
                </div>
                <div>
                  <div className="kv-label">Tổng số lần chạy</div>
                  <div className="kv-val mono">{selectedJob.totalRuns} lượt</div>
                </div>
                <div>
                  <div className="kv-label">Lần chạy gần nhất</div>
                  <div className="kv-val mono">{fmtDate(selectedJob.lastRunAt)}</div>
                </div>
              </div>
            </div>

            <div className="drawer-section">
              <div className="drawer-section-title">Kết quả gần nhất ({selectedJob.lastStatus})</div>
              <div style={{ fontSize: 13 }}>{selectedJob.lastSummary || 'Chưa có lịch sử chạy.'}</div>
            </div>

            <div className="drawer-section">
              <div className="drawer-section-title">Cấu hình Executor (Redacted Safe JSON)</div>
              <pre className="console-pre" style={{ background: '#0f172a', color: '#a7f3d0' }}>
                {formatJsonPretty(selectedJob.configJson)}
              </pre>
            </div>
          </>
        )}
      </DetailDrawer>

      {/* Drawer 2: Execution Payload Inspector */}
      <DetailDrawer
        open={Boolean(selectedLog)}
        onClose={() => setSelectedLog(null)}
        eyebrow="Execution Payload Inspector"
        title={selectedLog?.jobName}
        subtitle={`Kích hoạt: ${selectedLog?.trigger || ''} · ${fmtDate(selectedLog?.startedAt)}`}
        badge={selectedLog && (
          <span className={`badge ${selectedLog.status === 'Success' ? 'success' : selectedLog.status === 'Warning' ? 'warning' : 'danger'}`}>
            {selectedLog.status}
          </span>
        )}
      >
        {selectedLog && (
          <>
            <div className="drawer-section">
              <div className="drawer-section-title">Chỉ số thực thi</div>
              <div className="kv-grid">
                <div>
                  <div className="kv-label">Thời gian xử lý</div>
                  <div className="kv-val mono">{selectedLog.durationMs} ms</div>
                </div>
                <div>
                  <div className="kv-label">Hạng mục đã xử lý</div>
                  <div className="kv-val mono">{selectedLog.itemsProcessed} bản ghi</div>
                </div>
              </div>
            </div>

            <div className="drawer-section">
              <div className="drawer-section-title">Tóm tắt kết quả</div>
              <div style={{ fontSize: 13 }}>{selectedLog.summary}</div>
            </div>

            <div className="drawer-section">
              <div className="drawer-section-title">Detail JSON Payload</div>
              <pre className="console-pre" style={{ background: '#0f172a', color: '#e2e8f0' }}>
                {formatJsonPretty(selectedLog.detailJson)}
              </pre>
            </div>
          </>
        )}
      </DetailDrawer>

      {/* Drawer 3: Macro Snapshot Inspector */}
      <DetailDrawer
        open={Boolean(selectedMacro)}
        onClose={() => setSelectedMacro(null)}
        eyebrow={selectedMacro?.countryCode}
        title={selectedMacro?.indicatorCode}
        subtitle={`Nguồn: ${selectedMacro?.source || ''}`}
      >
        {selectedMacro && (
          <div className="drawer-section">
            <div className="drawer-section-title">Chi tiết chỉ số vĩ mô</div>
            <div className="kv-grid">
              <div>
                <div className="kv-label">Giá trị đo</div>
                <div className="kv-val mono">{selectedMacro.value} {selectedMacro.unit}</div>
              </div>
              <div>
                <div className="kv-label">Kỳ dữ liệu</div>
                <div className="kv-val mono">{selectedMacro.periodLabel}</div>
              </div>
              <div>
                <div className="kv-label">Cập nhật lúc</div>
                <div className="kv-val mono">{fmtDate(selectedMacro.capturedAt)}</div>
              </div>
            </div>
            <div style={{ marginTop: 12, fontSize: 13 }}>{selectedMacro.summary}</div>
          </div>
        )}
      </DetailDrawer>

      {modalOpen && (
        <div
          className="modal-bg"
          onMouseDown={(e) => { modalBackdropDown.current = e.target === e.currentTarget; }}
          onClick={(e) => {
            if (modalBackdropDown.current && e.target === e.currentTarget) setModalOpen(false);
            modalBackdropDown.current = false;
          }}
        >
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={saveJob}>
            <div className="modal-head">
              <h2>{editingId ? 'Chỉnh sửa Job tự động' : 'Tạo Job tự động hóa mới'}</h2>
              <button type="button" className="btn gray xs" onClick={() => setModalOpen(false)} aria-label="Đóng">
                <Icon name="x" size={14} />
              </button>
            </div>
            <div className="modal-body">
              <div className="form-grid">
                <div>
                  <label>Mã Job (Code)</label>
                  <input required disabled={Boolean(editingId)} value={form.code} onChange={(e) => setForm({ ...form, code: e.target.value })} placeholder="JOB_PING_SERVICE" />
                </div>
                <div>
                  <label>Tên Job</label>
                  <input required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} placeholder="Kiểm tra API định kỳ" />
                </div>
                <div>
                  <label>Loại Executor</label>
                  <select value={form.jobType} onChange={(e) => setForm({ ...form, jobType: e.target.value })}>
                    {JOB_TYPES.map((t) => <option key={t.value} value={t.value}>{t.label}</option>)}
                  </select>
                </div>
                <div>
                  <label>Phân loại</label>
                  <input value={form.category} onChange={(e) => setForm({ ...form, category: e.target.value })} />
                </div>
                <div>
                  <label>Mô tả lịch chạy</label>
                  <input value={form.scheduleCron} onChange={(e) => setForm({ ...form, scheduleCron: e.target.value })} />
                </div>
                <div>
                  <label>Chu kỳ tự động (phút, 0 = thủ công)</label>
                  <input type="number" min="0" value={form.intervalMinutes} onChange={(e) => setForm({ ...form, intervalMinutes: Number(e.target.value || 0) })} />
                </div>
              </div>
              <div style={{ marginTop: 12 }}>
                <label>Cấu hình JSON (ConfigJson)</label>
                <textarea rows="4" className="mono" value={form.configJson} onChange={(e) => setForm({ ...form, configJson: e.target.value })} />
              </div>
              <div className="row" style={{ marginTop: 10 }}>
                <input id="jobEnabled" type="checkbox" checked={form.isEnabled} onChange={(e) => setForm({ ...form, isEnabled: e.target.checked })} />
                <label htmlFor="jobEnabled" style={{ margin: 0 }}>Kích hoạt chạy tự động theo lịch</label>
              </div>
            </div>
            <div className="modal-foot">
              <button type="button" className="btn ghost" onClick={() => setModalOpen(false)}>Hủy</button>
              <button type="submit" className="btn">Lưu cấu hình Job</button>
            </div>
          </form>
        </div>
      )}

      <ShareSnapshotModal
        open={snapshotModalOpen}
        onClose={() => setSnapshotModalOpen(false)}
        defaultTitle="Ảnh chụp Hiệu suất Scheduled Jobs"
        scope="jobs"
        filters={{ q, typeFilter, logStatusFilter }}
        payload={{ totalJobs: jobs.length, enabledJobs: jobs.filter((j) => j.isEnabled).length, totalLogs: logs.length }}
        notify={notify}
      />

      <DrilldownDrawer
        open={drilldownState.open}
        onClose={() => setDrilldownState((s) => ({ ...s, open: false }))}
        metric={drilldownState.metric}
        dimension={drilldownState.dimension}
        value={drilldownState.value}
        onSelectCrossFilter={(cf) => {
          setCrossFilter(cf);
          if (cf.value) setLogStatusFilter(cf.value);
        }}
        notify={notify}
      />
    </div>
  );
}
