import React, { useEffect, useRef } from 'react';
import Icon from './Icons';

export default function DetailDrawer({
  open,
  onClose,
  eyebrow,
  title,
  subtitle,
  badge,
  size = 'md',
  subHeader = null,
  children,
  footer
}) {
  const backdropDown = useRef(false);

  useEffect(() => {
    if (!open) return undefined;
    function onKeyDown(e) {
      if (e.key === 'Escape') {
        onClose();
      }
    }
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [open, onClose]);

  if (!open) return null;

  const sizeClass = size === 'xl' ? 'size-xl' : size === 'lg' ? 'size-lg' : 'size-md';

  return (
    <div
      className="drawer-backdrop"
      role="presentation"
      onMouseDown={(e) => { backdropDown.current = e.target === e.currentTarget; }}
      onClick={(e) => {
        if (backdropDown.current && e.target === e.currentTarget) onClose?.();
        backdropDown.current = false;
      }}
    >
      <aside
        className={`drawer-panel ${sizeClass}`}
        role="dialog"
        aria-modal="true"
        aria-label={title || 'Chi tiết bản ghi'}
        onClick={(e) => e.stopPropagation()}
      >
        <div className="drawer-header">
          <div style={{ minWidth: 0, flex: 1 }}>
            <div className="row" style={{ gap: 6, marginBottom: 4 }}>
              {eyebrow && <span className="drawer-eyebrow">{eyebrow}</span>}
              {badge}
            </div>
            <h2 className="drawer-title">{title}</h2>
            {subtitle && <div className="drawer-subtitle">{subtitle}</div>}
          </div>
          <button
            type="button"
            className="btn gray xs drawer-close"
            onClick={onClose}
            aria-label="Đóng chi tiết"
            title="Đóng (ESC)"
          >
            <Icon name="x" size={16} />
          </button>
        </div>

        {subHeader}

        <div className="drawer-body">{children}</div>

        {footer && <div className="drawer-footer">{footer}</div>}
      </aside>
    </div>
  );
}
