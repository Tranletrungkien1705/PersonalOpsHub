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
  activeTabLabel,
  activeSubLabel,
  onSelectTab,
  onOpenCmd,
  dbProvider,
  isAdmin,
  session,
  ssoSession,
  pageExport,
  exportBusy,
  onTriggerExport,
  onOpenTt78Modal,
  onOpenLogin,
  onStartSsoLogin,
  onOpenPrivacy,
  onLogout,
  onToggleMobileMenu
}) {
  const ssoAuthority = ssoSession?.ssoAuthority || 'https://minisso.onrender.com';
  const ssoRegisterUrl = ssoSession?.ssoRegisterUrl || `${ssoAuthority}/register`;
  const displayUser = session?.tenant || ssoSession?.tenant
    ? `[${session?.tenant || ssoSession?.tenant}] ${session?.displayName || ssoSession?.name || session?.email || 'Admin'}`
    : (session?.displayName || session?.email || 'Admin');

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

      <div className="ops-top-context">
        <span className="ops-top-crumb-group">{activeTabLabel}</span>
        <span className="ops-top-crumb-sep">/</span>
        <strong className="ops-top-crumb-title">{activeSubLabel}</strong>
      </div>

      <div className="ops-top-right">
        <button
          type="button"
          className="ops-top-btn ops-export-btn"
          disabled={!!exportBusy || !pageExport?.onExportExcel}
          onClick={() => onTriggerExport('xlsx')}
          title={`Xuất Excel (.xlsx) · ${pageExport?.title || activeSubLabel}`}
        >
          <Icon name="download" size={14} />
          <span>{exportBusy === 'xlsx' ? 'Đang xuất...' : 'Xuất Excel (.xlsx)'}</span>
        </button>
        <button
          type="button"
          className="ops-top-btn ops-export-pdf-btn"
          disabled={!!exportBusy || !pageExport?.onExportPdf}
          onClick={() => onTriggerExport('pdf')}
          title={`In / Tải PDF · ${pageExport?.title || activeSubLabel}`}
        >
          <Icon name="stickyNote" size={14} />
          <span>{exportBusy === 'pdf' ? 'Đang tạo...' : 'In / Tải PDF'}</span>
        </button>
        <button
          type="button"
          className="ops-top-btn"
          onClick={onOpenTt78Modal}
          title="Xem / Tải XML TT78 2.1.0 & Payload Hilo CQT"
        >
          <Icon name="shieldCheck" size={14} />
          <span>XML TT78 / Hilo</span>
        </button>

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
              <span>{displayUser}</span>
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
          <>
            <button
              type="button"
              className="ops-top-btn ops-login-cta"
              onClick={onStartSsoLogin}
              title="Đăng nhập tập trung qua MiniSSO (OAuth2/OIDC)"
            >
              <Icon name="shieldCheck" size={14} />
              <span>Đăng nhập MiniSSO</span>
            </button>
            <button
              type="button"
              className="ops-top-btn"
              onClick={onOpenLogin}
              title="Đăng nhập cục bộ / Đăng ký NĐ 13"
            >
              <Icon name="lock" size={14} />
              <span className="ops-top-btn-label">Quản trị</span>
            </button>
            <a
              className="ops-top-btn"
              href={ssoRegisterUrl}
              target="_blank"
              rel="noreferrer"
              style={{ textDecoration: 'none' }}
            >
              <span>Đăng ký</span>
            </a>
          </>
        )}
      </div>
    </header>
  );
}
