import React, { useState } from 'react';

export default function Sidebar({ title, items, activeSub, onSelectSub, collapsed, onToggleCollapse, footerText }) {
  const [filter, setFilter] = useState('');

  const filtered = items.filter((item) =>
    !filter.trim() || item.label.toLowerCase().includes(filter.trim().toLowerCase())
  );

  return (
    <aside className={`ecore-sidebar ${collapsed ? 'collapsed' : ''}`}>
      <div className="ecore-sidebar-head">
        <span className="ecore-sidebar-title">{title}</span>
        <button
          type="button"
          className="ecore-collapse-btn"
          onClick={onToggleCollapse}
          title={collapsed ? 'Mở rộng menu' : 'Thu gọn menu'}
        >
          {collapsed ? '»' : '«'}
        </button>
      </div>

      {!collapsed && (
        <div className="ecore-sidebar-search">
          <input
            type="text"
            placeholder="Lọc mục con..."
            value={filter}
            onChange={(e) => setFilter(e.target.value)}
          />
        </div>
      )}

      <div className="ecore-subnav">
        {filtered.map((item) => (
          <button
            key={item.id}
            type="button"
            className={`ecore-sublink ${activeSub === item.id ? 'active' : ''}`}
            onClick={() => onSelectSub(item.id)}
            title={item.label}
          >
            <div className="ecore-sublink-left">
              <span aria-hidden="true">{item.icon}</span>
              <span>{item.label}</span>
            </div>
            {item.count !== undefined && (
              <span className="ecore-sublink-count">{item.count}</span>
            )}
          </button>
        ))}
      </div>

      {!collapsed && (
        <div className="ecore-sidebar-foot">
          <span>
            <span className="dot-live" /> {footerText || 'Sẵn sàng'}
          </span>
          <span className="mono">v1.0</span>
        </div>
      )}
    </aside>
  );
}
