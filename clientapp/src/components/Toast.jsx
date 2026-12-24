import React from 'react';
import Icon from './Icons';

export default function Toast({ toasts, onDismiss }) {
  if (!toasts.length) return null;

  return (
    <div className="toast-stack" role="status" aria-live="polite">
      {toasts.map((t) => (
        <div key={t.id} className={`toast-item ${t.type === 'err' ? 'err' : 'ok'}`}>
          <span className="row" style={{ gap: 8, flexWrap: 'nowrap' }}>
            <Icon name={t.type === 'err' ? 'xCircle' : t.type === 'info' ? 'clock' : 'checkCircle'} size={16} />
            <span>{t.message}</span>
          </span>
          <button
            type="button"
            onClick={() => onDismiss(t.id)}
            aria-label="Đóng thông báo"
            style={{ background: 'transparent', border: 'none', color: '#cbd5e1', cursor: 'pointer', display: 'grid', placeItems: 'center' }}
          >
            <Icon name="x" size={14} />
          </button>
        </div>
      ))}
    </div>
  );
}
