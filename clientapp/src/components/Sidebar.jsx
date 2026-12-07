import React, { useState } from 'react';
import Icon from './Icons';

export default function Sidebar({ title, items, activeSub, onSelectSub, collapsed, onToggleCollapse, footerText }) {
  const [filter, setFilter] = useState('');

  const filtered = items.filter((item) =>
    !filter.trim() || item.label.toLowerCase().includes(filter.trim().toLowerCase())
  );

  return (
    <aside className={`ops-sidebar ${collapsed ? 'collapsed' : ''}`}>
      <div className="ops-sidebar-head">
        <span className="ops-sidebar-title">{title}</span>
        <button
          type="button"
          className="ops-collapse-btn"
          onClick={onToggleCollapse}
          aria-label={collapsed ? 'Mở rộng thanh điều hướng' : 'Thu gọn thanh điều hướng'}
          title={collapsed ? 'Mở rộng menu' : 'Thu gọn menu'}
        >
          <Icon name={collapsed ? 'chevronRight' : 'chevronLeft'} size={15} />
        </button>
      </div>

      {!collapsed && (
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
      )}

      <nav className="ops-subnav" aria-label={title}>
        {filtered.map((item) => (
          <button
            key={item.id}
            type="button"
            data-subview={item.id}
            className={`ops-sublink ${activeSub === item.id ? 'active' : ''}`}
            onClick={() => onSelectSub(item.id)}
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
        ))}
      </nav>

      {!collapsed && (
        <div className="ops-sidebar-foot">
          <span className="row" style={{ gap: 6 }}>
            <span className="dot-live" />
            <span>{footerText || 'Sẵn sàng'}</span>
          </span>
          <span className="mono">v2.3</span>
        </div>
      )}
    </aside>
  );
}
