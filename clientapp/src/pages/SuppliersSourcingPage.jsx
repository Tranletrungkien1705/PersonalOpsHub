import React, { useEffect, useMemo, useRef, useState } from 'react';
import Icon from '../components/Icons';
import KpiCard from '../components/KpiCard';
import PaginationBar from '../components/PaginationBar';
import ShipmentLedgerView from '../components/sourcing/ShipmentLedgerView';
import PlaybooksEcosystemView from '../components/sourcing/PlaybooksEcosystemView';
import MarketScannerWorkflowView from '../components/sourcing/MarketScannerWorkflowView';
import VideoRenderStudioView from '../components/sourcing/VideoRenderStudioView';
import SkuAnalysis360Drawer from '../components/sourcing/SkuAnalysis360Drawer';
import Tt78XmlPreviewModal from '../components/Tt78XmlPreviewModal';
import { api, fmtMoney } from '../api/client';
import { VinaWorkflowMap, useVinaPageExport } from '../vinacore-ui';

function SourcingExportBridge({ config, deps }) {
  useVinaPageExport(config, deps);
  return null;
}

const CATEGORIES = [
  'Tất cả',
  'Vật dụng văn phòng',
  'Công nghệ & Desk Setup',
  'Gia dụng thông minh',
  'Chăm sóc cá nhân',
  'Phụ kiện Ô tô & Du lịch',
  'Thú cưng & Học tập',
  'Mẹ & Bé',
  'Sức khỏe & Thể thao',
  'Thời trang & Phụ kiện (Không size)',
  'Smart Home & Decor',
  'Cắm trại & Outdoor',
  'Dụng cụ DIY & Sửa chữa',
  'Thiết bị Livestream & Creator',
  'Quà tặng Doanh nghiệp B2B',
  'Đồ chơi Giáo dục & STEM'
];

const PLATFORMS = ['Tất cả', '1688', 'TikTok Shop VN', 'Tổng kho VN'];
const VERDICTS = ['Tất cả', 'NÊN LÀM', 'COMBO / GOM LÔ', 'LOẠI'];
const SORTS = [
  { id: 'cheapest', label: 'Giá vốn rẻ nhất' },
  { id: 'margin', label: 'Biên lãi cao nhất' },
  { id: 'trust', label: 'Uy tín cao nhất' },
  { id: 'price_multiple', label: 'Hệ số giá cao nhất' }
];

const TEST_14D_STORAGE_KEY = 'personalopshub.sourcing.test14d.v1';
const MAX_WARMUP_RETRIES = 24;
const MAX_TRANSIENT_RETRIES = 6;
const WARMUP_RETRY_DELAY_MS = 2500;

function isTransientColdStartError(err) {
  if (!err || err.name === 'AbortError') return false;
  const msg = String(err.message || '').toLowerCase();
  return (
    err instanceof TypeError ||
    msg.includes('502') ||
    msg.includes('503') ||
    msg.includes('504') ||
    msg.includes('bad gateway') ||
    msg.includes('service unavailable') ||
    msg.includes('failed to fetch') ||
    msg.includes('network') ||
    msg.includes('load failed')
  );
}

const TEST_14D_PHASES = [
  {
    id: 'phase-1',
    days: 'Ngày 1 - 3',
    title: 'Nhập mẫu & Dựng nội dung Hook 3 giây',
    badge: 'Khởi động vốn nhỏ',
    steps: [
      { id: 'd1-select', text: 'Chốt 3-5 mã Winner có Landed Cost <= 1/2.5 giá bán và trọng lượng < 600g (ưu tiên 2 mã Desk Setup + 2 mã ngách nhẹ).' },
      { id: 'd2-sample', text: 'Đặt mỗi mã 2-5 mẫu test từ Tổng kho VN (nếu có sẵn) hoặc tiểu ngạch 1688 (vốn mẫu < 2.5 triệu đồng).' },
      { id: 'd3-video', text: 'Quay 3 góc video cận cảnh giải quyết nỗi đau (theo kịch bản Douyin/Xiaohongshu), không đọc thông số khô khan.' }
    ]
  },
  {
    id: 'phase-2',
    days: 'Ngày 4 - 7',
    title: 'Micro-Test TikTok Video & KOC Affiliate',
    badge: 'Đo nhu cầu thật',
    steps: [
      { id: 'd4-post', text: 'Đăng 6-9 video ngắn organic + gắn giỏ hàng TikTok Shop kiểm tra tỷ lệ giữ chân 3 giây đầu (>35%).' },
      { id: 'd5-koc', text: 'Gửi mẫu cho 8-10 micro-KOC (10k-50k follow) chạy hoa hồng Affiliate 14% để lấy tín hiệu đơn tự nhiên.' },
      { id: 'd6-ctr', text: 'Đo CTR (mục tiêu >= 2.5%) và tỷ lệ nhấn mua; loại ngay mã không có bình luận hỏi giá sau 72h.' }
    ]
  },
  {
    id: 'phase-3',
    days: 'Ngày 8 - 10',
    title: 'Kiểm toán COD, Tỷ lệ Hoàn & Lãi Ròng thực',
    badge: 'Lọc rủi ro hoàn đơn',
    steps: [
      { id: 'd8-confirm', text: 'Kích hoạt ZNS / gọi xác nhận đơn hàng giá trị > 250k và chấm điểm SĐT bom hàng trước khi giao ĐVVC.' },
      { id: 'd9-vietqr', text: 'Tặng voucher giảm 10k-15k khi thanh toán trước qua VietQR để kéo tỷ lệ hoàn COD xuống dưới 12%.' },
      { id: 'd10-audit', text: 'Đối soát chi phí Ads + phí sàn 14% + phí hoàn 28k/đơn hoàn; giữ lại mã có biên ròng thực >= 15%.' }
    ]
  },
  {
    id: 'phase-4',
    days: 'Ngày 11 - 14',
    title: 'Scale Lô >500kg & Fulfillment HN/HCM',
    badge: 'Mở rộng biên lãi',
    steps: [
      { id: 'd11-oem', text: 'Đàm phán trực tiếp xưởng Đầu Trâu qua WeChat/1688: lấy bản OEM trắng hoặc khắc laser logo, giảm 10-15% giá xưởng.' },
      { id: 'd12-bulk', text: 'Chuyển sang gom lô >500kg / ghép cont C/O Form E (cước 16k-18k/kg) cho Top 2 SKU thắng để hạ đáy Landed Cost.' },
      { id: 'd14-fulfill', text: 'Nhập tồn kho tại HN/HCM đảm bảo SLA giao ĐVVC < 24h trên sàn và đẩy chính thức vào Danh mục SKU TMĐT.' }
    ]
  }
];

const COST_DOWN_CARDS = [
  {
    id: 'oem',
    title: '1. Đàm phán OEM trắng qua WeChat / 1688',
    tag: 'Giảm 10% - 15% giá xưởng',
    icon: 'award',
    desc: 'Liên hệ xưởng cấp 2/Đầu Trâu, bỏ bao bì màu thương hiệu Trung Quốc sang hộp kraft trơn OEM trắng hoặc khắc laser logo riêng từ MOQ 50.',
    actionLabel: 'Lọc xưởng Đầu Trâu 1688',
    filterPlatform: '1688'
  },
  {
    id: 'bulk',
    title: '2. Gom lô >500kg & Ghép Cont C/O Form E',
    tag: 'Cước 30k -> 16k-18k/kg',
    icon: 'layers',
    desc: 'Cắt phí mua hộ xuống 1%, chia ship nội địa TQ về 1.5 CNY/sp và đi chính ngạch ghép container để tối ưu thuế & có hóa đơn đầu vào.',
    actionLabel: 'Bật chế độ Lô >500kg',
    actionMode: 'bulk'
  },
  {
    id: 'vn-hub',
    title: '3. Tổng kho & Xưởng nội địa VN (HN / HCM)',
    tag: 'SLA <24h, thắng hàng nặng',
    icon: 'store',
    desc: 'Các mã nặng >1.2kg (gác chân Ergo, tay nâng màn hình, kệ gia vị thép, vali 80 bút) lấy thẳng Tổng kho VN rẻ hơn cước lẻ TQ và giao sàn kịp SLA.',
    actionLabel: 'Lọc Tổng kho VN',
    filterPlatform: 'Tổng kho VN'
  },
  {
    id: 'combo',
    title: '4. Đóng Combo / Bundle & Set Quà B2B',
    tag: 'AOV 350k - 1.2tr đ',
    icon: 'package',
    desc: 'Gộp 2-3 phụ kiện cùng xưởng thành giải pháp trọn gói hoặc Set quà doanh nghiệp in logo B2B để thoát hoàn toàn cuộc đua giá <100k trên sàn.',
    actionLabel: 'Xem mã Combo / Gom lô',
    filterVerdict: 'COMBO / GOM LÔ'
  }
];

const EMPTY_FORM = {
  skuCode: '',
  productName: '',
  category: 'Vật dụng văn phòng',
  subNiche: '',
  sourcePlatform: '1688',
  supplierName: '',
  supplierRegion: 'Thâm Quyến (Quảng Đông)',
  badgeTier: 'Đầu Trâu 1688',
  trustScore: 4.8,
  yearsInBusiness: 5,
  repeatBuyerRatePct: 38,
  moq: 5,
  factoryPriceCny: 25,
  domesticCnShipCny: 5,
  localWholesaleVnd: 0,
  weightKg: 0.35,
  marketPriceTikTokVn: 289000,
  targetSalePriceVnd: 349000,
  searchKeywordCn: '',
  sourceUrl: '',
  tikTokBenchmarkUrl: '',
  costDownStrategy: '',
  comboIdea: '',
  isRedOceanTrap: false,
  notes: ''
};

function getSafeReturnRatePct(val) {
  if (val === '' || val === null || val === undefined) return 15;
  const num = Number(val);
  if (Number.isNaN(num) || num < 0) return 15;
  return num;
}

function escapeCsvCell(val) {
  const raw = val === null || val === undefined ? '' : String(val);
  const safe = /^[=+\-@\t\r]/.test(raw) ? `'${raw}` : raw;
  return `"${safe.replace(/"/g, '""')}"`;
}

function getVerdictBadgeClass(verdict) {
  if (verdict === 'NÊN LÀM') return 'success';
  if (verdict === 'COMBO / GOM LÔ') return 'warning';
  return 'danger';
}

export default function SuppliersSourcingPage({
  subView,
  onSelectSubView,
  onNavigateTab,
  notify,
  onAnyChange,
  isAdmin = false,
  onRequireLogin,
  incomingAiVideoRequest = null,
  onConsumeIncomingAiVideoRequest = null
}) {
  const [categoryFilter, setCategoryFilter] = useState('Tất cả');
  const [platformFilter, setPlatformFilter] = useState('Tất cả');
  const [verdictFilter, setVerdictFilter] = useState('Tất cả');
  const [sortBy, setSortBy] = useState('cheapest');
  const [searchQuery, setSearchQuery] = useState('');

  // Live Unit Economics controls
  const [cnyRate, setCnyRate] = useState(3550);
  const [mode, setMode] = useState('retail');
  const [channel, setChannel] = useState('tiktok_affiliate');
  const [returnRatePct, setReturnRatePct] = useState(15);
  const [liveFx, setLiveFx] = useState(null);
  const [syncingLive, setSyncingLive] = useState(false);

  const [items, setItems] = useState([]);
  const [allOffers, setAllOffers] = useState([]);
  const [summary, setSummary] = useState(null);
  const [warmingUp, setWarmingUp] = useState(false);
  const [warmupAttempt, setWarmupAttempt] = useState(0);
  const [loading, setLoading] = useState(false);
  const [promotingId, setPromotingId] = useState(null);
  const [exportingXlsx, setExportingXlsx] = useState(false);
  const [exportingPdf, setExportingPdf] = useState(false);
  const [tt78ModalOpen, setTt78ModalOpen] = useState(false);

  const [selectedOffer, setSelectedOffer] = useState(null);
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(15);
  const [videoSkuCode, setVideoSkuCode] = useState('');
  const [modalOpen, setModalOpen] = useState(false);
  const [editingId, setEditingId] = useState(null);
  const [form, setForm] = useState(EMPTY_FORM);
  const [saving, setSaving] = useState(false);

  const [checklist, setChecklist] = useState(() => {
    try {
      const saved = localStorage.getItem(TEST_14D_STORAGE_KEY);
      return saved ? JSON.parse(saved) : {};
    } catch {
      return {};
    }
  });

  const abortRef = useRef(null);
  const debounceRef = useRef(null);
  const reqSeqRef = useRef(0);

  const summaryAbortRef = useRef(null);
  const summaryDebounceRef = useRef(null);
  const summarySeqRef = useRef(0);

  const warmupRetryTimerRef = useRef(null);
  const warmupAttemptsRef = useRef(0);
  const itemsRef = useRef([]);
  const isMountedRef = useRef(true);
  const modalBackdropRef = useRef(false);

  function getEconParams() {
    return {
      cnyRate: Number(cnyRate) || 3550,
      mode,
      channel,
      returnRatePct: getSafeReturnRatePct(returnRatePct)
    };
  }

  function scheduleWarmupRetry(maxRetries = MAX_WARMUP_RETRIES) {
    if (!isMountedRef.current) return;
    if (warmupRetryTimerRef.current) return;
    if (warmupAttemptsRef.current >= maxRetries) return;
    warmupAttemptsRef.current += 1;
    setWarmupAttempt(warmupAttemptsRef.current);
    warmupRetryTimerRef.current = setTimeout(() => {
      warmupRetryTimerRef.current = null;
      if (!isMountedRef.current) return;
      loadOffers(true);
      loadSummary(true);
    }, WARMUP_RETRY_DELAY_MS);
  }

  async function loadOffers(immediate = false) {
    if (debounceRef.current) clearTimeout(debounceRef.current);

    const run = async () => {
      if (abortRef.current) abortRef.current.abort();
      const controller = new AbortController();
      abortRef.current = controller;
      const reqId = ++reqSeqRef.current;
      setLoading(true);
      try {
        const econParams = getEconParams();
        const supRes = await api.getSourcingSuppliers({
          ...econParams,
          category: categoryFilter,
          platform: platformFilter,
          verdict: verdictFilter,
          q: searchQuery,
          sort: sortBy
        }, { signal: controller.signal });

        if (controller.signal.aborted || reqId !== reqSeqRef.current) return;

        if (supRes?.warmingUp === true) {
          setWarmingUp(true);
          setItems([]);
          itemsRef.current = [];
          scheduleWarmupRetry();
          return;
        }

        warmupAttemptsRef.current = 0;
        setWarmupAttempt(0);
        setWarmingUp(false);
        if (warmupRetryTimerRef.current) {
          clearTimeout(warmupRetryTimerRef.current);
          warmupRetryTimerRef.current = null;
        }
        const newItems = supRes?.items || [];
        itemsRef.current = newItems;
        setItems(newItems);

        const isDefaultFilters =
          categoryFilter === 'Tất cả' &&
          platformFilter === 'Tất cả' &&
          verdictFilter === 'Tất cả' &&
          !String(searchQuery || '').trim();
        if (isDefaultFilters) {
          setAllOffers(newItems);
        }

        if (selectedOffer) {
          const refreshed = newItems.find((x) => x.id === selectedOffer.id);
          if (refreshed) setSelectedOffer(refreshed);
        }
      } catch (err) {
        if (err?.name !== 'AbortError' && reqId === reqSeqRef.current) {
          if (
            itemsRef.current.length === 0 &&
            isTransientColdStartError(err) &&
            warmupAttemptsRef.current < MAX_TRANSIENT_RETRIES
          ) {
            setWarmingUp(true);
            scheduleWarmupRetry(MAX_TRANSIENT_RETRIES);
          } else {
            notify(err.message || 'Không tải được dữ liệu nguồn hàng.', 'err');
          }
        }
      } finally {
        if (!controller.signal.aborted && reqId === reqSeqRef.current) {
          setLoading(false);
        }
      }
    };

    if (immediate) {
      await run();
    } else {
      debounceRef.current = setTimeout(run, 180);
    }
  }

  async function loadSummary(immediate = false) {
    if (summaryDebounceRef.current) clearTimeout(summaryDebounceRef.current);

    const run = async () => {
      if (summaryAbortRef.current) summaryAbortRef.current.abort();
      const controller = new AbortController();
      summaryAbortRef.current = controller;
      const reqId = ++summarySeqRef.current;
      try {
        const econParams = getEconParams();
        const isDefaultFilters =
          categoryFilter === 'Tất cả' &&
          platformFilter === 'Tất cả' &&
          verdictFilter === 'Tất cả' &&
          !String(searchQuery || '').trim();

        const sumRes = await api.getSourcingSummary(econParams, { signal: controller.signal });
        let allRes = null;
        if (!isDefaultFilters) {
          allRes = await api.getSourcingSuppliers(econParams, { signal: controller.signal });
        }

        if (controller.signal.aborted || reqId !== summarySeqRef.current) return;

        if (sumRes?.warmingUp === true || allRes?.warmingUp === true) {
          setWarmingUp(true);
          scheduleWarmupRetry();
          return;
        }

        warmupAttemptsRef.current = 0;
        setWarmupAttempt(0);
        setWarmingUp(false);
        setSummary(sumRes?.summary || null);
        if (allRes?.items) {
          const fullList = allRes.items;
          setAllOffers(fullList);
          if (selectedOffer) {
            const refreshed = fullList.find((x) => x.id === selectedOffer.id);
            if (refreshed) setSelectedOffer(refreshed);
          }
        }
      } catch (err) {
        if (err?.name !== 'AbortError' && reqId === summarySeqRef.current) {
          if (
            itemsRef.current.length === 0 &&
            isTransientColdStartError(err) &&
            warmupAttemptsRef.current < MAX_TRANSIENT_RETRIES
          ) {
            setWarmingUp(true);
            scheduleWarmupRetry(MAX_TRANSIENT_RETRIES);
          } else {
            notify(err.message || 'Không tải được tổng hợp Unit Economics.', 'err');
          }
        }
      }
    };

    if (immediate) {
      await run();
    } else {
      summaryDebounceRef.current = setTimeout(run, 180);
    }
  }

  useEffect(() => {
    setPage(1);
  }, [categoryFilter, platformFilter, verdictFilter, sortBy, searchQuery, mode, channel]);

  useEffect(() => {
    loadOffers(false);
    return () => {
      if (debounceRef.current) clearTimeout(debounceRef.current);
      if (abortRef.current) abortRef.current.abort();
    };
  }, [categoryFilter, platformFilter, verdictFilter, sortBy, searchQuery, cnyRate, mode, channel, returnRatePct]);

  useEffect(() => {
    loadSummary(false);
    return () => {
      if (summaryDebounceRef.current) clearTimeout(summaryDebounceRef.current);
      if (summaryAbortRef.current) summaryAbortRef.current.abort();
    };
  }, [cnyRate, mode, channel, returnRatePct]);

  useEffect(() => {
    let cancelled = false;
    isMountedRef.current = true;
    api.getLiveFx()
      .then((fx) => {
        if (!cancelled && fx) setLiveFx(fx);
      })
      .catch(() => {
        // Ignore transient FX fetch failures; default rate 3550 applies
      });
    return () => {
      cancelled = true;
      isMountedRef.current = false;
      if (warmupRetryTimerRef.current) {
        clearTimeout(warmupRetryTimerRef.current);
        warmupRetryTimerRef.current = null;
      }
    };
  }, []);

  useEffect(() => {
    try {
      localStorage.setItem(TEST_14D_STORAGE_KEY, JSON.stringify(checklist));
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
  }, [checklist]);

  const categoryCounts = useMemo(() => {
    const map = { 'Tất cả': summary?.totalOffers ?? items.length };
    (summary?.categories || []).forEach((c) => {
      map[c.category] = c.totalOffers;
    });
    return map;
  }, [summary, items.length]);

  const allChecklistSteps = useMemo(
    () => TEST_14D_PHASES.flatMap((p) => p.steps),
    []
  );
  const doneStepsCount = allChecklistSteps.filter((s) => Boolean(checklist[s.id])).length;

  const totalSupplierItems = items.length;
  const totalSupplierPages = Math.max(1, Math.ceil(totalSupplierItems / pageSize));
  const currentPage = Math.min(page, totalSupplierPages);
  const pagedItems = useMemo(() => {
    const start = (currentPage - 1) * pageSize;
    return items.slice(start, start + pageSize);
  }, [items, currentPage, pageSize]);

  function openCreateModal() {
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    setEditingId(null);
    setForm(EMPTY_FORM);
    setModalOpen(true);
  }

  function openEditModal(offer) {
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    setEditingId(offer.id);
    setForm({
      skuCode: offer.skuCode,
      productName: offer.productName,
      category: offer.category,
      subNiche: offer.subNiche || '',
      sourcePlatform: offer.sourcePlatform || '1688',
      supplierName: offer.supplierName || '',
      supplierRegion: offer.supplierRegion || '',
      badgeTier: offer.badgeTier || 'Đầu Trâu 1688',
      trustScore: offer.trustScore ?? 4.8,
      yearsInBusiness: offer.yearsInBusiness ?? 4,
      repeatBuyerRatePct: offer.repeatBuyerRatePct ?? 35,
      moq: offer.moq ?? 3,
      factoryPriceCny: offer.factoryPriceCny ?? 0,
      domesticCnShipCny: offer.domesticCnShipCny ?? 0,
      localWholesaleVnd: offer.localWholesaleVnd ?? 0,
      weightKg: offer.weightKg ?? 0.35,
      marketPriceTikTokVn: offer.marketPriceTikTokVn ?? 0,
      targetSalePriceVnd: offer.targetSalePriceVnd ?? 0,
      searchKeywordCn: offer.searchKeywordCn || '',
      sourceUrl: offer.sourceUrl || '',
      tikTokBenchmarkUrl: offer.tikTokBenchmarkUrl || '',
      costDownStrategy: offer.costDownStrategy || '',
      comboIdea: offer.comboIdea || '',
      isRedOceanTrap: Boolean(offer.isRedOceanTrap),
      notes: offer.notes || ''
    });
    setModalOpen(true);
  }

  async function handleSaveModal(e) {
    e.preventDefault();
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    setSaving(true);
    try {
      const payload = {
        ...form,
        trustScore: Number(form.trustScore),
        yearsInBusiness: Number(form.yearsInBusiness),
        repeatBuyerRatePct: Number(form.repeatBuyerRatePct),
        moq: Number(form.moq),
        factoryPriceCny: Number(form.factoryPriceCny),
        domesticCnShipCny: Number(form.domesticCnShipCny),
        localWholesaleVnd: Number(form.localWholesaleVnd),
        weightKg: Number(form.weightKg),
        marketPriceTikTokVn: Number(form.marketPriceTikTokVn),
        targetSalePriceVnd: Number(form.targetSalePriceVnd)
      };

      const econParams = getEconParams();
      if (editingId) {
        const updated = await api.updateSupplierOffer(editingId, payload, econParams);
        notify(`Đã cập nhật nguồn hàng ${updated.skuCode}.`, 'ok');
        setSelectedOffer(updated);
      } else {
        const created = await api.createSupplierOffer(payload, econParams);
        notify(`Đã thêm mới nguồn hàng ${created.skuCode}.`, 'ok');
        setSelectedOffer(created);
      }

      setModalOpen(false);
      await Promise.all([loadOffers(true), loadSummary(true)]);
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message || 'Lỗi khi lưu hồ sơ nguồn hàng.', 'err');
    } finally {
      setSaving(false);
    }
  }

  async function handleDeleteOffer(offer) {
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    try {
      await api.deleteSupplierOffer(offer.id);
      notify(`Đã xóa nguồn hàng ${offer.skuCode}.`, 'ok');
      if (selectedOffer?.id === offer.id) setSelectedOffer(null);
      await Promise.all([loadOffers(true), loadSummary(true)]);
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message || 'Không thể xóa nguồn hàng.', 'err');
    }
  }

  async function handlePromoteToSku(offer, e) {
    if (e) e.stopPropagation();
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    setPromotingId(offer.id);
    try {
      const res = await api.promoteSupplierToSku(offer.id, getEconParams());
      notify(res?.message || `Đã đưa ${offer.skuCode} vào Danh mục SKU TMĐT.`, 'ok');
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message || 'Không thể đồng bộ sang Danh mục SKU.', 'err');
    } finally {
      setPromotingId(null);
    }
  }

  function handleApplyLiveFx() {
    const targetRate = Number(liveFx?.cnyToVnd);
    if (!targetRate || Number.isNaN(targetRate)) return;
    setCnyRate(Math.round(targetRate));
    notify(`Đã áp dụng tỷ giá Live 1¥ = ${Math.round(targetRate).toLocaleString('vi-VN')}đ vào bảng Unit Economics.`, 'ok');
  }

  async function handleSyncMarketLive() {
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    setSyncingLive(true);
    try {
      const res = await api.syncSourcingLive({
        mode,
        channel,
        returnRatePct: getSafeReturnRatePct(returnRatePct)
      });
      if (res?.fx) {
        setLiveFx(res.fx);
        if (res.fx.cnyToVnd) {
          setCnyRate(Math.round(Number(res.fx.cnyToVnd)));
        }
      }
      if (res?.summary) {
        setSummary(res.summary);
      }
      await loadOffers(true);
      notify(
        `Đã đồng bộ thị trường Live: ${res?.summary?.totalOffers ?? items.length} SKU / ${res?.summary?.categories?.length ?? 15} ngành (1¥ = ${Math.round(Number(res?.fx?.cnyToVnd || cnyRate)).toLocaleString('vi-VN')}đ).`,
        'ok'
      );
    } catch (err) {
      notify(err.message || 'Không thể đồng bộ tỷ giá thị trường.', 'err');
    } finally {
      setSyncingLive(false);
    }
  }

  function openVideoForSku(skuCode) {
    setVideoSkuCode(skuCode || '');
    setSelectedOffer(null);
    if (onSelectSubView) onSelectSubView('video-studio');
  }

  function handleExportCsv() {
    const headers = [
      'SKU', 'Sản phẩm', 'Ngành hàng', 'Ngách', 'Nguồn', 'Nhà cung cấp', 'Khu vực', 'Huy hiệu',
      'Điểm uy tín', 'Giá xưởng (CNY)', 'Ship TQ (CNY)', 'Kho VN (VND)', 'Cân nặng (kg)',
      'Landed Cost Lẻ (VND)', 'Landed Cost Lô (VND)', 'Landed Cost Đang tính (VND)',
      'Giá TikTok VN (VND)', 'Giá bán mục tiêu (VND)', 'Hệ số giá (x)',
      'Lãi ròng (VND)', 'Biên ròng (%)', 'Kết luận', 'Từ khóa 1688'
    ];
    const rows = items.map((x) => [
      x.skuCode,
      x.productName,
      x.category,
      x.subNiche,
      x.sourcePlatform,
      x.supplierName,
      x.supplierRegion,
      x.badgeTier,
      x.trustScore,
      x.factoryPriceCny,
      x.domesticCnShipCny,
      x.localWholesaleVnd,
      x.weightKg,
      x.landedCostRetailVnd,
      x.landedCostBulkVnd,
      x.activeLandedCostVnd,
      x.marketPriceTikTokVn,
      x.targetSalePriceVnd,
      x.priceMultiple,
      x.netProfitVnd,
      x.netMarginPct,
      x.verdict,
      x.searchKeywordCn
    ]);

    const csvLines = [headers, ...rows].map((row) => row.map(escapeCsvCell).join(','));
    const blob = new Blob([`\uFEFF${csvLines.join('\r\n')}`], { type: 'text/csv;charset=utf-8;' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `nguon-hang-1688-${mode}-${new Date().toISOString().slice(0, 10)}.csv`;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
    URL.revokeObjectURL(url);
    notify(`Đã xuất ${items.length} dòng CSV an toàn.`, 'ok');
  }

  async function handleExportXlsx() {
    if (exportingXlsx) return;
    setExportingXlsx(true);
    try {
      const econ = getEconParams();
      await api.export.sourcingXlsx({
        cnyRate: econ.cnyRate,
        mode: econ.mode,
        channel: econ.channel,
        returnRatePct: econ.returnRatePct,
        category: categoryFilter !== 'Tất cả' ? categoryFilter : undefined,
        verdict: verdictFilter !== 'Tất cả' ? verdictFilter : undefined,
        search: searchQuery.trim() || undefined,
        platform: platformFilter !== 'Tất cả' ? platformFilter : undefined,
        sort: sortBy
      });
      notify('Đã tải xuống file Excel Nguồn hàng 1688 (.xlsx).', 'ok');
    } catch (err) {
      notify(err?.message || 'Không thể xuất file Excel nguồn hàng.', 'err');
    } finally {
      setExportingXlsx(false);
    }
  }

  async function handleExportBatchPdf() {
    if (exportingPdf) return;
    setExportingPdf(true);
    try {
      try {
        await api.export.batchPnlPdf(1);
        notify('Đã tải xuống Phiếu P&L & Thuế 2026 (.pdf) cho lô #1.', 'ok');
      } catch {
        await api.export.playbooksLawPdf();
        notify('Đã tải xuống Sổ tay 12 Playbook & Luật 2026 (.pdf).', 'ok');
      }
    } catch (err) {
      notify(err?.message || 'Không thể xuất file PDF.', 'err');
    } finally {
      setExportingPdf(false);
    }
  }

  function renderWarmupBanner() {
    if (!warmingUp) return null;
    return (
      <div
        className="card"
        role="status"
        style={{
          padding: '10px 14px',
          marginBottom: 14,
          background: 'var(--info-bg)',
          borderColor: 'var(--info-border)',
          color: 'var(--info)',
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 10
        }}
      >
        <span className="row" style={{ gap: 8, fontSize: 12.5, fontWeight: 600 }}>
          <Icon name="clock" size={15} />
          <span>
            Cơ sở dữ liệu đang khởi tạo sau cold-boot, hệ thống tự động tải lại mỗi 2,5 giây
            {warmupAttempt > 0 ? ` (lần thử ${warmupAttempt}/${MAX_WARMUP_RETRIES})` : ''}...
          </span>
        </span>
        <button
          type="button"
          className="btn ghost xs"
          onClick={() => {
            if (warmupRetryTimerRef.current) {
              clearTimeout(warmupRetryTimerRef.current);
              warmupRetryTimerRef.current = null;
            }
            loadOffers(true);
            loadSummary(true);
          }}
        >
          <Icon name="refresh" size={12} />
          <span>Thử lại ngay</span>
        </button>
      </div>
    );
  }

  function renderUnitEconomicsBar() {
    const liveRateRounded = liveFx?.cnyToVnd ? Math.round(Number(liveFx.cnyToVnd)) : 3550;
    return (
      <div className="econ-bar" aria-label="Bảng tham số Unit Economics trực tiếp">
        <div className="econ-bar-item">
          <span className="econ-bar-label">Tỷ giá CNY / VND</span>
          <input
            type="number"
            min={2500}
            max={5000}
            step={10}
            value={cnyRate}
            onChange={(e) => setCnyRate(e.target.value)}
            aria-label="Tỷ giá CNY sang VND"
          />
          <div className="fx-live-row">
            <span className={`fx-live-pill ${liveFx?.isLive ? 'live' : ''}`} title={liveFx?.source || 'open.er-api.com'}>
              <span className="dot-live" />
              <span>Tỷ giá thực Live: 1¥ = {liveRateRounded.toLocaleString('vi-VN')}đ</span>
            </span>
            {liveFx && (
              <button
                type="button"
                className="btn ghost xs fx-apply-btn"
                onClick={handleApplyLiveFx}
                title="Áp dụng tỷ giá Live CNY/VND vào tính toán"
              >
                Áp dụng tỷ giá Live
              </button>
            )}
          </div>
        </div>
        <div className="econ-bar-item">
          <span className="econ-bar-label">Chế độ nhập &amp; cước TQ-VN</span>
          <select value={mode} onChange={(e) => setMode(e.target.value)} aria-label="Chế độ nhập hàng">
            <option value="retail">Lẻ &lt;50kg (26k/kg · chia ship kiện)</option>
            <option value="bulk">Lô &gt;500kg (18k/kg · giảm -12%)</option>
            <option value="vn_warehouse">Tổng kho VN (Giao 24h)</option>
          </select>
        </div>
        <div className="econ-bar-item">
          <span className="econ-bar-label">Kênh bán &amp; Chi phí Ads</span>
          <select value={channel} onChange={(e) => setChannel(e.target.value)} aria-label="Kênh bán">
            <option value="tiktok_affiliate">TikTok Shop 2026 (HH + 6% + 3k + KOC/Ads 18%)</option>
            <option value="shopee_search">Shopee VN 2026 (HH + 6% + 3k + PiShip + Ads 12%)</option>
            <option value="ads_landing">Landing Page Ads (2% cổng + 26% Ads + 26k ship)</option>
          </select>
        </div>
        <div className="econ-bar-item">
          <span className="econ-bar-label">Tỷ lệ hoàn COD (%)</span>
          <input
            type="number"
            min={0}
            max={50}
            step={1}
            value={returnRatePct}
            onChange={(e) => setReturnRatePct(e.target.value)}
            aria-label="Tỷ lệ hoàn COD phần trăm"
          />
        </div>
      </div>
    );
  }

  function renderSuppliersView() {
    return (
      <>
        <div className="view-header">
          <div>
            <h1 className="view-title">
              <Icon name="store" size={20} />
              <span>NCC 1688 &amp; TikTok Shop VN — Đối chiếu Giá vốn Thực</span>
            </h1>
            <p className="view-subtitle">
              Loại bỏ bẫy đại dương đỏ, tính đủ cước TQ–VN, phí sàn, Ads và tổn thất hoàn COD theo thời gian thực.
            </p>
          </div>
          <div className="row">
            <button
              type="button"
              className="btn ghost sm"
              onClick={() => onSelectSubView && onSelectSubView('playbooks')}
              title="Mở 12 Playbook Nghiệp vụ, Luật 2026 & 35 App Hệ sinh thái"
            >
              <Icon name="shieldCheck" size={14} />
              <span>Luật &amp; 35 App</span>
            </button>
            <button
              type="button"
              className="btn ghost sm"
              onClick={() => onSelectSubView && onSelectSubView('pnl-ledger')}
              title="Mở sổ P&L Lô hàng, 7 Chế độ Thuế & Bản đồ GPS"
            >
              <Icon name="calculator" size={14} />
              <span>P&amp;L &amp; Thuế 2026</span>
            </button>
            <button type="button" className="btn ghost sm" onClick={handleExportCsv}>
              <Icon name="download" size={14} />
              <span>Xuất CSV</span>
            </button>
            <button
              type="button"
              className="btn ghost sm"
              onClick={() => setTt78ModalOpen(true)}
              title="Kiểm định 12 tiêu chí XML TT78 2.1.0 & Payload Hilo CQT cho Lô #1"
            >
              <Icon name="shieldCheck" size={14} />
              <span>XML TT78 / Hilo</span>
            </button>
            {isAdmin ? (
              <>
                <button
                  type="button"
                  className="btn ghost sm"
                  disabled={syncingLive}
                  onClick={handleSyncMarketLive}
                >
                  <Icon name="refresh" size={14} />
                  <span>{syncingLive ? 'Đang đồng bộ...' : 'Đồng bộ thị trường Live'}</span>
                </button>
                <button type="button" className="btn sm" onClick={openCreateModal}>
                  <Icon name="plus" size={14} />
                  <span>Thêm NCC mới</span>
                </button>
              </>
            ) : (
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => onRequireLogin?.()}
                title="Đăng nhập quản trị để thêm, sửa hoặc đồng bộ SKU"
              >
                <Icon name="lock" size={13} />
                <span>Đăng nhập để thêm/sửa</span>
              </button>
            )}
          </div>
        </div>

        {renderWarmupBanner()}

        <div className="kpi-grid">
          <KpiCard
            label="Tổng hồ sơ NCC"
            value={summary?.totalOffers ?? items.length}
            sub="15 ngành hàng đã kiểm định"
            iconName="store"
          />
          <KpiCard
            label="Đạt chuẩn NÊN LÀM"
            value={summary?.winnerCount ?? 0}
            sub={`Biên ròng TB: ${summary?.avgWinnerMarginPct ?? 0}%`}
            delta="Biên >= 15%"
            tone="ok"
            iconName="checkCircle"
          />
          <KpiCard
            label="Bẫy Đại Dương Đỏ (LOẠI)"
            value={summary?.trapCount ?? 0}
            sub="Giá vốn sát/cao hơn giá sàn VN"
            tone="warn"
            iconName="alertTriangle"
          />
          <KpiCard
            label="Landed Cost Winner rẻ nhất"
            value={fmtMoney(summary?.cheapestWinnerLandedVnd || 0)}
            sub={mode === 'bulk' ? 'Theo chế độ Lô >500kg' : mode === 'vn_warehouse' ? 'Theo Tổng kho / Cont' : 'Theo chế độ Nhập lẻ'}
            tone="info"
            iconName="calculator"
          />
        </div>

        <div className="pill-tabs sourcing-cats" role="tablist" aria-label="Lọc ngành hàng nguồn hàng">
          {CATEGORIES.map((cat) => (
            <button
              key={cat}
              type="button"
              role="tab"
              aria-selected={categoryFilter === cat}
              className={`pill-tab ${categoryFilter === cat ? 'active' : ''}`}
              onClick={() => setCategoryFilter(cat)}
            >
              <span>{cat}</span>
              <span className="mono" style={{ fontSize: 11, opacity: 0.85 }}>
                ({categoryCounts[cat] ?? 0})
              </span>
            </button>
          ))}
        </div>

        {renderUnitEconomicsBar()}

        <div className="filter-bar">
          <div className="f-item" style={{ flex: 2, minWidth: 220 }}>
            <label htmlFor="src-search">Tìm kiếm nhanh</label>
            <input
              id="src-search"
              type="text"
              placeholder="SKU, tên sản phẩm, xưởng 1688, từ khóa tiếng Trung..."
              value={searchQuery}
              onChange={(e) => setSearchQuery(e.target.value)}
            />
          </div>
          <div className="f-item">
            <label htmlFor="src-platform">Nguồn cung</label>
            <select id="src-platform" value={platformFilter} onChange={(e) => setPlatformFilter(e.target.value)}>
              {PLATFORMS.map((p) => <option key={p} value={p}>{p}</option>)}
            </select>
          </div>
          <div className="f-item">
            <label htmlFor="src-verdict">Kết luận</label>
            <select id="src-verdict" value={verdictFilter} onChange={(e) => setVerdictFilter(e.target.value)}>
              {VERDICTS.map((v) => <option key={v} value={v}>{v}</option>)}
            </select>
          </div>
          <div className="f-item">
            <label htmlFor="src-sort">Sắp xếp theo</label>
            <select id="src-sort" value={sortBy} onChange={(e) => setSortBy(e.target.value)}>
              {SORTS.map((s) => <option key={s.id} value={s.id}>{s.label}</option>)}
            </select>
          </div>
        </div>

        <div className="card" style={{ padding: 0, overflow: 'hidden' }}>
          <div className="card-header" style={{ padding: '11px 16px', marginBottom: 0 }}>
            <h2 className="card-title" style={{ fontSize: 14 }}>
              <Icon name="listChecks" size={15} />
              <span>Danh sách Nguồn hàng &amp; Giá vốn ({totalSupplierItems} SKU)</span>
            </h2>
            <span className="badge primary tnum">
              Trang {currentPage}/{totalSupplierPages} · {pageSize} SKU/trang
            </span>
          </div>
          <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
            <table className="sourcing-table">
              <thead>
                <tr>
                  <th>SKU &amp; Sản phẩm</th>
                  <th>Ngành &amp; Nguồn</th>
                  <th>NCC &amp; Uy tín</th>
                  <th className="right">Giá vốn (Xưởng ➔ VN)</th>
                  <th className="right">Giá TikTok VN</th>
                  <th className="right">Lãi ròng</th>
                  <th>Kết luận</th>
                  <th className="right">Thao tác</th>
                </tr>
              </thead>
              <tbody>
                {pagedItems.length === 0 ? (
                  <tr>
                    <td colSpan={8} className="center muted" style={{ padding: 28 }}>
                      {loading || warmingUp ? (
                        <span className="row" style={{ justifyContent: 'center', gap: 8 }}>
                          <Icon name="refresh" size={15} />
                          <span>Đang đánh thức dữ liệu từ máy chủ (tự động thử lại mỗi 2,5 giây)...</span>
                        </span>
                      ) : (
                        'Không có nguồn hàng khớp bộ lọc hiện tại.'
                      )}
                    </td>
                  </tr>
                ) : (
                  pagedItems.map((o) => (
                    <tr
                      key={o.id}
                      className={`row-clickable ${o.isRedOceanTrap ? 'trap-row' : ''}`}
                      onClick={() => setSelectedOffer(o)}
                    >
                      <td style={{ minWidth: 155, maxWidth: 205 }}>
                        <div className="row" style={{ gap: 5, marginBottom: 2 }}>
                          <span className="mono" style={{ fontSize: 11, fontWeight: 700, color: 'var(--brand)' }}>
                            {o.skuCode}
                          </span>
                          {o.isRedOceanTrap && (
                            <span className="badge danger" style={{ fontSize: 10, padding: '1px 5px' }}>Bẫy Đỏ</span>
                          )}
                        </div>
                        <div style={{ fontWeight: 700, fontSize: 12.2, lineHeight: 1.32 }}>{o.productName}</div>
                        <div className="muted" style={{ fontSize: 10.8 }}>{o.subNiche}</div>
                        {Array.isArray(o.strengths) && o.strengths.length > 0 && (
                          <div style={{ marginTop: 3, fontSize: 10.2, color: 'var(--ok)', lineHeight: 1.3 }} title={o.strengths.join(' | ')}>
                            + {o.strengths[0].length > 46 ? `${o.strengths[0].slice(0, 46)}…` : o.strengths[0]}
                          </div>
                        )}
                      </td>
                      <td style={{ minWidth: 102, maxWidth: 132 }}>
                        <div style={{ fontWeight: 600, fontSize: 11.5, lineHeight: 1.3 }}>{o.category}</div>
                        <span className={`badge ${o.sourcePlatform === '1688' ? 'primary' : o.sourcePlatform === 'Tổng kho VN' ? 'info' : 'secondary'}`} style={{ marginTop: 4, fontSize: 10, padding: '1.5px 6px' }}>
                          {o.sourcePlatform}
                        </span>
                      </td>
                      <td style={{ minWidth: 140, maxWidth: 175 }}>
                        <div style={{ fontWeight: 600, fontSize: 11.8, lineHeight: 1.3 }}>{o.supplierName}</div>
                        <div className="muted" style={{ fontSize: 10.5 }}>{o.supplierRegion}</div>
                        <div className="row" style={{ gap: 4, marginTop: 3 }}>
                          <span className="pill" style={{ fontSize: 10, padding: '1px 5px' }}>{o.badgeTier}</span>
                          <span className="mono" style={{ fontSize: 10.5, color: '#b45309', display: 'inline-flex', alignItems: 'center', gap: 2 }}>
                            <Icon name="star" size={10} filled />
                            {Number(o.trustScore).toFixed(1)} · {o.yearsInBusiness}n
                          </span>
                        </div>
                      </td>
                      <td className="right mono" style={{ whiteSpace: 'nowrap' }}>
                        <div style={{ fontWeight: 800, color: 'var(--text)' }}>{fmtMoney(o.activeLandedCostVnd)}</div>
                        <div className="muted" style={{ fontSize: 10.5 }}>
                          {o.factoryPriceCny > 0
                            ? `${Number(o.factoryPriceCny).toFixed(1)}¥ (+${Number(o.domesticCnShipCny).toFixed(0)}¥/kiện) · Lô ${fmtMoney(o.landedCostBulkVnd)}`
                            : `Kho VN · MOQ ${o.moq} · ${o.weightKg}kg`}
                        </div>
                      </td>
                      <td className="right mono" style={{ whiteSpace: 'nowrap' }}>
                        <div style={{ fontWeight: 700 }}>{fmtMoney(o.marketPriceTikTokVn)}</div>
                        <div className="muted" style={{ fontSize: 10.5 }}>
                          Mục tiêu: {fmtMoney(o.targetSalePriceVnd)} ({Number(o.priceMultiple).toFixed(2)}x)
                        </div>
                      </td>
                      <td className="right mono" style={{ whiteSpace: 'nowrap' }}>
                        <div style={{ fontWeight: 800, color: o.netProfitVnd > 0 ? 'var(--ok)' : 'var(--err)' }}>
                          {o.netProfitVnd > 0 ? '+' : ''}{fmtMoney(o.netProfitVnd)}
                        </div>
                        <div style={{ fontSize: 10.5, fontWeight: 700, color: o.netMarginPct >= 15 ? 'var(--ok)' : o.netMarginPct > 0 ? 'var(--warn)' : 'var(--err)' }}>
                          {Number(o.netMarginPct).toFixed(1)}% ròng
                        </div>
                      </td>
                      <td style={{ whiteSpace: 'nowrap' }}>
                        <span className={`badge ${getVerdictBadgeClass(o.verdict)}`} style={{ fontSize: 10.8, padding: '2px 7px' }}>{o.verdict}</span>
                      </td>
                      <td className="right" style={{ whiteSpace: 'nowrap' }}>
                        <div style={{ display: 'inline-flex', alignItems: 'center', justifyContent: 'flex-end', gap: 4 }}>
                          <button
                            type="button"
                            className="btn ghost xs"
                            style={{ padding: '4px 6px' }}
                            onClick={(e) => {
                              e.stopPropagation();
                              setSelectedOffer(o);
                            }}
                            title="Xem chi tiết nguồn hàng"
                            aria-label={`Xem chi tiết ${o.skuCode}`}
                          >
                            <Icon name="eye" size={13} />
                          </button>
                          {isAdmin && (
                            <button
                              type="button"
                              className="btn xs"
                              style={{ padding: '4px 7px' }}
                              disabled={promotingId === o.id}
                              onClick={(e) => handlePromoteToSku(o, e)}
                              title="Đẩy nguồn hàng này sang Danh mục SKU TMĐT"
                            >
                              {promotingId === o.id ? '...' : '+ SKU'}
                            </button>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))
                )}
              </tbody>
            </table>
          </div>
          <PaginationBar
            page={currentPage}
            pageSize={pageSize}
            totalItems={totalSupplierItems}
            onPageChange={setPage}
            onPageSizeChange={(next) => {
              setPageSize(next);
              setPage(1);
            }}
            itemLabel="SKU"
          />
        </div>
      </>
    );
  }

  function renderArbitrageView() {
    const evalPool = allOffers.length > 0 ? allOffers : items;
    const traps = evalPool.filter((x) => x.isRedOceanTrap || x.verdict === 'LOẠI');
    const winners = evalPool
      .filter((x) => x.verdict === 'NÊN LÀM')
      .sort((a, b) => b.netMarginPct - a.netMarginPct || b.netProfitVnd - a.netProfitVnd)
      .slice(0, 8);
    const categories = summary?.categories || [];

    return (
      <>
        <div className="view-header">
          <div>
            <h1 className="view-title">
              <Icon name="trendingUp" size={20} />
              <span>Phá vỡ Giá vốn 1688 &amp; Kiểm định Pivot Ngành hàng</span>
            </h1>
            <p className="view-subtitle">
              Đối chiếu trực diện Bẫy Đại Dương Đỏ vs Micro-Niche / Combo thắng và 4 đòn bẩy hạ giá vốn sâu hơn mặt bằng 1688.
            </p>
          </div>
          <button
            type="button"
            className="btn ghost sm"
            onClick={() => onSelectSubView && onSelectSubView('suppliers')}
          >
            <Icon name="store" size={14} />
            <span>Mở bảng NCC chi tiết</span>
          </button>
        </div>

        {renderWarmupBanner()}
        {renderUnitEconomicsBar()}

        {/* 4.1 Side-by-side Red-Ocean Traps vs Winners */}
        <div className="dash-grid-equal">
          <div className="card">
            <div className="card-header">
              <h2 className="card-title" style={{ color: 'var(--err)' }}>
                <Icon name="alertTriangle" size={16} />
                <span>Bẫy Đại Dương Đỏ (LOẠI ngay khi nhập lẻ)</span>
              </h2>
              <span className="badge danger">{traps.length} mã cảnh báo</span>
            </div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 9 }}>
              {traps.length === 0 ? (
                <div className="muted">Không có mã bẫy đỏ trong bộ lọc hiện tại (chuyển ngành về Tất cả để xem).</div>
              ) : (
                traps.map((t) => (
                  <div
                    key={t.id}
                    className="launch-item trap-row"
                    style={{ cursor: 'pointer' }}
                    onClick={() => setSelectedOffer(t)}
                  >
                    <div style={{ minWidth: 0, flex: 1 }}>
                      <div className="row" style={{ gap: 6 }}>
                        <span className="mono" style={{ fontSize: 11, fontWeight: 700, color: 'var(--err)' }}>{t.skuCode}</span>
                        <span className="badge danger">{t.verdict}</span>
                      </div>
                      <div style={{ fontWeight: 700, fontSize: 13 }}>{t.productName}</div>
                      <div className="muted" style={{ fontSize: 11.5 }}>{t.notes}</div>
                    </div>
                    <div className="right mono" style={{ flexShrink: 0 }}>
                      <div style={{ fontWeight: 800, color: 'var(--err)' }}>Vốn: {fmtMoney(t.activeLandedCostVnd)}</div>
                      <div className="muted" style={{ fontSize: 11 }}>TikTok VN: {fmtMoney(t.marketPriceTikTokVn)}</div>
                      <div style={{ fontSize: 11, fontWeight: 700, color: 'var(--err)' }}>
                        Lãi: {fmtMoney(t.netProfitVnd)}
                      </div>
                    </div>
                  </div>
                ))
              )}
            </div>
          </div>

          <div className="card">
            <div className="card-header">
              <h2 className="card-title" style={{ color: 'var(--ok)' }}>
                <Icon name="checkCircle" size={16} />
                <span>Micro-Niche &amp; Combo Thắng (Biên ròng &gt;= 15%)</span>
              </h2>
              <span className="badge success">{winners.length} mã nổi bật</span>
            </div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 9 }}>
              {winners.map((w) => (
                <div
                  key={w.id}
                  className="launch-item"
                  style={{ cursor: 'pointer' }}
                  onClick={() => setSelectedOffer(w)}
                >
                  <div style={{ minWidth: 0, flex: 1 }}>
                    <div className="row" style={{ gap: 6 }}>
                      <span className="mono" style={{ fontSize: 11, fontWeight: 700, color: 'var(--brand)' }}>{w.skuCode}</span>
                      <span className="badge success">{Number(w.priceMultiple).toFixed(2)}x</span>
                    </div>
                    <div style={{ fontWeight: 700, fontSize: 13 }}>{w.productName}</div>
                    <div className="muted" style={{ fontSize: 11.5 }}>{w.category} · {w.supplierRegion}</div>
                  </div>
                  <div className="right mono" style={{ flexShrink: 0 }}>
                    <div style={{ fontWeight: 800, color: 'var(--ok)' }}>+{fmtMoney(w.netProfitVnd)}</div>
                    <div style={{ fontSize: 11, fontWeight: 700, color: 'var(--ok)' }}>{Number(w.netMarginPct).toFixed(1)}% ròng</div>
                    <div className="muted" style={{ fontSize: 11 }}>Vốn: {fmtMoney(w.activeLandedCostVnd)}</div>
                  </div>
                </div>
              ))}
            </div>
          </div>
        </div>

        {/* 4.2 Four Cost-Down Playbook Cards */}
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">
              <Icon name="sliders" size={16} />
              <span>4 Chiến lược Phá vỡ Giá vốn (Cost-Down Playbook)</span>
            </h2>
            <span className="muted">Áp dụng trực tiếp xuống bộ lọc bảng nguồn hàng</span>
          </div>
          <div className="dash-grid-equal" style={{ marginBottom: 0 }}>
            {COST_DOWN_CARDS.map((c) => (
              <div key={c.id} className="pivot-card">
                <div className="row" style={{ justifyContent: 'space-between' }}>
                  <span className="row" style={{ gap: 7, fontWeight: 700, fontSize: 13.5 }}>
                    <Icon name={c.icon} size={16} />
                    <span>{c.title}</span>
                  </span>
                  <span className="badge primary">{c.tag}</span>
                </div>
                <p className="muted" style={{ margin: 0, fontSize: 12.5 }}>{c.desc}</p>
                <div>
                  <button
                    type="button"
                    className="btn ghost xs"
                    onClick={() => {
                      setCategoryFilter('Tất cả');
                      setPlatformFilter(c.filterPlatform || 'Tất cả');
                      setVerdictFilter(c.filterVerdict || 'Tất cả');
                      setSearchQuery('');
                      if (c.actionMode) setMode(c.actionMode);
                      if (onSelectSubView) onSelectSubView('suppliers');
                    }}
                  >
                    <span>{c.actionLabel}</span>
                    <Icon name="arrowRight" size={12} />
                  </button>
                </div>
              </div>
            ))}
          </div>
        </div>

        {/* 4.3 15-Category Pivot Comparison Chart */}
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">
              <Icon name="barChart" size={16} />
              <span>Kiểm định Pivot 15 Ngành hàng (Tỷ lệ Winner &amp; Biên ròng Trung bình)</span>
            </h2>
            <span className="muted">Nhấn vào từng ngành để nhảy thẳng vào danh sách NCC</span>
          </div>
          <div className="pivot-grid">
            {categories.map((cat) => {
              const barPct = Math.max(8, Math.min(100, Math.round(cat.winnerRatePct)));
              return (
                <div key={cat.category} className="pivot-card">
                  <div className="row" style={{ justifyContent: 'space-between' }}>
                    <strong style={{ fontSize: 13.5 }}>{cat.category}</strong>
                    <span className={`badge ${cat.winnerRatePct >= 75 ? 'success' : cat.winnerRatePct >= 50 ? 'primary' : 'warning'}`}>
                      {cat.winnerCount}/{cat.totalOffers} Winner ({cat.winnerRatePct}%)
                    </span>
                  </div>
                  <div className="match-wrap">
                    <div className="match-bar-track">
                      <div className="match-bar-fill" style={{ width: `${barPct}%` }} />
                    </div>
                    <span className="mono" style={{ fontSize: 11.5, fontWeight: 700 }}>{cat.avgNetMarginPct}% ròng TB</span>
                  </div>
                  <div className="kv-grid" style={{ gap: 6 }}>
                    <div>
                      <div className="kv-label">Vốn thấp nhất</div>
                      <div className="kv-val mono">{fmtMoney(cat.cheapestLandedCostVnd)}</div>
                    </div>
                    <div>
                      <div className="kv-label">Hệ số giá TB</div>
                      <div className="kv-val mono">{Number(cat.avgPriceMultiple).toFixed(2)}x</div>
                    </div>
                  </div>
                  {(Array.isArray(cat.strengths) && cat.strengths.length > 0) && (
                    <div style={{ fontSize: 11.5, color: 'var(--ok)', background: 'var(--ok-bg)', border: '1px solid var(--ok-border)', borderRadius: 7, padding: '6px 8px' }}>
                      <strong>Điểm mạnh:</strong> {cat.strengths.slice(0, 2).join(' · ')}
                    </div>
                  )}
                  {(Array.isArray(cat.weaknesses) && cat.weaknesses.length > 0) && (
                    <div style={{ fontSize: 11.5, color: 'var(--warn)', background: 'var(--warn-bg)', border: '1px solid var(--warn-border)', borderRadius: 7, padding: '6px 8px' }}>
                      <strong>Lưu ý / Điểm yếu:</strong> {cat.weaknesses.slice(0, 2).join(' · ')}
                    </div>
                  )}
                  {cat.bestChannels && (
                    <div className="muted" style={{ fontSize: 11.2 }}>
                      <strong>Kênh bán tối ưu:</strong> {cat.bestChannels}
                    </div>
                  )}
                  <div className="row" style={{ gap: 6 }}>
                    <button
                      type="button"
                      className="btn ghost xs"
                      onClick={() => {
                        setCategoryFilter(cat.category);
                        setPlatformFilter('Tất cả');
                        setVerdictFilter('Tất cả');
                        setSearchQuery('');
                        if (onSelectSubView) onSelectSubView('suppliers');
                      }}
                    >
                      <span>Lọc {cat.category}</span>
                      <Icon name="arrowRight" size={12} />
                    </button>
                  </div>
                </div>
              );
            })}
          </div>
        </div>
      </>
    );
  }

  function renderValidation14dView() {
    const topWinners = summary?.topWinners || [];
    const pctDone = allChecklistSteps.length > 0
      ? Math.round((doneStepsCount * 100) / allChecklistSteps.length)
      : 0;

    return (
      <>
        <div className="view-header">
          <div>
            <h1 className="view-title">
              <Icon name="listChecks" size={20} />
              <span>Kế hoạch Kiểm chứng Nhanh 14 Ngày (Vốn tối thiểu)</span>
            </h1>
            <p className="view-subtitle">
              Top 5 Winner SKUs xếp hạng tự động theo biên lãi &amp; uy tín xưởng, kèm checklist thực chiến 14 ngày.
            </p>
          </div>
          <div className="row">
            <span className="badge primary">Tiến độ: {doneStepsCount}/{allChecklistSteps.length} ({pctDone}%)</span>
            <button
              type="button"
              className="btn gray xs"
              onClick={() => {
                setChecklist({});
                notify('Đã đặt lại tiến độ checklist 14 ngày.', 'ok');
              }}
            >
              Đặt lại checklist
            </button>
          </div>
        </div>

        {renderWarmupBanner()}
        {renderUnitEconomicsBar()}

        <div className="card">
          <div className="card-header">
            <h2 className="card-title">
              <Icon name="award" size={16} />
              <span>Top 5 SKU Vượt Vòng Kiểm Định (Sẵn sàng Test 14 Ngày)</span>
            </h2>
            <span className="muted">Tự động xếp hạng theo Biên lãi ròng &amp; Điểm uy tín NCC</span>
          </div>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>#</th>
                  <th>SKU &amp; Sản phẩm</th>
                  <th>Ngành</th>
                  <th>NCC &amp; Cụm xưởng</th>
                  <th className="right">Vốn về tay VN</th>
                  <th className="right">Giá bán mục tiêu</th>
                  <th className="right">Lãi ròng / đơn</th>
                  <th className="right">Thao tác</th>
                </tr>
              </thead>
              <tbody>
                {topWinners.map((w, idx) => (
                  <tr key={w.id} className="row-clickable" onClick={() => setSelectedOffer(w)}>
                    <td className="mono" style={{ fontWeight: 800 }}>#{idx + 1}</td>
                    <td>
                      <div className="mono" style={{ fontSize: 11, color: 'var(--brand)', fontWeight: 700 }}>{w.skuCode}</div>
                      <div style={{ fontWeight: 700 }}>{w.productName}</div>
                    </td>
                    <td>{w.category}</td>
                    <td>
                      <div style={{ fontWeight: 600 }}>{w.supplierName}</div>
                      <div className="muted" style={{ fontSize: 11 }}>{w.supplierRegion} · {w.trustScore} sao</div>
                    </td>
                    <td className="right mono">{fmtMoney(w.activeLandedCostVnd)}</td>
                    <td className="right mono">{fmtMoney(w.targetSalePriceVnd)} ({Number(w.priceMultiple).toFixed(2)}x)</td>
                    <td className="right mono" style={{ color: 'var(--ok)', fontWeight: 800 }}>
                      +{fmtMoney(w.netProfitVnd)} ({Number(w.netMarginPct).toFixed(1)}%)
                    </td>
                    <td className="right">
                      {isAdmin ? (
                        <button
                          type="button"
                          className="btn xs"
                          disabled={promotingId === w.id}
                          onClick={(e) => handlePromoteToSku(w, e)}
                        >
                          {promotingId === w.id ? '...' : 'Đưa vào SKU'}
                        </button>
                      ) : (
                        <button
                          type="button"
                          className="btn ghost xs"
                          onClick={(e) => {
                            e.stopPropagation();
                            setSelectedOffer(w);
                          }}
                        >
                          <Icon name="eye" size={13} />
                          <span>Chi tiết</span>
                        </button>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <PaginationBar
            page={currentPage}
            pageSize={pageSize}
            totalItems={totalSupplierItems}
            onPageChange={setPage}
            onPageSizeChange={(next) => {
              setPageSize(next);
              setPage(1);
            }}
            itemLabel="SKU"
          />
        </div>

        <div className="dash-grid-equal">
          {TEST_14D_PHASES.map((phase) => {
            const phaseDone = phase.steps.filter((s) => checklist[s.id]).length;
            return (
              <div key={phase.id} className="check-phase">
                <div className="row" style={{ justifyContent: 'space-between' }}>
                  <div>
                    <div className="mono" style={{ fontSize: 11.5, fontWeight: 700, color: 'var(--brand)' }}>{phase.days}</div>
                    <strong style={{ fontSize: 14.5 }}>{phase.title}</strong>
                  </div>
                  <span className={`badge ${phaseDone === phase.steps.length ? 'success' : 'secondary'}`}>
                    {phaseDone}/{phase.steps.length} · {phase.badge}
                  </span>
                </div>
                {phase.steps.map((step) => {
                  const checked = Boolean(checklist[step.id]);
                  return (
                    <label key={step.id} className={`check-item ${checked ? 'done' : ''}`} style={{ marginBottom: 0 }}>
                      <input
                        type="checkbox"
                        checked={checked}
                        onChange={() => setChecklist((prev) => ({ ...prev, [step.id]: !prev[step.id] }))}
                      />
                      <span style={{ fontSize: 12.8, fontWeight: checked ? 600 : 500, color: 'var(--text)' }}>
                        {step.text}
                      </span>
                    </label>
                  );
                })}
              </div>
            );
          })}
        </div>
      </>
    );
  }

  const offersPool = allOffers.length > 0 ? allOffers : items;
  const usesLocalExportBridge = subView === 'suppliers' || subView === 'arbitrage' || subView === 'validation-14d';

  const localExportConfig = useMemo(() => {
    if (subView === 'arbitrage') {
      const pool = (allOffers.length > 0 ? allOffers : items);
      const highlights = pool.filter((x) => x.isRedOceanTrap || x.verdict === 'LOẠI' || x.verdict === 'NÊN LÀM');
      const rows = (highlights.length ? highlights : pool).slice(0, 80).map((x) => [
        x.skuCode,
        x.productName,
        x.category,
        x.sourcePlatform,
        x.verdict,
        Math.round(Number(x.activeLandedCostVnd || 0)),
        Math.round(Number(x.marketPriceTikTokVn || 0)),
        Math.round(Number(x.netProfitVnd || 0)),
        `${Number(x.netMarginPct || 0).toFixed(1)}%`
      ]);
      return {
        title: 'Phá vỡ Giá vốn 1688 & Bẫy Đại Dương Đỏ',
        onExportExcel: () => api.export.tableXlsx({
          title: 'Phá vỡ Giá vốn 1688 & Bẫy Đại Dương Đỏ',
          subtitle: `Tổng ${rows.length} mã đối chiếu · Tỷ giá 1¥ = ${Math.round(Number(cnyRate) || 3550).toLocaleString('vi-VN')}đ`,
          fileName: 'pha-vo-gia-von-1688.xlsx',
          columns: ['SKU', 'Sản phẩm', 'Ngành', 'Nguồn', 'Kết luận', 'Landed Cost', 'Giá TikTok VN', 'Lãi ròng', 'Biên ròng'],
          rows
        }),
        onExportPdf: () => api.export.tablePdf({
          title: 'Phá vỡ Giá vốn 1688 & Bẫy Đại Dương Đỏ',
          subtitle: `Đối chiếu Winner vs Bẫy Đỏ (${rows.length} mã tiêu biểu)`,
          fileName: 'pha-vo-gia-von-1688.pdf',
          columns: ['SKU', 'Sản phẩm', 'Kết luận', 'Landed Cost', 'TikTok VN', 'Lãi ròng', 'Biên'],
          rows: rows.map((r) => [r[0], r[1], r[4], fmtMoney(r[5]), fmtMoney(r[6]), fmtMoney(r[7]), r[8]])
        })
      };
    }

    if (subView === 'validation-14d') {
      const topWinners = summary?.topWinners || [];
      const rows = TEST_14D_PHASES.flatMap((phase) =>
        phase.steps.map((step) => [
          phase.days,
          phase.title,
          step.text,
          checklist[step.id] ? 'Đã hoàn thành' : 'Chưa làm',
          topWinners[0] ? `${topWinners[0].skuCode} (+${fmtMoney(topWinners[0].netProfitVnd)})` : '—'
        ])
      );
      return {
        title: 'Kế hoạch Kiểm chứng Nhanh 14 Ngày',
        onExportExcel: () => api.export.tableXlsx({
          title: 'Kế hoạch Kiểm chứng Nhanh 14 Ngày & Top Winner',
          subtitle: `Tiến độ checklist: ${doneStepsCount}/${allChecklistSteps.length} bước · Top ${topWinners.length} Winner SKU`,
          fileName: 'ke-hoach-test-14-ngay.xlsx',
          columns: ['Giai đoạn', 'Mục tiêu', 'Hành động chi tiết', 'Trạng thái', 'SKU Winner dẫn đầu'],
          rows
        }),
        onExportPdf: () => api.export.tablePdf({
          title: 'Kế hoạch Kiểm chứng Nhanh 14 Ngày',
          subtitle: `Tiến độ checklist: ${doneStepsCount}/${allChecklistSteps.length} bước`,
          fileName: 'ke-hoach-test-14-ngay.pdf',
          columns: ['Giai đoạn', 'Mục tiêu', 'Hành động chi tiết', 'Trạng thái'],
          rows: rows.map((r) => [r[0], r[1], r[2], r[3]])
        })
      };
    }

    const supRows = items.slice(0, 120).map((o) => [
      o.skuCode,
      o.productName,
      o.category,
      o.sourcePlatform,
      o.supplierName,
      fmtMoney(o.activeLandedCostVnd),
      fmtMoney(o.targetSalePriceVnd),
      fmtMoney(o.netProfitVnd),
      `${Number(o.netMarginPct || 0).toFixed(1)}%`,
      o.verdict
    ]);
    return {
      title: 'NCC 1688 & Giá vốn Thực',
      onExportExcel: handleExportXlsx,
      onExportPdf: () => api.export.tablePdf({
        title: 'NCC 1688 & TikTok Shop VN — Đối chiếu Giá vốn Thực',
        subtitle: `Ngành: ${categoryFilter} · Kênh: ${channel} · ${items.length} SKU`,
        fileName: 'nguon-hang-1688-doi-chieu.pdf',
        columns: ['SKU', 'Sản phẩm', 'Ngành', 'Nguồn', 'Xưởng / NCC', 'Vốn tay VN', 'Giá bán', 'Lãi ròng', 'Biên', 'Kết luận'],
        rows: supRows
      })
    };
  }, [
    subView, items, allOffers, summary, checklist, doneStepsCount, allChecklistSteps.length,
    categoryFilter, platformFilter, verdictFilter, sortBy, searchQuery, cnyRate, mode, channel, returnRatePct
  ]);

  const activeWorkflowStep =
    subView === 'arbitrage' ? 'po-b2-red-ocean'
      : subView === 'pnl-ledger' ? 'po-b3-inbound'
        : subView === 'market-ops' ? 'po-b4-cod'
          : subView === 'playbooks' ? 'po-b5-tt78'
            : subView === 'validation-14d' ? 'po-b7-risk'
              : 'po-b1-compare';

  const workflowSteps = [
    {
      id: 'po-b1-compare',
      stepNo: 1,
      phase: 'input',
      title: 'So sánh Giá vốn 1688/Taobao vs Sàn VN',
      subtitle: 'Đối chiếu đa nguồn giá xưởng 1688, TikTok Shop, Shopee & Tổng kho VN',
      role: 'Sourcing',
      count: summary?.totalOffers ?? items.length,
      countLabel: 'SKU',
      status: 'ok',
      action: () => onSelectSubView?.('suppliers')
    },
    {
      id: 'po-b2-red-ocean',
      stepNo: 2,
      phase: 'approve',
      title: 'Lọc Bẫy Đại Dương Đỏ & Chọn NCC',
      subtitle: 'Loại mã bẫy giá vốn sát sàn & chốt xưởng Đầu Trâu đạt chuẩn >= 15%',
      role: 'Quản lý',
      count: summary?.winnerCount ?? 0,
      countLabel: 'NÊN LÀM',
      status: Number(summary?.trapCount || 0) > 0 ? 'warn' : 'ok',
      _defaultRoute: '/sourcing/arbitrage',
      passLabel: 'Đặt hàng & Nhập kho TQ–VN',
      passRoute: '/sourcing/pnl-ledger',
      failLabel: 'So sánh lại NCC 1688',
      failRoute: '/sourcing/suppliers',
      action: () => onSelectSubView?.('arbitrage')
    },
    {
      id: 'po-b3-inbound',
      stepNo: 3,
      phase: 'process',
      title: 'Đặt hàng, Vận chuyển TQ–VN & Nhập kho',
      subtitle: 'Theo dõi lô hàng TQ–VN, thông quan C/O Form E & nhập kho thực tế',
      role: 'Kho vận',
      countLabel: 'TQ–VN',
      status: 'ok',
      _defaultRoute: '/sourcing/pnl-ledger',
      passLabel: 'Quét Thị trường & Đơn COD',
      passRoute: '/sourcing/market-ops',
      failLabel: 'Rà soát Bẫy giá & Chi phí',
      failRoute: '/sourcing/arbitrage',
      action: () => onSelectSubView?.('pnl-ledger')
    },
    {
      id: 'po-b4-cod',
      stepNo: 4,
      phase: 'process',
      title: 'Vận hành Bán hàng & Theo dõi Đơn COD',
      subtitle: 'Quét thị trường, đẩy đơn đa kênh & kiểm soát rủi ro hoàn COD',
      role: 'Bán hàng',
      countLabel: 'COD',
      status: 'ok',
      _defaultRoute: '/sourcing/market-ops',
      passLabel: 'Kế hoạch Test 14 Ngày',
      passRoute: '/sourcing/validation-14d',
      failLabel: 'Đối soát Lãi/Lỗ Lô hàng',
      failRoute: '/sourcing/pnl-ledger',
      action: () => {
        if (isAdmin && onNavigateTab) onNavigateTab('workflows', 'orders');
        else onSelectSubView?.('market-ops');
      }
    },
    {
      id: 'po-b5-tt78',
      stepNo: 5,
      phase: 'finance',
      title: 'Hóa đơn TT78/Hilo & Thuế 2026',
      subtitle: 'Phát hành XML TT78 2.1.0, XAdES-BES & tính 7 chế độ thuế 2026',
      role: 'Kế toán',
      countLabel: 'TT78',
      status: 'ok',
      _defaultRoute: '/sourcing/playbooks',
      passLabel: 'Đối soát 6 Hũ & P&L',
      passRoute: '/sourcing/pnl-ledger',
      failLabel: 'Kiểm tra Playbook Thuế 2026',
      failRoute: '/sourcing/playbooks',
      action: () => setTt78ModalOpen(true)
    },
    {
      id: 'po-b6-sixjars',
      stepNo: 6,
      phase: 'finance',
      title: 'Đối soát 6 Hũ Dòng tiền & P&L',
      subtitle: 'Phân bổ 6 Hũ tài chính, dòng tiền thuần & theo dõi số tháng Runway',
      role: 'Tài chính',
      countLabel: '6 Hũ',
      status: 'ok',
      action: () => {
        if (isAdmin && onNavigateTab) onNavigateTab('finance', 'cashflow-bi');
        else onSelectSubView?.('pnl-ledger');
      }
    },
    {
      id: 'po-b7-risk',
      stepNo: 7,
      phase: 'done',
      title: 'Báo cáo Biên ròng & Quản trị Rủi ro',
      subtitle: 'Chốt biên ròng sau thuế, kế hoạch test 14 ngày & xuất Excel/PDF',
      role: 'Chủ shop',
      count: `${summary?.avgWinnerMarginPct ?? 0}%`,
      countLabel: 'biên TB',
      status: 'ok',
      action: () => {
        if (isAdmin && onNavigateTab) onNavigateTab('dashboard', 'overview');
        else onSelectSubView?.('validation-14d');
      }
    }
  ];

  return (
    <div>
      {usesLocalExportBridge && (
        <SourcingExportBridge
          config={localExportConfig}
          deps={[localExportConfig]}
        />
      )}
      <VinaWorkflowMap
        title="Luồng Sourcing 1688, Vận hành & Dòng tiền 6 Hũ (7 Bước)"
        subtitle="Từ So sánh Giá vốn → Lọc Bẫy Đỏ → Nhập kho TQ–VN → Đơn COD → Hóa đơn TT78/Hilo → Đối soát 6 Hũ → Báo cáo Biên ròng."
        steps={workflowSteps}
        activeStepId={activeWorkflowStep}
        onSelectStep={(step) => {
          if (step?.route && step.route !== step._defaultRoute) {
            const [tab, sub] = String(step.route).replace(/^\//, '').split('/');
            if (tab === 'sourcing' && sub) {
              onSelectSubView?.(sub);
              return;
            }
            if (isAdmin && onNavigateTab && tab) {
              onNavigateTab(tab, sub);
              return;
            }
            if (sub) {
              onSelectSubView?.(sub);
              return;
            }
          }
          step?.action?.();
        }}
      />

      {subView === 'pnl-ledger' ? (
        <ShipmentLedgerView
          isAdmin={isAdmin}
          onRequireLogin={onRequireLogin}
          notify={notify}
          onNavigateSubView={onSelectSubView}
        />
      ) : subView === 'playbooks' ? (
        <PlaybooksEcosystemView
          notify={notify}
          onNavigateSubView={onSelectSubView}
        />
      ) : subView === 'market-ops' ? (
        <MarketScannerWorkflowView
          offers={offersPool}
          cnyRate={Number(cnyRate) || 3550}
          mode={mode}
          channel={channel}
          returnRatePct={getSafeReturnRatePct(returnRatePct)}
          notify={notify}
          onOpenVideoStudio={openVideoForSku}
        />
      ) : subView === 'video-studio' ? (
        <VideoRenderStudioView
          offers={offersPool}
          initialSkuCode={videoSkuCode}
          cnyRate={Number(cnyRate) || 3550}
          mode={mode}
          channel={channel}
          notify={notify}
          incomingAiVideoRequest={incomingAiVideoRequest}
          onConsumeIncomingAiVideoRequest={onConsumeIncomingAiVideoRequest}
        />
      ) : subView === 'arbitrage' ? (
        renderArbitrageView()
      ) : subView === 'validation-14d' ? (
        renderValidation14dView()
      ) : (
        renderSuppliersView()
      )}

      <SkuAnalysis360Drawer
        offer={selectedOffer}
        open={Boolean(selectedOffer)}
        onClose={() => setSelectedOffer(null)}
        cnyRate={Number(cnyRate) || 3550}
        mode={mode}
        channel={channel}
        returnRatePct={getSafeReturnRatePct(returnRatePct)}
        isAdmin={isAdmin}
        promotingId={promotingId}
        onRequireLogin={onRequireLogin}
        onEdit={openEditModal}
        onDelete={handleDeleteOffer}
        onPromoteToSku={(offer) => handlePromoteToSku(offer)}
        onJumpVideo={openVideoForSku}
        onJumpLedger={() => {
          setSelectedOffer(null);
          if (onSelectSubView) onSelectSubView('pnl-ledger');
        }}
        onJumpPlaybooks={() => {
          setSelectedOffer(null);
          if (onSelectSubView) onSelectSubView('playbooks');
        }}
        notify={notify}
      />

      {modalOpen && (
        <div
          className="modal-bg"
          onMouseDown={(e) => { modalBackdropRef.current = e.target === e.currentTarget; }}
          onClick={(e) => {
            if (modalBackdropRef.current && e.target === e.currentTarget) setModalOpen(false);
            modalBackdropRef.current = false;
          }}
        >
          <div className="modal wide" onClick={(e) => e.stopPropagation()} role="dialog" aria-modal="true" aria-label={editingId ? 'Sửa hồ sơ nguồn hàng' : 'Thêm NCC mới'}>
            <div className="modal-head">
              <h2>{editingId ? `Cập nhật NCC ${form.skuCode}` : 'Thêm Nhà cung cấp / Nguồn hàng mới'}</h2>
              <button type="button" className="btn gray xs" onClick={() => setModalOpen(false)} aria-label="Đóng">
                <Icon name="x" size={14} />
              </button>
            </div>
            <form onSubmit={handleSaveModal}>
              <div className="modal-body">
                <div className="form-grid">
                  <div>
                    <label htmlFor="f-sku">Mã SKU *</label>
                    <input id="f-sku" required value={form.skuCode} onChange={(e) => setForm({ ...form, skuCode: e.target.value })} placeholder="VD: OFF-DESK-PAD" />
                  </div>
                  <div>
                    <label htmlFor="f-name">Tên sản phẩm *</label>
                    <input id="f-name" required value={form.productName} onChange={(e) => setForm({ ...form, productName: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-cat">Ngành hàng *</label>
                    <select id="f-cat" value={form.category} onChange={(e) => setForm({ ...form, category: e.target.value })}>
                      {CATEGORIES.filter((c) => c !== 'Tất cả').map((c) => <option key={c} value={c}>{c}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="f-niche">Phân khúc ngách</label>
                    <input id="f-niche" value={form.subNiche} onChange={(e) => setForm({ ...form, subNiche: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-plat">Nền tảng nguồn *</label>
                    <select id="f-plat" value={form.sourcePlatform} onChange={(e) => setForm({ ...form, sourcePlatform: e.target.value })}>
                      {PLATFORMS.filter((p) => p !== 'Tất cả').map((p) => <option key={p} value={p}>{p}</option>)}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="f-sup">Tên Nhà cung cấp *</label>
                    <input id="f-sup" required value={form.supplierName} onChange={(e) => setForm({ ...form, supplierName: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-reg">Cụm xưởng / Khu vực</label>
                    <input id="f-reg" value={form.supplierRegion} onChange={(e) => setForm({ ...form, supplierRegion: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-badge">Huy hiệu</label>
                    <select id="f-badge" value={form.badgeTier} onChange={(e) => setForm({ ...form, badgeTier: e.target.value })}>
                      <option value="Đầu Trâu 1688">Đầu Trâu 1688</option>
                      <option value="Xưởng Thực lực 1688">Xưởng Thực lực 1688</option>
                      <option value="TikTok Mall / Top Shop">TikTok Mall / Top Shop</option>
                      <option value="Tổng kho Sỉ VN">Tổng kho Sỉ VN</option>
                    </select>
                  </div>
                  <div>
                    <label htmlFor="f-cny">Giá xưởng (CNY ¥)</label>
                    <input id="f-cny" type="number" step="0.1" min={0} value={form.factoryPriceCny} onChange={(e) => setForm({ ...form, factoryPriceCny: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-shipcn">Ship nội địa TQ (CNY ¥)</label>
                    <input id="f-shipcn" type="number" step="0.1" min={0} value={form.domesticCnShipCny} onChange={(e) => setForm({ ...form, domesticCnShipCny: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-local">Giá Tổng kho VN (VND)</label>
                    <input id="f-local" type="number" min={0} value={form.localWholesaleVnd} onChange={(e) => setForm({ ...form, localWholesaleVnd: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-wt">Cân nặng (kg) *</label>
                    <input id="f-wt" type="number" step="0.01" min={0.01} required value={form.weightKg} onChange={(e) => setForm({ ...form, weightKg: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-mkt">Giá TikTok VN (VND)</label>
                    <input id="f-mkt" type="number" min={0} value={form.marketPriceTikTokVn} onChange={(e) => setForm({ ...form, marketPriceTikTokVn: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-tgt">Giá bán mục tiêu (VND) *</label>
                    <input id="f-tgt" type="number" min={1000} required value={form.targetSalePriceVnd} onChange={(e) => setForm({ ...form, targetSalePriceVnd: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-trust">Điểm uy tín (0-5)</label>
                    <input id="f-trust" type="number" step="0.1" min={0} max={5} value={form.trustScore} onChange={(e) => setForm({ ...form, trustScore: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-moq">MOQ</label>
                    <input id="f-moq" type="number" min={1} value={form.moq} onChange={(e) => setForm({ ...form, moq: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-kw">Từ khóa tiếng Trung 1688</label>
                    <input id="f-kw" value={form.searchKeywordCn} onChange={(e) => setForm({ ...form, searchKeywordCn: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-url">Link nguồn HTTPS</label>
                    <input id="f-url" type="url" placeholder="https://s.1688.com/..." value={form.sourceUrl} onChange={(e) => setForm({ ...form, sourceUrl: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-tturl">Link TikTok Shop đối chiếu (https://)</label>
                    <input id="f-tturl" type="url" placeholder="https://www.tiktok.com/..." value={form.tikTokBenchmarkUrl} onChange={(e) => setForm({ ...form, tikTokBenchmarkUrl: e.target.value })} />
                  </div>
                </div>
                <div className="form-grid" style={{ marginTop: 11 }}>
                  <div>
                    <label htmlFor="f-cd">Chiến lược Cost-Down</label>
                    <textarea id="f-cd" rows={2} value={form.costDownStrategy} onChange={(e) => setForm({ ...form, costDownStrategy: e.target.value })} />
                  </div>
                  <div>
                    <label htmlFor="f-combo">Ý tưởng Combo / B2B</label>
                    <textarea id="f-combo" rows={2} value={form.comboIdea} onChange={(e) => setForm({ ...form, comboIdea: e.target.value })} />
                  </div>
                </div>
                <div style={{ marginTop: 11 }}>
                  <label htmlFor="f-notes">Ghi chú đàm phán / Đóng gói</label>
                  <textarea id="f-notes" rows={2} placeholder="Lưu ý MOQ, đóng gói chống sốc, biến động giá theo mùa..." value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} />
                </div>
                <div style={{ marginTop: 10 }}>
                  <label className="row" style={{ gap: 8, cursor: 'pointer' }}>
                    <input type="checkbox" checked={form.isRedOceanTrap} onChange={(e) => setForm({ ...form, isRedOceanTrap: e.target.checked })} />
                    <span>Đánh dấu là Bẫy Đại Dương Đỏ (giá vốn về tay sát/cao hơn giá sàn VN)</span>
                  </label>
                </div>
              </div>
              <div className="modal-foot">
                <button type="button" className="btn gray sm" onClick={() => setModalOpen(false)}>Hủy</button>
                <button type="submit" className="btn sm" disabled={saving}>
                  {saving ? 'Đang lưu...' : editingId ? 'Lưu cập nhật' : 'Tạo NCC mới'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      <Tt78XmlPreviewModal
        open={tt78ModalOpen}
        onClose={() => setTt78ModalOpen(false)}
        title="HĐĐT TT78 2.1.0 & Payload Hilo · Lô #1"
        subtitle="Kiểm định 12 tiêu chí TT78/2021/TT-BTC, chữ ký XAdES-BES & JSON Cổng Hilo CQT"
        previewKey="home-batch-1"
        loadPreview={() => api.export.batchTt78Preview(1)}
        downloadUrl={() => api.export.batchTt78XmlUrl(1)}
        fallbackFilename="PersonalOps_TT78_Hilo_Batch1.xml"
        notify={notify}
      />
    </div>
  );
}
