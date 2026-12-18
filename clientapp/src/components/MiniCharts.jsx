import React from 'react';
import { fmtMoney } from '../api/client';

export function ChannelRevenueChart({ channelStats = [], activeChannel = '', onSelectChannel }) {
  if (!channelStats || channelStats.length === 0) {
    return <div className="muted">Chưa có dữ liệu đơn hàng theo kênh.</div>;
  }

  const maxRev = Math.max(...channelStats.map((c) => Number(c.revenue || 0)), 1);

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 11 }}>
      {channelStats.map((c) => {
        const revPct = Math.max(6, Math.round((Number(c.revenue) / maxRev) * 100));
        const profitPct = c.revenue > 0 ? Math.round((Number(c.netProfit) / Number(c.revenue)) * 100) : 0;
        const isSelected = activeChannel && activeChannel.toLowerCase() === String(c.channel).toLowerCase();
        return (
          <div
            key={c.channel}
            role={onSelectChannel ? 'button' : undefined}
            tabIndex={onSelectChannel ? 0 : undefined}
            onClick={() => onSelectChannel?.(c.channel)}
            onKeyDown={(e) => {
              if (onSelectChannel && (e.key === 'Enter' || e.key === ' ')) {
                e.preventDefault();
                onSelectChannel(c.channel);
              }
            }}
            title={onSelectChannel ? `Nhấn để phân rã (Drilldown) kênh ${c.channel}` : undefined}
            style={{
              cursor: onSelectChannel ? 'pointer' : 'default',
              padding: '6px 8px',
              borderRadius: 8,
              border: isSelected ? '1px solid var(--brand)' : '1px solid transparent',
              background: isSelected ? 'var(--brand-soft)' : 'transparent',
              transition: 'background .12s, border-color .12s'
            }}
          >
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
              <span style={{ fontWeight: 700, fontSize: 12.8 }}>
                {c.channel} <span className="muted">({c.orders} đơn)</span>
              </span>
              <span className="mono" style={{ fontSize: 12 }}>
                {fmtMoney(c.revenue)} · <strong style={{ color: 'var(--ok)' }}>+{fmtMoney(c.netProfit)}</strong> ({profitPct}%)
              </span>
            </div>
            <div style={{ height: 9, borderRadius: 99, background: '#f1f5f9', overflow: 'hidden', position: 'relative' }}>
              <div
                style={{
                  width: `${revPct}%`,
                  height: '100%',
                  borderRadius: 99,
                  background: isSelected
                    ? 'linear-gradient(90deg, #00703c 0%, #059669 100%)'
                    : 'linear-gradient(90deg, #0f766e 0%, #14b8a6 100%)',
                  transition: 'width .3s ease'
                }}
              />
            </div>
          </div>
        );
      })}
    </div>
  );
}

export function JobWorkflowSparkBars({ jobs = [], workflows = [], onSelectBar }) {
  const totalJobRuns = jobs.reduce((s, j) => s + (j.totalRuns || 0), 0);
  const totalWfRuns = workflows.reduce((s, w) => s + (w.totalRuns || 0), 0);
  const maxVal = Math.max(
    ...jobs.map((j) => j.totalRuns || 0),
    ...workflows.map((w) => w.totalRuns || 0),
    1
  );

  return (
    <div>
      <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
        <span className="badge primary">Job chạy: {totalJobRuns} lượt</span>
        <span className="badge success">Workflow chạy: {totalWfRuns} lượt</span>
      </div>
      <svg viewBox="0 0 360 110" width="100%" height="110" style={{ display: 'block' }} role="img" aria-label="Biểu đồ tần suất chạy Job và Workflow">
        {jobs.slice(0, 6).map((j, idx) => {
          const h = Math.max(10, Math.round(((j.totalRuns || 1) / maxVal) * 72));
          const x = 10 + idx * 28;
          return (
            <g
              key={`j-${j.id}`}
              style={{ cursor: onSelectBar ? 'pointer' : 'default' }}
              onClick={() => onSelectBar?.({ kind: 'job', item: j })}
            >
              <title>{`${j.name}: ${j.totalRuns || 0} lượt`}</title>
              <rect x={x} y={84 - h} width={18} height={h} rx={4} fill="#0f766e" opacity="0.92" />
              <text x={x + 9} y={100} textAnchor="middle" fontSize="9.5" fill="#64748b">J{idx + 1}</text>
            </g>
          );
        })}
        <line x1="184" y1="8" x2="184" y2="96" stroke="#e2e8f0" strokeDasharray="3 3" />
        {workflows.slice(0, 5).map((w, idx) => {
          const h = Math.max(10, Math.round(((w.totalRuns || 1) / maxVal) * 72));
          const x = 198 + idx * 30;
          return (
            <g
              key={`w-${w.id}`}
              style={{ cursor: onSelectBar ? 'pointer' : 'default' }}
              onClick={() => onSelectBar?.({ kind: 'workflow', item: w })}
            >
              <title>{`${w.name}: ${w.totalRuns || 0} lượt`}</title>
              <rect x={x} y={84 - h} width={20} height={h} rx={4} fill="#14b8a6" />
              <text x={x + 10} y={100} textAnchor="middle" fontSize="9.5" fill="#64748b">W{idx + 1}</text>
            </g>
          );
        })}
      </svg>
    </div>
  );
}
