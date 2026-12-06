import React, { useEffect, useState } from 'react';
import { api, fmtDate } from '../api/client';

const JOB_TYPES = [
  { value: 'PartTimeJobHunter', label: 'Quét việc Part-time / Remote' },
  { value: 'CustomerEmailCampaign', label: 'Chiến dịch Email Khách hàng' },
  { value: 'MacroEconomyScan', label: 'Quét Kinh tế Vĩ mô' },
  { value: 'CustomHttpWebhook', label: 'Custom HTTP / Webhook' }
];

const EMPTY_JOB = {
  code: '',
  name: '',
  jobType: 'CustomHttpWebhook',
  category: 'Hạ tầng Cloud',
  scheduleCron: 'Mỗi 30 phút',
  intervalMinutes: 30,
  isEnabled: true,
  configJson: '{"url":"https://minisso.onrender.com/portal","method":"GET"}'
};

export default function JobsPage({ subView, notify, onAnyChange }) {
  const [jobs, setJobs] = useState([]);
  const [logs, setLogs] = useState([]);
  const [macros, setMacros] = useState([]);
  const [q, setQ] = useState('');
  const [typeFilter, setTypeFilter] = useState('Tất cả');
  const [runningId, setRunningId] = useState(null);
  const [modalOpen, setModalOpen] = useState(false);
  const [editingId, setEditingId] = useState(null);
  const [form, setForm] = useState(EMPTY_JOB);

  async function loadAll() {
    try {
      const [j, l, m] = await Promise.all([
        api.getJobs(q, typeFilter),
        api.getJobLogs(40),
        api.getMacroSnapshots()
      ]);
      setJobs(j || []);
      setLogs(l || []);
      setMacros(m || []);
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  useEffect(() => {
    loadAll();
  }, [typeFilter]);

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
      await api.toggleJob(job.id);
      notify(`Đã ${job.isEnabled ? 'tắt' : 'bật'} lịch chạy "${job.name}"`, 'ok');
      await loadAll();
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
      await loadAll();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  return (
    <div>
      {subView !== 'logs' && subView !== 'macro' && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">⚙️ Danh sách Job Tự động hóa Cá nhân ({jobs.length})</h2>
            <div className="row">
              <button type="button" className="btn" onClick={openCreate}>+ Tạo Job mới</button>
            </div>
          </div>

          <div className="filter-bar">
            <div className="f-item">
              <label>Tìm theo tên / mã Job</label>
              <input
                value={q}
                onChange={(e) => setQ(e.target.value)}
                onKeyDown={(e) => e.key === 'Enter' && loadAll()}
                placeholder="VD: Part-time, Webhook, Email..."
              />
            </div>
            <div className="f-item" style={{ maxWidth: 260 }}>
              <label>Loại Executor</label>
              <select value={typeFilter} onChange={(e) => setTypeFilter(e.target.value)}>
                <option value="Tất cả">Tất cả loại Job</option>
                {JOB_TYPES.map((t) => <option key={t.value} value={t.value}>{t.label}</option>)}
              </select>
            </div>
            <button type="button" className="btn ghost" onClick={loadAll}>Lọc</button>
          </div>

          <div className="table-wrap">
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
                {jobs.map((j) => (
                  <tr key={j.id}>
                    <td>
                      <div style={{ fontWeight: 700 }}>{j.name}</div>
                      <div className="mono muted" style={{ fontSize: 11.2 }}>{j.code} · {j.category}</div>
                      <div className="muted" style={{ fontSize: 11.5, marginTop: 2 }}>{j.lastSummary}</div>
                    </td>
                    <td><span className="badge info">{j.jobType}</span></td>
                    <td>
                      <div>{j.scheduleCron}</div>
                      <div className="muted" style={{ fontSize: 11 }}>{j.intervalMinutes > 0 ? `${j.intervalMinutes} phút/lần` : 'Thủ công'} · {j.totalRuns} lượt</div>
                    </td>
                    <td className="mono">{fmtDate(j.lastRunAt)}</td>
                    <td>
                      <div className="row">
                        <span className={`badge ${j.lastStatus === 'Success' ? 'success' : j.lastStatus === 'Warning' ? 'warning' : j.lastStatus === 'Failed' ? 'danger' : 'secondary'}`}>
                          {j.lastStatus}
                        </span>
                        <span className={`badge ${j.isEnabled ? 'primary' : 'secondary'}`}>
                          {j.isEnabled ? 'Bật' : 'Tạm dừng'}
                        </span>
                      </div>
                    </td>
                    <td className="right">
                      <div className="row" style={{ justifyContent: 'flex-end' }}>
                        <button
                          type="button"
                          className="btn xs"
                          disabled={runningId === j.id}
                          onClick={() => handleRun(j)}
                        >
                          {runningId === j.id ? 'Đang chạy...' : 'Chạy ngay'}
                        </button>
                        <button type="button" className="btn ghost xs" onClick={() => handleToggle(j)}>
                          {j.isEnabled ? 'Tắt' : 'Bật'}
                        </button>
                        <button type="button" className="btn gray xs" onClick={() => openEdit(j)}>Sửa</button>
                        <button type="button" className="btn gray xs" onClick={() => deleteJob(j)}>Xóa</button>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {subView !== 'macro' && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">📜 Lịch sử thực thi Job ({logs.length})</h2>
            <button type="button" className="btn ghost sm" onClick={loadAll}>Làm mới</button>
          </div>
          <div className="table-wrap">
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
                {logs.map((l) => (
                  <tr key={l.id}>
                    <td className="mono">{fmtDate(l.startedAt)}</td>
                    <td style={{ fontWeight: 600 }}>{l.jobName}</td>
                    <td><span className="badge secondary">{l.trigger}</span></td>
                    <td><span className={`badge ${l.status === 'Success' ? 'success' : l.status === 'Warning' ? 'warning' : 'danger'}`}>{l.status}</span></td>
                    <td className="right mono">{l.itemsProcessed}</td>
                    <td className="right mono">{l.durationMs} ms</td>
                    <td style={{ maxWidth: 420 }}>{l.summary}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {(subView === 'macro' || subView === 'scheduler') && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">🌐 Dữ liệu Quét Kinh tế Vĩ mô (World Bank &amp; MacroFlowAtlas)</h2>
            <button
              type="button"
              className="btn sm"
              onClick={() => {
                const macroJob = jobs.find((x) => x.jobType === 'MacroEconomyScan');
                if (macroJob) handleRun(macroJob);
              }}
            >
              Quét vĩ mô ngay
            </button>
          </div>
          <div className="table-wrap">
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
                {macros.map((m) => (
                  <tr key={m.id}>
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
        </div>
      )}

      {modalOpen && (
        <div className="modal-bg" onClick={() => setModalOpen(false)}>
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={saveJob}>
            <div className="modal-head">
              <h2>{editingId ? 'Cập nhật Job Tự động hóa' : 'Tạo Job Tự động hóa mới'}</h2>
              <button type="button" className="btn gray xs" onClick={() => setModalOpen(false)}>✕</button>
            </div>
            <div className="modal-body">
              <div className="form-grid">
                <div>
                  <label>Mã Job</label>
                  <input required disabled={!!editingId} value={form.code} onChange={(e) => setForm({ ...form, code: e.target.value })} placeholder="JOB_CUSTOM_PING" />
                </div>
                <div>
                  <label>Tên hiển thị</label>
                  <input required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} placeholder="Ping webhook đồng bộ" />
                </div>
                <div>
                  <label>Loại Executor</label>
                  <select value={form.jobType} onChange={(e) => setForm({ ...form, jobType: e.target.value })}>
                    {JOB_TYPES.map((t) => <option key={t.value} value={t.value}>{t.label}</option>)}
                  </select>
                </div>
                <div>
                  <label>Nhóm nghiệp vụ</label>
                  <input value={form.category} onChange={(e) => setForm({ ...form, category: e.target.value })} />
                </div>
                <div>
                  <label>Mô tả lịch chạy</label>
                  <input value={form.scheduleCron} onChange={(e) => setForm({ ...form, scheduleCron: e.target.value })} />
                </div>
                <div>
                  <label>Chu kỳ phút (0 = thủ công)</label>
                  <input type="number" min="0" value={form.intervalMinutes} onChange={(e) => setForm({ ...form, intervalMinutes: Number(e.target.value) })} />
                </div>
              </div>
              <div style={{ marginTop: 12 }}>
                <label>Cấu hình JSON (keywords / url &amp; method / templateCode)</label>
                <textarea rows="4" className="mono" value={form.configJson} onChange={(e) => setForm({ ...form, configJson: e.target.value })} />
              </div>
              <div className="row" style={{ marginTop: 10 }}>
                <input id="jobEnabled" type="checkbox" checked={form.isEnabled} onChange={(e) => setForm({ ...form, isEnabled: e.target.checked })} />
                <label htmlFor="jobEnabled" style={{ margin: 0 }}>Kích hoạt lập lịch tự động</label>
              </div>
            </div>
            <div className="modal-foot">
              <button type="button" className="btn ghost" onClick={() => setModalOpen(false)}>Hủy</button>
              <button type="submit" className="btn">{editingId ? 'Lưu thay đổi' : 'Tạo Job'}</button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}
