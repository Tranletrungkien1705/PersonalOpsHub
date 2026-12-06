import React, { useEffect, useRef, useState } from 'react';

export default function CommandPalette({ open, onClose, commands }) {
  const [query, setQuery] = useState('');
  const inputRef = useRef(null);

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
    <div className="modal-bg" onClick={onClose}>
      <div className="modal cmd-modal" onClick={(e) => e.stopPropagation()}>
        <input
          ref={inputRef}
          className="cmd-input"
          placeholder="Gõ lệnh, tên trang, hoặc tác vụ muốn chạy ngay..."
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
                <span>{cmd.label}</span>
                <span className="badge secondary">{cmd.hint}</span>
              </button>
            ))
          )}
        </div>
      </div>
    </div>
  );
}
