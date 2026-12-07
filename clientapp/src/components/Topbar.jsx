import React from 'react';
import Icon from './Icons';

export const TOP_TABS = [
  { id: 'dashboard', label: 'Tổng quan', iconName: 'dashboard' },
  { id: 'jobs', label: 'Quản lý Job', iconName: 'clock' },
  { id: 'parttime-email', label: 'Việc làm & Email', iconName: 'briefcase' },
  { id: 'workflows', label: 'Workflow TMĐT', iconName: 'gitBranch' },
  { id: 'sourcing', label: 'Nguồn hàng 1688', iconName: 'store' },
  { id: 'utilities', label: 'Tiện ích & API Free', iconName: 'key' }
];

export default function Topbar({ activeTab, onSelectTab, onOpenCmd, dbProvider }) {
  return (
    <header className="ops-topbar">
      <button
        type="button"
        className="ops-brand"
        onClick={() => onSelectTab('dashboard')}
        title="Về Tổng quan PersonalOps Hub"
      >
        <div className="ops-brand-mark">PO</div>
        <div style={{ textAlign: 'left' }}>
          <div className="ops-brand-name">PersonalOps Hub</div>
          <div className="ops-brand-sub">
            Automation &amp; TMĐT · {dbProvider === 'PostgreSQL (Neon)' ? 'Neon Live' : 'SQLite Local'}
          </div>
        </div>
      </button>

      <nav className="ops-top-tabs" aria-label="Module chính">
        {TOP_TABS.map((t) => (
          <button
            key={t.id}
            type="button"
            data-toptab={t.id}
            className={`ops-top-tab ${activeTab === t.id ? 'active' : ''}`}
            onClick={() => onSelectTab(t.id)}
          >
            <Icon name={t.iconName} size={15} strokeWidth={1.9} />
            <span>{t.label}</span>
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
          <Icon name="search" size={14} />
          <span>Tìm nhanh</span>
          <span className="ops-kbd">Ctrl+K</span>
        </button>
        <a
          className="ops-top-btn"
          href="https://macroflowatlas.onrender.com"
          target="_blank"
          rel="noopener noreferrer"
        >
          <span>MacroFlow</span>
          <Icon name="externalLink" size={13} />
        </a>
        <a
          className="ops-top-btn"
          href="https://minisso.onrender.com/portal"
          target="_blank"
          rel="noopener noreferrer"
        >
          <span>Portal</span>
          <Icon name="externalLink" size={13} />
        </a>
      </div>
    </header>
  );
}
