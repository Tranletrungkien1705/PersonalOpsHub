import React from 'react';

export default function KpiCard({ label, value, sub, delta, icon }) {
  return (
    <div className="kpi">
      <div className="kpi-top">
        <span className="kpi-label">{label}</span>
        <div className="kpi-icon">{icon}</div>
      </div>
      <div className="kpi-val">{value}</div>
      <div className="kpi-sub">
        <span>{sub}</span>
        {delta && <span className="delta-up">{delta}</span>}
      </div>
    </div>
  );
}
