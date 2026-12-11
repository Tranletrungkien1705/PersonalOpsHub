import React, { useState } from 'react';
import Icon from './Icons';

export default function Sidebar({
  title,
  items,
  tierGroups = [],
  activeSub,
  onSelectSub,
  onSelectTierItem,
  collapsed,
  onToggleCollapse,
  footerText,
  mobileOpen = false,
  onCloseMobile,
  topTabs = [],
  activeTab,
  onSelectTab
}) {
  const [filter, setFilter] = useState('');
  const q = filter.trim().toLowerCase();

  const [openGroups, setOpenGroups] = useState({});
  const toggleGroup = (label) => setOpenGroups((prev) => ({
    ...prev,
    [label]: !prev[label]
  }));

  const filtered = items.filter((item) =>
    !q || item.label.toLowerCase().includes(q)
  );

  const filteredTiers = tierGroups
    .map((grp) => ({
      ...grp,
      items: grp.items.filter((it) => !q || it.label.toLowerCase().includes(q) || grp.label.toLowerCase().includes(q))
    }))
    .filter((grp) => grp.items.length > 0);

  return (
    <aside className={`ops-sidebar ${collapsed ? 'collapsed' : ''} ${mobileOpen ? 'mobile-open' : ''}`}>
      <div className="ops-sidebar-head">
        <span className="ops-sidebar-title">{title}</span>
        <div className="row" style={{ gap: 6, flexWrap: 'nowrap' }}>
          <button
            type="button"
            className="ops-collapse-btn ops-desktop-only"
            onClick={onToggleCollapse}
            aria-label={collapsed ? 'Mở rộng thanh điều hướng' : 'Thu gọn thanh điều hướng'}
            title={collapsed ? 'Mở rộng menu' : 'Thu gọn menu'}
          >
            <Icon name={collapsed ? 'chevronRight' : 'chevronLeft'} size={15} />
          </button>
          {onCloseMobile && (
            <button
              type="button"
              className="ops-collapse-btn ops-mobile-only"
              onClick={onCloseMobile}
              aria-label="Đóng menu"
              title="Đóng menu"
            >
              <Icon name="x" size={15} />
            </button>
          )}
        </div>
      </div>

      <div className="ops-sidebar-search">
        <div className="input-icon-wrap">
          <Icon name="search" size={14} className="input-icon-left" />
          <input
            type="text"
            placeholder="Lọc nhanh mục..."
            value={filter}
            onChange={(e) => setFilter(e.target.value)}
          />
        </div>
      </div>

      <nav className="ops-subnav" aria-label={title}>
        {filteredTiers.length > 0 ? (
          filteredTiers.map((grp) => {
            const isOpen = Boolean(q) || Boolean(openGroups[grp.label]);
            return (
            <div key={grp.label} className="ops-tier-group">
              <button
                type="button"
                className={`ops-tier-label ops-tier-toggle${isOpen ? ' is-open' : ''}`}
                aria-expanded={isOpen}
                onClick={() => toggleGroup(grp.label)}
              >
                <span className="ops-tier-title-text">{grp.label}</span>
                <span className="ops-tier-chev" aria-hidden="true">
                  <Icon name={isOpen ? 'chevronDown' : 'chevronRight'} size={15} />
                </span>
              </button>
              {isOpen && grp.items.map((item) => {
                const isActive = item.tab === activeTab && item.sub === activeSub;
                return (
                  <button
                    key={`${item.tab}-${item.sub}`}
                    type="button"
                    data-subview={item.sub}
                    className={`ops-sublink ${isActive ? 'active' : ''}`}
                    onClick={() => {
                      if (onSelectTierItem) onSelectTierItem(item);
                      else onSelectSub(item.sub);
                      onCloseMobile?.();
                    }}
                    title={item.label}
                  >
                    <div className="ops-sublink-left">
                      <span className="ops-sublink-ico" aria-hidden="true">
                        <Icon name={item.iconName || 'zap'} size={15} strokeWidth={1.8} />
                      </span>
                      <span className="ops-sublink-label">{item.label}</span>
                    </div>
                    {item.locked ? (
                      <span className="ops-sublink-count" title="Đăng nhập Quản trị để mở">
                        <Icon name="lock" size={12} />
                      </span>
                    ) : item.count !== undefined ? (
                      <span className="ops-sublink-count">{item.count}</span>
                    ) : null}
                  </button>
                );
              })}
            </div>
            );
          })
        ) : (
          filtered.map((item) => (
            <button
              key={item.id}
              type="button"
              data-subview={item.id}
              className={`ops-sublink ${activeSub === item.id ? 'active' : ''}`}
              onClick={() => {
                onSelectSub(item.id);
                onCloseMobile?.();
              }}
              title={item.label}
            >
              <div className="ops-sublink-left">
                <span className="ops-sublink-ico" aria-hidden="true">
                  <Icon name={item.iconName || 'zap'} size={16} strokeWidth={1.8} />
                </span>
                <span className="ops-sublink-label">{item.label}</span>
              </div>
              {item.count !== undefined && (
                <span className="ops-sublink-count">{item.count}</span>
              )}
            </button>
          ))
        )}
      </nav>

      <div className="ops-sidebar-foot">
        <span className="row" style={{ gap: 6 }}>
          <span className="dot-live" />
          <span>{footerText || 'Sẵn sàng'}</span>
        </span>
        <span className="mono">v2.3</span>
      </div>
    </aside>
  );
}
