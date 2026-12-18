import React, { useEffect, useState } from 'react';
import Icon from '../Icons';
import { api } from '../../api/client';

export default function SaveViewPopover({
  appCode = 'PersonalOpsHub',
  screenKey = 'dashboard',
  currentFilters = {},
  onApplyView,
  notify
}) {
  const [open, setOpen] = useState(false);
  const [views, setViews] = useState([]);
  const [name, setName] = useState('');
  const [isPinned, setIsPinned] = useState(true);
  const [busy, setBusy] = useState(false);

  async function loadViews() {
    try {
      const res = await api.savedViews.list(appCode, screenKey);
      setViews(res?.items || []);
    } catch (err) {
      notify?.(err.message, 'err');
    }
  }

  useEffect(() => {
    loadViews();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [appCode, screenKey]);

  async function handleSave(e) {
    e.preventDefault();
    if (!name.trim()) return;
    setBusy(true);
    try {
      await api.savedViews.save({
        appCode,
        screenKey,
        name: name.trim(),
        filtersJson: JSON.stringify(currentFilters || {}),
        isPinned
      });
      setName('');
      await loadViews();
      notify?.('Đã lưu góc nhìn bộ lọc vào hệ thống.', 'ok');
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setBusy(false);
    }
  }

  async function handleTogglePin(v) {
    try {
      await api.savedViews.pin(v.id, !v.isPinned);
      await loadViews();
    } catch (err) {
      notify?.(err.message, 'err');
    }
  }

  async function handleDelete(v) {
    try {
      await api.savedViews.remove(v.id);
      await loadViews();
      notify?.(`Đã xóa góc nhìn "${v.name}".`, 'ok');
    } catch (err) {
      notify?.(err.message, 'err');
    }
  }

  function applySaved(v) {
    let parsed = {};
    try {
      parsed = typeof v.filtersJson === 'string' ? JSON.parse(v.filtersJson) : (v.filters || {});
    } catch {
      parsed = {};
    }
    onApplyView?.(parsed, v);
    setOpen(false);
    notify?.(`Đã áp dụng góc nhìn "${v.name}".`, 'ok');
  }

  return (
    <div style={{ position: 'relative', display: 'inline-flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
      {views.filter((v) => v.isPinned).slice(0, 3).map((v) => (
        <button
          key={v.id}
          type="button"
          className="pill-tab"
          onClick={() => applySaved(v)}
          title={`Áp dụng Saved View: ${v.name}`}
        >
          <Icon name="pin" size={12} />
          <span>{v.name}</span>
        </button>
      ))}

      <button
        type="button"
        className="btn ghost xs"
        onClick={() => setOpen((x) => !x)}
        aria-expanded={open}
      >
        <Icon name="bookmark" size={13} />
        <span>Lưu góc nhìn ({views.length})</span>
      </button>

      {open && (
        <div
          className="card"
          style={{
            position: 'absolute',
            top: 'calc(100% + 6px)',
            right: 0,
            zIndex: 55,
            width: 'min(340px, 90vw)',
            margin: 0,
            boxShadow: 'var(--shadow-lg)'
          }}
        >
          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
            <strong style={{ fontSize: 13 }}>Góc nhìn đã lưu ({screenKey})</strong>
            <button type="button" className="btn gray xs" onClick={() => setOpen(false)}>
              <Icon name="x" size={13} />
            </button>
          </div>

          <form onSubmit={handleSave} style={{ display: 'flex', flexDirection: 'column', gap: 8, marginBottom: 10 }}>
            <input
              placeholder="Tên góc nhìn (VD: Kênh Shopee lãi cao)"
              value={name}
              onChange={(e) => setName(e.target.value)}
            />
            <div className="row" style={{ justifyContent: 'space-between' }}>
              <label className="row" style={{ gap: 6, margin: 0, cursor: 'pointer' }}>
                <input type="checkbox" checked={isPinned} onChange={(e) => setIsPinned(e.target.checked)} />
                <span>Ghim lên thanh lọc</span>
              </label>
              <button type="submit" className="btn xs" disabled={busy || !name.trim()}>
                <Icon name="plus" size={12} />
                <span>{busy ? 'Đang lưu...' : 'Lưu mới'}</span>
              </button>
            </div>
          </form>

          <div style={{ display: 'flex', flexDirection: 'column', gap: 6, maxHeight: 200, overflowY: 'auto' }}>
            {views.length === 0 ? (
              <div className="muted" style={{ fontSize: 12 }}>Chưa có góc nhìn nào được lưu cho màn hình này.</div>
            ) : (
              views.map((v) => (
                <div
                  key={v.id}
                  className="row"
                  style={{
                    justifyContent: 'space-between',
                    padding: '6px 8px',
                    borderRadius: 7,
                    background: 'var(--surface-subtle)',
                    border: '1px solid var(--border)'
                  }}
                >
                  <button
                    type="button"
                    onClick={() => applySaved(v)}
                    style={{
                      background: 'none',
                      border: 'none',
                      padding: 0,
                      textAlign: 'left',
                      fontFamily: 'inherit',
                      fontWeight: 600,
                      fontSize: 12.2,
                      color: 'var(--text)',
                      cursor: 'pointer',
                      flex: 1
                    }}
                  >
                    {v.name}
                  </button>
                  <div className="row" style={{ gap: 4 }}>
                    <button type="button" className="btn gray xs" onClick={() => handleTogglePin(v)} title={v.isPinned ? 'Bỏ ghim' : 'Ghim'}>
                      <Icon name="pin" size={12} filled={v.isPinned} />
                    </button>
                    <button type="button" className="btn danger-ghost xs" onClick={() => handleDelete(v)} title="Xóa">
                      <Icon name="trash" size={12} />
                    </button>
                  </div>
                </div>
              ))
            )}
          </div>
        </div>
      )}
    </div>
  );
}
