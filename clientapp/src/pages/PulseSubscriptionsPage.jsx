import React, { useEffect, useState } from 'react';
import Icon from '../components/Icons';
import KpiCard from '../components/KpiCard';
import SubscribePulseModal from '../components/bi/SubscribePulseModal';
import ThresholdAlertModal from '../components/bi/ThresholdAlertModal';
import ScheduledDigestDrawer from '../components/bi/ScheduledDigestDrawer';
import AlertHistoryLog from '../components/bi/AlertHistoryLog';
import { api, fmtDate } from '../api/client';
import { useVinaPageExport } from '../vinacore-ui';

export default function PulseSubscriptionsPage({ notify, onAnyChange }) {
  const [pulses, setPulses] = useState([]);
  const [rules, setRules] = useState([]);
  const [events, setEvents] = useState([]);
  const [loading, setLoading] = useState(true);
  const [busyId, setBusyId] = useState('');

  const [pulseModalOpen, setPulseModalOpen] = useState(false);
  const [editingPulse, setEditingPulse] = useState(null);
  const [ruleModalOpen, setRuleModalOpen] = useState(false);
  const [editingRule, setEditingRule] = useState(null);
  const [digestPreview, setDigestPreview] = useState(null);

  async function loadAll() {
    setLoading(true);
    try {
      const [pRes, rRes, eRes] = await Promise.all([
        api.bi.pulses(),
        api.bi.alertRules(),
        api.bi.events({ limit: 80 })
      ]);
      setPulses(pRes?.items || []);
      setRules(rRes?.items || []);
      setEvents(eRes?.items || []);
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    loadAll();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useVinaPageExport(() => {
    const today = new Date().toISOString().slice(0, 10).replace(/-/g, '');
    const payload = {
      title: 'Báo cáo Pulse Định kỳ & Cảnh báo Ngưỡng BI',
      subtitle: `${pulses.length} đăng ký Pulse · ${rules.length} quy tắc ngưỡng · ${events.length} sự kiện`,
      columns: ['Loại', 'Mã', 'Tên', 'Phạm vi / Chỉ số', 'Lịch / Ngưỡng', 'Kênh', 'Trạng thái'],
      rows: [
        ...pulses.map((p) => ['Pulse', p.pulseCode, p.name, p.reportScope, `${p.schedule} (${p.runHourUtc}h UTC)`, p.channel, p.isEnabled ? 'Bật' : 'Tắt']),
        ...rules.map((r) => ['ThresholdRule', r.ruleCode, r.ruleName, r.metricKey, `${r.operator} ${r.thresholdValue}`, r.channel, r.isEnabled ? 'Bật' : 'Tắt'])
      ]
    };
    return {
      title: payload.title,
      onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_BI_Pulses_Alerts_${today}.xlsx` }),
      onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_BI_Pulses_Alerts_${today}.pdf` })
    };
  }, [pulses, rules, events.length]);

  async function handleSendTest(p) {
    setBusyId(`test-${p.id}`);
    try {
      const res = await api.bi.sendTestPulse(p.id);
      setDigestPreview(res);
      notify?.(`Đã gửi thử bản tin Pulse "${p.name}".`, 'ok');
      await loadAll();
      onAnyChange?.();
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setBusyId('');
    }
  }

  async function handleDeletePulse(p) {
    try {
      await api.bi.deletePulse(p.id);
      notify?.(`Đã xóa đăng ký Pulse "${p.name}".`, 'ok');
      await loadAll();
    } catch (err) {
      notify?.(err.message, 'err');
    }
  }

  async function handleEvaluateAll() {
    setBusyId('eval-all');
    try {
      const res = await api.bi.evaluateAlertRules();
      notify?.(`Đã đánh giá ${res.evaluatedCount} quy tắc: ${res.triggeredCount} cảnh báo được ghi nhận.`, res.triggeredCount > 0 ? 'err' : 'ok');
      await loadAll();
      onAnyChange?.();
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setBusyId('');
    }
  }

  async function handleToggleRule(r) {
    try {
      await api.bi.toggleAlertRule(r.id);
      notify?.(`Đã ${r.isEnabled ? 'tắt' : 'bật'} quy tắc "${r.ruleName}".`, 'ok');
      await loadAll();
    } catch (err) {
      notify?.(err.message, 'err');
    }
  }

  async function handleDeleteRule(r) {
    try {
      await api.bi.deleteAlertRule(r.id);
      notify?.(`Đã xóa quy tắc "${r.ruleName}".`, 'ok');
      await loadAll();
    } catch (err) {
      notify?.(err.message, 'err');
    }
  }

  const enabledPulses = pulses.filter((p) => p.isEnabled).length;
  const enabledRules = rules.filter((r) => r.isEnabled).length;
  const triggeredEvents = events.filter((e) => e.eventType === 'ThresholdTriggered').length;

  return (
    <div data-view="bi-pulses">
      <div className="view-header">
        <div>
          <h1 className="view-title">
            <Icon name="zap" size={20} />
            <span>BI Scheduled Pulse &amp; Cảnh báo Ngưỡng Tự động</span>
          </h1>
          <p className="view-subtitle">
            Lập lịch gửi bản tin BI định kỳ (Daily/Weekly/Monthly) và giám sát ngưỡng KPI tự động qua AlertEvaluationWorker.
          </p>
        </div>
        <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
          <button
            type="button"
            className="btn ghost"
            disabled={busyId === 'eval-all'}
            onClick={handleEvaluateAll}
          >
            <Icon name="play" size={14} />
            <span>{busyId === 'eval-all' ? 'Đang quét ngưỡng...' : 'Đánh giá ngưỡng ngay'}</span>
          </button>
          <button
            type="button"
            className="btn ghost"
            onClick={() => { setEditingRule(null); setRuleModalOpen(true); }}
          >
            <Icon name="alertTriangle" size={14} />
            <span>Thêm Cảnh báo Ngưỡng</span>
          </button>
          <button
            type="button"
            className="btn"
            onClick={() => { setEditingPulse(null); setPulseModalOpen(true); }}
          >
            <Icon name="plus" size={14} />
            <span>Đăng ký Pulse mới</span>
          </button>
        </div>
      </div>

      <div className="kpi-grid">
        <KpiCard label="Đăng ký Pulse đang bật" value={`${enabledPulses}/${pulses.length}`} sub="Daily / Weekly / Monthly" iconName="mail" tone="primary" />
        <KpiCard label="Quy tắc Ngưỡng BI" value={`${enabledRules}/${rules.length}`} sub="AlertEvaluationWorker 24/7" iconName="alertTriangle" tone="warn" />
        <KpiCard label="Cảnh báo đã kích hoạt" value={triggeredEvents} sub="Trong nhật ký sự kiện" iconName="zap" tone="info" />
        <KpiCard label="Tổng sự kiện Digest & Alert" value={events.length} sub={loading ? 'Đang tải...' : 'Đã đồng bộ DB'} iconName="history" tone="ok" />
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">
            <Icon name="mail" size={16} />
            <span>Danh sách Lịch gửi Báo cáo BI Pulse ({pulses.length})</span>
          </h2>
        </div>

        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Mã Pulse</th>
                <th>Tên bản tin &amp; Tóm tắt gần nhất</th>
                <th>Phạm vi</th>
                <th>Chu kỳ</th>
                <th>Kênh &amp; Người nhận</th>
                <th>Lần gửi kế tiếp</th>
                <th>Trạng thái</th>
                <th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {pulses.length === 0 ? (
                <tr>
                  <td colSpan={8} className="center muted">Chưa có đăng ký Pulse nào.</td>
                </tr>
              ) : (
                pulses.map((p) => (
                  <tr key={p.id}>
                    <td className="mono">{p.pulseCode}</td>
                    <td>
                      <div style={{ fontWeight: 700 }}>{p.name}</div>
                      {p.lastDigestSummary && (
                        <div className="muted" style={{ fontSize: 11.8 }}>{p.lastDigestSummary}</div>
                      )}
                    </td>
                    <td><span className="badge info">{p.reportScope}</span></td>
                    <td className="mono">{p.schedule} · {p.runHourUtc}h UTC</td>
                    <td>
                      <div><strong>{p.channel}</strong></div>
                      <div className="muted" style={{ fontSize: 11.5 }}>{p.recipients}</div>
                    </td>
                    <td className="mono">{fmtDate(p.nextRunAtUtc)}</td>
                    <td>
                      <span className={`badge ${p.isEnabled ? 'success' : 'secondary'}`}>
                        {p.isEnabled ? (p.lastStatus || 'Đang bật') : 'Tạm tắt'}
                      </span>
                    </td>
                    <td className="right">
                      <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                        <button
                          type="button"
                          className="btn xs"
                          disabled={busyId === `test-${p.id}`}
                          onClick={() => handleSendTest(p)}
                        >
                          <Icon name="send" size={12} />
                          <span>{busyId === `test-${p.id}` ? 'Đang gửi...' : 'Gửi thử'}</span>
                        </button>
                        <button
                          type="button"
                          className="btn ghost xs"
                          onClick={() => setDigestPreview({ pulse: p })}
                          title="Xem Digest"
                        >
                          <Icon name="eye" size={12} />
                        </button>
                        <button
                          type="button"
                          className="btn ghost xs"
                          onClick={() => { setEditingPulse(p); setPulseModalOpen(true); }}
                          title="Sửa"
                        >
                          <Icon name="edit" size={12} />
                        </button>
                        <button
                          type="button"
                          className="btn danger-ghost xs"
                          onClick={() => handleDeletePulse(p)}
                          title="Xóa"
                        >
                          <Icon name="trash" size={12} />
                        </button>
                      </div>
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>

      <div className="card">
        <div className="card-header">
          <h2 className="card-title">
            <Icon name="alertTriangle" size={16} />
            <span>Quy tắc Cảnh báo Ngưỡng BI ({rules.length})</span>
          </h2>
        </div>

        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Mã</th>
                <th>Tên quy tắc</th>
                <th>Chỉ số</th>
                <th>Điều kiện</th>
                <th className="right">Giá trị đo gần nhất</th>
                <th>Mức độ</th>
                <th>Kênh</th>
                <th className="right">Thao tác</th>
              </tr>
            </thead>
            <tbody>
              {rules.length === 0 ? (
                <tr>
                  <td colSpan={8} className="center muted">Chưa có quy tắc ngưỡng BI nào.</td>
                </tr>
              ) : (
                rules.map((r) => (
                  <tr key={r.id}>
                    <td className="mono">{r.ruleCode}</td>
                    <td>
                      <div style={{ fontWeight: 700 }}>{r.ruleName}</div>
                      <div className="muted" style={{ fontSize: 11.5 }}>{r.description}</div>
                    </td>
                    <td className="mono">{r.metricKey}</td>
                    <td className="mono">{r.operator} {Number(r.thresholdValue).toLocaleString('vi-VN')}</td>
                    <td className="right mono">
                      {r.lastEvalValue !== null && r.lastEvalValue !== undefined
                        ? Number(r.lastEvalValue).toLocaleString('vi-VN')
                        : '—'}
                    </td>
                    <td>
                      <span className={`badge ${r.severity === 'Critical' ? 'danger' : r.severity === 'Warning' ? 'warning' : 'info'}`}>
                        {r.severity}
                      </span>
                    </td>
                    <td>{r.channel}</td>
                    <td className="right">
                      <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                        <button type="button" className="btn ghost xs" onClick={() => handleToggleRule(r)}>
                          {r.isEnabled ? 'Tắt' : 'Bật'}
                        </button>
                        <button
                          type="button"
                          className="btn ghost xs"
                          onClick={() => { setEditingRule(r); setRuleModalOpen(true); }}
                        >
                          <Icon name="edit" size={12} />
                        </button>
                        <button type="button" className="btn danger-ghost xs" onClick={() => handleDeleteRule(r)}>
                          <Icon name="trash" size={12} />
                        </button>
                      </div>
                    </td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
      </div>

      <AlertHistoryLog events={events} onRefresh={loadAll} />

      <SubscribePulseModal
        open={pulseModalOpen}
        onClose={() => setPulseModalOpen(false)}
        initialPulse={editingPulse}
        notify={notify}
        onSaved={loadAll}
      />

      <ThresholdAlertModal
        open={ruleModalOpen}
        onClose={() => setRuleModalOpen(false)}
        initialRule={editingRule}
        notify={notify}
        onSaved={loadAll}
      />

      <ScheduledDigestDrawer
        open={Boolean(digestPreview)}
        onClose={() => setDigestPreview(null)}
        pulseResult={digestPreview}
      />
    </div>
  );
}
