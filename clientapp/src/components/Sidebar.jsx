import React, { useState } from 'react';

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
          title={collapsed ? 'Mở rộng menu' : 'Thu gọn menu'}
        >
          {collapsed ? '»' : '«'}
        </button>
      </div>

      {!collapsed && (
        <div className="ops-sidebar-search">
          <input
            type="text"
            placeholder="Lọc mục con..."
            value={filter}
            onChange={(e) => setFilter(e.target.value)}
          />
        </div>
      )}

      <div className="ops-subnav">
        {filtered.map((item) => (
          <button
            key={item.id}
            type="button"
            className={`ops-sublink ${activeSub === item.id ? 'active' : ''}`}
            onClick={() => onSelectSub(item.id)}
            title={item.label}
          >
            <div className="ops-sublink-left">
              <span aria-hidden="true">{item.icon}</span>
              <span>{item.label}</span>
            </div>
            {item.count !== undefined && (
              <span className="ops-sublink-count">{item.count}</span>
            )}
          </button>
        ))}
      </div>

      {!collapsed && (
        <div className="ops-sidebar-foot">
          <span>
            <span className="dot-live" /> {footerText || 'Sẵn sàng'}
          </span>
          <span className="mono">v1.0</span>
        </div>
      )}
    </aside>
  );
}
