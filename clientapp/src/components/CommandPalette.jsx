import React, { useEffect, useRef, useState } from 'react';
import Icon from './Icons';

export default function CommandPalette({ open, onClose, commands }) {
  const [query, setQuery] = useState('');
  const inputRef = useRef(null);
  const backdropDown = useRef(false);

  useEffect(() => {
    if (open) {
      setQuery('');
      setTimeout(() => inputRef.current?.focus(), 30);
    }
  }, [open]);

  if (!open) return null;

  const list = commands.filter((c) =>
    !query.trim() ||
    c.label.toLowerCase().includes(query.trim().toLowerCase()) ||
    (c.hint || '').toLowerCase().includes(query.trim().toLowerCase())
  );

  return (
    <div
      className="modal-bg"
      onMouseDown={(e) => { backdropDown.current = e.target === e.currentTarget; }}
      onClick={(e) => {
        if (backdropDown.current && e.target === e.currentTarget) onClose?.();
        backdropDown.current = false;
      }}
    >
      <div className="modal cmd-modal" onClick={(e) => e.stopPropagation()} role="dialog" aria-modal="true" aria-label="Bảng lệnh nhanh">
        <div className="cmd-head">
          <Icon name="search" size={16} className="muted" />
          <input
            ref={inputRef}
            className="cmd-input"
            placeholder="Gõ lệnh, tên màn hình hoặc nghiệp vụ..."
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === 'Escape') onClose();
              if (e.key === 'Enter' && list.length > 0) {
                list[0].action();
                onClose();
              }
            }}
          />
          <button type="button" className="btn gray xs" onClick={onClose} aria-label="Đóng">
            <Icon name="x" size={14} />
          </button>
        </div>
        <div className="cmd-list">
          {list.length === 0 ? (
            <div className="muted" style={{ padding: 14 }}>Không tìm thấy lệnh phù hợp.</div>
          ) : (
            list.map((cmd) => (
              <button
                key={cmd.id}
                type="button"
                className="cmd-item"
                onClick={() => {
                  cmd.action();
                  onClose();
                }}
              >
                <span className="row" style={{ gap: 8 }}>
                  <Icon name={cmd.iconName || 'zap'} size={15} />
                  <span>{cmd.label}</span>
                </span>
                <span className="badge secondary">{cmd.hint}</span>
              </button>
            ))
          )}
        </div>
      </div>
    </div>
  );
}
