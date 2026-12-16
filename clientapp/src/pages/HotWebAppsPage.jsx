import React, { useCallback, useEffect, useMemo, useState } from 'react';
import Icon from '../components/Icons';
import { api, fmtDate } from '../api/client';
import { safeHttpUrl } from '../utils/safety';
import {
  VinaEmptyState,
  VinaKpiStrip,
  VinaListToolbar,
  VinaSavedViewsBar,
  VinaSkeletonTable,
  useVinaPageExport
} from '../vinacore-ui';

const CATEGORIES = [
  'Tất cả',
  'UI/UX Admin',
  'CRM & SaaS',
  'AI & Copilot',
  'E-Commerce',
  'Workflow & Kanban',
  'DevTools & Infra',
  'BI & Analytics'
];

const LANGUAGES = ['Tất cả', 'TypeScript', 'JavaScript', 'C#', 'Go', 'Python', 'Rust'];

const STATUS_META = {
  watching: { label: 'Đang theo dõi', cls: 'info' },
  analyzing: { label: 'Đang phân tích', cls: 'warning' },
  applied: { label: 'Đã áp dụng', cls: 'success' },
  archived: { label: 'Lưu trữ', cls: 'secondary' }
};

const EMPTY_FORM = {
  name: '',
  repoFullName: '',
  liveUrl: '',
  category: 'UI/UX Admin',
  stars: 0,
  techStack: '',
  smoothnessLogic: '',
  applyToVinaCoreApps: '',
  source: 'User Submitted',
  status: 'watching',
  isBookmarked: false,
  notes: ''
};

function fmtStars(n) {
  const num = Number(n || 0);
  if (num >= 1000) return `${(num / 1000).toFixed(1).replace(/\.0$/, '')}k`;
  return String(num);
}

export default function HotWebAppsPage({ subView = 'watchlist', notify, onAnyChange }) {
  const [items, setItems] = useState([]);
  const [kpis, setKpis] = useState({
    totalItems: 0,
    watchingCount: 0,
    analyzingCount: 0,
    appliedCount: 0,
    bookmarkedCount: 0,
    totalStars: 0
  });
  const [loading, setLoading] = useState(true);

  // Watchlist Filters
  const [q, setQ] = useState('');
  const [category, setCategory] = useState('Tất cả');
  const [statusTab, setStatusTab] = useState('all'); // all | watching | analyzing | applied | bookmarked

  // Live GitHub Scanner
  const [scanQuery, setScanQuery] = useState('');
  const [scanCategory, setScanCategory] = useState('UI/UX Admin');
  const [scanLang, setScanLang] = useState('TypeScript');
  const [scanMinStars, setScanMinStars] = useState(2000);
  const [scanBusy, setScanBusy] = useState(false);
  const [scanResult, setScanResult] = useState(null);
  const [savingRepo, setSavingRepo] = useState('');

  // Quick-add / Edit Modal
  const [modalOpen, setModalOpen] = useState(false);
  const [editingItem, setEditingItem] = useState(null);
  const [form, setForm] = useState(EMPTY_FORM);
  const [submitting, setSubmitting] = useState(false);

  const loadData = useCallback(async ({ force = false } = {}) => {
    setLoading(true);
    try {
      const res = await api.hotWebApps.list(
        {
          q: q.trim() || undefined,
          category: category !== 'Tất cả' ? category : undefined,
          status: statusTab !== 'all' && statusTab !== 'bookmarked' ? statusTab : undefined,
          bookmarkedOnly: statusTab === 'bookmarked' ? 'true' : undefined
        },
        { force }
      );
      setItems(Array.isArray(res?.items) ? res.items : []);
      if (res?.kpis) setKpis(res.kpis);
    } catch (err) {
      notify?.(err.message || 'Không thể tải Radar Web/App Hot.', 'err');
    } finally {
      setLoading(false);
    }
  }, [q, category, statusTab, notify]);

  useEffect(() => {
    loadData();
  }, [loadData]);

  const currentFilters = useMemo(() => ({
    q,
    category: category === 'Tất cả' ? '' : category,
    statusTab: statusTab === 'all' ? '' : statusTab
  }), [q, category, statusTab]);

  const resetFilters = () => {
    setQ('');
    setCategory('Tất cả');
    setStatusTab('all');
  };

  const applySavedFilters = (f = {}) => {
    setQ(f.q || '');
    setCategory(f.category || 'Tất cả');
    setStatusTab(f.statusTab || 'all');
  };

  const kpiItems = useMemo(() => [
    {
      key: 'all',
      label: 'Tổng Web/App chuẩn mẫu',
      value: kpis.totalItems,
      delta: `${fmtStars(kpis.totalStars)} ★ cộng gộp`,
      deltaType: 'up',
      subtext: 'Kho benchmark mượt mà',
      tone: 'brand',
      active: statusTab === 'all' && category === 'Tất cả',
      onClick: resetFilters
    },
    {
      key: 'analyzing',
      label: 'Đang phân tích logic',
      value: kpis.analyzingCount,
      delta: `${kpis.watchingCount} đang theo dõi`,
      deltaType: 'up',
      subtext: 'Mổ xẻ UX & kiến trúc',
      tone: 'warning',
      active: statusTab === 'analyzing',
      onClick: () => setStatusTab((prev) => (prev === 'analyzing' ? 'all' : 'analyzing'))
    },
    {
      key: 'applied',
      label: 'Đã áp dụng vào VinaCore',
      value: kpis.appliedCount,
      delta: 'Đã ship UI-Kit',
      deltaType: 'up',
      subtext: 'Kế thừa thực tế',
      tone: 'success',
      active: statusTab === 'applied',
      onClick: () => setStatusTab((prev) => (prev === 'applied' ? 'all' : 'applied'))
    },
    {
      key: 'bookmarked',
      label: 'Đã ghim / Ưu tiên',
      value: kpis.bookmarkedCount,
      delta: 'Top mẫu cốt lõi',
      deltaType: 'up',
      subtext: 'Đánh dấu quan trọng',
      tone: 'info',
      active: statusTab === 'bookmarked',
      onClick: () => setStatusTab((prev) => (prev === 'bookmarked' ? 'all' : 'bookmarked'))
    }
  ], [kpis, statusTab, category]);

  const savedViewPresets = useMemo(() => [
    { id: 'sv-ui', name: 'UI/UX Admin', filters: { category: 'UI/UX Admin' } },
    { id: 'sv-crm', name: 'CRM & SaaS', filters: { category: 'CRM & SaaS' } },
    { id: 'sv-ai', name: 'AI & Copilot', filters: { category: 'AI & Copilot' } },
    { id: 'sv-applied', name: 'Đã áp dụng VinaCore', filters: { statusTab: 'applied' }, count: kpis.appliedCount },
    { id: 'sv-bookmarked', name: 'Đã ghim', filters: { statusTab: 'bookmarked' }, count: kpis.bookmarkedCount }
  ], [kpis]);

  const handleScanGithub = async (e) => {
    if (e) e.preventDefault();
    setScanBusy(true);
    try {
      const res = await api.hotWebApps.scanGithub({
        query: scanQuery.trim() || undefined,
        category: scanCategory !== 'Tất cả' ? scanCategory : undefined,
        minStars: Number(scanMinStars || 1000),
        language: scanLang !== 'Tất cả' ? scanLang : undefined
      });
      setScanResult(res);
      notify?.(`Đã quét ${res?.count || 0} dự án hot từ ${res?.source || 'GitHub Live'}.`, 'ok');
    } catch (err) {
      notify?.(err.message || 'Quét GitHub thất bại.', 'err');
    } finally {
      setScanBusy(false);
    }
  };

  const handleQuickSaveRepo = async (repo) => {
    setSavingRepo(repo.repoFullName || repo.name);
    try {
      await api.hotWebApps.create({
        name: repo.name,
        repoFullName: repo.repoFullName || '',
        liveUrl: repo.liveUrl || repo.githubUrl || '',
        category: repo.category || 'UI/UX Admin',
        stars: Number(repo.stars || 0),
        techStack: repo.techStack || '',
        smoothnessLogic: repo.smoothnessLogic || '',
        applyToVinaCoreApps: repo.applyToVinaCoreApps || '',
        source: 'GitHub Live',
        status: 'watching',
        isBookmarked: false,
        notes: repo.description || ''
      });
      setScanResult((prev) => prev ? {
        ...prev,
        items: (prev.items || []).map((x) =>
          x.repoFullName === repo.repoFullName ? { ...x, alreadySaved: true } : x
        )
      } : prev);
      notify?.(`Đã lưu "${repo.name}" vào danh sách theo dõi.`, 'ok');
      await loadData({ force: true });
      onAnyChange?.();
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setSavingRepo('');
    }
  };

  const handleChangeStatus = async (item, nextStatus) => {
    try {
      await api.hotWebApps.update(item.id, {
        name: item.name,
        repoFullName: item.repoFullName,
        liveUrl: item.liveUrl,
        category: item.category,
        stars: item.stars,
        techStack: item.techStack,
        smoothnessLogic: item.smoothnessLogic,
        applyToVinaCoreApps: item.applyToVinaCoreApps,
        source: item.source,
        status: nextStatus,
        isBookmarked: item.isBookmarked,
        notes: item.notes
      });
      notify?.(`Đã chuyển "${item.name}" sang trạng thái "${STATUS_META[nextStatus]?.label || nextStatus}".`, 'ok');
      await loadData({ force: true });
    } catch (err) {
      notify?.(err.message, 'err');
    }
  };

  const handleToggleBookmark = async (item) => {
    try {
      await api.hotWebApps.toggleBookmark(item.id);
      await loadData({ force: true });
    } catch (err) {
      notify?.(err.message, 'err');
    }
  };

  const handleDelete = async (item) => {
    if (!window.confirm(`Xóa "${item.name}" khỏi Radar Web/App Hot?`)) return;
    try {
      await api.hotWebApps.remove(item.id);
      notify?.(`Đã xóa "${item.name}".`, 'ok');
      await loadData({ force: true });
      onAnyChange?.();
    } catch (err) {
      notify?.(err.message, 'err');
    }
  };

  const openCreateModal = () => {
    setEditingItem(null);
    setForm(EMPTY_FORM);
    setModalOpen(true);
  };

  const openEditModal = (item) => {
    setEditingItem(item);
    setForm({
      name: item.name || '',
      repoFullName: item.repoFullName || '',
      liveUrl: item.liveUrl || '',
      category: item.category || 'UI/UX Admin',
      stars: Number(item.stars || 0),
      techStack: item.techStack || '',
      smoothnessLogic: item.smoothnessLogic || '',
      applyToVinaCoreApps: item.applyToVinaCoreApps || '',
      source: item.source || 'User Submitted',
      status: item.status || 'watching',
      isBookmarked: Boolean(item.isBookmarked),
      notes: item.notes || ''
    });
    setModalOpen(true);
  };

  const handleSaveForm = async (e) => {
    e.preventDefault();
    if (!form.name.trim()) {
      notify?.('Vui lòng nhập tên Web/App.', 'err');
      return;
    }
    setSubmitting(true);
    try {
      const payload = {
        ...form,
        stars: Number(form.stars || 0)
      };
      if (editingItem) {
        await api.hotWebApps.update(editingItem.id, payload);
        notify?.(`Đã cập nhật "${form.name}".`, 'ok');
      } else {
        await api.hotWebApps.create(payload);
        notify?.(`Đã thêm "${form.name}" vào Radar theo dõi.`, 'ok');
      }
      setModalOpen(false);
      await loadData({ force: true });
      onAnyChange?.();
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setSubmitting(false);
    }
  };

  useVinaPageExport(() => {
    const today = new Date().toISOString().slice(0, 10).replace(/-/g, '');
    const payload = {
      title: 'Radar Web/App Hot & Bí quyết UX mượt mà · VinaCore',
      subtitle: `Nhóm: ${category} · Trạng thái: ${statusTab} · Tổng ${items.length} dự án`,
      columns: ['Tên dự án', 'Repo GitHub', 'Nhóm', 'Stars', 'Trạng thái', 'Tech Stack', 'Logic mượt mà / UX', 'Áp dụng cho VinaCore'],
      rows: items.map((w) => [
        w.name,
        w.repoFullName,
        w.category,
        w.stars,
        STATUS_META[w.status]?.label || w.status,
        w.techStack,
        w.smoothnessLogic,
        w.applyToVinaCoreApps
      ])
    };
    return {
      title: payload.title,
      onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_RadarWebHot_${today}.xlsx` }),
      onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_RadarWebHot_${today}.pdf` })
    };
  }, [items, category, statusTab]);

  return (
    <div data-view={`hot-webapps-${subView}`} style={{ display: 'flex', flexDirection: 'column', gap: 14, minWidth: 0 }}>
      {/* Header */}
      <div className="view-header" style={{ flexWrap: 'wrap', gap: 10 }}>
        <div style={{ minWidth: 0 }}>
          <h1 className="view-title">
            <Icon name="flame" size={20} />
            <span>Radar Web/App Hot &amp; Sao chép Logic ({items.length}/{kpis.totalItems})</span>
          </h1>
          <p className="view-subtitle">
            Quét live các kho GitHub/WebApp hàng đầu, trích xuất bí quyết làm giao diện siêu mượt (SWR, Optimistic UI, Virtualization, Edge Cache) để nhân bản cho 40 App VinaCore.
          </p>
        </div>
        <button type="button" className="btn sm" onClick={openCreateModal}>
          <Icon name="plus" size={14} />
          <span>Thêm Web/App mới</span>
        </button>
      </div>

      {/* 4 KPI Cards */}
      <VinaKpiStrip items={kpiItems} loading={loading && items.length === 0} />

      {/* Live GitHub Scanner Bar */}
      <form
        className="card"
        style={{
          marginBottom: 0,
          background: 'linear-gradient(135deg, #f8fafc 0%, #f0f9ff 100%)',
          borderColor: 'var(--info-border)'
        }}
        onSubmit={handleScanGithub}
      >
        <div className="row" style={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 8, marginBottom: 10 }}>
          <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
            <span className="badge info">
              <Icon name="zap" size={12} />
              <span>GitHub Live Radar</span>
            </span>
            <strong style={{ fontSize: 14 }}>Quét Web/Repo Hot trên GitHub &amp; tự phân tích Logic mượt</strong>
          </div>
          {scanResult?.source && (
            <span className={`badge ${scanResult.rateLimited ? 'warning' : 'success'}`}>
              {scanResult.source} · {scanResult.count} kết quả
            </span>
          )}
        </div>

        <div
          style={{
            display: 'grid',
            gridTemplateColumns: 'repeat(auto-fit, minmax(min(100%, 160px), 1fr))',
            gap: 8,
            alignItems: 'end'
          }}
        >
          <div style={{ gridColumn: 'span 1', minWidth: 0 }}>
            <label htmlFor="gh-scan-q">Từ khóa (tùy chọn)</label>
            <input
              id="gh-scan-q"
              value={scanQuery}
              onChange={(e) => setScanQuery(e.target.value)}
              placeholder="VD: crm, kanban, dashboard, pos..."
            />
          </div>
          <div style={{ minWidth: 0 }}>
            <label htmlFor="gh-scan-cat">Danh mục</label>
            <select id="gh-scan-cat" value={scanCategory} onChange={(e) => setScanCategory(e.target.value)}>
              {CATEGORIES.map((c) => <option key={c} value={c}>{c}</option>)}
            </select>
          </div>
          <div style={{ minWidth: 0 }}>
            <label htmlFor="gh-scan-lang">Ngôn ngữ</label>
            <select id="gh-scan-lang" value={scanLang} onChange={(e) => setScanLang(e.target.value)}>
              {LANGUAGES.map((l) => <option key={l} value={l}>{l}</option>)}
            </select>
          </div>
          <div style={{ minWidth: 0 }}>
            <label htmlFor="gh-scan-stars">Số sao tối thiểu</label>
            <select id="gh-scan-stars" value={scanMinStars} onChange={(e) => setScanMinStars(Number(e.target.value))}>
              <option value={500}>&gt;= 500 ★</option>
              <option value={2000}>&gt;= 2.000 ★</option>
              <option value={5000}>&gt;= 5.000 ★</option>
              <option value={15000}>&gt;= 15.000 ★</option>
            </select>
          </div>
          <div>
            <button type="submit" className="btn" style={{ width: '100%' }} disabled={scanBusy}>
              <Icon name="search" size={14} />
              <span>{scanBusy ? 'Đang quét...' : 'Quét GitHub Live'}</span>
            </button>
          </div>
        </div>

        {/* Live Scan Results */}
        {scanBusy && (
          <div style={{ marginTop: 12 }}>
            <VinaSkeletonTable rows={3} columns={4} />
          </div>
        )}
        {!scanBusy && scanResult && Array.isArray(scanResult.items) && (
          <div style={{ marginTop: 14 }}>
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8, flexWrap: 'wrap', gap: 6 }}>
              <span className="muted" style={{ fontSize: 12 }}>
                Truy vấn: <code className="mono">{scanResult.queryUsed}</code>
              </span>
              <button type="button" className="btn gray xs" onClick={() => setScanResult(null)}>
                <Icon name="x" size={12} />
                <span>Ẩn kết quả quét</span>
              </button>
            </div>
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fill, minmax(min(100%, 290px), 1fr))',
                gap: 10
              }}
            >
              {scanResult.items.map((repo) => {
                const liveHref = safeHttpUrl(repo.liveUrl);
                const isSaving = savingRepo === (repo.repoFullName || repo.name);
                return (
                  <div
                    key={repo.repoFullName}
                    style={{
                      background: '#fff',
                      border: '1px solid var(--border)',
                      borderRadius: 10,
                      padding: 12,
                      display: 'flex',
                      flexDirection: 'column',
                      gap: 7,
                      minWidth: 0
                    }}
                  >
                    <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 6 }}>
                      <div style={{ minWidth: 0 }}>
                        <strong style={{ fontSize: 13.8, overflowWrap: 'anywhere' }}>{repo.name}</strong>
                        <div className="mono muted" style={{ fontSize: 11.2, overflowWrap: 'anywhere' }}>{repo.repoFullName}</div>
                      </div>
                      <span className="badge warning tnum">★ {fmtStars(repo.stars)}</span>
                    </div>

                    <div className="row" style={{ flexWrap: 'wrap', gap: 5 }}>
                      <span className="badge primary">{repo.category}</span>
                      {repo.techStack && <span className="badge secondary">{repo.techStack.split(',').slice(0, 3).join(', ')}</span>}
                    </div>

                    <div
                      style={{
                        background: 'var(--brand-soft)',
                        border: '1px solid var(--brand-border)',
                        borderRadius: 8,
                        padding: '7px 9px',
                        fontSize: 12,
                        overflowWrap: 'anywhere'
                      }}
                    >
                      <strong style={{ color: 'var(--brand)' }}>Logic mượt:</strong> {repo.smoothnessLogic}
                    </div>

                    <div style={{ fontSize: 11.8, color: 'var(--text-secondary)', overflowWrap: 'anywhere' }}>
                      <strong>Áp dụng VinaCore:</strong> {repo.applyToVinaCoreApps}
                    </div>

                    <div className="row" style={{ justifyContent: 'space-between', marginTop: 'auto', paddingTop: 4 }}>
                      {liveHref ? (
                        <a className="btn gray xs" href={liveHref} target="_blank" rel="noopener noreferrer">
                          <span>Mở Demo / Repo</span>
                          <Icon name="externalLink" size={12} />
                        </a>
                      ) : <span />}
                      <button
                        type="button"
                        className={`btn xs ${repo.alreadySaved ? 'gray' : ''}`}
                        disabled={repo.alreadySaved || isSaving}
                        onClick={() => handleQuickSaveRepo(repo)}
                      >
                        <Icon name={repo.alreadySaved ? 'checkCircle' : 'plus'} size={12} />
                        <span>{repo.alreadySaved ? 'Đã theo dõi' : (isSaving ? 'Đang lưu...' : '+ Lưu theo dõi')}</span>
                      </button>
                    </div>
                  </div>
                );
              })}
            </div>
          </div>
        )}
      </form>

      {/* Saved Views Bar */}
      <VinaSavedViewsBar
        appCode="personalopshub"
        screenKey="hot-webapps"
        currentFilters={currentFilters}
        defaultViews={savedViewPresets}
        onApplyView={(f) => applySavedFilters(f)}
        onResetFilters={resetFilters}
        allLabel="Tất cả dự án"
        saveButtonLabel="Lưu bộ lọc"
      />

      {/* Watchlist Container */}
      <div className="card" style={{ marginBottom: 0 }}>
        {/* Status Tabs */}
        <div className="pill-tabs" role="tablist" aria-label="Trạng thái theo dõi" style={{ marginBottom: 12 }}>
          {[
            { id: 'all', label: `Tất cả (${kpis.totalItems})` },
            { id: 'watching', label: `Đang theo dõi (${kpis.watchingCount})` },
            { id: 'analyzing', label: `Đang phân tích (${kpis.analyzingCount})` },
            { id: 'applied', label: `Đã áp dụng (${kpis.appliedCount})` },
            { id: 'bookmarked', label: `Đã ghim (${kpis.bookmarkedCount})` }
          ].map((tab) => (
            <button
              key={tab.id}
              type="button"
              role="tab"
              aria-selected={statusTab === tab.id}
              className={`pill-tab ${statusTab === tab.id ? 'active' : ''}`}
              onClick={() => setStatusTab(tab.id)}
            >
              {tab.label}
            </button>
          ))}
        </div>

        <VinaListToolbar
          searchValue={q}
          onSearchChange={setQ}
          searchPlaceholder="Tìm shadcn, twenty, tanstack, SWR, Optimistic UI, VinaCore..."
          extra={
            <select
              aria-label="Lọc theo danh mục WebApp"
              value={category}
              onChange={(e) => setCategory(e.target.value)}
              style={{ maxWidth: 185 }}
            >
              {CATEGORIES.map((c) => <option key={c} value={c}>{c}</option>)}
            </select>
          }
          primaryAction={{
            label: 'Thêm Web/App bất kỳ',
            onClick: openCreateModal
          }}
        />

        <div style={{ marginTop: 14 }}>
          {loading ? (
            <VinaSkeletonTable rows={6} columns={4} />
          ) : items.length === 0 ? (
            <VinaEmptyState
              title="Chưa có Web/App nào khớp bộ lọc"
              description="Quét trực tiếp trên GitHub Live ở khung trên hoặc thêm URL trang web hot bạn vừa gặp."
              action={{ label: '+ Thêm Web/App mới', onClick: openCreateModal }}
              secondaryAction={{ label: 'Xóa bộ lọc', onClick: resetFilters }}
            />
          ) : (
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fill, minmax(min(100%, 310px), 1fr))',
                gap: 12
              }}
            >
              {items.map((w) => {
                const liveHref = safeHttpUrl(w.liveUrl);
                const repoHref = w.repoFullName && w.repoFullName.includes('/')
                  ? `https://github.com/${w.repoFullName}`
                  : null;
                const stMeta = STATUS_META[w.status] || STATUS_META.watching;
                return (
                  <div
                    key={w.id}
                    style={{
                      border: w.isBookmarked ? '1.5px solid var(--brand-border)' : '1px solid var(--border)',
                      borderRadius: 12,
                      padding: 13,
                      background: w.isBookmarked ? 'linear-gradient(180deg, #f8fffc 0%, #ffffff 100%)' : '#fff',
                      display: 'flex',
                      flexDirection: 'column',
                      gap: 8,
                      minWidth: 0
                    }}
                  >
                    <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 8 }}>
                      <div style={{ minWidth: 0 }}>
                        <strong style={{ fontSize: 14.5, overflowWrap: 'anywhere' }}>{w.name}</strong>
                        {w.repoFullName && (
                          <div className="mono muted" style={{ fontSize: 11.4, overflowWrap: 'anywhere' }}>{w.repoFullName}</div>
                        )}
                      </div>
                      <div className="row" style={{ gap: 5, flexShrink: 0 }}>
                        {w.stars > 0 && (
                          <span className="badge warning tnum">★ {fmtStars(w.stars)}</span>
                        )}
                        <button
                          type="button"
                          className="btn gray xs"
                          onClick={() => handleToggleBookmark(w)}
                          title={w.isBookmarked ? 'Bỏ ghim' : 'Ghim mẫu quan trọng'}
                          aria-label={w.isBookmarked ? `Bỏ ghim ${w.name}` : `Ghim ${w.name}`}
                        >
                          <Icon name="bookmark" size={13} filled={Boolean(w.isBookmarked)} />
                        </button>
                      </div>
                    </div>

                    <div className="row" style={{ flexWrap: 'wrap', gap: 5 }}>
                      <span className="badge primary">{w.category}</span>
                      <span className={`badge ${stMeta.cls}`}>{stMeta.label}</span>
                      <span className="badge secondary">{w.source}</span>
                    </div>

                    {w.techStack && (
                      <div className="muted" style={{ fontSize: 11.8, overflowWrap: 'anywhere' }}>
                        <strong>Stack:</strong> {w.techStack}
                      </div>
                    )}

                    <div
                      style={{
                        background: 'var(--brand-soft)',
                        border: '1px solid var(--brand-border)',
                        borderRadius: 8,
                        padding: '8px 10px',
                        fontSize: 12.2,
                        overflowWrap: 'anywhere'
                      }}
                    >
                      <div style={{ fontSize: 11, fontWeight: 700, color: 'var(--brand)', textTransform: 'uppercase', marginBottom: 2 }}>
                        Bí quyết mượt mà &amp; Kiến trúc UX
                      </div>
                      <div>{w.smoothnessLogic || 'Chưa ghi chú logic mượt mà.'}</div>
                    </div>

                    {w.applyToVinaCoreApps && (
                      <div style={{ fontSize: 12, color: 'var(--text-secondary)', overflowWrap: 'anywhere' }}>
                        <strong>Áp dụng cho VinaCore:</strong> {w.applyToVinaCoreApps}
                      </div>
                    )}

                    {w.notes && (
                      <div className="muted" style={{ fontSize: 11.6, overflowWrap: 'anywhere' }}>
                        {w.notes}
                      </div>
                    )}

                    <div
                      className="row"
                      style={{
                        justifyContent: 'space-between',
                        marginTop: 'auto',
                        paddingTop: 7,
                        borderTop: '1px solid var(--border)',
                        flexWrap: 'wrap',
                        gap: 6
                      }}
                    >
                      <select
                        aria-label={`Đổi trạng thái ${w.name}`}
                        value={w.status}
                        onChange={(e) => handleChangeStatus(w, e.target.value)}
                        style={{ padding: '4px 8px', fontSize: 11.8, width: 'auto', minWidth: 126 }}
                      >
                        <option value="watching">Đang theo dõi</option>
                        <option value="analyzing">Đang phân tích</option>
                        <option value="applied">Đã áp dụng</option>
                        <option value="archived">Lưu trữ</option>
                      </select>

                      <div className="row" style={{ gap: 4 }}>
                        {liveHref && (
                          <a className="btn ghost xs" href={liveHref} target="_blank" rel="noopener noreferrer" title="Mở Live Demo">
                            <span>Live</span>
                            <Icon name="externalLink" size={12} />
                          </a>
                        )}
                        {repoHref && (
                          <a className="btn gray xs" href={repoHref} target="_blank" rel="noopener noreferrer" title="Mở GitHub Repo">
                            <span>Repo</span>
                          </a>
                        )}
                        <button type="button" className="btn gray xs" onClick={() => openEditModal(w)} aria-label={`Sửa ${w.name}`}>
                          <Icon name="edit" size={12} />
                        </button>
                        <button type="button" className="btn danger-ghost xs" onClick={() => handleDelete(w)} aria-label={`Xóa ${w.name}`}>
                          <Icon name="trash" size={12} />
                        </button>
                      </div>
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </div>
      </div>

      {/* Add / Edit Modal */}
      {modalOpen && (
        <div className="modal-bg" onClick={() => setModalOpen(false)}>
          <div
            className="modal"
            style={{ maxWidth: 640, width: 'calc(100vw - 24px)', maxHeight: '90dvh', overflowY: 'auto' }}
            onClick={(e) => e.stopPropagation()}
            role="dialog"
            aria-modal="true"
            aria-label={editingItem ? 'Sửa Web/App theo dõi' : 'Thêm Web/App Hot mới'}
          >
            <div className="modal-head">
              <strong>{editingItem ? `Chỉnh sửa: ${editingItem.name}` : 'Thêm Web / App Hot vào Radar theo dõi'}</strong>
              <button type="button" className="btn gray xs" onClick={() => setModalOpen(false)} aria-label="Đóng">
                <Icon name="x" size={14} />
              </button>
            </div>
            <form onSubmit={handleSaveForm} style={{ padding: 16, display: 'flex', flexDirection: 'column', gap: 10 }}>
              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(min(100%, 220px), 1fr))', gap: 10 }}>
                <div>
                  <label>Tên Web/App *</label>
                  <input
                    required
                    value={form.name}
                    onChange={(e) => setForm({ ...form, name: e.target.value })}
                    placeholder="VD: Linear, Notion, Cal.com..."
                  />
                </div>
                <div>
                  <label>Repo GitHub (nếu có)</label>
                  <input
                    value={form.repoFullName}
                    onChange={(e) => setForm({ ...form, repoFullName: e.target.value })}
                    placeholder="VD: owner/repo"
                  />
                </div>
                <div>
                  <label>Danh mục</label>
                  <select value={form.category} onChange={(e) => setForm({ ...form, category: e.target.value })}>
                    {CATEGORIES.filter((c) => c !== 'Tất cả').map((c) => <option key={c} value={c}>{c}</option>)}
                  </select>
                </div>
                <div>
                  <label>Trạng thái nghiên cứu</label>
                  <select value={form.status} onChange={(e) => setForm({ ...form, status: e.target.value })}>
                    <option value="watching">Đang theo dõi</option>
                    <option value="analyzing">Đang phân tích</option>
                    <option value="applied">Đã áp dụng</option>
                    <option value="archived">Lưu trữ</option>
                  </select>
                </div>
                <div>
                  <label>Live URL (https://...)</label>
                  <input
                    type="url"
                    value={form.liveUrl}
                    onChange={(e) => setForm({ ...form, liveUrl: e.target.value })}
                    placeholder="https://linear.app"
                  />
                </div>
                <div>
                  <label>Số Stars GitHub</label>
                  <input
                    type="number"
                    min="0"
                    value={form.stars}
                    onChange={(e) => setForm({ ...form, stars: e.target.value })}
                  />
                </div>
              </div>

              <div>
                <label>Tech Stack</label>
                <input
                  value={form.techStack}
                  onChange={(e) => setForm({ ...form, techStack: e.target.value })}
                  placeholder="VD: React 19, IndexedDB Sync Engine, Tailwind, Edge Cache..."
                />
              </div>

              <div>
                <label>Logic mượt mà / Bí quyết UX cần học hỏi</label>
                <textarea
                  rows="3"
                  value={form.smoothnessLogic}
                  onChange={(e) => setForm({ ...form, smoothnessLogic: e.target.value })}
                  placeholder="VD: Optimistic UI 0ms, SWR Cache RAM, View Transitions, Virtualized List..."
                />
              </div>

              <div>
                <label>Áp dụng cho ứng dụng VinaCore nào</label>
                <input
                  value={form.applyToVinaCoreApps}
                  onChange={(e) => setForm({ ...form, applyToVinaCoreApps: e.target.value })}
                  placeholder="VD: MiniCSKH, QinvoiceLite, VinaCore UI-Kit..."
                />
              </div>

              <div>
                <label>Ghi chú cá nhân</label>
                <textarea
                  rows="2"
                  value={form.notes}
                  onChange={(e) => setForm({ ...form, notes: e.target.value })}
                  placeholder="Link màn hình đẹp, ý tưởng clone về VinaCore..."
                />
              </div>

              <label className="row" style={{ gap: 6, margin: 0, cursor: 'pointer' }}>
                <input
                  type="checkbox"
                  checked={form.isBookmarked}
                  onChange={(e) => setForm({ ...form, isBookmarked: e.target.checked })}
                />
                <span>Ghim vào danh sách ưu tiên (Bookmark)</span>
              </label>

              <div className="row" style={{ justifyContent: 'flex-end', gap: 8, marginTop: 6 }}>
                <button type="button" className="btn gray" onClick={() => setModalOpen(false)}>Hủy</button>
                <button type="submit" className="btn" disabled={submitting}>
                  <Icon name="checkCircle" size={14} />
                  <span>{submitting ? 'Đang lưu...' : (editingItem ? 'Cập nhật' : 'Lưu theo dõi')}</span>
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
