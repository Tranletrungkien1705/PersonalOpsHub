import React, { useEffect, useState } from 'react';
import Icon from '../components/Icons';
import AiFreeTokenRouterPanel from '../components/AiFreeTokenRouterPanel';
import { api, fmtDate } from '../api/client';
import { safeHttpUrl } from '../utils/safety';
import { useVinaPageExport } from '../vinacore-ui';

const API_CATEGORIES = ['Tất cả', 'Bản đồ', 'Việc làm', 'Vĩ mô', 'Email', 'Hạ tầng & DB', 'Hàng đợi & Edge'];
const NOTE_CATEGORIES = ['Tất cả', 'Công việc', 'TMĐT', 'Tài chính', 'Checklist'];

export default function UtilitiesPage({ subView, notify }) {
  const [apis, setApis] = useState([]);
  const [category, setCategory] = useState('Tất cả');
  const [q, setQ] = useState('');
  const [notes, setNotes] = useState([]);
  const [noteCategoryFilter, setNoteCategoryFilter] = useState('Tất cả');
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

  const filteredNotes = notes.filter((n) => noteCategoryFilter === 'Tất cả' || n.category === noteCategoryFilter);

  useVinaPageExport(() => {
    const today = new Date().toISOString().slice(0, 10).replace(/-/g, '');
    if (subView === 'notes') {
      const payload = {
        title: 'Ghi chú & Checklist Cá nhân PersonalOps',
        subtitle: `Nhóm: ${noteCategoryFilter} · Tổng ${filteredNotes.length} ghi chú`,
        columns: ['Tiêu đề', 'Nhóm', 'Ghim Dashboard', 'Nội dung', 'Cập nhật'],
        rows: filteredNotes.map((n) => [n.title, n.category, n.isPinned ? 'Có' : 'Không', n.content || '', fmtDate(n.updatedAt || n.createdAt)])
      };
      return {
        title: payload.title,
        onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_GhiChu_${today}.xlsx` }),
        onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_GhiChu_${today}.pdf` })
      };
    }
    const payload = {
      title: 'Kho API & Dịch vụ Miễn phí ($0/tháng)',
      subtitle: `Nhóm: ${category} · Tổng ${apis.length} API`,
      columns: ['Tên dịch vụ', 'Nhóm', 'Yêu cầu Key', 'Giới hạn Free Tier', 'Endpoint', 'Ghi chú'],
      rows: apis.map((r) => [r.name, r.category, r.authRequired ? 'Cần Free Key' : 'Không cần Key', r.freeTierLimit, r.endpointUrl, r.notes || ''])
    };
    return {
      title: payload.title,
      onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_KhoApiMienPhi_${today}.xlsx` }),
      onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_KhoApiMienPhi_${today}.pdf` })
    };
  }, [subView, apis, filteredNotes, category, noteCategoryFilter]);

  return (
    <div data-view={subView}>
      {subView === 'free-apis' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="key" size={20} />
                <span>Kho API &amp; Dịch vụ Miễn phí $0/tháng ({apis.length})</span>
              </h1>
              <p className="view-subtitle">
                Cấu hình bộ định tuyến Token AI Miễn phí đa nhà cung cấp + danh mục tài nguyên miễn phí (Bản đồ, Việc làm, Vĩ mô, CloudAMQP, Cloudflare, Brevo/Resend, Neon).
              </p>
            </div>
            <div className="row">
              <span className="badge success">Curated Free-Tier Stack</span>
            </div>
          </div>

          <AiFreeTokenRouterPanel notify={notify} />

          <div className="card">
            <div className="pill-tabs" role="tablist" aria-label="Nhóm API miễn phí">
              {API_CATEGORIES.map((c) => (
                <button
                  key={c}
                  type="button"
                  className={`pill-tab ${category === c ? 'active' : ''}`}
                  onClick={() => setCategory(c)}
                >
                  {c}
                </button>
              ))}
            </div>

            <div className="filter-bar">
              <div className="f-item">
                <label htmlFor="api-search">Tìm API / Dịch vụ</label>
                <input
                  id="api-search"
                  value={q}
                  onChange={(e) => setQ(e.target.value)}
                  onKeyDown={(e) => e.key === 'Enter' && loadAll()}
                  placeholder="VD: OpenFreeMap, MapTiler, CloudAMQP, Brevo..."
                />
              </div>
              <button type="button" className="btn ghost" onClick={loadAll}>
                <Icon name="search" size={14} />
                <span>Lọc</span>
              </button>
            </div>

            <div className="api-grid">
              {apis.map((r) => {
                const docsHref = safeHttpUrl(r.docsUrl);
                return (
                  <div key={r.id} className="api-card">
                    <div className="row" style={{ justifyContent: 'space-between', flexWrap: 'nowrap' }}>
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
                        aria-label={r.isFavorite ? 'Bỏ yêu thích' : 'Đánh dấu yêu thích'}
                        title="Đánh dấu yêu thích"
                      >
                        <Icon name="star" size={14} filled={Boolean(r.isFavorite)} />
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
                        <Icon name="copy" size={12} />
                        <span>Copy URL</span>
                      </button>
                      {docsHref ? (
                        <a className="btn gray xs" href={docsHref} target="_blank" rel="noopener noreferrer">
                          <span>Tài liệu</span>
                          <Icon name="externalLink" size={12} />
                        </a>
                      ) : (
                        <span className="badge secondary">Docs nội bộ</span>
                      )}
                    </div>
                  </div>
                );
              })}
            </div>
          </div>
        </>
      )}

      {subView === 'notes' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="stickyNote" size={20} />
                <span>Ghi chú &amp; Checklist Cá nhân ({filteredNotes.length})</span>
              </h1>
              <p className="view-subtitle">
                Lưu nhanh checklist vận hành sáng, công thức tính giá và mục tiêu thu nhập. Ghim ghi chú quan trọng lên Dashboard.
              </p>
            </div>
          </div>

          <div className="dash-grid-2">
            <form className="card" style={{ marginBottom: 0 }} onSubmit={addNote}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="plus" size={16} />
                  <span>Tạo Ghi chú mới</span>
                </h2>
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
                <textarea required rows="5" value={noteForm.content} onChange={(e) => setNoteForm({ ...noteForm, content: e.target.value })} placeholder="Ghi nhanh checklist, công thức, hoặc link tài liệu..." />
              </div>
              <div className="row" style={{ justifyContent: 'space-between', marginTop: 12 }}>
                <div className="row">
                  <input id="pinNote" type="checkbox" checked={noteForm.isPinned} onChange={(e) => setNoteForm({ ...noteForm, isPinned: e.target.checked })} />
                  <label htmlFor="pinNote" style={{ margin: 0 }}>Ghim lên Dashboard</label>
                </div>
                <button type="submit" className="btn">
                  <Icon name="plus" size={14} />
                  <span>Lưu ghi chú</span>
                </button>
              </div>
            </form>

            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="pin" size={16} />
                  <span>Sổ Ghi chú &amp; Checklist ({filteredNotes.length})</span>
                </h2>
              </div>

              <div className="pill-tabs" role="tablist" aria-label="Lọc nhóm ghi chú">
                {NOTE_CATEGORIES.map((cat) => (
                  <button
                    key={cat}
                    type="button"
                    className={`pill-tab ${noteCategoryFilter === cat ? 'active' : ''}`}
                    onClick={() => setNoteCategoryFilter(cat)}
                  >
                    {cat}
                  </button>
                ))}
              </div>

              <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
                {filteredNotes.map((n) => (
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
                          <Icon name="pin" size={12} />
                          <span>{n.isPinned ? 'Bỏ ghim' : 'Ghim'}</span>
                        </button>
                        <button type="button" className="btn danger-ghost xs" onClick={() => removeNote(n.id)} aria-label="Xóa ghi chú">
                          <Icon name="trash" size={12} />
                        </button>
                      </div>
                    </div>
                    <div style={{ fontSize: 12.5, marginTop: 6, whiteSpace: 'pre-line', color: 'var(--text-secondary)' }}>{n.content}</div>
                  </div>
                ))}
              </div>
            </div>
          </div>
        </>
      )}
    </div>
  );
}
