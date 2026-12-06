import React from 'react';

export const TOP_TABS = [
  { id: 'dashboard', label: 'Tổng quan' },
  { id: 'jobs', label: 'Quản lý Job' },
  { id: 'parttime-email', label: 'Việc Part-time & Email' },
  { id: 'workflows', label: 'Workflow TMĐT' },
  { id: 'utilities', label: 'Tiện ích & API Free' }
];

export default function Topbar({ activeTab, onSelectTab, onOpenCmd, dbProvider }) {
  return (
    <header className="ops-topbar">
      <div
        className="ops-brand"
        onClick={() => onSelectTab('dashboard')}
        title="Về Tổng quan PersonalOps Hub"
      >
        <div className="ops-brand-mark">PO</div>
        <div>
          <div className="ops-brand-name">PersonalOps Hub</div>
          <div className="ops-brand-sub">
            Automation &amp; TMĐT · {dbProvider === 'PostgreSQL (Neon)' ? 'Neon Live' : 'SQLite Local'}
          </div>
        </div>
      </div>

      <nav className="ops-top-tabs" aria-label="Module chính">
        {TOP_TABS.map((t) => (
          <button
            key={t.id}
            type="button"
            className={`ops-top-tab ${activeTab === t.id ? 'active' : ''}`}
            onClick={() => onSelectTab(t.id)}
          >
            {t.label}
          </button>
        ))}
      </nav>

      <div className="ops-top-right">
        <button
          type="button"
          className="ops-top-btn"
          onClick={onOpenCmd}
          title="Mở bảng lệnh nhanh (Ctrl+K)"
        >
          <span>Tìm nhanh</span>
          <span className="ops-kbd">Ctrl+K</span>
        </button>
        <a
          className="ops-top-btn"
          href="https://macroflowatlas.onrender.com"
          target="_blank"
          rel="noreferrer"
        >
          MacroFlow ↗
        </a>
        <a
          className="ops-top-btn"
          href="https://minisso.onrender.com/portal"
          target="_blank"
          rel="noreferrer"
        >
          Portal ↗
        </a>
      </div>
    </header>
  );
}
