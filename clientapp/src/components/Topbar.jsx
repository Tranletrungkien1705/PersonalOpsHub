import React from 'react';
import Icon from './Icons';

export const TOP_TABS = [
  { id: 'dashboard', label: 'Tổng quan', iconName: 'dashboard', privateOnly: true },
  { id: 'finance', label: 'Tài chính & Pipeline', iconName: 'wallet', privateOnly: true },
  { id: 'jobs', label: 'Quản lý Job', iconName: 'clock', privateOnly: true },
  { id: 'parttime-email', label: 'Việc làm & Email', iconName: 'briefcase', privateOnly: true },
  { id: 'workflows', label: 'Workflow TMĐT', iconName: 'gitBranch', privateOnly: true },
  { id: 'sourcing', label: 'Nguồn hàng & Vận hành', iconName: 'store', privateOnly: false },
  { id: 'utilities', label: 'Tiện ích & API Free', iconName: 'key', privateOnly: true }
];

export default function Topbar({
  activeTab,
  onSelectTab,
  onOpenCmd,
  dbProvider,
  isAdmin,
  session,
  onOpenLogin,
  onOpenPrivacy,
  onLogout,
  onToggleMobileMenu
}) {
  const visibleTabs = isAdmin ? TOP_TABS : TOP_TABS.filter((t) => !t.privateOnly);

  return (
    <header className="ops-topbar">
      <div className="ops-topbar-left">
        <button
          type="button"
          className="ops-mobile-menu-btn"
          onClick={onToggleMobileMenu}
          aria-label="Mở menu"
          title="Mở menu điều hướng"
        >
          <Icon name="menu" size={20} />
        </button>

        <button
          type="button"
          className="ops-brand"
          onClick={() => onSelectTab(isAdmin ? 'dashboard' : 'sourcing')}
          title={isAdmin ? 'Về Tổng quan PersonalOps Hub' : 'Về Nguồn hàng 1688'}
        >
          <div className="ops-brand-mark">PO</div>
          <div style={{ textAlign: 'left', minWidth: 0 }}>
            <div className="ops-brand-name">PersonalOps Hub</div>
            <div className="ops-brand-sub">
              {isAdmin ? 'Automation & TMĐT' : 'Cổng Nguồn hàng 1688'} · {dbProvider === 'PostgreSQL (Neon)' ? 'Neon Live' : 'SQLite Local'}
            </div>
          </div>
        </button>
      </div>

      <nav className="ops-top-tabs" aria-label="Module chính">
        {visibleTabs.map((t) => (
          <button
            key={t.id}
            type="button"
            data-toptab={t.id}
            className={`ops-top-tab ${activeTab === t.id ? 'active' : ''}`}
            onClick={() => onSelectTab(t.id)}
          >
            <Icon name={t.iconName} size={14} strokeWidth={1.9} />
            <span>{t.label}</span>
          </button>
        ))}
      </nav>

      <div className="ops-top-right">
        <button
          type="button"
          className="ops-top-btn ops-cmd-btn"
          onClick={onOpenCmd}
          title="Mở bảng lệnh nhanh (Ctrl+K)"
          aria-label="Tìm nhanh"
        >
          <Icon name="search" size={14} />
          <span className="ops-top-btn-label">Tìm nhanh</span>
          <span className="ops-kbd">Ctrl+K</span>
        </button>

        <button
          type="button"
          className="ops-top-btn"
          onClick={onOpenPrivacy}
          title="Quản lý Riêng tư & Đồng thuận NĐ 13/2023/NĐ-CP"
          aria-label="Riêng tư NĐ 13"
        >
          <Icon name="shieldCheck" size={14} />
          <span className="ops-top-btn-label">Riêng tư NĐ 13</span>
        </button>

        {isAdmin ? (
          <>
            <span className="ops-admin-pill" title={`Đang đăng nhập (${session?.authProvider || 'Admin'})`}>
              <Icon name="shieldCheck" size={13} />
              <span>{session?.email || 'Admin'}</span>
            </span>
            <button
              type="button"
              className="ops-top-btn"
              onClick={onLogout}
              title="Đăng xuất tài khoản quản trị"
              aria-label="Đăng xuất"
            >
              <Icon name="logOut" size={14} />
              <span className="ops-top-btn-label">Đăng xuất</span>
            </button>
          </>
        ) : (
          <button
            type="button"
            className="ops-top-btn ops-login-cta"
            onClick={onOpenLogin}
            title="Đăng nhập quản trị để mở khóa các module điều hành"
          >
            <Icon name="lock" size={14} />
            <span>Đăng nhập</span>
          </button>
        )}
      </div>
    </header>
  );
}
