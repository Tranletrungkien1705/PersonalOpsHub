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
  'Frontend/Edge',
  'Backend/Container',
  'Database',
  'Storage/CDN',
  'Email/Notify',
  'AI/GPU',
  'VPS Giá Rẻ'
];

const PRICING_TIERS = [
  'Tất cả',
  'Free 100%',
  'Freemium',
  'Giá rẻ < $5/tháng',
  'Mới ra mắt'
];

const SLEEP_OPTIONS = ['Không ngủ', 'Ngủ sau 15 phút', 'Serverless 0ms'];

const EMPTY_FORM = {
  name: '',
  category: 'Backend/Container',
  websiteUrl: '',
  pricingTier: 'Free 100%',
  freeQuotaSummary: '',
  ramCpuLimit: '',
  sleepColdStart: 'Không ngủ',
  requiresCard: false,
  bestForStack: '',
  monthlyCostUsd: 0,
  rating: 5,
  isNewLaunch: true,
  isPinned: false,
  notes: ''
};

function pricingBadgeClass(tier) {
  if (tier === 'Free 100%') return 'success';
  if (tier === 'Mới ra mắt') return 'info';
  if (tier === 'Giá rẻ < $5/tháng') return 'primary';
  return 'warning';
}

function sleepBadgeClass(sleep) {
  if (sleep === 'Serverless 0ms') return 'info';
  if (sleep === 'Không ngủ') return 'success';
  return 'warning';
}

export default function CloudInfraPage({ subView = 'radar', notify, onAnyChange }) {
  const [items, setItems] = useState([]);
  const [kpis, setKpis] = useState({
    totalProviders: 0,
    free100Count: 0,
    noCardCount: 0,
    newLaunchCount: 0,
    userAddedCount: 0,
    pinnedCount: 0,
    underFiveUsdCount: 0
  });
  const [stacksData, setStacksData] = useState(null);
  const [selectedStackId, setSelectedStackId] = useState('combo-zero-40apps');
  const [showRamBanner, setShowRamBanner] = useState(true);
  const [loading, setLoading] = useState(true);

  // Filters
  const [q, setQ] = useState('');
  const [category, setCategory] = useState('Tất cả');
  const [pricingTier, setPricingTier] = useState('Tất cả');
  const [noCardOnly, setNoCardOnly] = useState(false);
  const [newOnly, setNewOnly] = useState(false);
  const [userOnly, setUserOnly] = useState(false);
  const [viewMode, setViewMode] = useState('cards');

  // GitHub Live Discovery
  const [discoverOpen, setDiscoverOpen] = useState(false);
  const [discoverBusy, setDiscoverBusy] = useState(false);
  const [discoverQuery, setDiscoverQuery] = useState('');
  const [discoverResult, setDiscoverResult] = useState(null);
  const [savingRepo, setSavingRepo] = useState('');

  // CRUD Modal
  const [modalOpen, setModalOpen] = useState(false);
  const [editingItem, setEditingItem] = useState(null);
  const [form, setForm] = useState(EMPTY_FORM);
  const [submitting, setSubmitting] = useState(false);

  const loadData = useCallback(async ({ force = false } = {}) => {
    setLoading(true);
    try {
      const [listRes, stacksRes] = await Promise.all([
        api.cloudInfra.list(
          {
            q: q.trim() || undefined,
            category: category !== 'Tất cả' ? category : undefined,
            pricingTier: pricingTier !== 'Tất cả' ? pricingTier : undefined,
            noCardOnly: noCardOnly ? 'true' : undefined,
            newOnly: newOnly ? 'true' : undefined,
            userOnly: userOnly ? 'true' : undefined
          },
          { force }
        ),
        api.cloudInfra.stacks({ force })
      ]);
      setItems(Array.isArray(listRes?.items) ? listRes.items : []);
      if (listRes?.kpis) setKpis(listRes.kpis);
      if (stacksRes) setStacksData(stacksRes);
    } catch (err) {
      notify?.(err.message || 'Không thể tải danh mục Hạ tầng Cloud.', 'err');
    } finally {
      setLoading(false);
    }
  }, [q, category, pricingTier, noCardOnly, newOnly, userOnly, notify]);

  useEffect(() => {
    loadData();
  }, [loadData]);

  const currentFilters = useMemo(() => ({
    q,
    category: category === 'Tất cả' ? '' : category,
    pricingTier: pricingTier === 'Tất cả' ? '' : pricingTier,
    noCardOnly,
    newOnly,
    userOnly
  }), [q, category, pricingTier, noCardOnly, newOnly, userOnly]);

  const resetFilters = () => {
    setQ('');
    setCategory('Tất cả');
    setPricingTier('Tất cả');
    setNoCardOnly(false);
    setNewOnly(false);
    setUserOnly(false);
  };

  const applySavedFilters = (f = {}) => {
    setQ(f.q || '');
    setCategory(f.category || 'Tất cả');
    setPricingTier(f.pricingTier || 'Tất cả');
    setNoCardOnly(Boolean(f.noCardOnly));
    setNewOnly(Boolean(f.newOnly));
    setUserOnly(Boolean(f.userOnly));
  };

  const kpiItems = useMemo(() => [
    {
      key: 'all',
      label: 'Tổng nền tảng Cloud',
      value: kpis.totalProviders,
      delta: `${kpis.pinnedCount} đã ghim`,
      deltaType: 'up',
      subtext: 'Đã kiểm chứng quota',
      tone: 'brand',
      active: !noCardOnly && !newOnly && !userOnly && pricingTier === 'Tất cả' && category === 'Tất cả',
      onClick: resetFilters
    },
    {
      key: 'free100',
      label: 'Gói Free 100% ($0)',
      value: kpis.free100Count,
      delta: `${kpis.underFiveUsdCount} gói <$5`,
      deltaType: 'up',
      subtext: 'Chạy 0đ mỗi tháng',
      tone: 'success',
      active: pricingTier === 'Free 100%' && !noCardOnly && !newOnly,
      onClick: () => {
        resetFilters();
        setPricingTier('Free 100%');
      }
    },
    {
      key: 'nocard',
      label: 'Không cần thẻ Visa',
      value: kpis.noCardCount,
      delta: 'Đăng ký nhanh',
      deltaType: 'up',
      subtext: 'Không lo tính phí ẩn',
      tone: 'info',
      active: noCardOnly,
      onClick: () => {
        setNoCardOnly((v) => !v);
      }
    },
    {
      key: 'new-user',
      label: 'Mới ra mắt / Tự thêm',
      value: `${kpis.newLaunchCount} / ${kpis.userAddedCount}`,
      delta: 'Cập nhật live',
      deltaType: 'up',
      subtext: 'Nền tảng mới & tự lưu',
      tone: 'warning',
      active: newOnly || userOnly,
      onClick: () => {
        if (!newOnly) {
          resetFilters();
          setNewOnly(true);
        } else {
          resetFilters();
        }
      }
    }
  ], [kpis, noCardOnly, newOnly, userOnly, pricingTier, category]);

  const savedViewPresets = useMemo(() => [
    {
      id: 'preset-free-nocard',
      name: 'Free 100% không thẻ',
      filters: { pricingTier: 'Free 100%', noCardOnly: true },
      count: kpis.free100Count
    },
    {
      id: 'preset-new-launch',
      name: 'Nền tảng mới ra mắt',
      filters: { newOnly: true },
      count: kpis.newLaunchCount
    },
    {
      id: 'preset-under-5',
      name: 'Giá rẻ < $5/tháng',
      filters: { pricingTier: 'Giá rẻ < $5/tháng' },
      count: kpis.underFiveUsdCount
    },
    {
      id: 'preset-db',
      name: 'Database & Cache',
      filters: { category: 'Database' }
    },
    {
      id: 'preset-vps',
      name: 'VPS Giá Rẻ',
      filters: { category: 'VPS Giá Rẻ' }
    },
    {
      id: 'preset-user-added',
      name: 'Tôi tự thêm',
      filters: { userOnly: true },
      count: kpis.userAddedCount
    }
  ], [kpis]);

  const openCreateModal = () => {
    setEditingItem(null);
    setForm(EMPTY_FORM);
    setModalOpen(true);
  };

  const openEditModal = (item) => {
    setEditingItem(item);
    setForm({
      name: item.name || '',
      category: item.category || 'Backend/Container',
      websiteUrl: item.websiteUrl || '',
      pricingTier: item.pricingTier || 'Free 100%',
      freeQuotaSummary: item.freeQuotaSummary || '',
      ramCpuLimit: item.ramCpuLimit || '',
      sleepColdStart: item.sleepColdStart || 'Không ngủ',
      requiresCard: Boolean(item.requiresCard),
      bestForStack: item.bestForStack || '',
      monthlyCostUsd: Number(item.monthlyCostUsd || 0),
      rating: Number(item.rating || 4),
      isNewLaunch: Boolean(item.isNewLaunch),
      isPinned: Boolean(item.isPinned),
      notes: item.notes || ''
    });
    setModalOpen(true);
  };

  const handleSaveForm = async (e) => {
    e.preventDefault();
    if (!form.name.trim()) {
      notify?.('Vui lòng nhập tên nền tảng Cloud.', 'err');
      return;
    }
    setSubmitting(true);
    try {
      const payload = {
        ...form,
        monthlyCostUsd: Number(form.monthlyCostUsd || 0),
        rating: Number(form.rating || 4)
      };
      if (editingItem) {
        await api.cloudInfra.update(editingItem.id, payload);
        notify?.(`Đã cập nhật nền tảng "${form.name}".`, 'ok');
      } else {
        await api.cloudInfra.create(payload);
        notify?.(`Đã thêm nền tảng mới "${form.name}" vào Kho Hạ tầng.`, 'ok');
      }
      setModalOpen(false);
      await loadData({ force: true });
      onAnyChange?.();
    } catch (err) {
      notify?.(err.message || 'Không thể lưu nền tảng Cloud.', 'err');
    } finally {
      setSubmitting(false);
    }
  };

  const handleTogglePin = async (item) => {
    try {
      await api.cloudInfra.togglePin(item.id);
      await loadData({ force: true });
    } catch (err) {
      notify?.(err.message, 'err');
    }
  };

  const handleDelete = async (item) => {
    if (!window.confirm(`Xóa nền tảng "${item.name}" khỏi danh mục Hạ tầng Cloud?`)) return;
    try {
      await api.cloudInfra.remove(item.id);
      notify?.(`Đã xóa "${item.name}".`, 'ok');
      await loadData({ force: true });
      onAnyChange?.();
    } catch (err) {
      notify?.(err.message, 'err');
    }
  };

  const handleDiscoverNew = async () => {
    setDiscoverOpen(true);
    setDiscoverBusy(true);
    try {
      const res = await api.cloudInfra.discoverNew({
        query: discoverQuery.trim() || undefined,
        daysBack: 90
      });
      setDiscoverResult(res);
      notify?.(`Đã quét ${res?.count || 0} nền tảng/PaaS mới từ ${res?.source || 'GitHub'}.`, 'ok');
    } catch (err) {
      notify?.(err.message || 'Không thể quét GitHub lúc này.', 'err');
    } finally {
      setDiscoverBusy(false);
    }
  };

  const handleQuickSaveDiscovered = async (cand) => {
    setSavingRepo(cand.repoFullName || cand.name);
    try {
      await api.cloudInfra.create({
        name: cand.name,
        category: cand.category || 'Backend/Container',
        websiteUrl: cand.websiteUrl || '',
        pricingTier: cand.pricingTier || 'Mới ra mắt',
        freeQuotaSummary: cand.freeQuotaSummary || '',
        ramCpuLimit: cand.ramCpuLimit || '',
        sleepColdStart: cand.sleepColdStart || 'Không ngủ',
        requiresCard: Boolean(cand.requiresCard),
        bestForStack: cand.bestForStack || '',
        monthlyCostUsd: Number(cand.monthlyCostUsd || 0),
        rating: Number(cand.rating || 4),
        isNewLaunch: true,
        isPinned: false,
        notes: `Quét từ GitHub (${cand.repoFullName} · ${Number(cand.stars || 0).toLocaleString('vi-VN')}★).`
      });
      setDiscoverResult((prev) => prev ? {
        ...prev,
        items: (prev.items || []).map((x) =>
          (x.repoFullName === cand.repoFullName ? { ...x, alreadyAdded: true } : x)
        )
      } : prev);
      notify?.(`Đã lưu "${cand.name}" vào danh sách Hạ tầng Cloud.`, 'ok');
      await loadData({ force: true });
      onAnyChange?.();
    } catch (err) {
      notify?.(err.message, 'err');
    } finally {
      setSavingRepo('');
    }
  };

  useVinaPageExport(() => {
    const today = new Date().toISOString().slice(0, 10).replace(/-/g, '');
    const payload = {
      title: 'Radar Hạ tầng Cloud Free & Giá Rẻ · VinaCore',
      subtitle: `Danh mục: ${category} · Mức giá: ${pricingTier} · Tổng ${items.length} nền tảng`,
      columns: ['Tên nền tảng', 'Danh mục', 'Mức giá', 'Chi phí ($/th)', 'Cần thẻ', 'Cold Start', 'RAM / CPU', 'Free Quota', 'Phù hợp Stack'],
      rows: items.map((p) => [
        p.name,
        p.category,
        p.pricingTier,
        Number(p.monthlyCostUsd || 0) === 0 ? '$0' : `$${Number(p.monthlyCostUsd).toFixed(2)}`,
        p.requiresCard ? 'Cần thẻ' : 'Không cần thẻ',
        p.sleepColdStart,
        p.ramCpuLimit,
        p.freeQuotaSummary,
        p.bestForStack
      ])
    };
    return {
      title: payload.title,
      onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_HaTangCloud_${today}.xlsx` }),
      onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_HaTangCloud_${today}.pdf` })
    };
  }, [items, category, pricingTier]);

  const activeStack = useMemo(() => {
    const list = stacksData?.recommendedStacks || [];
    return list.find((s) => s.id === selectedStackId) || list[0] || null;
  }, [stacksData, selectedStackId]);

  return (
    <div data-view={`cloud-infra-${subView}`} style={{ display: 'flex', flexDirection: 'column', gap: 14, minWidth: 0 }}>
      {/* Header */}
      <div className="view-header" style={{ flexWrap: 'wrap', gap: 10 }}>
        <div style={{ minWidth: 0 }}>
          <h1 className="view-title">
            <Icon name="cloud" size={20} />
            <span>Hạ tầng Cloud Free &amp; Giá rẻ ({items.length}/{kpis.totalProviders})</span>
          </h1>
          <p className="view-subtitle">
            So sánh nền tảng hosting/database $0–$5/tháng, tối ưu RAM-first giảm tải CPU Render/Neon và cập nhật nền tảng PaaS mới ra mắt.
          </p>
        </div>
        <div className="row" style={{ flexWrap: 'wrap', gap: 8 }}>
          <button
            type="button"
            className="btn ghost sm"
            onClick={() => setShowRamBanner((v) => !v)}
          >
            <Icon name="cpu" size={14} />
            <span>{showRamBanner ? 'Ẩn Combo Tối ưu' : 'Xem Combo 0đ & RAM-First'}</span>
          </button>
          <button
            type="button"
            className="btn ghost sm"
            disabled={discoverBusy}
            onClick={handleDiscoverNew}
          >
            <Icon name="globe" size={14} />
            <span>{discoverBusy ? 'Đang quét GitHub...' : 'Quét nền tảng mới trên GitHub'}</span>
          </button>
        </div>
      </div>

      {/* 4 KPI Cards */}
      <VinaKpiStrip items={kpiItems} loading={loading && items.length === 0} />

      {/* Interactive Optimal Cost & RAM-First Banner */}
      {showRamBanner && activeStack && (
        <div
          className="card"
          style={{
            marginBottom: 0,
            background: 'linear-gradient(135deg, #ecfdf5 0%, #f0f9ff 100%)',
            borderColor: 'var(--brand-border)'
          }}
        >
          <div className="row" style={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 8, marginBottom: 10 }}>
            <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
              <span className="badge primary">
                <Icon name="cpu" size={12} />
                <span>Combo Tối ưu Chi phí &amp; RAM-First</span>
              </span>
              <strong style={{ fontSize: 14.5 }}>{activeStack.title}</strong>
              <span className="badge success">{activeStack.badge}</span>
            </div>
            <div className="row" style={{ flexWrap: 'wrap', gap: 6 }}>
              {(stacksData?.recommendedStacks || []).map((st) => (
                <button
                  key={st.id}
                  type="button"
                  className={`btn xs ${selectedStackId === st.id ? '' : 'gray'}`}
                  onClick={() => setSelectedStackId(st.id)}
                >
                  {st.monthlyCostUsd === 0 ? (st.id === 'combo-zero-40apps' ? 'Combo 0đ (40 App)' : 'Combo AI $0') : 'VPS < $5/th'}
                </button>
              ))}
            </div>
          </div>

          <div
            style={{
              fontSize: 12.6,
              color: 'var(--text-secondary)',
              background: 'rgba(255,255,255,0.85)',
              padding: '9px 12px',
              borderRadius: 8,
              border: '1px solid var(--border)',
              marginBottom: 10,
              overflowWrap: 'anywhere'
            }}
          >
            <strong>Kiến trúc đề xuất:</strong> {activeStack.architecture}
          </div>

          <div
            style={{
              display: 'grid',
              gridTemplateColumns: 'repeat(auto-fit, minmax(min(100%, 220px), 1fr))',
              gap: 8,
              marginBottom: 10
            }}
          >
            {(activeStack.layers || []).map((layer, idx) => (
              <div
                key={idx}
                style={{
                  background: '#fff',
                  border: '1px solid var(--border)',
                  borderRadius: 9,
                  padding: '9px 11px',
                  minWidth: 0
                }}
              >
                <div style={{ fontSize: 11, fontWeight: 700, color: 'var(--brand)', textTransform: 'uppercase' }}>{layer.role}</div>
                <div style={{ fontSize: 13, fontWeight: 700, marginTop: 2 }}>{layer.provider}</div>
                <div className="muted" style={{ fontSize: 12, marginTop: 3 }}>{layer.benefit}</div>
              </div>
            ))}
          </div>

          {/* 4-Layer RAM Optimization Strip */}
          {Array.isArray(stacksData?.ramOptimizationChecklist) && (
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fit, minmax(min(100%, 220px), 1fr))',
                gap: 8
              }}
            >
              {stacksData.ramOptimizationChecklist.map((tip, idx) => (
                <div
                  key={idx}
                  style={{
                    background: 'rgba(15, 23, 42, 0.03)',
                    border: '1px dashed var(--border-strong)',
                    borderRadius: 8,
                    padding: '8px 10px',
                    minWidth: 0
                  }}
                >
                  <div className="row" style={{ justifyContent: 'space-between', gap: 6 }}>
                    <strong style={{ fontSize: 12 }}>{tip.layer}</strong>
                    <span className="badge info">{tip.cpuSaved}</span>
                  </div>
                  <div className="mono" style={{ fontSize: 11.2, color: 'var(--brand)', marginTop: 3, overflowWrap: 'anywhere' }}>
                    {tip.technique}
                  </div>
                  <div className="muted" style={{ fontSize: 11.5, marginTop: 2 }}>{tip.detail}</div>
                </div>
              ))}
            </div>
          )}
        </div>
      )}

      {/* Live GitHub Discovery Panel */}
      {discoverOpen && (
        <div className="card" style={{ marginBottom: 0, borderColor: 'var(--info-border)' }}>
          <div className="row" style={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 8, marginBottom: 10 }}>
            <div className="row" style={{ gap: 8 }}>
              <Icon name="globe" size={16} />
              <strong>Quét Nền tảng PaaS / Self-Hosted mới trên GitHub (90 ngày gần nhất)</strong>
              {discoverResult?.source && (
                <span className={`badge ${discoverResult.rateLimited ? 'warning' : 'success'}`}>
                  {discoverResult.source}
                </span>
              )}
            </div>
            <button type="button" className="btn gray xs" onClick={() => setDiscoverOpen(false)}>
              <Icon name="x" size={13} />
              <span>Đóng</span>
            </button>
          </div>

          <div className="row" style={{ flexWrap: 'wrap', gap: 8, marginBottom: 12 }}>
            <input
              style={{ flex: '1 1 240px', minWidth: 0 }}
              value={discoverQuery}
              onChange={(e) => setDiscoverQuery(e.target.value)}
              onKeyDown={(e) => e.key === 'Enter' && handleDiscoverNew()}
              placeholder="Từ khóa tùy chọn (vd: self-hosted paas, serverless sqlite, docker deploy)..."
            />
            <button type="button" className="btn sm" disabled={discoverBusy} onClick={handleDiscoverNew}>
              <Icon name="search" size={14} />
              <span>{discoverBusy ? 'Đang quét...' : 'Quét ngay'}</span>
            </button>
          </div>

          {discoverBusy ? (
            <VinaSkeletonTable rows={3} columns={4} />
          ) : (
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fill, minmax(min(100%, 280px), 1fr))',
                gap: 10
              }}
            >
              {(discoverResult?.items || []).map((cand) => {
                const href = safeHttpUrl(cand.websiteUrl);
                const isSaving = savingRepo === (cand.repoFullName || cand.name);
                return (
                  <div
                    key={cand.repoFullName || cand.name}
                    style={{
                      border: '1px solid var(--border)',
                      borderRadius: 10,
                      padding: 12,
                      background: '#fff',
                      display: 'flex',
                      flexDirection: 'column',
                      gap: 7,
                      minWidth: 0
                    }}
                  >
                    <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 8 }}>
                      <div style={{ minWidth: 0 }}>
                        <strong style={{ fontSize: 13.8, overflowWrap: 'anywhere' }}>{cand.name}</strong>
                        <div className="mono muted" style={{ fontSize: 11.2, overflowWrap: 'anywhere' }}>{cand.repoFullName}</div>
                      </div>
                      <span className="badge warning tnum">★ {Number(cand.stars || 0).toLocaleString('vi-VN')}</span>
                    </div>
                    <div className="row" style={{ flexWrap: 'wrap', gap: 5 }}>
                      <span className="badge primary">{cand.category}</span>
                      <span className="badge info">{cand.language}</span>
                    </div>
                    <div className="muted" style={{ fontSize: 12.2, overflowWrap: 'anywhere' }}>{cand.freeQuotaSummary}</div>
                    <div className="row" style={{ justifyContent: 'space-between', marginTop: 'auto', paddingTop: 4 }}>
                      {href ? (
                        <a className="btn gray xs" href={href} target="_blank" rel="noopener noreferrer">
                          <span>Mở trang</span>
                          <Icon name="externalLink" size={12} />
                        </a>
                      ) : <span />}
                      <button
                        type="button"
                        className={`btn xs ${cand.alreadyAdded ? 'gray' : ''}`}
                        disabled={cand.alreadyAdded || isSaving}
                        onClick={() => handleQuickSaveDiscovered(cand)}
                      >
                        <Icon name={cand.alreadyAdded ? 'checkCircle' : 'plus'} size={12} />
                        <span>{cand.alreadyAdded ? 'Đã lưu' : (isSaving ? 'Đang lưu...' : '+ Lưu vào Kho')}</span>
                      </button>
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </div>
      )}

      {/* Saved Views Bar */}
      <VinaSavedViewsBar
        appCode="personalopshub"
        screenKey="cloud-infra"
        currentFilters={currentFilters}
        defaultViews={savedViewPresets}
        onApplyView={(f) => applySavedFilters(f)}
        onResetFilters={resetFilters}
        allLabel="Tất cả nền tảng"
        saveButtonLabel="Lưu bộ lọc"
      />

      {/* Main Toolbar + Filters */}
      <div className="card" style={{ marginBottom: 0 }}>
        <VinaListToolbar
          searchValue={q}
          onSearchChange={setQ}
          searchPlaceholder="Tìm Vercel, Render, Neon, Oracle, Cloudflare, RAM, stack..."
          filters={[
            {
              key: 'noCard',
              label: 'Không cần thẻ',
              active: noCardOnly,
              count: kpis.noCardCount,
              onClick: () => setNoCardOnly((v) => !v)
            },
            {
              key: 'newLaunch',
              label: 'Mới ra mắt',
              active: newOnly,
              count: kpis.newLaunchCount,
              onClick: () => setNewOnly((v) => !v)
            },
            {
              key: 'userAdded',
              label: 'Tôi tự thêm',
              active: userOnly,
              count: kpis.userAddedCount,
              onClick: () => setUserOnly((v) => !v)
            }
          ]}
          viewMode={viewMode}
          viewModes={[
            { key: 'cards', label: 'Thẻ so sánh' },
            { key: 'table', label: 'Bảng so sánh' }
          ]}
          onViewModeChange={setViewMode}
          extra={
            <div className="row" style={{ flexWrap: 'wrap', gap: 6 }}>
              <select
                aria-label="Lọc theo danh mục"
                value={category}
                onChange={(e) => setCategory(e.target.value)}
                style={{ maxWidth: 170 }}
              >
                {CATEGORIES.map((c) => <option key={c} value={c}>{c}</option>)}
              </select>
              <select
                aria-label="Lọc theo mức giá"
                value={pricingTier}
                onChange={(e) => setPricingTier(e.target.value)}
                style={{ maxWidth: 165 }}
              >
                {PRICING_TIERS.map((t) => <option key={t} value={t}>{t}</option>)}
              </select>
            </div>
          }
          primaryAction={{
            label: 'Thêm nền tảng mới',
            onClick: openCreateModal
          }}
        />

        {/* Content: Loading / Empty / Cards / Table */}
        <div style={{ marginTop: 14 }}>
          {loading ? (
            <VinaSkeletonTable rows={6} columns={5} />
          ) : items.length === 0 ? (
            <VinaEmptyState
              title="Không có nền tảng Cloud phù hợp bộ lọc"
              description="Thử xóa bộ lọc, quét thêm nền tảng mới trên GitHub hoặc tự thêm nhà cung cấp bạn vừa phát hiện."
              action={{ label: '+ Thêm nền tảng mới', onClick: openCreateModal }}
              secondaryAction={{ label: 'Đặt lại bộ lọc', onClick: resetFilters }}
            />
          ) : viewMode === 'cards' ? (
            <div
              style={{
                display: 'grid',
                gridTemplateColumns: 'repeat(auto-fill, minmax(min(100%, 300px), 1fr))',
                gap: 12
              }}
            >
              {items.map((p) => {
                const href = safeHttpUrl(p.websiteUrl);
                return (
                  <div
                    key={p.id}
                    style={{
                      border: p.isPinned ? '1.5px solid var(--brand-border)' : '1px solid var(--border)',
                      borderRadius: 12,
                      padding: 13,
                      background: p.isPinned ? 'linear-gradient(180deg, #f8fffc 0%, #ffffff 100%)' : '#fff',
                      display: 'flex',
                      flexDirection: 'column',
                      gap: 8,
                      minWidth: 0
                    }}
                  >
                    <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 8 }}>
                      <div style={{ minWidth: 0 }}>
                        <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
                          <strong style={{ fontSize: 14.5 }}>{p.name}</strong>
                          {p.isNewLaunch && <span className="badge info">Mới</span>}
                          {p.isUserAdded && <span className="badge primary">Tự thêm</span>}
                        </div>
                        <div className="row" style={{ gap: 5, flexWrap: 'wrap', marginTop: 5 }}>
                          <span className="badge secondary">{p.category}</span>
                          <span className={`badge ${pricingBadgeClass(p.pricingTier)}`}>
                            {p.pricingTier}{Number(p.monthlyCostUsd) > 0 ? ` · $${Number(p.monthlyCostUsd).toFixed(2)}/th` : ''}
                          </span>
                        </div>
                      </div>
                      <div className="row" style={{ gap: 4, flexShrink: 0 }}>
                        <button
                          type="button"
                          className="btn gray xs"
                          onClick={() => handleTogglePin(p)}
                          title={p.isPinned ? 'Bỏ ghim' : 'Ghim lên đầu'}
                          aria-label={p.isPinned ? `Bỏ ghim ${p.name}` : `Ghim ${p.name}`}
                        >
                          <Icon name="pin" size={13} filled={Boolean(p.isPinned)} />
                        </button>
                      </div>
                    </div>

                    <div style={{ fontSize: 12.6, fontWeight: 600, color: 'var(--ok)', overflowWrap: 'anywhere' }}>
                      {p.freeQuotaSummary}
                    </div>

                    <div
                      style={{
                        display: 'grid',
                        gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
                        gap: 6,
                        background: 'var(--surface-subtle)',
                        borderRadius: 8,
                        padding: '7px 9px',
                        fontSize: 11.8
                      }}
                    >
                      <div style={{ minWidth: 0 }}>
                        <div className="muted" style={{ fontSize: 10.8 }}>RAM / CPU</div>
                        <div style={{ fontWeight: 600, overflowWrap: 'anywhere' }}>{p.ramCpuLimit || '—'}</div>
                      </div>
                      <div style={{ minWidth: 0 }}>
                        <div className="muted" style={{ fontSize: 10.8 }}>Trạng thái ngủ &amp; Thẻ</div>
                        <div className="row" style={{ gap: 4, flexWrap: 'wrap', marginTop: 2 }}>
                          <span className={`badge ${sleepBadgeClass(p.sleepColdStart)}`}>{p.sleepColdStart}</span>
                          <span className={`badge ${p.requiresCard ? 'warning' : 'success'}`}>
                            {p.requiresCard ? 'Cần thẻ' : '0 thẻ'}
                          </span>
                        </div>
                      </div>
                    </div>

                    {p.bestForStack && (
                      <div style={{ fontSize: 12, color: 'var(--text-secondary)', overflowWrap: 'anywhere' }}>
                        <strong>Hợp stack:</strong> {p.bestForStack}
                      </div>
                    )}

                    {p.notes && (
                      <div className="muted" style={{ fontSize: 11.8, overflowWrap: 'anywhere' }}>
                        {p.notes}
                      </div>
                    )}

                    <div
                      className="row"
                      style={{
                        justifyContent: 'space-between',
                        marginTop: 'auto',
                        paddingTop: 6,
                        borderTop: '1px solid var(--border)',
                        flexWrap: 'wrap',
                        gap: 6
                      }}
                    >
                      <span className="tnum" style={{ fontSize: 12, color: '#d97706', fontWeight: 700 }} aria-label={`Đánh giá ${p.rating} trên 5`}>
                        {'★'.repeat(Math.max(1, Math.min(5, p.rating || 4)))}
                        {'☆'.repeat(Math.max(0, 5 - Math.max(1, Math.min(5, p.rating || 4))))}
                      </span>
                      <div className="row" style={{ gap: 5 }}>
                        {href && (
                          <a className="btn ghost xs" href={href} target="_blank" rel="noopener noreferrer">
                            <span>Truy cập</span>
                            <Icon name="externalLink" size={12} />
                          </a>
                        )}
                        <button type="button" className="btn gray xs" onClick={() => openEditModal(p)} aria-label={`Sửa ${p.name}`}>
                          <Icon name="edit" size={12} />
                        </button>
                        <button type="button" className="btn danger-ghost xs" onClick={() => handleDelete(p)} aria-label={`Xóa ${p.name}`}>
                          <Icon name="trash" size={12} />
                        </button>
                      </div>
                    </div>
                  </div>
                );
              })}
            </div>
          ) : (
            <div style={{ width: '100%', overflowX: 'auto' }}>
              <table className="table" style={{ width: '100%', minWidth: 820 }}>
                <thead>
                  <tr>
                    <th>Nền tảng</th>
                    <th>Danh mục</th>
                    <th>Mức giá</th>
                    <th>Quota Free &amp; RAM/CPU</th>
                    <th>Cold Start</th>
                    <th>Thẻ Visa</th>
                    <th>Đánh giá</th>
                    <th style={{ textAlign: 'right' }}>Thao tác</th>
                  </tr>
                </thead>
                <tbody>
                  {items.map((p) => {
                    const href = safeHttpUrl(p.websiteUrl);
                    return (
                      <tr key={p.id}>
                        <td>
                          <div style={{ fontWeight: 700 }}>{p.name}</div>
                          <div className="row" style={{ gap: 4, marginTop: 3 }}>
                            {p.isPinned && <span className="badge primary">Ghim</span>}
                            {p.isNewLaunch && <span className="badge info">Mới</span>}
                            {p.isUserAdded && <span className="badge secondary">Tự thêm</span>}
                          </div>
                        </td>
                        <td><span className="badge secondary">{p.category}</span></td>
                        <td className="tnum">
                          <span className={`badge ${pricingBadgeClass(p.pricingTier)}`}>{p.pricingTier}</span>
                          <div className="muted" style={{ fontSize: 11.5, marginTop: 2 }}>
                            {Number(p.monthlyCostUsd) === 0 ? '$0/tháng' : `$${Number(p.monthlyCostUsd).toFixed(2)}/tháng`}
                          </div>
                        </td>
                        <td style={{ maxWidth: 320 }}>
                          <div style={{ fontSize: 12.2, fontWeight: 600, color: 'var(--ok)' }}>{p.freeQuotaSummary}</div>
                          <div className="muted" style={{ fontSize: 11.4, marginTop: 2 }}>{p.ramCpuLimit}</div>
                        </td>
                        <td><span className={`badge ${sleepBadgeClass(p.sleepColdStart)}`}>{p.sleepColdStart}</span></td>
                        <td>
                          <span className={`badge ${p.requiresCard ? 'warning' : 'success'}`}>
                            {p.requiresCard ? 'Cần thẻ' : 'Không cần'}
                          </span>
                        </td>
                        <td className="tnum" style={{ color: '#d97706', fontWeight: 700 }}>{p.rating}/5 ★</td>
                        <td style={{ textAlign: 'right', whiteSpace: 'nowrap' }}>
                          <div className="row" style={{ justifyContent: 'flex-end', gap: 4 }}>
                            {href && (
                              <a className="btn ghost xs" href={href} target="_blank" rel="noopener noreferrer" title="Mở website">
                                <Icon name="externalLink" size={12} />
                              </a>
                            )}
                            <button type="button" className="btn gray xs" onClick={() => handleTogglePin(p)} title="Ghim">
                              <Icon name="pin" size={12} filled={Boolean(p.isPinned)} />
                            </button>
                            <button type="button" className="btn gray xs" onClick={() => openEditModal(p)} title="Sửa">
                              <Icon name="edit" size={12} />
                            </button>
                            <button type="button" className="btn danger-ghost xs" onClick={() => handleDelete(p)} title="Xóa">
                              <Icon name="trash" size={12} />
                            </button>
                          </div>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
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
            aria-label={editingItem ? 'Sửa nền tảng Cloud' : 'Thêm nền tảng Cloud mới'}
          >
            <div className="modal-head">
              <strong>{editingItem ? `Chỉnh sửa: ${editingItem.name}` : 'Thêm nền tảng Cloud / Hosting mới'}</strong>
              <button type="button" className="btn gray xs" onClick={() => setModalOpen(false)} aria-label="Đóng">
                <Icon name="x" size={14} />
              </button>
            </div>
            <form onSubmit={handleSaveForm} style={{ padding: 16, display: 'flex', flexDirection: 'column', gap: 10 }}>
              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(min(100%, 220px), 1fr))', gap: 10 }}>
                <div>
                  <label>Tên nền tảng *</label>
                  <input
                    required
                    value={form.name}
                    onChange={(e) => setForm({ ...form, name: e.target.value })}
                    placeholder="VD: Dokploy, Northflank, ClawCloud..."
                  />
                </div>
                <div>
                  <label>Danh mục</label>
                  <select value={form.category} onChange={(e) => setForm({ ...form, category: e.target.value })}>
                    {CATEGORIES.filter((c) => c !== 'Tất cả').map((c) => <option key={c} value={c}>{c}</option>)}
                  </select>
                </div>
                <div>
                  <label>Mức giá</label>
                  <select value={form.pricingTier} onChange={(e) => setForm({ ...form, pricingTier: e.target.value })}>
                    {PRICING_TIERS.filter((t) => t !== 'Tất cả').map((t) => <option key={t} value={t}>{t}</option>)}
                  </select>
                </div>
                <div>
                  <label>Chi phí tháng (USD)</label>
                  <input
                    type="number"
                    min="0"
                    step="0.01"
                    value={form.monthlyCostUsd}
                    onChange={(e) => setForm({ ...form, monthlyCostUsd: e.target.value })}
                  />
                </div>
                <div>
                  <label>Chế độ Cold Start / Ngủ</label>
                  <select value={form.sleepColdStart} onChange={(e) => setForm({ ...form, sleepColdStart: e.target.value })}>
                    {SLEEP_OPTIONS.map((s) => <option key={s} value={s}>{s}</option>)}
                  </select>
                </div>
                <div>
                  <label>Đánh giá (1–5 sao)</label>
                  <select value={form.rating} onChange={(e) => setForm({ ...form, rating: Number(e.target.value) })}>
                    {[5, 4, 3, 2, 1].map((r) => <option key={r} value={r}>{r} sao</option>)}
                  </select>
                </div>
              </div>

              <div>
                <label>Website URL (https://...)</label>
                <input
                  type="url"
                  value={form.websiteUrl}
                  onChange={(e) => setForm({ ...form, websiteUrl: e.target.value })}
                  placeholder="https://example.com"
                />
              </div>

              <div>
                <label>Tóm tắt Quota Miễn phí / Gói rẻ</label>
                <input
                  value={form.freeQuotaSummary}
                  onChange={(e) => setForm({ ...form, freeQuotaSummary: e.target.value })}
                  placeholder="VD: 512MB RAM free 24/7, 100GB băng thông, không ngủ..."
                />
              </div>

              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(min(100%, 220px), 1fr))', gap: 10 }}>
                <div>
                  <label>Giới hạn RAM / CPU</label>
                  <input
                    value={form.ramCpuLimit}
                    onChange={(e) => setForm({ ...form, ramCpuLimit: e.target.value })}
                    placeholder="VD: 512MB RAM · 0.5 vCPU"
                  />
                </div>
                <div>
                  <label>Phù hợp Stack nào</label>
                  <input
                    value={form.bestForStack}
                    onChange={(e) => setForm({ ...form, bestForStack: e.target.value })}
                    placeholder="VD: .NET 8 Docker, React Vite, PostgreSQL..."
                  />
                </div>
              </div>

              <div>
                <label>Ghi chú kinh nghiệm thực chiến</label>
                <textarea
                  rows="3"
                  value={form.notes}
                  onChange={(e) => setForm({ ...form, notes: e.target.value })}
                  placeholder="Mẹo tối ưu RAM/CPU, độ trễ về VN, lưu ý gia hạn..."
                />
              </div>

              <div className="row" style={{ flexWrap: 'wrap', gap: 14 }}>
                <label className="row" style={{ gap: 6, margin: 0, cursor: 'pointer' }}>
                  <input
                    type="checkbox"
                    checked={form.requiresCard}
                    onChange={(e) => setForm({ ...form, requiresCard: e.target.checked })}
                  />
                  <span>Yêu cầu thẻ Visa</span>
                </label>
                <label className="row" style={{ gap: 6, margin: 0, cursor: 'pointer' }}>
                  <input
                    type="checkbox"
                    checked={form.isNewLaunch}
                    onChange={(e) => setForm({ ...form, isNewLaunch: e.target.checked })}
                  />
                  <span>Đánh dấu Mới ra mắt</span>
                </label>
                <label className="row" style={{ gap: 6, margin: 0, cursor: 'pointer' }}>
                  <input
                    type="checkbox"
                    checked={form.isPinned}
                    onChange={(e) => setForm({ ...form, isPinned: e.target.checked })}
                  />
                  <span>Ghim lên đầu</span>
                </label>
              </div>

              <div className="row" style={{ justifyContent: 'flex-end', gap: 8, marginTop: 6 }}>
                <button type="button" className="btn gray" onClick={() => setModalOpen(false)}>Hủy</button>
                <button type="submit" className="btn" disabled={submitting}>
                  <Icon name="checkCircle" size={14} />
                  <span>{submitting ? 'Đang lưu...' : (editingItem ? 'Cập nhật' : 'Lưu nền tảng')}</span>
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
