import React, { useEffect, useRef, useState } from 'react';
import Icon from '../Icons';
import { api, fmtDate } from '../../api/client';

export default function ShareSnapshotModal({
  open,
  onClose,
  defaultTitle = 'Ảnh chụp Báo cáo BI',
  scope = 'dashboard',
  filters = {},
  payload = {},
  notify
}) {
  const backdropDown = useRef(false);
  const [title, setTitle] = useState(defaultTitle);
  const [expiresInHours, setExpiresInHours] = useState(24);
  const [busy, setBusy] = useState(false);
  const [created, setCreated] = useState(null);
  const [previewData, setPreviewData] = useState(null);

  useEffect(() => {
    if (!open) return;
    setTitle(defaultTitle);
    setCreated(null);
    setPreviewData(null);
  }, [open, defaultTitle]);

  if (!open) return null;

  async function handleCreate(e) {
    e.preventDefault();
    setBusy(true);
    try {
      const res = await api.bi.createSnapshot({
        title: title.trim() || defaultTitle,
        scope,
        filters,
        payload,
        expiresInHours: Number(expiresInHours)
      });
      setCreated(res);
      notify?.('Đã tạo liên kết ảnh chụp BI ký HMAC có thời hạn.', 'ok');
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setBusy(false);
    }
  }

  async function handleCopy() {
    if (!created?.shareUrl) return;
    const fullUrl = `${window.location.origin}${created.shareUrl}`;
    try {
      await navigator.clipboard.writeText(fullUrl);
      notify?.('Đã sao chép liên kết Snapshot chỉ đọc.', 'ok');
    } catch {
      notify?.(`Liên kết: ${fullUrl}`, 'ok');
    }
  }

  async function handlePreview() {
    if (!created?.token) return;
    try {
      const res = await api.bi.getSnapshot(created.token);
      setPreviewData(res);
    } catch (err) {
      notify?.(err.message, 'err');
    }
  }

  return (
    <div
      className="modal-bg"
      role="presentation"
      onMouseDown={(e) => { backdropDown.current = e.target === e.currentTarget; }}
      onClick={(e) => {
        if (backdropDown.current && e.target === e.currentTarget) onClose?.();
        backdropDown.current = false;
      }}
    >
      <div className="modal" role="dialog" aria-modal="true" aria-label="Chia sẻ Ảnh chụp Báo cáo HMAC" onClick={(e) => e.stopPropagation()}>
        <div className="modal-head">
          <h2 className="row" style={{ gap: 8 }}>
            <Icon name="lock" size={16} />
            <span>Chia sẻ Ảnh chụp Báo cáo BI (Ký HMAC · Chỉ đọc)</span>
          </h2>
          <button type="button" className="btn gray xs" onClick={onClose} aria-label="Đóng">
            <Icon name="x" size={15} />
          </button>
        </div>

        <form onSubmit={handleCreate}>
          <div className="modal-body">
            <div className="form-grid">
              <div style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="snap-title">Tiêu đề ảnh chụp</label>
                <input
                  id="snap-title"
                  required
                  value={title}
                  onChange={(e) => setTitle(e.target.value)}
                />
              </div>

              <div>
                <label htmlFor="snap-ttl">Thời hạn hiệu lực (giờ)</label>
                <select
                  id="snap-ttl"
                  value={expiresInHours}
                  onChange={(e) => setExpiresInHours(Number(e.target.value))}
                >
                  <option value={1}>1 giờ</option>
                  <option value={24}>24 giờ</option>
                  <option value={72}>3 ngày (72 giờ)</option>
                  <option value={168}>7 ngày (168 giờ)</option>
                </select>
              </div>

              <div>
                <label>Phạm vi dữ liệu</label>
                <input value={scope} readOnly />
              </div>
            </div>

            {created && (
              <div className="drawer-section" style={{ marginTop: 14 }}>
                <div className="drawer-section-title">Liên kết Snapshot đã ký HMAC-SHA256</div>
                <div className="code-box" style={{ marginBottom: 8 }}>
                  {`${window.location.origin}${created.shareUrl}`}
                </div>
                <div className="row" style={{ justifyContent: 'space-between', fontSize: 12 }}>
                  <span className="muted">Mã: <strong className="mono">{created.snapshotCode}</strong> · Hết hạn: {fmtDate(created.expiresAtUtc)}</span>
                  <div className="row" style={{ gap: 6 }}>
                    <button type="button" className="btn ghost xs" onClick={handleCopy}>
                      <Icon name="copy" size={13} />
                      <span>Sao chép Link</span>
                    </button>
                    <button type="button" className="btn ghost xs" onClick={handlePreview}>
                      <Icon name="eye" size={13} />
                      <span>Kiểm tra Token</span>
                    </button>
                  </div>
                </div>
                {previewData && (
                  <pre className="console-pre" style={{ marginTop: 10, maxHeight: 180, overflow: 'auto' }}>
                    {JSON.stringify(previewData, null, 2)}
                  </pre>
                )}
              </div>
            )}
          </div>

          <div className="modal-foot">
            <button type="button" className="btn ghost" onClick={onClose}>Đóng</button>
            <button type="submit" className="btn" disabled={busy}>
              <Icon name="shieldCheck" size={14} />
              <span>{busy ? 'Đang ký HMAC...' : 'Tạo Link Snapshot HMAC'}</span>
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
