import React from 'react';
import Icon from './Icons';

export default function KpiCard({ label, value, sub, delta, iconName = 'zap', tone = 'brand' }) {
  return (
    <div className="kpi">
      <div className="kpi-top">
        <span className="kpi-label">{label}</span>
        <div className={`kpi-icon tone-${tone}`}>
          <Icon name={iconName} size={18} strokeWidth={1.85} />
        </div>
      </div>
      <div className="kpi-val">{value}</div>
      <div className="kpi-sub">
        <span>{sub}</span>
        {delta && <span className="delta-up">{delta}</span>}
      </div>
    </div>
  );
}
