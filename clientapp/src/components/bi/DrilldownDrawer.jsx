import React, { useEffect, useState } from 'react';
import DetailDrawer from '../DetailDrawer';
import Icon from '../Icons';
import { api, fmtDate, fmtMoney } from '../../api/client';

const DIMENSION_LABELS = {
  channel: 'Kênh bán hàng',
  month: 'Tháng',
  sourceCategory: 'Nhóm Thu Chi',
  stage: 'Giai đoạn Pipeline',
  jobStatus: 'Trạng thái Job'
};

export default function DrilldownDrawer({
  open,
  onClose,
  metric = 'revenue',
  dimension = 'channel',
  value = '',
  onSelectCrossFilter,
  notify
}) {
  const [loading, setLoading] = useState(false);
  const [data, setData] = useState(null);
  const [activeValue, setActiveValue] = useState(value);

  useEffect(() => {
    setActiveValue(value || '');
  }, [value, open]);

  useEffect(() => {
    if (!open) return undefined;
    let cancelled = false;
    async function load() {
      setLoading(true);
      try {
        const res = await api.bi.drilldown({
          metric,
          dimension,
          value: activeValue || undefined
        });
        if (!cancelled) setData(res);
      } catch (err) {
        if (!cancelled) notify?.(err.message, 'err');
      } finally {
        if (!cancelled) setLoading(false);
      }
    }
    load();
    return () => { cancelled = true; };
  }, [open, metric, dimension, activeValue, notify]);

  const isDurationMetric = dimension === 'jobStatus' || metric === 'jobRuns';
  const breakdown = data?.breakdown || [];
  const maxBreakdown = Math.max(...breakdown.map((b) => Number(b.amountVnd || 0)), 1);

  return (
    <DetailDrawer
      open={open}
      onClose={onClose}
      eyebrow="BI CROSS-DRILLDOWN"
      title={`Phân rã: ${DIMENSION_LABELS[dimension] || dimension}${activeValue ? ` = ${activeValue}` : ''}`}
      subtitle={`Chỉ số: ${metric} · Tổng ${data?.totalCount ?? 0} bản ghi khớp`}
      badge={activeValue ? <span className="badge primary">Đang lọc: {activeValue}</span> : <span className="badge secondary">Tất cả giá trị</span>}
      size="lg"
      footer={
        <>
          {activeValue && (
            <button type="button" className="btn ghost" onClick={() => setActiveValue('')}>
              Xem tất cả ({DIMENSION_LABELS[dimension] || dimension})
            </button>
          )}
          {onSelectCrossFilter && activeValue && (
            <button
              type="button"
              className="btn"
              onClick={() => {
                onSelectCrossFilter({ metric, dimension, value: activeValue });
                onClose?.();
              }}
            >
              <Icon name="target" size={14} />
              <span>Áp dụng Cross-Filter lên màn hình</span>
            </button>
          )}
          <button type="button" className="btn gray" onClick={onClose}>Đóng</button>
        </>
      }
    >
      {loading && !data ? (
        <div className="muted">Đang truy vấn dữ liệu drilldown...</div>
      ) : data ? (
        <>
          <div className="kpi-grid" style={{ marginBottom: 4 }}>
            <div className="kpi">
              <div className="kpi-label">Số bản ghi</div>
              <div className="kpi-val">{data.totalCount}</div>
            </div>
            <div className="kpi">
              <div className="kpi-label">{isDurationMetric ? 'Tổng lượt xử lý' : 'Tổng giá trị'}</div>
              <div className="kpi-val">{isDurationMetric ? data.totalAmountVnd : fmtMoney(data.totalAmountVnd)}</div>
            </div>
            <div className="kpi">
              <div className="kpi-label">{isDurationMetric ? 'Thời lượng TB (ms)' : 'Trung bình / bản ghi'}</div>
              <div className="kpi-val">{isDurationMetric ? `${data.avgAmountVnd} ms` : fmtMoney(data.avgAmountVnd)}</div>
            </div>
          </div>

          {breakdown.length > 0 && (
            <div className="drawer-section">
              <div className="drawer-section-title">Phân bổ theo {DIMENSION_LABELS[dimension] || dimension} (Nhấn để lọc nhanh)</div>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                {breakdown.map((b) => {
                  const pct = Math.max(5, Math.round((Number(b.amountVnd || 0) / maxBreakdown) * 100));
                  const isSelected = activeValue && activeValue.toLowerCase() === String(b.key).toLowerCase();
                  return (
                    <button
                      key={b.key}
                      type="button"
                      onClick={() => setActiveValue(isSelected ? '' : b.key)}
                      style={{
                        border: isSelected ? '1px solid var(--brand)' : '1px solid var(--border)',
                        background: isSelected ? 'var(--brand-soft)' : '#fff',
                        borderRadius: 8,
                        padding: '8px 10px',
                        textAlign: 'left',
                        cursor: 'pointer',
                        fontFamily: 'inherit'
                      }}
                    >
                      <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
                        <strong style={{ fontSize: 12.5 }}>{b.key} <span className="muted">({b.count})</span></strong>
                        <span className="mono" style={{ fontSize: 12 }}>
                          {isDurationMetric ? `${b.amountVnd} ms` : fmtMoney(b.amountVnd)}
                        </span>
                      </div>
                      <div style={{ height: 6, borderRadius: 99, background: '#f1f5f9', overflow: 'hidden' }}>
                        <div style={{ width: `${pct}%`, height: '100%', background: 'var(--brand)', borderRadius: 99 }} />
                      </div>
                    </button>
                  );
                })}
              </div>
            </div>
          )}

          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Mã</th>
                  <th>Chi tiết</th>
                  <th>Nhóm</th>
                  <th>Trạng thái</th>
                  <th className="right">{isDurationMetric ? 'Thời lượng (ms)' : 'Giá trị'}</th>
                  <th>Thời gian</th>
                </tr>
              </thead>
              <tbody>
                {(data.records || []).length === 0 ? (
                  <tr>
                    <td colSpan={6} className="center muted">Không có bản ghi nào khớp điều kiện lọc.</td>
                  </tr>
                ) : (
                  (data.records || []).map((r) => (
                    <tr key={`${r.id}-${r.code}`}>
                      <td className="mono">{r.code}</td>
                      <td style={{ fontWeight: 600 }}>{r.title}</td>
                      <td>{r.category}</td>
                      <td><span className="badge secondary">{r.status}</span></td>
                      <td className="right mono">{isDurationMetric ? `${r.amountVnd} ms` : fmtMoney(r.amountVnd)}</td>
                      <td className="mono">{fmtDate(r.dateUtc)}</td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
        </>
      ) : null}
    </DetailDrawer>
  );
}
