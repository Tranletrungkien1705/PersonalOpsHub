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
    <header className="ecore-topbar">
      <div
        className="ecore-brand"
        onClick={() => onSelectTab('dashboard')}
        title="Về Tổng quan PersonalOps Hub"
      >
        <div className="ecore-brand-mark">PO</div>
        <div>
          <div className="ecore-brand-name">PersonalOps Hub</div>
          <div className="ecore-brand-sub">
            Automation &amp; TMĐT · {dbProvider === 'PostgreSQL (Neon)' ? 'Neon Live' : 'SQLite Local'}
          </div>
        </div>
      </div>

      <nav className="ecore-top-tabs" aria-label="Module chính">
        {TOP_TABS.map((t) => (
          <button
            key={t.id}
            type="button"
            className={`ecore-top-tab ${activeTab === t.id ? 'active' : ''}`}
            onClick={() => onSelectTab(t.id)}
          >
            {t.label}
          </button>
        ))}
      </nav>

      <div className="ecore-top-right">
        <button
          type="button"
          className="ecore-top-btn"
          onClick={onOpenCmd}
          title="Mở bảng lệnh nhanh (Ctrl+K)"
        >
          <span>Tìm nhanh</span>
          <span className="ecore-kbd">Ctrl+K</span>
        </button>
        <a
          className="ecore-top-btn"
          href="https://macroflowatlas.onrender.com"
          target="_blank"
          rel="noreferrer"
        >
          MacroFlow ↗
        </a>
        <a
          className="ecore-top-btn"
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
