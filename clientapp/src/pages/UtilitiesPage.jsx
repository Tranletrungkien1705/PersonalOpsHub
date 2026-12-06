import React, { useEffect, useState } from 'react';
import { api, fmtDate } from '../api/client';

const API_CATEGORIES = ['Tất cả', 'Bản đồ', 'Việc làm', 'Vĩ mô', 'Email', 'Hạ tầng & DB', 'Hàng đợi & Edge'];

export default function UtilitiesPage({ subView, notify }) {
  const [apis, setApis] = useState([]);
  const [category, setCategory] = useState('Tất cả');
  const [q, setQ] = useState('');
  const [notes, setNotes] = useState([]);
  const [noteForm, setNoteForm] = useState({ title: '', category: 'Công việc', content: '', isPinned: true });

  async function loadAll() {
    try {
      const [a, n] = await Promise.all([api.getFreeApis(category, q), api.getNotes('')]);
      setApis(a || []);
      setNotes(n || []);
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  useEffect(() => {
    loadAll();
  }, [category]);

  async function copyEndpoint(text, name) {
    try {
      await navigator.clipboard.writeText(text);
      notify(`Đã copy endpoint của ${name}`, 'ok');
    } catch {
      notify(`Endpoint: ${text}`, 'ok');
    }
  }

  async function toggleFavorite(id) {
    try {
      await api.toggleApiFavorite(id);
      await loadAll();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function addNote(e) {
    e.preventDefault();
    try {
      await api.createNote(noteForm);
      notify('Đã lưu ghi chú nhanh.', 'ok');
      setNoteForm({ title: '', category: 'Công việc', content: '', isPinned: false });
      await loadAll();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function togglePin(id) {
    try {
      await api.toggleNotePin(id);
      await loadAll();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function removeNote(id) {
    try {
      await api.deleteNote(id);
      notify('Đã xóa ghi chú.', 'ok');
      await loadAll();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  const showApis = subView !== 'notes';
  const showNotes = subView !== 'free-apis';

  return (
    <div>
      {showApis && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">🔑 Kho API &amp; Dịch vụ Miễn phí ($0/tháng) ({apis.length})</h2>
            <span className="badge success">Bản đồ · CloudAMQP · Cloudflare · Brevo/Resend · Neon</span>
          </div>

          <div className="filter-bar">
            <div className="f-item">
              <label>Tìm API / Dịch vụ</label>
              <input
                value={q}
                onChange={(e) => setQ(e.target.value)}
                onKeyDown={(e) => e.key === 'Enter' && loadAll()}
                placeholder="VD: OpenFreeMap, MapTiler, CloudAMQP, Brevo..."
              />
            </div>
            <div className="f-item" style={{ maxWidth: 230 }}>
              <label>Nhóm dịch vụ</label>
              <select value={category} onChange={(e) => setCategory(e.target.value)}>
                {API_CATEGORIES.map((c) => <option key={c} value={c}>{c}</option>)}
              </select>
            </div>
            <button type="button" className="btn ghost" onClick={loadAll}>Lọc</button>
          </div>

          <div className="api-grid">
            {apis.map((r) => (
              <div key={r.id} className="api-card">
                <div className="row" style={{ justifyContent: 'space-between' }}>
                  <div>
                    <strong style={{ fontSize: 14 }}>{r.name}</strong>
                    <div className="row" style={{ marginTop: 4 }}>
                      <span className="badge primary">{r.category}</span>
                      <span className={`badge ${r.authRequired ? 'warning' : 'success'}`}>
                        {r.authRequired ? 'Cần Free Key' : 'Không cần Key'}
                      </span>
                    </div>
                  </div>
                  <button
                    type="button"
                    className="btn gray xs"
                    onClick={() => toggleFavorite(r.id)}
                    title="Đánh dấu yêu thích"
                  >
                    {r.isFavorite ? '★' : '☆'}
                  </button>
                </div>

                <div style={{ fontSize: 12.2, fontWeight: 600, color: 'var(--ok)' }}>{r.freeTierLimit}</div>
                <div className="muted" style={{ fontSize: 12 }}>{r.notes}</div>
                <div className="code-box" title={r.endpointUrl}>{r.endpointUrl}</div>

                <div className="row" style={{ justifyContent: 'space-between', marginTop: 'auto' }}>
                  <button
                    type="button"
                    className="btn ghost xs"
                    onClick={() => copyEndpoint(r.endpointUrl, r.name)}
                  >
                    Copy Endpoint
                  </button>
                  <a className="btn gray xs" href={r.docsUrl} target="_blank" rel="noreferrer">
                    Tài liệu / Đăng ký ↗
                  </a>
                </div>
              </div>
            ))}
          </div>
        </div>
      )}

      {showNotes && (
        <div className="dash-grid-2">
          <form className="card" style={{ marginBottom: 0 }} onSubmit={addNote}>
            <div className="card-header">
              <h2 className="card-title">📝 Thêm Ghi chú nhanh cá nhân</h2>
            </div>
            <div className="form-grid">
              <div>
                <label>Tiêu đề</label>
                <input required value={noteForm.title} onChange={(e) => setNoteForm({ ...noteForm, title: e.target.value })} placeholder="VD: Ý tưởng gói combo Shopee" />
              </div>
              <div>
                <label>Nhóm</label>
                <select value={noteForm.category} onChange={(e) => setNoteForm({ ...noteForm, category: e.target.value })}>
                  <option>Công việc</option>
                  <option>TMĐT</option>
                  <option>Tài chính</option>
                  <option>Checklist</option>
                </select>
              </div>
            </div>
            <div style={{ marginTop: 10 }}>
              <label>Nội dung ghi chú</label>
              <textarea required rows="4" value={noteForm.content} onChange={(e) => setNoteForm({ ...noteForm, content: e.target.value })} placeholder="Ghi nhanh checklist, công thức, hoặc link tài liệu..." />
            </div>
            <div className="row" style={{ justifyContent: 'space-between', marginTop: 10 }}>
              <div className="row">
                <input id="pinNote" type="checkbox" checked={noteForm.isPinned} onChange={(e) => setNoteForm({ ...noteForm, isPinned: e.target.checked })} />
                <label htmlFor="pinNote" style={{ margin: 0 }}>Ghim lên Dashboard</label>
              </div>
              <button type="submit" className="btn">Lưu ghi chú</button>
            </div>
          </form>

          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h2 className="card-title">📌 Sổ Ghi chú Cá nhân ({notes.length})</h2>
            </div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
              {notes.map((n) => (
                <div
                  key={n.id}
                  style={{
                    padding: '11px 13px',
                    borderRadius: 10,
                    border: n.isPinned ? '1px solid var(--brand-border)' : '1px solid var(--border)',
                    background: n.isPinned ? 'var(--brand-soft)' : '#fff'
                  }}
                >
                  <div className="row" style={{ justifyContent: 'space-between' }}>
                    <div className="row">
                      <strong>{n.title}</strong>
                      <span className="badge secondary">{n.category}</span>
                      {n.isPinned && <span className="badge primary">Đã ghim</span>}
                    </div>
                    <div className="row">
                      <span className="muted mono" style={{ fontSize: 11 }}>{fmtDate(n.updatedAt)}</span>
                      <button type="button" className="btn gray xs" onClick={() => togglePin(n.id)}>
                        {n.isPinned ? 'Bỏ ghim' : 'Ghim'}
                      </button>
                      <button type="button" className="btn gray xs" onClick={() => removeNote(n.id)}>Xóa</button>
                    </div>
                  </div>
                  <div style={{ fontSize: 12.5, marginTop: 6, whiteSpace: 'pre-line', color: 'var(--text-secondary)' }}>{n.content}</div>
                </div>
              ))}
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
