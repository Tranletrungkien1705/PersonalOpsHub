import React from 'react';
import Icon from '../Icons';

const DIM_LABELS = {
  channel: 'Kênh TMĐT',
  month: 'Tháng',
  sourceCategory: 'Nhóm Thu Chi',
  stage: 'Giai đoạn Pipeline',
  jobStatus: 'Trạng thái Job'
};

export default function CrossFilterBreadcrumb({ crossFilter, onClear, onOpenDrilldown }) {
  if (!crossFilter || !crossFilter.value) return null;

  return (
    <div
      className="ops-subbar"
      style={{
        marginBottom: 12,
        background: 'var(--brand-soft)',
        borderColor: 'var(--brand-border)',
        padding: '7px 12px'
      }}
    >
      <div className="row" style={{ gap: 8 }}>
        <Icon name="target" size={14} />
        <span style={{ fontSize: 12.2, fontWeight: 600, color: 'var(--brand)' }}>
          Cross-Filter đang bật:
        </span>
        <span className="badge primary">
          {DIM_LABELS[crossFilter.dimension] || crossFilter.dimension}: <strong>{crossFilter.value}</strong>
        </span>
      </div>
      <div className="row" style={{ gap: 6 }}>
        {onOpenDrilldown && (
          <button type="button" className="btn ghost xs" onClick={() => onOpenDrilldown(crossFilter)}>
            <Icon name="barChart" size={13} />
            <span>Mở Drilldown</span>
          </button>
        )}
        <button type="button" className="btn gray xs" onClick={onClear}>
          <Icon name="x" size={13} />
          <span>Xóa lọc</span>
        </button>
      </div>
    </div>
  );
}
