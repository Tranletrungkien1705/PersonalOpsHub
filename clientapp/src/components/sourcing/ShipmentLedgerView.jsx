import React, { useEffect, useMemo, useRef, useState } from 'react';
import Icon from '../Icons';
import KpiCard from '../KpiCard';
import Tt78XmlPreviewModal from '../Tt78XmlPreviewModal';
import { api, fmtDate, fmtMoney } from '../../api/client';
import { safeHttpUrl } from '../../utils/safety';
import { useVinaPageExport } from '../../vinacore-ui';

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

const TAX_REGIME_OPTIONS = [
  { value: 'ALL', label: 'Tất cả chế độ thuế' },
  { value: 'INDIVIDUAL_EXEMPT_1B', label: 'Cá nhân / HKD <= 1 tỷ (Miễn thuế)' },
  { value: 'HKD_1B_3B_REVENUE', label: 'HKD 1–3 tỷ (% Doanh thu)' },
  { value: 'HKD_1B_3B_PROFIT', label: 'HKD 1–3 tỷ (15% Lợi nhuận)' },
  { value: 'HKD_3B_50B_PROFIT', label: 'HKD 3–50 tỷ (17% Lợi nhuận)' },
  { value: 'CORP_MICRO_15', label: 'Công ty Siêu nhỏ <= 3 tỷ (15%)' },
  { value: 'CORP_SMALL_17', label: 'Công ty Nhỏ 3–50 tỷ (17%)' },
  { value: 'CORP_STD_20', label: 'Doanh nghiệp > 50 tỷ (20%)' }
];

const STAGE_OPTIONS = [
  { value: '', label: 'Tất cả 7 bước' },
  { value: '1', label: 'Bước 1 · Đặt hàng xưởng' },
  { value: '2', label: 'Bước 2 · Vận chuyển TQ -> BG' },
  { value: '3', label: 'Bước 3 · Thông quan C/O Form E' },
  { value: '4', label: 'Bước 4 · Nhập kho MiniWMS' },
  { value: '5', label: 'Bước 5 · Cấp tem MiniStamp' },
  { value: '6', label: 'Bước 6 · HĐĐT QinvoiceLite' },
  { value: '7', label: 'Bước 7 · Kế toán & P&L' }
];

const MOVEMENT_TYPES = [
  'NHẬP KHO',
  'XUẤT BÁN',
  'HOÀN COD NHẬP LẠI',
  'XUẤT HỦY / LỖI',
  'ĐIỀU CHUYỂN KHO'
];

const EXPENSE_TYPES = [
  'Phí lưu kho bãi / DEM-DET',
  'Phí kiểm hóa / Hải quan ngoài giờ',
  'In tem QR MiniStamp & Nhãn phụ',
  'Chứng nhận hợp quy / Kiểm định',
  'Phí chuyển tiền TT quốc tế',
  'Chi phí phát sinh khác'
];

const SUB_TABS = [
  { id: 'overview', label: 'Tổng quan, Quy trình & Bản đồ GPS', icon: 'globe' },
  { id: 'three_angles', label: 'So sánh 3 Góc nhìn (Tiểu ngạch vs HKD vs Công ty)', icon: 'sliders' },
  { id: 'regimes', label: 'So sánh 7 Chế độ Thuế 2026', icon: 'calculator' },
  { id: 'accounting', label: 'Kế toán kép & Chi phí phát sinh', icon: 'listChecks' },
  { id: 'wms_sync', label: 'Kho vận MiniWMS & Đồng bộ Hệ sinh thái', icon: 'layers' }
];

const INITIAL_BATCH_FORM = {
  batchCode: '',
  skuCode: '',
  productName: '',
  category: 'Công nghệ & Desk Setup',
  supplierName: '',
  hsCode: '8504.40.90',
  importMode: 'Chính ngạch C/O Form E',
  taxEntityType: 'CORP_SMALL_17',
  hasCoFormE: true,
  quantityOrdered: 200,
  quantityDamaged: 0,
  factoryUnitPriceCny: 32,
  cnyRate: 3550,
  domesticCnFreightVnd: 850000,
  internationalFreightVnd: 3800000,
  customsBrokerFeeVnd: 1500000,
  importDutyRatePct: 10,
  importVatRatePct: 8,
  expectedUnitSalePriceVnd: 449000,
  platformFeePct: 10,
  adsBudgetVnd: 7000000,
  returnRatePct: 8,
  originHubName: 'Thâm Quyến (Quảng Đông)',
  originLat: 22.5431,
  originLng: 114.0579,
  borderGateName: 'Cửa khẩu Hữu Nghị (Lạng Sơn)',
  borderLat: 21.9736,
  borderLng: 106.7126,
  destinationWarehouse: 'Kho Thủ Đức - TP.HCM',
  destLat: 10.8494,
  destLng: 106.7718,
  carrierName: 'VietLog Chính Ngạch',
  trackingCode: '',
  notes: ''
};

function shortRegimeLabel(code) {
  switch ((code || '').toUpperCase()) {
    case 'INDIVIDUAL_EXEMPT_1B':
      return 'Cá nhân <= 1 tỷ';
    case 'HKD_1_5':
    case 'HKD_1B_3B_REVENUE':
      return 'HKD 1–3 tỷ (% DT)';
    case 'HKD_1B_3B_PROFIT':
      return 'HKD 1–3 tỷ (15% LN)';
    case 'HKD_3B_50B_PROFIT':
      return 'HKD 3–50 tỷ (17% LN)';
    case 'CORP_MICRO_15':
      return 'Cty Siêu nhỏ 15%';
    case 'CORP_VAT_CIT':
    case 'CORP_SMALL_17':
      return 'Cty Nhỏ 17%';
    case 'CORP_STD_20':
      return 'DN Chuẩn 20%';
    default:
      return code || 'Công ty 17%';
  }
}

function slaBadgeClass(slaStatus) {
  if (slaStatus === 'Quá hạn') return 'danger';
  if (slaStatus === 'Sắp đến hạn') return 'warning';
  return 'success';
}

function stageBadgeClass(status) {
  if (status === 'Hoàn tất') return 'success';
  if (status === 'Đang thực hiện') return 'primary';
  return 'secondary';
}

function movementBadgeClass(type) {
  if (type === 'NHẬP KHO') return 'success';
  if (type === 'XUẤT BÁN') return 'primary';
  if (type === 'HOÀN COD NHẬP LẠI') return 'warning';
  if (type === 'XUẤT HỦY / LỖI') return 'danger';
  return 'info';
}

function fmtPct(val) {
  const num = Number(val || 0);
  if (!Number.isFinite(num)) return '0%';
  return `${num.toFixed(1)}%`;
}

function fmtDateShort(iso) {
  if (!iso) return '—';
  let normalized = iso;
  if (typeof iso === 'string') {
    const trimmed = iso.trim();
    if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(trimmed) && !/[zZ]$|[+-]\d{2}:?\d{2}$/.test(trimmed)) {
      normalized = `${trimmed}Z`;
    }
  }
  const d = new Date(normalized);
  if (Number.isNaN(d.getTime())) return '—';
  return d.toLocaleDateString('vi-VN', {
    day: '2-digit',
    month: '2-digit',
    year: 'numeric'
  });
}

function buildSimReqFromBatch(batch) {
  if (!batch) {
    return {
      skuCode: 'OFF-LIGHTBAR-PRO',
      productName: 'Sản phẩm mô phỏng lô hàng',
      taxEntityType: 'CORP_SMALL_17',
      hasCoFormE: true,
      quantityOrdered: 200,
      quantityDamaged: 0,
      factoryUnitPriceCny: 32,
      cnyRate: 3550,
      domesticCnFreightVnd: 850000,
      internationalFreightVnd: 3800000,
      customsBrokerFeeVnd: 1500000,
      importDutyRatePct: 10,
      importVatRatePct: 8,
      expectedUnitSalePriceVnd: 449000,
      platformFeePct: 10,
      adsBudgetVnd: 7000000,
      returnRatePct: 8,
      incidentalExpensesVnd: 1800000,
      incidentalExpensesHasVat: true,
      activityType: 'GOODS',
      includeForeignAdsFct: false
    };
  }

  const incidentalTotal = (batch.expenses || []).reduce((acc, item) => acc + Number(item.amountVnd || 0), 0);
  const hasVatIncidental = (batch.expenses || []).some((item) => item.hasVatInvoice);

  return {
    skuCode: batch.skuCode || 'SKU-DEMO',
    productName: batch.productName || 'Lô hàng mô phỏng',
    taxEntityType: batch.taxEntityType || 'CORP_SMALL_17',
    hasCoFormE: Boolean(batch.hasCoFormE),
    quantityOrdered: Number(batch.quantityOrdered || 100),
    quantityDamaged: Number(batch.quantityDamaged || 0),
    factoryUnitPriceCny: Number(batch.factoryUnitPriceCny || 0),
    cnyRate: Number(batch.cnyRate || 3550),
    domesticCnFreightVnd: Number(batch.domesticCnFreightVnd || 0),
    internationalFreightVnd: Number(batch.internationalFreightVnd || 0),
    customsBrokerFeeVnd: Number(batch.customsBrokerFeeVnd || 0),
    importDutyRatePct: Number(batch.importDutyRatePct || 0),
    importVatRatePct: Number(batch.importVatRatePct || 8),
    expectedUnitSalePriceVnd: Number(batch.expectedUnitSalePriceVnd || 100000),
    platformFeePct: Number(batch.platformFeePct || 10),
    adsBudgetVnd: Number(batch.adsBudgetVnd || 0),
    returnRatePct: Number(batch.returnRatePct || 0),
    incidentalExpensesVnd: incidentalTotal,
    incidentalExpensesHasVat: hasVatIncidental || incidentalTotal === 0,
    activityType: batch.breakdown?.activityType || 'GOODS',
    includeForeignAdsFct: Boolean(batch.breakdown?.includeForeignAdsFct)
  };
}

// ── SVG Cross-Border Map Bounds & Projection (lat 8.5..24.5, lng 101.5..116.5) ──
const MAP_W = 680;
const MAP_H = 380;
const MAP_PAD_X = 44;
const MAP_PAD_Y = 26;
const LAT_MIN = 8.5;
const LAT_MAX = 24.5;
const LNG_MIN = 101.5;
const LNG_MAX = 116.5;

function projectLatLng(lat, lng) {
  const nLat = Number(lat);
  const nLng = Number(lng);
  const safeLat = Math.max(LAT_MIN, Math.min(LAT_MAX, Number.isFinite(nLat) ? nLat : 16));
  const safeLng = Math.max(LNG_MIN, Math.min(LNG_MAX, Number.isFinite(nLng) ? nLng : 108));
  const x = MAP_PAD_X + ((safeLng - LNG_MIN) / (LNG_MAX - LNG_MIN)) * (MAP_W - MAP_PAD_X * 2);
  const y = MAP_PAD_Y + ((LAT_MAX - safeLat) / (LAT_MAX - LAT_MIN)) * (MAP_H - MAP_PAD_Y * 2);
  return { x: Number(x.toFixed(1)), y: Number(y.toFixed(1)) };
}

function waypointVisualStyle(order) {
  switch (order) {
    case 1:
      return { color: '#2563eb', soft: '#dbeafe', label: 'Xưởng TQ' };
    case 2:
      return { color: '#d97706', soft: '#fef3c7', label: 'Cửa khẩu' };
    case 3:
      return { color: '#0f766e', soft: '#ccfbf1', label: 'GPS Live', pulse: true };
    default:
      return { color: '#059669', soft: '#d1fae5', label: 'Kho đích' };
  }
}

function buildPolylinePath(points) {
  if (!points || points.length === 0) return '';
  return points.map((p, idx) => `${idx === 0 ? 'M' : 'L'} ${p.x} ${p.y}`).join(' ');
}

const GEO_SOUTH_CHINA_PATH = (() => {
  const coords = [
    [24.5, 102.0], [24.5, 116.5], [23.3, 116.5], [22.6, 114.6], [22.2, 113.5],
    [21.5, 111.0], [20.3, 110.2], [21.2, 109.2], [21.5, 108.0], [21.9, 106.8],
    [22.7, 104.5], [22.8, 102.2], [24.5, 102.0]
  ];
  return buildPolylinePath(coords.map(([la, ln]) => projectLatLng(la, ln))) + ' Z';
})();

const GEO_VIETNAM_PATH = (() => {
  const coords = [
    [22.8, 102.2], [22.7, 104.5], [21.9, 106.8], [21.5, 108.0], [20.8, 106.9],
    [19.8, 106.0], [18.2, 106.4], [16.9, 107.2], [16.1, 108.2], [14.5, 109.1],
    [12.9, 109.4], [11.6, 109.2], [10.4, 107.2], [9.6, 106.5], [8.6, 104.8],
    [9.4, 104.7], [10.4, 105.0], [11.4, 106.0], [12.3, 107.5], [14.4, 107.6],
    [16.6, 106.5], [18.7, 105.2], [20.7, 104.2], [21.4, 103.0], [22.8, 102.2]
  ];
  return buildPolylinePath(coords.map(([la, ln]) => projectLatLng(la, ln))) + ' Z';
})();

const GEO_HAINAN_PATH = (() => {
  const coords = [
    [20.0, 109.9], [19.9, 110.9], [19.0, 110.6], [18.2, 109.5], [18.8, 108.7], [19.6, 109.1], [20.0, 109.9]
  ];
  return buildPolylinePath(coords.map(([la, ln]) => projectLatLng(la, ln))) + ' Z';
})();

export default function ShipmentLedgerView({
  isAdmin = false,
  onRequireLogin,
  notify,
  onNavigateSubView
}) {
  // Overview & master-detail state
  const [overview, setOverview] = useState(null);
  const [warmingUp, setWarmingUp] = useState(false);
  const [warmupAttempt, setWarmupAttempt] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const overviewRef = useRef(null);
  const createBackdropRef = useRef(false);
  const [q, setQ] = useState('');
  const [stageFilter, setStageFilter] = useState('');
  const [taxEntityFilter, setTaxEntityFilter] = useState('ALL');
  const [selectedBatchId, setSelectedBatchId] = useState(null);
  const [activeBatch, setActiveBatch] = useState(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [activeSubTab, setActiveSubTab] = useState('overview');
  const [reloadTick, setReloadTick] = useState(0);

  // Waypoint inspector state
  const [selectedWaypointOrder, setSelectedWaypointOrder] = useState(3);

  // Admin advance stage inline state
  const [advanceForm, setAdvanceForm] = useState({
    targetStage: '',
    customsDeclarationNo: '',
    miniStampBatchCode: '',
    invoiceNumber: '',
    currentLocationName: '',
    note: ''
  });
  const [advancingStage, setAdvancingStage] = useState(false);

  // Simulator (Tab 2: 7 Tax Regimes)
  const [simReq, setSimReq] = useState(() => buildSimReqFromBatch(null));
  const [compareRes, setCompareRes] = useState(null);
  const [compareLoading, setCompareLoading] = useState(false);
  const [simDetailRes, setSimDetailRes] = useState(null);
  const [selectedRegimeCode, setSelectedRegimeCode] = useState('');

  // Admin add expense inline form (Tab 3)
  const [expenseForm, setExpenseForm] = useState({
    expenseType: EXPENSE_TYPES[0],
    description: '',
    amountVnd: '',
    hasVatInvoice: true
  });
  const [savingExpense, setSavingExpense] = useState(false);
  const [deletingExpenseId, setDeletingExpenseId] = useState(null);

  // Admin add movement inline form (Tab 4)
  const [movementForm, setMovementForm] = useState({
    movementType: 'XUẤT BÁN',
    warehouseName: '',
    quantity: 10,
    referenceCode: '',
    note: ''
  });
  const [savingMovement, setSavingMovement] = useState(false);

  // Ecosystem sync panel (Tab 4)
  const [ecoTargets, setEcoTargets] = useState([]);
  const [ecoLoading, setEcoLoading] = useState(false);
  const [ecoBearerToken, setEcoBearerToken] = useState('');
  const [ecoNote, setEcoNote] = useState('');
  const [ecoDispatchingKey, setEcoDispatchingKey] = useState('');
  const [bridgeResult, setBridgeResult] = useState(null);

  // Create Batch modal
  const [createOpen, setCreateOpen] = useState(false);
  const [batchForm, setBatchForm] = useState(INITIAL_BATCH_FORM);
  const [creatingBatch, setCreatingBatch] = useState(false);
  const [exportingLedgerXlsx, setExportingLedgerXlsx] = useState(false);
  const [exportingBatchPdf, setExportingBatchPdf] = useState(false);
  const [tt78ModalOpen, setTt78ModalOpen] = useState(false);

  const notifyRef = useRef(notify);
  useEffect(() => {
    notifyRef.current = notify;
  }, [notify]);

  useEffect(() => {
    if (!isAdmin) setEcoBearerToken('');
  }, [isAdmin]);

  // ── 1. Load ledger overview when filters or reloadTick change ──────────────
  useEffect(() => {
    let cancelled = false;
    let warmupTimer = null;
    let attempt = 0;

    async function fetchOverview(isRetry = false) {
      if (!isRetry) {
        setLoading(true);
        setError('');
      }
      try {
        const params = {};
        if (stageFilter) params.stage = Number(stageFilter);
        if (taxEntityFilter && taxEntityFilter !== 'ALL') params.taxEntity = taxEntityFilter;
        if (q.trim()) params.q = q.trim();

        const data = await api.getLedgerBatches(params);
        if (cancelled) return;
        overviewRef.current = data;
        setOverview(data);

        const list = data?.batches || [];
        if (list.length === 0) {
          setSelectedBatchId(null);
          setActiveBatch(null);
        } else {
          setSelectedBatchId((prev) => {
            const exists = list.some((b) => b.id === prev);
            return exists ? prev : list[0].id;
          });
        }

        if (data?.warmingUp === true) {
          setWarmingUp(true);
          if (attempt < MAX_WARMUP_RETRIES) {
            attempt += 1;
            setWarmupAttempt(attempt);
            warmupTimer = setTimeout(() => {
              if (!cancelled) fetchOverview(true);
            }, WARMUP_RETRY_DELAY_MS);
          }
        } else {
          attempt = 0;
          setWarmupAttempt(0);
          setWarmingUp(false);
          setError('');
        }
      } catch (err) {
        if (cancelled) return;
        const currentBatches = overviewRef.current?.batches || [];
        if (
          currentBatches.length === 0 &&
          isTransientColdStartError(err) &&
          attempt < MAX_TRANSIENT_RETRIES
        ) {
          attempt += 1;
          setWarmupAttempt(attempt);
          setWarmingUp(true);
          warmupTimer = setTimeout(() => {
            if (!cancelled) fetchOverview(true);
          }, WARMUP_RETRY_DELAY_MS);
        } else {
          setWarmingUp(false);
          setError(err.message || 'Không thể tải Sổ cái Lô hàng.');
        }
      } finally {
        if (!cancelled) setLoading(false);
      }
    }

    const timer = setTimeout(() => {
      if (!cancelled) fetchOverview(false);
    }, 180);

    return () => {
      cancelled = true;
      clearTimeout(timer);
      if (warmupTimer) clearTimeout(warmupTimer);
    };
  }, [q, stageFilter, taxEntityFilter, reloadTick]);

  // ── 2. Load selected batch detail ──────────────────────────────────────────
  useEffect(() => {
    if (!selectedBatchId) return undefined;
    let cancelled = false;

    (async () => {
      setDetailLoading(true);
      try {
        const detail = await api.getLedgerBatch(selectedBatchId);
        if (cancelled || !detail) return;
        setActiveBatch(detail);
        setSelectedWaypointOrder(detail.currentStage >= 4 ? 4 : 3);
        setAdvanceForm({
          targetStage: String(Math.min(7, Number(detail.currentStage || 1) + 1)),
          customsDeclarationNo: detail.customsDeclarationNo || '',
          miniStampBatchCode: detail.miniStampBatchCode || '',
          invoiceNumber: detail.invoiceNumber || '',
          currentLocationName: detail.currentLocationName || '',
          note: ''
        });
        setMovementForm((prev) => ({
          ...prev,
          warehouseName: detail.destinationWarehouse || prev.warehouseName
        }));
      } catch (err) {
        if (!cancelled) notifyRef.current?.(err.message || 'Không thể tải chi tiết lô hàng.', 'err');
      } finally {
        if (!cancelled) setDetailLoading(false);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [selectedBatchId, reloadTick]);

  // ── 3. Sync simulator inputs & auto-compare 7 regimes on activeBatch change ──
  useEffect(() => {
    if (!activeBatch) return undefined;
    let cancelled = false;
    const nextReq = buildSimReqFromBatch(activeBatch);
    setSimReq(nextReq);
    setSelectedRegimeCode(activeBatch.taxEntityType || '');

    (async () => {
      setCompareLoading(true);
      try {
        const [cmp, sim] = await Promise.all([
          api.compareTaxRegimes(nextReq),
          api.simulateTaxPnl(nextReq)
        ]);
        if (cancelled) return;
        setCompareRes(cmp);
        setSimDetailRes(sim);
      } catch (err) {
        if (!cancelled) notifyRef.current?.(err.message || 'Không thể chạy so sánh 7 chế độ thuế.', 'err');
      } finally {
        if (!cancelled) setCompareLoading(false);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [activeBatch]);

  // ── 4. Load Ecosystem Targets once ─────────────────────────────────────────
  useEffect(() => {
    let cancelled = false;
    (async () => {
      setEcoLoading(true);
      try {
        const res = await api.getEcosystemTargets();
        if (!cancelled) setEcoTargets(res?.targets || []);
      } catch {
        // Optional info panel; keep empty quietly if unavailable
      } finally {
        if (!cancelled) setEcoLoading(false);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, []);

  // ── Derived helpers ────────────────────────────────────────────────────────
  const batches = overview?.batches || [];

  const accountingTotals = useMemo(() => {
    const entries = activeBatch?.accountingEntries || [];
    const totalAmount = entries.reduce((sum, item) => sum + Number(item.amountVnd || 0), 0);
    return { count: entries.length, totalDebit: totalAmount, totalCredit: totalAmount };
  }, [activeBatch]);

  const activeWaypoint = useMemo(() => {
    const pts = activeBatch?.routeWaypoints || [];
    return pts.find((w) => w.order === selectedWaypointOrder) || pts[0] || null;
  }, [activeBatch, selectedWaypointOrder]);

  const mapProjection = useMemo(() => {
    const pts = activeBatch?.routeWaypoints || [];
    const projected = pts.map((w) => ({
      ...w,
      ...projectLatLng(w.lat, w.lng),
      style: waypointVisualStyle(w.order)
    }));
    const dPath = buildPolylinePath(projected);
    return { points: projected, dPath };
  }, [activeBatch]);

  const selectedRegimeBreakdown = useMemo(() => {
    const list = compareRes?.regimes || [];
    return list.find((r) => r.regimeCode === selectedRegimeCode) || list.find((r) => r.isHighestNetProfit) || null;
  }, [compareRes, selectedRegimeCode]);

  const threeAngles = useMemo(() => {
    if (!activeBatch) return null;
    const bd = activeBatch.breakdown || {};
    const regimes = compareRes?.regimes || [];
    const hkdRegime =
      regimes.find((r) => r.regimeCode === 'HKD_1B_3B_REVENUE') ||
      regimes.find((r) => r.regimeCode === 'HKD_1B_3B_PROFIT') ||
      null;
    const corpRegime =
      regimes.find((r) => r.regimeCode === 'CORP_SMALL_17') ||
      regimes.find((r) => r.regimeCode === 'CORP_MICRO_15') ||
      null;

    const revenue = Number(bd.projectedRevenueVnd || 0);
    const factory = Number(bd.factoryTotalVnd || 0);
    const cnShip = Number(bd.domesticCnFreightVnd || 0);
    const intlShip = Number(bd.internationalFreightVnd || 0);
    const opsFee = Number(bd.platformFeeVnd || 0) + Number(bd.adsCostVnd || 0) + Number(bd.codReturnLossVnd || 0);

    // 1. Tiểu ngạch / Bao thuế (ước tính cước bao thuế cao hơn ~18%, không có VAT đầu vào)
    const informalFreight = Math.round(intlShip * 1.18);
    const informalCost = factory + cnShip + informalFreight;
    const informalTax = Math.round(revenue * 0.015);
    const informalNet = Math.round(revenue - informalCost - opsFee - informalTax);
    const informalMargin = revenue > 0 ? Number(((informalNet / revenue) * 100).toFixed(1)) : 0;

    // 2. Chính ngạch HKD
    const hkdBd = hkdRegime?.breakdown || simDetailRes?.hkdComparison || bd;
    const hkdNet = Number(hkdBd.netProfitAfterTaxVnd ?? bd.netProfitAfterTaxVnd ?? 0);
    const hkdTax = Number(hkdBd.totalTaxPayableVnd ?? bd.totalTaxPayableVnd ?? 0);
    const hkdMargin = revenue > 0 ? Number(((hkdNet / revenue) * 100).toFixed(1)) : Number(bd.netMarginAfterTaxPct || 0);

    // 3. Chính ngạch Công ty TNHH (C/O Form E + Khấu trừ VAT NK)
    const corpBd = corpRegime?.breakdown || simDetailRes?.corpComparison || bd;
    const corpNet = Number(corpBd.netProfitAfterTaxVnd ?? bd.netProfitAfterTaxVnd ?? 0);
    const corpTax = Number(corpBd.totalTaxPayableVnd ?? bd.totalTaxPayableVnd ?? 0);
    const corpDeductibleVat = Number(corpBd.deductibleInputVatVnd ?? bd.deductibleInputVatVnd ?? 0);
    const corpCoSavings = Number(bd.coFormEDutySavingsVnd || 0);
    const corpMargin = revenue > 0 ? Number(((corpNet / revenue) * 100).toFixed(1)) : Number(bd.netMarginAfterTaxPct || 0);

    return {
      revenue,
      cols: [
        {
          id: 'informal',
          title: '1. Tiểu ngạch / Bao thuế',
          badge: 'Rủi ro cao 2026',
          badgeTone: 'danger',
          landedVnd: informalCost,
          taxVnd: informalTax,
          deductibleVatVnd: 0,
          coSavingsVnd: 0,
          netProfitVnd: informalNet,
          marginPct: informalMargin,
          invoiceCapability: 'Không hóa đơn GTGT · Bị chặn Mall/B2B',
          customsRisk: 'Rủi ro tắc biên, kiểm tra hóa đơn nguồn gốc từ 2026 & truy thu 1.5% doanh thu sàn.'
        },
        {
          id: 'hkd',
          title: '2. Chính ngạch Hộ Kinh Doanh (HKD)',
          badge: 'Đơn giản sổ sách',
          badgeTone: 'warning',
          landedVnd: Number(bd.totalLandedBatchCostVnd || 0),
          taxVnd: hkdTax,
          deductibleVatVnd: 0,
          coSavingsVnd: corpCoSavings,
          netProfitVnd: hkdNet,
          marginPct: hkdMargin,
          invoiceCapability: 'Hóa đơn bán hàng / NĐ 117 sàn khấu trừ tại nguồn',
          customsRisk: 'Không được khấu trừ VAT nhập khẩu (8%–10% cộng thẳng vào giá vốn).'
        },
        {
          id: 'corp',
          title: '3. Công ty TNHH (C/O Form E + VAT)',
          badge: corpNet >= hkdNet ? 'Tối ưu dài hạn' : 'Chuẩn B2B & Mall',
          badgeTone: 'success',
          landedVnd: Number(bd.totalLandedBatchCostVnd || 0),
          taxVnd: corpTax,
          deductibleVatVnd: corpDeductibleVat,
          coSavingsVnd: corpCoSavings,
          netProfitVnd: corpNet,
          marginPct: corpMargin,
          invoiceCapability: 'Xuất HĐĐT QinvoiceLite + Đủ điều kiện Mall/B2B',
          customsRisk: 'Sạch pháp lý 100%, khấu trừ toàn bộ VAT đầu vào NK & dịch vụ logistics.'
        }
      ]
    };
  }, [activeBatch, compareRes, simDetailRes]);

  // ── Handlers ───────────────────────────────────────────────────────────────
  function requireAdminAction(fn) {
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    fn();
  }

  async function handleRunTaxComparison(e) {
    if (e) e.preventDefault();
    setCompareLoading(true);
    try {
      const payload = {
        ...simReq,
        quantityOrdered: Math.max(1, Number(simReq.quantityOrdered || 1)),
        quantityDamaged: Math.max(0, Number(simReq.quantityDamaged || 0)),
        factoryUnitPriceCny: Math.max(0, Number(simReq.factoryUnitPriceCny || 0)),
        cnyRate: Math.max(1000, Number(simReq.cnyRate || 3550)),
        expectedUnitSalePriceVnd: Math.max(1, Number(simReq.expectedUnitSalePriceVnd || 1000)),
        platformFeePct: Math.max(0, Number(simReq.platformFeePct || 0)),
        adsBudgetVnd: Math.max(0, Number(simReq.adsBudgetVnd || 0)),
        returnRatePct: Math.max(0, Number(simReq.returnRatePct || 0))
      };
      const [cmp, sim] = await Promise.all([
        api.compareTaxRegimes(payload),
        api.simulateTaxPnl(payload)
      ]);
      setCompareRes(cmp);
      setSimDetailRes(sim);
      notify?.(`Đã cập nhật bảng so sánh 7 chế độ thuế · Tối ưu: ${cmp?.bestRegimeName || '—'}`, 'ok');
    } catch (err) {
      notify?.(err.message || 'Lỗi khi chạy mô phỏng thuế.', 'err');
    } finally {
      setCompareLoading(false);
    }
  }

  async function handleAdvanceStage(e) {
    e.preventDefault();
    if (!activeBatch) return;
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    setAdvancingStage(true);
    try {
      const updated = await api.advanceLedgerStage(activeBatch.id, {
        targetStage: advanceForm.targetStage ? Number(advanceForm.targetStage) : undefined,
        customsDeclarationNo: advanceForm.customsDeclarationNo.trim() || undefined,
        miniStampBatchCode: advanceForm.miniStampBatchCode.trim() || undefined,
        invoiceNumber: advanceForm.invoiceNumber.trim() || undefined,
        currentLocationName: advanceForm.currentLocationName.trim() || undefined,
        note: advanceForm.note.trim() || undefined
      });
      setActiveBatch(updated);
      setReloadTick((t) => t + 1);
      notify?.(`Đã chuyển lô ${updated.batchCode} sang Bước ${updated.currentStage}/7.`, 'ok');
    } catch (err) {
      notify?.(err.message || 'Không thể chuyển bước quy trình.', 'err');
    } finally {
      setAdvancingStage(false);
    }
  }

  async function handleAddExpense(e) {
    e.preventDefault();
    if (!activeBatch) return;
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    const amt = Number(expenseForm.amountVnd);
    if (!amt || amt <= 0) {
      notify?.('Vui lòng nhập số tiền chi phí phát sinh > 0đ.', 'err');
      return;
    }
    setSavingExpense(true);
    try {
      const updated = await api.addLedgerExpense(activeBatch.id, {
        expenseType: expenseForm.expenseType.trim(),
        description: expenseForm.description.trim(),
        amountVnd: amt,
        hasVatInvoice: Boolean(expenseForm.hasVatInvoice)
      });
      setActiveBatch(updated);
      setExpenseForm((prev) => ({ ...prev, description: '', amountVnd: '' }));
      setReloadTick((t) => t + 1);
      notify?.('Đã thêm khoản chi phí phát sinh và tính lại giá vốn / VAT.', 'ok');
    } catch (err) {
      notify?.(err.message || 'Không thể thêm chi phí phát sinh.', 'err');
    } finally {
      setSavingExpense(false);
    }
  }

  async function handleDeleteExpense(expenseId) {
    if (!activeBatch) return;
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    setDeletingExpenseId(expenseId);
    try {
      await api.deleteLedgerExpense(expenseId);
      const refreshed = await api.getLedgerBatch(activeBatch.id);
      setActiveBatch(refreshed);
      setReloadTick((t) => t + 1);
      notify?.('Đã xóa khoản chi phí phát sinh.', 'ok');
    } catch (err) {
      notify?.(err.message || 'Không thể xóa chi phí.', 'err');
    } finally {
      setDeletingExpenseId(null);
    }
  }

  async function handleAddMovement(e) {
    e.preventDefault();
    if (!activeBatch) return;
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    const qty = Number(movementForm.quantity);
    if (!qty || qty < 1) {
      notify?.('Số lượng biến động kho phải >= 1.', 'err');
      return;
    }
    setSavingMovement(true);
    try {
      const updated = await api.addLedgerMovement(activeBatch.id, {
        movementType: movementForm.movementType,
        warehouseName: movementForm.warehouseName.trim() || activeBatch.destinationWarehouse,
        quantity: qty,
        referenceCode: movementForm.referenceCode.trim(),
        note: movementForm.note.trim()
      });
      setActiveBatch(updated);
      setMovementForm((prev) => ({ ...prev, referenceCode: '', note: '' }));
      setReloadTick((t) => t + 1);
      notify?.(`Đã ghi nhận phiếu ${movementForm.movementType} (${qty} sp).`, 'ok');
    } catch (err) {
      notify?.(err.message || 'Không thể ghi nhận biến động kho.', 'err');
    } finally {
      setSavingMovement(false);
    }
  }

  async function handleCreateBatch(e) {
    e.preventDefault();
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    setCreatingBatch(true);
    try {
      const payload = {
        ...batchForm,
        batchCode: batchForm.batchCode.trim().toUpperCase(),
        skuCode: batchForm.skuCode.trim().toUpperCase(),
        productName: batchForm.productName.trim(),
        quantityOrdered: Math.max(1, Number(batchForm.quantityOrdered || 1)),
        quantityDamaged: Math.max(0, Number(batchForm.quantityDamaged || 0)),
        factoryUnitPriceCny: Math.max(0, Number(batchForm.factoryUnitPriceCny || 0)),
        cnyRate: Math.max(1000, Number(batchForm.cnyRate || 3550)),
        domesticCnFreightVnd: Math.max(0, Number(batchForm.domesticCnFreightVnd || 0)),
        internationalFreightVnd: Math.max(0, Number(batchForm.internationalFreightVnd || 0)),
        customsBrokerFeeVnd: Math.max(0, Number(batchForm.customsBrokerFeeVnd || 0)),
        importDutyRatePct: Math.max(0, Number(batchForm.importDutyRatePct || 0)),
        importVatRatePct: Math.max(0, Number(batchForm.importVatRatePct || 8)),
        expectedUnitSalePriceVnd: Math.max(1, Number(batchForm.expectedUnitSalePriceVnd || 1000)),
        platformFeePct: Math.max(0, Number(batchForm.platformFeePct || 0)),
        adsBudgetVnd: Math.max(0, Number(batchForm.adsBudgetVnd || 0)),
        returnRatePct: Math.max(0, Number(batchForm.returnRatePct || 0)),
        currentLocationName: batchForm.originHubName,
        currentLat: Number(batchForm.originLat),
        currentLng: Number(batchForm.originLng)
      };
      const created = await api.createLedgerBatch(payload);
      setCreateOpen(false);
      setBatchForm(INITIAL_BATCH_FORM);
      setSelectedBatchId(created.id);
      setReloadTick((t) => t + 1);
      notify?.(`Đã tạo lô hàng mới ${created.batchCode}.`, 'ok');
    } catch (err) {
      notify?.(err.message || 'Không thể tạo lô hàng mới.', 'err');
    } finally {
      setCreatingBatch(false);
    }
  }

  async function handleDispatchSync(targetKey, dryRun) {
    if (!activeBatch) return;
    if (!isAdmin) {
      onRequireLogin?.();
      return;
    }
    setEcoDispatchingKey(`${targetKey}:${dryRun ? 'dry' : 'live'}`);
    try {
      const res = await api.dispatchEcosystemSync({
        batchId: activeBatch.id,
        targetKey,
        dryRun,
        bearerToken: ecoBearerToken.trim() || undefined,
        note: ecoNote.trim() || undefined
      });
      setBridgeResult(res);
      notify?.(
        res?.message || res?.summary || (dryRun ? 'Đã dựng xong Payload Dry-Run.' : 'Đã hoàn tất đồng bộ.'),
        res?.dryRun || res?.success ? 'ok' : 'err'
      );
    } catch (err) {
      notify?.(err.message || 'Lỗi khi đồng bộ tới ứng dụng hệ sinh thái.', 'err');
    } finally {
      setEcoDispatchingKey('');
    }
  }

  async function handleExportLedgerXlsx() {
    if (exportingLedgerXlsx) return;
    setExportingLedgerXlsx(true);
    try {
      await api.export.ledgerXlsx({
        stage: stageFilter ? Number(stageFilter) : undefined,
        taxEntity: taxEntityFilter && taxEntityFilter !== 'ALL' ? taxEntityFilter : undefined,
        q: q.trim() || undefined
      });
      notify?.('Đã tải xuống file Excel Sổ cái Lô hàng (.xlsx).', 'ok');
    } catch (err) {
      notify?.(err?.message || 'Không thể xuất Excel Sổ cái Lô hàng.', 'err');
    } finally {
      setExportingLedgerXlsx(false);
    }
  }

  async function handleExportBatchPdf() {
    if (!activeBatch?.id || exportingBatchPdf) return;
    setExportingBatchPdf(true);
    try {
      await api.export.batchPnlPdf(activeBatch.id);
      notify?.(`Đã tải Phiếu P&L & Thuế 2026 (.pdf) cho lô ${activeBatch.batchCode}.`, 'ok');
    } catch (err) {
      notify?.(err?.message || 'Không thể xuất PDF phiếu P&L lô hàng.', 'err');
    } finally {
      setExportingBatchPdf(false);
    }
  }

  const b = activeBatch?.breakdown || {};

  useVinaPageExport({
    title: activeBatch ? `Sổ cái Lô ${activeBatch.batchCode}` : 'Sổ cái Lô hàng & Thuế 2026',
    onExportExcel: handleExportLedgerXlsx,
    onExportPdf: async () => {
      if (activeBatch?.id) {
        await api.export.batchPnlPdf(activeBatch.id);
        return;
      }
      await api.export.tablePdf({
        title: 'Sổ cái Lô hàng Nhập khẩu & Thuế 2026',
        subtitle: `Tổng ${(overview?.batches || []).length} lô hàng đang theo dõi`,
        fileName: 'so-cai-lo-hang-2026.pdf',
        columns: ['Mã lô', 'SKU', 'Sản phẩm', 'Chế độ thuế', 'Bước', 'SLA', 'Lãi ròng'],
        rows: (overview?.batches || []).map((item) => [
          item.batchCode,
          item.skuCode,
          item.productName,
          shortRegimeLabel(item.taxEntityType),
          `${item.currentStage}/7`,
          item.slaStatus,
          fmtMoney(item.breakdown?.netProfitAfterTaxVnd)
        ])
      });
    }
  }, [activeBatch, overview, stageFilter, taxEntityFilter, q]);

  return (
    <div className="slv-root">
      <style>{`
        @keyframes slvSpin { from { transform: rotate(0deg); } to { transform: rotate(360deg); } }
        .slv-spin { animation: slvSpin 0.9s linear infinite; display: inline-flex; }
        .slv-root { display: flex; flex-direction: column; gap: 14px; max-width: 100%; overflow-x: hidden; }
        .slv-kpi-6 { display: grid; grid-template-columns: repeat(6, minmax(0, 1fr)); gap: 10px; }
        @media (max-width: 1380px) { .slv-kpi-6 { grid-template-columns: repeat(3, minmax(0, 1fr)); } }
        @media (max-width: 720px) { .slv-kpi-6 { grid-template-columns: repeat(2, minmax(0, 1fr)); } }

        .slv-workspace { display: grid; grid-template-columns: 320px minmax(0, 1fr); gap: 16px; align-items: start; }
        @media (max-width: 1120px) { .slv-workspace { grid-template-columns: 1fr; } }

        .slv-master {
          background: var(--surface); border: 1px solid var(--border); border-radius: var(--radius-lg);
          box-shadow: var(--shadow-xs); padding: 14px; display: flex; flex-direction: column; gap: 10px;
          position: sticky; top: 72px; max-height: calc(100vh - 96px);
        }
        @media (max-width: 1120px) { .slv-master { position: static; max-height: none; } }

        .slv-batch-list { display: flex; flex-direction: column; gap: 8px; overflow-y: auto; padding-right: 2px; max-height: 680px; }
        .slv-batch-card {
          width: 100%; text-align: left; font-family: inherit; background: var(--surface-subtle);
          border: 1px solid var(--border); border-radius: 10px; padding: 11px 12px; cursor: pointer;
          display: flex; flex-direction: column; gap: 6px; transition: border-color .14s, background .14s, box-shadow .14s;
        }
        .slv-batch-card:hover { background: #fff; border-color: var(--brand-border); box-shadow: var(--shadow-xs); }
        .slv-batch-card.active {
          background: var(--brand-soft); border-color: var(--brand);
          box-shadow: inset 3px 0 0 var(--brand), var(--shadow-xs);
        }

        .slv-detail { min-width: 0; display: flex; flex-direction: column; gap: 14px; }
        .slv-subtabs { display: flex; flex-wrap: wrap; gap: 6px; padding-bottom: 4px; border-bottom: 1px solid var(--border); }
        .slv-subtab {
          border: 1px solid var(--border); background: #fff; color: var(--text-secondary);
          padding: 7px 12px; border-radius: 8px; font-family: inherit; font-size: 12.2px; font-weight: 600;
          cursor: pointer; display: inline-flex; align-items: center; gap: 6px; transition: all .14s;
        }
        .slv-subtab:hover { border-color: var(--brand-border); color: var(--brand); background: var(--brand-soft); }
        .slv-subtab.active { background: var(--brand); color: #fff; border-color: var(--brand); }

        .slv-stage-grid { display: grid; grid-template-columns: repeat(7, minmax(145px, 1fr)); gap: 8px; overflow-x: auto; padding-bottom: 4px; }
        .slv-stage-card {
          border: 1px solid var(--border); border-radius: 10px; padding: 10px; background: var(--surface-subtle);
          display: flex; flex-direction: column; gap: 6px; justify-content: space-between; min-height: 142px;
        }
        .slv-stage-card.done { background: #f0fdf4; border-color: #bbf7d0; }
        .slv-stage-card.current { background: var(--brand-soft); border-color: var(--brand); box-shadow: 0 0 0 2px rgba(15, 118, 110, 0.12); }

        .slv-map-grid { display: grid; grid-template-columns: 1.45fr 1fr; gap: 14px; align-items: stretch; }
        @media (max-width: 1180px) { .slv-map-grid { grid-template-columns: 1fr; } }

        .slv-svg-wrap {
          border: 1px solid #cbd5e1; border-radius: 12px; overflow: hidden;
          background: linear-gradient(180deg, #e0f2fe 0%, #f0f9ff 100%);
          position: relative;
        }
        @keyframes slvPulseRing {
          0% { r: 7; opacity: 0.85; }
          100% { r: 20; opacity: 0; }
        }
        .slv-gps-pulse { animation: slvPulseRing 1.9s cubic-bezier(0.2, 0.7, 0.3, 1) infinite; }

        .slv-waterfall-row {
          display: flex; align-items: center; justify-content: space-between; gap: 10px;
          padding: 6px 0; border-bottom: 1px dashed #e2e8f0; font-size: 12.6px;
        }
        .slv-waterfall-row:last-child { border-bottom: none; }
        .slv-waterfall-row.total {
          border-top: 1.5px solid var(--border-strong); border-bottom: none;
          margin-top: 4px; padding-top: 9px; font-weight: 800; font-size: 13.5px;
        }

        .slv-regime-best { background: #ecfdf5 !important; }
        .slv-regime-best:hover { background: #d1fae5 !important; }

        .slv-eco-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(290px, 1fr)); gap: 10px; }
        .slv-eco-card {
          border: 1px solid var(--border); border-radius: 10px; padding: 12px; background: var(--surface-subtle);
          display: flex; flex-direction: column; gap: 8px; justify-content: space-between;
        }
        .slv-eco-card:hover { background: #fff; border-color: var(--brand-border); }
      `}</style>

      {/* ── Section 1: Top Executive KPI Strip (6 Cards) ────────────────────── */}
      <div className="slv-kpi-6">
        <KpiCard
          label="Tổng lô hàng & Vận chuyển"
          value={`${overview?.totalBatches ?? 0} lô`}
          sub={`${overview?.inTransitCount ?? 0} đang đi · ${overview?.customsCount ?? 0} thông quan`}
          delta={`${overview?.completedCount ?? 0} hoàn tất`}
          iconName="package"
          tone="brand"
        />
        <KpiCard
          label="Tổng vốn Landed Cost"
          value={fmtMoney(overview?.totalLandedCapitalVnd ?? 0)}
          sub={`DT dự kiến: ${fmtMoney(overview?.totalProjectedRevenueVnd ?? 0)}`}
          iconName="wallet"
          tone="info"
        />
        <KpiCard
          label="Tổng Lãi ròng sau thuế"
          value={fmtMoney(overview?.totalNetProfitAfterTaxVnd ?? 0)}
          sub="Đã trừ VAT, TNDN/TNCN, sàn, Ads, COD"
          iconName="trendingUp"
          tone={(overview?.totalNetProfitAfterTaxVnd ?? 0) >= 0 ? 'ok' : 'warn'}
        />
        <KpiCard
          label="Tổng Thuế phải nộp"
          value={fmtMoney(overview?.totalTaxPayableVnd ?? 0)}
          sub="NK + VAT + Thuế TN/HKD 2026"
          iconName="calculator"
          tone="warn"
        />
        <KpiCard
          label="Tiết kiệm nhờ C/O Form E"
          value={fmtMoney(overview?.totalCoFormESavingsVnd ?? 0)}
          sub="Ưu đãi thuế nhập khẩu 0%"
          iconName="award"
          tone="ok"
        />
        <KpiCard
          label="Tồn kho khả dụng & SLA"
          value={`${(overview?.totalStockAvailable ?? 0).toLocaleString('vi-VN')} sp`}
          sub={
            (overview?.overdueSlaCount ?? 0) > 0
              ? `Cảnh báo: ${overview.overdueSlaCount} lô quá hạn SLA`
              : 'Tất cả lô đạt SLA vận hành'
          }
          delta={(overview?.overdueSlaCount ?? 0) > 0 ? `${overview.overdueSlaCount} quá hạn` : 'SLA ổn định'}
          iconName="shieldCheck"
          tone={(overview?.overdueSlaCount ?? 0) > 0 ? 'warn' : 'ok'}
        />
      </div>

      {(warmingUp || overview?.warmingUp) && (
        <div className="login-info-banner" role="status" style={{ justifyContent: 'space-between', gap: 10 }}>
          <span className="row" style={{ gap: 8 }}>
            <span className="slv-spin">
              <Icon name="refresh" size={16} />
            </span>
            <span>
              Đang đánh thức dữ liệu Sổ cái Lô hàng từ máy chủ, tự động thử lại mỗi 2,5 giây
              {warmupAttempt > 0 ? ` (lần thử ${warmupAttempt}/${MAX_WARMUP_RETRIES})` : ''}...
            </span>
          </span>
          <button type="button" className="btn xs ghost" onClick={() => setReloadTick((t) => t + 1)}>
            <Icon name="refresh" size={12} />
            <span>Thử lại ngay</span>
          </button>
        </div>
      )}

      {error && (
        <div className="login-error-alert">
          <Icon name="alertTriangle" size={16} />
          <span>{error}</span>
          <button type="button" className="btn xs ghost" onClick={() => setReloadTick((t) => t + 1)}>
            Thử lại
          </button>
        </div>
      )}

      {/* ── Section 2: Split Master-Detail Workspace ─────────────────────────── */}
      <div className="slv-workspace">
        {/* Left Column (320px): Filters + Create Button + Scrollable Batch List */}
        <aside className="slv-master">
          <div className="row" style={{ justifyContent: 'space-between' }}>
            <div>
              <div style={{ fontWeight: 800, fontSize: 14, color: 'var(--text)' }}>Danh sách Lô hàng</div>
              <div className="muted" style={{ fontSize: 11.5 }}>{batches.length} lô khớp bộ lọc</div>
            </div>
            <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
              <button
                type="button"
                className="btn xs"
                onClick={() => requireAdminAction(() => setCreateOpen(true))}
                title={isAdmin ? 'Tạo lô hàng nhập khẩu mới' : 'Đăng nhập Admin để tạo lô mới'}
              >
                <Icon name={isAdmin ? 'plus' : 'lock'} size={13} />
                <span>Tạo lô mới</span>
              </button>
            </div>
          </div>

          <div className="input-icon-wrap">
            <span className="input-icon-left"><Icon name="search" size={14} /></span>
            <input
              type="text"
              placeholder="Tìm mã lô, SKU, tờ khai, tem..."
              value={q}
              onChange={(e) => setQ(e.target.value)}
              style={{ paddingLeft: 30, fontSize: 12.5 }}
            />
          </div>

          <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 6 }}>
            <select
              value={stageFilter}
              onChange={(e) => setStageFilter(e.target.value)}
              style={{ fontSize: 12, padding: '6px 8px' }}
              aria-label="Lọc theo bước quy trình"
            >
              {STAGE_OPTIONS.map((opt) => (
                <option key={opt.value || 'all'} value={opt.value}>{opt.label}</option>
              ))}
            </select>

            <select
              value={taxEntityFilter}
              onChange={(e) => setTaxEntityFilter(e.target.value)}
              style={{ fontSize: 12, padding: '6px 8px' }}
              aria-label="Lọc theo chế độ thuế"
            >
              {TAX_REGIME_OPTIONS.map((opt) => (
                <option key={opt.value} value={opt.value}>{opt.label}</option>
              ))}
            </select>
          </div>

          <div className="slv-batch-list">
            {loading && batches.length === 0 ? (
              <div className="muted center" style={{ padding: '24px 8px' }}>Đang tải danh sách lô hàng...</div>
            ) : batches.length === 0 ? (
              <div className="muted center" style={{ padding: '24px 8px' }}>
                Không có lô hàng nào phù hợp bộ lọc.
              </div>
            ) : (
              batches.map((item) => {
                const isSelected = item.id === selectedBatchId;
                const netProfit = Number(item.breakdown?.netProfitAfterTaxVnd || 0);
                return (
                  <button
                    key={item.id}
                    type="button"
                    className={`slv-batch-card${isSelected ? ' active' : ''}`}
                    onClick={() => setSelectedBatchId(item.id)}
                  >
                    <div className="row" style={{ justifyContent: 'space-between', width: '100%', gap: 6 }}>
                      <span className="mono" style={{ fontWeight: 700, fontSize: 12, color: 'var(--brand)' }}>
                        {item.batchCode}
                      </span>
                      <span className={`badge ${slaBadgeClass(item.slaStatus)}`} style={{ fontSize: 10.5, padding: '1.5px 7px' }}>
                        {item.slaStatus}
                      </span>
                    </div>

                    <div style={{ fontWeight: 700, fontSize: 12.8, color: 'var(--text)', lineHeight: 1.35 }}>
                      {item.productName}
                    </div>

                    <div className="row" style={{ gap: 5 }}>
                      <span className="badge primary" style={{ fontSize: 10.5, padding: '1.5px 7px' }}>
                        Bước {item.currentStage}/7
                      </span>
                      <span
                        className={`badge ${item.hasCoFormE ? 'success' : 'secondary'}`}
                        style={{ fontSize: 10.5, padding: '1.5px 7px' }}
                      >
                        {item.hasCoFormE ? 'C/O Form E 0%' : 'Không C/O'}
                      </span>
                      <span className="badge info" style={{ fontSize: 10.5, padding: '1.5px 7px' }}>
                        {shortRegimeLabel(item.taxEntityType)}
                      </span>
                    </div>

                    <div className="row" style={{ justifyContent: 'space-between', width: '100%', paddingTop: 2, borderTop: '1px solid #e2e8f0' }}>
                      <span className="muted" style={{ fontSize: 11 }}>Lãi ròng sau thuế</span>
                      <span
                        className="tnum mono"
                        style={{
                          fontWeight: 800,
                          fontSize: 12.5,
                          color: netProfit >= 0 ? 'var(--ok)' : 'var(--err)'
                        }}
                      >
                        {fmtMoney(netProfit)}
                      </span>
                    </div>
                  </button>
                );
              })
            )}
          </div>
        </aside>

        {/* Right Column: Detailed Active Batch Workbench */}
        <section className="slv-detail">
          {!activeBatch ? (
            (loading || detailLoading || warmingUp || Boolean(selectedBatchId)) ? (
              <div className="card center" style={{ padding: '52px 24px', display: 'flex', flexDirection: 'column', alignItems: 'center', gap: 10 }} role="status">
                <span className="slv-spin" style={{ color: 'var(--brand)', display: 'inline-flex' }}>
                  <Icon name="refresh" size={28} />
                </span>
                <div style={{ fontWeight: 700, fontSize: 14.5, color: 'var(--text)' }}>
                  Đang tải chi tiết lô hàng, bản đồ GPS &amp; 7 chế độ thuế...
                </div>
                <div className="muted" style={{ fontSize: 12.2 }}>
                  Đang đồng bộ hồ sơ thông quan, sổ cái hạch toán &amp; định vị tuyến vận chuyển từ cơ sở dữ liệu.
                </div>
              </div>
            ) : (
              <div className="card center" style={{ padding: '44px 20px' }}>
                <Icon name="package" size={30} />
                <div style={{ fontWeight: 700, marginTop: 8 }}>
                  Chọn một lô hàng ở cột trái để xem P&amp;L Thuế, Kho &amp; Bản đồ
                </div>
              </div>
            )
          ) : (
            <>
              {/* Active Batch Banner + Sub-Tabs */}
              <div className="card" style={{ marginBottom: 0 }}>
                <div className="view-header" style={{ marginBottom: 12 }}>
                  <div>
                    <div className="row" style={{ gap: 7, marginBottom: 4 }}>
                      <span className="badge primary mono">{activeBatch.batchCode}</span>
                      <span className="badge secondary mono">{activeBatch.skuCode}</span>
                      <span className={`badge ${slaBadgeClass(activeBatch.slaStatus)}`}>{activeBatch.slaStatus}</span>
                      {activeBatch.hasCoFormE && <span className="badge success">C/O Form E · Thuế NK 0%</span>}
                      {detailLoading && <span className="muted" style={{ fontSize: 11 }}>Đang đồng bộ...</span>}
                    </div>
                    <h2 className="view-title" style={{ fontSize: 17.5 }}>{activeBatch.productName}</h2>
                    <div className="view-subtitle">
                      NCC: <strong>{activeBatch.supplierName || 'Chưa cập nhật'}</strong> · HS Code:{' '}
                      <span className="mono">{activeBatch.hsCode || '—'}</span> · Chế độ thuế:{' '}
                      <strong>{b.taxRegimeLabel || shortRegimeLabel(activeBatch.taxEntityType)}</strong>
                    </div>
                  </div>
                  <div className="row" style={{ gap: 10, flexWrap: 'wrap', justifyContent: 'flex-end' }}>
                    <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
                      <button
                        type="button"
                        className="btn xs"
                        onClick={() => setTt78ModalOpen(true)}
                        title="Xem kiểm định 12 tiêu chí TT78 2.1.0, chữ ký XAdES-BES & JSON đẩy Cổng Hilo CQT"
                      >
                        <Icon name="shieldCheck" size={13} />
                        <span>Xem / Tải XML TT78 (Hilo)</span>
                      </button>
                    </div>
                    <div style={{ textAlign: 'right' }}>
                      <div className="muted" style={{ fontSize: 11 }}>Lãi ròng sau thuế lô hàng</div>
                      <div
                        className="tnum mono"
                        style={{
                          fontSize: 19,
                          fontWeight: 800,
                          color: Number(b.netProfitAfterTaxVnd || 0) >= 0 ? 'var(--ok)' : 'var(--err)'
                        }}
                      >
                        {fmtMoney(b.netProfitAfterTaxVnd)}
                      </div>
                      <div className="muted tnum" style={{ fontSize: 11 }}>
                        Biên ròng {fmtPct(b.netMarginAfterTaxPct)} · ROI {fmtPct(b.roiPct)}
                      </div>
                    </div>
                  </div>
                </div>

                <div className="slv-subtabs" role="tablist">
                  {SUB_TABS.map((tab) => (
                    <button
                      key={tab.id}
                      type="button"
                      role="tab"
                      aria-selected={activeSubTab === tab.id}
                      className={`slv-subtab${activeSubTab === tab.id ? ' active' : ''}`}
                      onClick={() => setActiveSubTab(tab.id)}
                    >
                      <Icon name={tab.icon} size={14} />
                      <span>{tab.label}</span>
                    </button>
                  ))}
                </div>
              </div>

              {/* ── Sub-tab 1: Tổng quan, Quy trình & Bản đồ GPS ─────────────── */}
              {activeSubTab === 'overview' && (
                <>
                  {/* 7-Stage Ecosystem Workflow Stepper */}
                  <div className="card" style={{ marginBottom: 0 }}>
                    <div className="card-header">
                      <h3 className="card-title">
                        <Icon name="gitBranch" size={16} />
                        <span>Quy trình 7 Chặng Liên thông Hệ sinh thái</span>
                      </h3>
                      <span className="badge primary">
                        Bước hiện tại: {activeBatch.currentStage}/7 · {activeBatch.currentStageLabel}
                      </span>
                    </div>

                    <div className="slv-stage-grid">
                      {(activeBatch.workflowStages || []).map((st) => {
                        const url = safeHttpUrl(st.partnerAppUrl);
                        const isDone = st.status === 'Hoàn tất';
                        const isCur = st.status === 'Đang thực hiện';
                        return (
                          <div
                            key={st.stage}
                            className={`slv-stage-card${isDone ? ' done' : isCur ? ' current' : ''}`}
                          >
                            <div>
                              <div className="row" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
                                <span className="mono" style={{ fontWeight: 800, fontSize: 11, color: 'var(--brand)' }}>
                                  B{st.stage}
                                </span>
                                <span className={`badge ${stageBadgeClass(st.status)}`} style={{ fontSize: 10, padding: '1px 6px' }}>
                                  {st.status}
                                </span>
                              </div>
                              <div style={{ fontWeight: 700, fontSize: 12, lineHeight: 1.3, marginBottom: 4 }}>
                                {st.title}
                              </div>
                              <div className="muted" style={{ fontSize: 11, lineHeight: 1.35 }}>
                                {st.actionSummary}
                              </div>
                            </div>

                            <div style={{ borderTop: '1px solid rgba(148,163,184,0.28)', paddingTop: 6 }}>
                              {st.partnerReferenceCode && (
                                <div className="mono" style={{ fontSize: 10.5, color: 'var(--text)', marginBottom: 3, wordBreak: 'break-all' }}>
                                  {st.partnerReferenceCode}
                                </div>
                              )}
                              {url ? (
                                <a
                                  href={url}
                                  target="_blank"
                                  rel="noopener noreferrer"
                                  className="row"
                                  style={{ fontSize: 11, fontWeight: 700, color: 'var(--brand)', textDecoration: 'none', gap: 4 }}
                                >
                                  <span>{st.partnerAppName}</span>
                                  <Icon name="externalLink" size={11} />
                                </a>
                              ) : (
                                <span className="muted" style={{ fontSize: 11 }}>{st.partnerAppName}</span>
                              )}
                            </div>
                          </div>
                        );
                      })}
                    </div>

                    {/* Admin inline Chuyển bước tiếp theo */}
                    <form
                      onSubmit={handleAdvanceStage}
                      className="filter-bar"
                      style={{ marginTop: 12, marginBottom: 0, padding: '10px 12px' }}
                    >
                      <div className="f-item" style={{ minWidth: 130 }}>
                        <label htmlFor="adv-stage">Bước đích (1..7)</label>
                        <select
                          id="adv-stage"
                          value={advanceForm.targetStage}
                          onChange={(e) => setAdvanceForm({ ...advanceForm, targetStage: e.target.value })}
                          disabled={!isAdmin}
                        >
                          {[1, 2, 3, 4, 5, 6, 7].map((s) => (
                            <option key={s} value={String(s)}>Bước {s}/7</option>
                          ))}
                        </select>
                      </div>
                      <div className="f-item" style={{ minWidth: 140 }}>
                        <label htmlFor="adv-tk">Tờ khai HQ</label>
                        <input
                          id="adv-tk"
                          placeholder="VD: TK-20261207"
                          value={advanceForm.customsDeclarationNo}
                          onChange={(e) => setAdvanceForm({ ...advanceForm, customsDeclarationNo: e.target.value })}
                          disabled={!isAdmin}
                        />
                      </div>
                      <div className="f-item" style={{ minWidth: 130 }}>
                        <label htmlFor="adv-ms">Mã tem MiniStamp</label>
                        <input
                          id="adv-ms"
                          placeholder="VD: MS-2026-001"
                          value={advanceForm.miniStampBatchCode}
                          onChange={(e) => setAdvanceForm({ ...advanceForm, miniStampBatchCode: e.target.value })}
                          disabled={!isAdmin}
                        />
                      </div>
                      <div className="f-item" style={{ minWidth: 130 }}>
                        <label htmlFor="adv-inv">Số HĐ QinvoiceLite</label>
                        <input
                          id="adv-inv"
                          placeholder="VD: 1C26TVC-0001"
                          value={advanceForm.invoiceNumber}
                          onChange={(e) => setAdvanceForm({ ...advanceForm, invoiceNumber: e.target.value })}
                          disabled={!isAdmin}
                        />
                      </div>
                      <div className="f-item" style={{ minWidth: 140 }}>
                        <label htmlFor="adv-loc">Vị trí GPS hiện tại</label>
                        <input
                          id="adv-loc"
                          placeholder="Cửa khẩu / Kho..."
                          value={advanceForm.currentLocationName}
                          onChange={(e) => setAdvanceForm({ ...advanceForm, currentLocationName: e.target.value })}
                          disabled={!isAdmin}
                        />
                      </div>
                      <div>
                        {isAdmin ? (
                          <button type="submit" className="btn sm" disabled={advancingStage}>
                            <Icon name="arrowRight" size={14} />
                            <span>{advancingStage ? 'Đang chuyển...' : 'Chuyển bước tiếp theo'}</span>
                          </button>
                        ) : (
                          <button type="button" className="btn ghost sm" onClick={() => onRequireLogin?.()}>
                            <Icon name="lock" size={14} />
                            <span>Đăng nhập để chuyển bước</span>
                          </button>
                        )}
                      </div>
                    </form>
                  </div>

                  {/* Interactive SVG Cross-Border Logistics Route Map + SLA Deadlines */}
                  <div className="card" style={{ marginBottom: 0 }}>
                    <div className="card-header">
                      <h3 className="card-title">
                        <Icon name="globe" size={16} />
                        <span>Bản đồ Hành trình Xuyên biên giới (TQ ➔ Cửa khẩu ➔ GPS Live ➔ Kho VN)</span>
                      </h3>
                      <div className="row" style={{ gap: 8 }}>
                        <span className="badge info">{activeBatch.carrierName || 'ĐVVC Chính ngạch'}</span>
                        {activeBatch.trackingCode && (
                          <span className="badge secondary mono">{activeBatch.trackingCode}</span>
                        )}
                      </div>
                    </div>

                    <div className="slv-map-grid">
                      {/* SVG Map Viewport */}
                      <div className="slv-svg-wrap">
                        <svg
                          viewBox={`0 0 ${MAP_W} ${MAP_H}`}
                          style={{ width: '100%', height: 'auto', display: 'block' }}
                          role="img"
                          aria-label="Bản đồ hành trình vận chuyển Trung Quốc - Việt Nam"
                        >
                          <defs>
                            <linearGradient id="slvSeaGrad" x1="0" y1="0" x2="0" y2="1">
                              <stop offset="0%" stopColor="#dbeafe" />
                              <stop offset="100%" stopColor="#ecfeff" />
                            </linearGradient>
                          </defs>
                          <rect x="0" y="0" width={MAP_W} height={MAP_H} fill="url(#slvSeaGrad)" />

                          {/* Lat/Lng Gridlines */}
                          {[10, 14, 18, 22].map((lat) => {
                            const pt = projectLatLng(lat, LNG_MIN);
                            return (
                              <g key={`lat-${lat}`}>
                                <line
                                  x1={MAP_PAD_X}
                                  y1={pt.y}
                                  x2={MAP_W - MAP_PAD_X}
                                  y2={pt.y}
                                  stroke="#94a3b8"
                                  strokeOpacity="0.25"
                                  strokeDasharray="3 3"
                                />
                                <text x={8} y={pt.y + 4} fontSize="9.5" fill="#64748b" fontFamily="JetBrains Mono, monospace">
                                  {lat}°N
                                </text>
                              </g>
                            );
                          })}
                          {[104, 108, 112, 115].map((lng) => {
                            const pt = projectLatLng(LAT_MAX, lng);
                            return (
                              <g key={`lng-${lng}`}>
                                <line
                                  x1={pt.x}
                                  y1={MAP_PAD_Y}
                                  x2={pt.x}
                                  y2={MAP_H - MAP_PAD_Y}
                                  stroke="#94a3b8"
                                  strokeOpacity="0.25"
                                  strokeDasharray="3 3"
                                />
                                <text x={pt.x - 14} y={MAP_H - 7} fontSize="9.5" fill="#64748b" fontFamily="JetBrains Mono, monospace">
                                  {lng}°E
                                </text>
                              </g>
                            );
                          })}

                          {/* Stylized Landmasses */}
                          <path d={GEO_SOUTH_CHINA_PATH} fill="#f1f5f9" stroke="#cbd5e1" strokeWidth="1.2" />
                          <path d={GEO_VIETNAM_PATH} fill="#f8fafc" stroke="#94a3b8" strokeWidth="1.4" />
                          <path d={GEO_HAINAN_PATH} fill="#f1f5f9" stroke="#cbd5e1" strokeWidth="1" />

                          {/* Region Labels */}
                          <text x={projectLatLng(23.5, 111.5).x} y={projectLatLng(23.5, 111.5).y} fontSize="11" fontWeight="700" fill="#64748b">
                            NAM TRUNG QUỐC
                          </text>
                          <text x={projectLatLng(15.2, 111.8).x} y={projectLatLng(15.2, 111.8).y} fontSize="10.5" fontWeight="600" fill="#0284c7" opacity="0.65">
                            BIỂN ĐÔNG
                          </text>
                          <text x={projectLatLng(16.3, 106.3).x} y={projectLatLng(16.3, 106.3).y} fontSize="11" fontWeight="700" fill="#0f766e">
                            VIỆT NAM
                          </text>

                          {/* Route Curve */}
                          {mapProjection.dPath && (
                            <>
                              <path
                                d={mapProjection.dPath}
                                fill="none"
                                stroke="#0f766e"
                                strokeOpacity="0.2"
                                strokeWidth="6"
                                strokeLinecap="round"
                                strokeLinejoin="round"
                              />
                              <path
                                d={mapProjection.dPath}
                                fill="none"
                                stroke="#0f766e"
                                strokeWidth="2.5"
                                strokeDasharray="7 5"
                                strokeLinecap="round"
                                strokeLinejoin="round"
                              />
                            </>
                          )}

                          {/* Waypoint Pins */}
                          {mapProjection.points.map((pt) => {
                            const isActive = pt.order === selectedWaypointOrder;
                            return (
                              <g
                                key={pt.order}
                                style={{ cursor: 'pointer' }}
                                onClick={() => setSelectedWaypointOrder(pt.order)}
                                onMouseEnter={() => setSelectedWaypointOrder(pt.order)}
                              >
                                {pt.style.pulse && (
                                  <circle
                                    cx={pt.x}
                                    cy={pt.y}
                                    r="11"
                                    fill="none"
                                    stroke="#14b8a6"
                                    strokeWidth="2.5"
                                    className="slv-gps-pulse"
                                  />
                                )}
                                <circle
                                  cx={pt.x}
                                  cy={pt.y}
                                  r={isActive ? 10 : 7.5}
                                  fill={pt.style.color}
                                  stroke="#ffffff"
                                  strokeWidth="2.5"
                                />
                                <text
                                  x={pt.x}
                                  y={pt.y + 3.5}
                                  textAnchor="middle"
                                  fontSize="9"
                                  fontWeight="800"
                                  fill="#ffffff"
                                >
                                  {pt.order}
                                </text>
                                <rect
                                  x={Math.min(MAP_W - 142, Math.max(8, pt.x + 12))}
                                  y={Math.max(8, pt.y - 11)}
                                  width="128"
                                  height="20"
                                  rx="5"
                                  fill="#ffffff"
                                  fillOpacity="0.92"
                                  stroke={isActive ? pt.style.color : '#cbd5e1'}
                                  strokeWidth={isActive ? '1.4' : '1'}
                                />
                                <text
                                  x={Math.min(MAP_W - 136, Math.max(14, pt.x + 18))}
                                  y={Math.max(21, pt.y + 2)}
                                  fontSize="10"
                                  fontWeight="700"
                                  fill="#0f172a"
                                >
                                  {pt.style.label}: {(pt.name || '').slice(0, 14)}
                                </text>
                              </g>
                            );
                          })}
                        </svg>
                      </div>

                      {/* Waypoint Inspector + 3 SLA Deadline Cards */}
                      <div style={{ display: 'flex', flexDirection: 'column', gap: 10, justifyContent: 'space-between' }}>
                        <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                          {(activeBatch.routeWaypoints || []).map((wp) => {
                            const st = waypointVisualStyle(wp.order);
                            const isSel = wp.order === selectedWaypointOrder;
                            return (
                              <button
                                key={wp.order}
                                type="button"
                                onClick={() => setSelectedWaypointOrder(wp.order)}
                                style={{
                                  textAlign: 'left',
                                  fontFamily: 'inherit',
                                  border: `1px solid ${isSel ? st.color : 'var(--border)'}`,
                                  background: isSel ? st.soft : 'var(--surface-subtle)',
                                  borderRadius: 9,
                                  padding: '8px 10px',
                                  cursor: 'pointer',
                                  display: 'flex',
                                  alignItems: 'center',
                                  justifyContent: 'space-between',
                                  gap: 8
                                }}
                              >
                                <div className="row" style={{ gap: 8, minWidth: 0 }}>
                                  <span
                                    style={{
                                      width: 22,
                                      height: 22,
                                      borderRadius: '50%',
                                      background: st.color,
                                      color: '#fff',
                                      display: 'grid',
                                      placeItems: 'center',
                                      fontWeight: 800,
                                      fontSize: 11,
                                      flexShrink: 0
                                    }}
                                  >
                                    {wp.order}
                                  </span>
                                  <div style={{ minWidth: 0 }}>
                                    <div style={{ fontSize: 11, fontWeight: 700, color: st.color }}>{wp.role}</div>
                                    <div style={{ fontSize: 12.5, fontWeight: 700, color: 'var(--text)' }}>{wp.name}</div>
                                  </div>
                                </div>
                                <div style={{ textAlign: 'right', flexShrink: 0 }}>
                                  <span className="badge secondary" style={{ fontSize: 10.5 }}>{wp.status}</span>
                                  <div className="mono muted" style={{ fontSize: 10, marginTop: 2 }}>
                                    {Number.isFinite(Number(wp.lat)) ? Number(wp.lat).toFixed(2) : '—'}, {Number.isFinite(Number(wp.lng)) ? Number(wp.lng).toFixed(2) : '—'}
                                  </div>
                                </div>
                              </button>
                            );
                          })}
                        </div>

                        {activeWaypoint && (
                          <div className="drawer-section" style={{ padding: '9px 11px' }}>
                            <div className="kv-label">Điểm đang chọn: <strong>{activeWaypoint.role}</strong></div>
                            <div style={{ fontSize: 12.5, fontWeight: 700 }}>{activeWaypoint.name}</div>
                            <div className="muted mono" style={{ fontSize: 11 }}>
                              GPS: {Number.isFinite(Number(activeWaypoint.lat)) ? Number(activeWaypoint.lat).toFixed(4) : '—'}°N, {Number.isFinite(Number(activeWaypoint.lng)) ? Number(activeWaypoint.lng).toFixed(4) : '—'}°E · Trạng thái: {activeWaypoint.status}
                            </div>
                          </div>
                        )}

                        {/* 3 SLA Deadline Cards */}
                        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(3, minmax(0, 1fr))', gap: 8 }}>
                          <div className="drawer-section" style={{ padding: '8px 10px' }}>
                            <div className="kv-label">Hạn thông quan</div>
                            <div className="kv-val tnum" style={{ fontSize: 12 }}>{fmtDateShort(activeBatch.customsDeadlineUtc)}</div>
                          </div>
                          <div className="drawer-section" style={{ padding: '8px 10px' }}>
                            <div className="kv-label">Hạn nhập kho</div>
                            <div className="kv-val tnum" style={{ fontSize: 12 }}>{fmtDateShort(activeBatch.warehouseDeadlineUtc)}</div>
                          </div>
                          <div className="drawer-section" style={{ padding: '8px 10px' }}>
                            <div className="kv-label">Hạn thu hồi vốn</div>
                            <div className="kv-val tnum" style={{ fontSize: 12 }}>{fmtDateShort(activeBatch.targetSelloutDeadlineUtc)}</div>
                          </div>
                        </div>

                        <div className="row" style={{ justifyContent: 'space-between' }}>
                          <span className={`badge ${slaBadgeClass(activeBatch.slaStatus)}`}>{activeBatch.slaStatus}</span>
                          <span className="muted" style={{ fontSize: 11.5 }}>{activeBatch.slaDetail}</span>
                        </div>
                      </div>
                    </div>
                  </div>

                  {/* Full Cost Waterfall & Unit P&L Card */}
                  <div className="dash-grid-equal" style={{ marginBottom: 0 }}>
                    <div className="card" style={{ marginBottom: 0 }}>
                      <div className="card-header">
                        <h3 className="card-title">
                          <Icon name="package" size={16} />
                          <span>Thác chi phí Landed Cost & Giá vốn đơn vị</span>
                        </h3>
                        {activeBatch.hasCoFormE && (
                          <span className="badge success">
                            Tiết kiệm C/O Form E: {fmtMoney(b.coFormEDutySavingsVnd)}
                          </span>
                        )}
                      </div>

                      <div className="slv-waterfall-row">
                        <span>Tiền hàng xuất xưởng ({activeBatch.quantityOrdered} sp × ¥{activeBatch.factoryUnitPriceCny} × {Number(activeBatch.cnyRate).toLocaleString('vi-VN')})</span>
                        <span className="mono tnum">{fmtMoney(b.factoryTotalVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row">
                        <span>Ship nội địa Trung Quốc</span>
                        <span className="mono tnum">{fmtMoney(b.domesticCnFreightVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row">
                        <span>Cước vận chuyển quốc tế (TQ ➔ VN)</span>
                        <span className="mono tnum">{fmtMoney(b.internationalFreightVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row" style={{ fontWeight: 700, color: 'var(--brand)' }}>
                        <span>Trị giá tính thuế CIF</span>
                        <span className="mono tnum">{fmtMoney(b.cifValueVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row">
                        <span>
                          Thuế nhập khẩu ({activeBatch.hasCoFormE ? '0% C/O Form E' : `${activeBatch.importDutyRatePct}%`})
                        </span>
                        <span className="mono tnum">
                          {fmtMoney(b.importDutyVnd)}
                          {activeBatch.hasCoFormE && (
                            <span className="badge success" style={{ marginLeft: 6, fontSize: 10 }}>0%</span>
                          )}
                        </span>
                      </div>
                      <div className="slv-waterfall-row">
                        <span>Thuế GTGT hàng nhập khẩu ({activeBatch.importVatRatePct}%)</span>
                        <span className="mono tnum">{fmtMoney(b.importVatVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row">
                        <span>Phí dịch vụ khai báo hải quan</span>
                        <span className="mono tnum">{fmtMoney(b.customsBrokerFeeVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row">
                        <span>Tổng chi phí phát sinh ({(activeBatch.expenses || []).length} khoản)</span>
                        <span className="mono tnum">{fmtMoney(b.totalIncidentalExpensesVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row total">
                        <span>Tổng Landed Cost cả lô ({b.sellableUnits} sp bán được)</span>
                        <span className="mono tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(b.totalLandedBatchCostVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row" style={{ fontWeight: 700 }}>
                        <span>Giá vốn Landed Cost / sản phẩm</span>
                        <span className="mono tnum">{fmtMoney(b.landedCostPerUnitVnd)} / sp</span>
                      </div>
                    </div>

                    <div className="card" style={{ marginBottom: 0 }}>
                      <div className="card-header">
                        <h3 className="card-title">
                          <Icon name="trendingUp" size={16} />
                          <span>P&L Dự kiến & Nghĩa vụ Thuế Lô hàng</span>
                        </h3>
                        <span className="badge info">{shortRegimeLabel(activeBatch.taxEntityType)}</span>
                      </div>

                      <div className="slv-waterfall-row" style={{ fontWeight: 700 }}>
                        <span>Doanh thu dự kiến ({b.sellableUnits} sp × {fmtMoney(activeBatch.expectedUnitSalePriceVnd)})</span>
                        <span className="mono tnum">{fmtMoney(b.projectedRevenueVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row">
                        <span>Phí sàn TMĐT ({activeBatch.platformFeePct}%)</span>
                        <span className="mono tnum" style={{ color: 'var(--err)' }}>-{fmtMoney(b.platformFeeVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row">
                        <span>Ngân sách Ads</span>
                        <span className="mono tnum" style={{ color: 'var(--err)' }}>-{fmtMoney(b.adsCostVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row">
                        <span>Thiệt hại hoàn COD ({activeBatch.returnRatePct}% × 28.000đ)</span>
                        <span className="mono tnum" style={{ color: 'var(--err)' }}>-{fmtMoney(b.codReturnLossVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row">
                        <span>
                          Thuế GTGT phải nộp ròng (Đầu ra {fmtMoney(b.domesticOutputVatVnd)} − Khấu trừ {fmtMoney(b.deductibleInputVatVnd)})
                        </span>
                        <span className="mono tnum">{fmtMoney(b.netVatPayableVnd)}</span>
                      </div>
                      <div className="slv-waterfall-row">
                        <span>Thuế TNCN / TNDN phải nộp</span>
                        <span className="mono tnum">{fmtMoney(b.incomeTaxVnd)}</span>
                      </div>
                      {Number(b.foreignAdsFctTaxVnd || 0) > 0 && (
                        <div className="slv-waterfall-row">
                          <span>Thuế Nhà thầu Ads nước ngoài (FCT 5%+5%)</span>
                          <span className="mono tnum">{fmtMoney(b.foreignAdsFctTaxVnd)}</span>
                        </div>
                      )}
                      <div className="slv-waterfall-row total">
                        <span>Lãi ròng sau thuế</span>
                        <span
                          className="mono tnum"
                          style={{ color: Number(b.netProfitAfterTaxVnd || 0) >= 0 ? 'var(--ok)' : 'var(--err)' }}
                        >
                          {fmtMoney(b.netProfitAfterTaxVnd)}
                        </span>
                      </div>
                      <div className="row" style={{ justifyContent: 'space-between', marginTop: 10 }}>
                        <span className="badge success tnum">Biên ròng: {fmtPct(b.netMarginAfterTaxPct)}</span>
                        <span className="badge primary tnum">ROI: {fmtPct(b.roiPct)}</span>
                        <span className="badge info tnum">Điểm hòa vốn: {b.breakEvenUnits || 0} sp</span>
                      </div>
                    </div>
                  </div>
                </>
              )}

              {/* ── Sub-tab 1B: So sánh 3 Góc nhìn (Tiểu ngạch vs HKD vs Công ty) ─ */}
              {activeSubTab === 'three_angles' && threeAngles && (
                <>
                  <div className="card" style={{ marginBottom: 0 }}>
                    <div className="card-header">
                      <div>
                        <h3 className="card-title">
                          <Icon name="sliders" size={16} />
                          <span>So sánh 3 Góc nhìn Pháp nhân &amp; Thông quan — Lô {activeBatch.batchCode}</span>
                        </h3>
                        <div className="muted" style={{ fontSize: 12 }}>
                          Đối chiếu trực diện Tiểu ngạch vs Chính ngạch HKD vs Công ty TNHH (C/O Form E + VAT khấu trừ) trên doanh thu dự kiến {fmtMoney(threeAngles.revenue)}.
                        </div>
                      </div>
                      <span className="badge primary">{activeBatch.quantityOrdered} sản phẩm</span>
                    </div>

                    <div className="angle-grid-3" style={{ marginBottom: 14 }}>
                      {threeAngles.cols.map((col) => (
                        <div
                          key={col.id}
                          style={{
                            border: col.id === 'corp' ? '2px solid var(--brand)' : '1px solid var(--border)',
                            background: col.id === 'corp' ? 'var(--brand-soft)' : 'var(--surface-subtle)',
                            borderRadius: 12,
                            padding: '13px 14px',
                            display: 'flex',
                            flexDirection: 'column',
                            gap: 8
                          }}
                        >
                          <div className="row" style={{ justifyContent: 'space-between', gap: 6 }}>
                            <strong style={{ fontSize: 13 }}>{col.title}</strong>
                            <span className={`badge ${col.badgeTone}`} style={{ fontSize: 10.5 }}>{col.badge}</span>
                          </div>

                          <div style={{ background: '#ffffff', border: '1px solid var(--border)', borderRadius: 9, padding: '10px 11px' }}>
                            <div className="kv-label">Lãi ròng sau thuế ước tính</div>
                            <div
                              className="mono tnum"
                              style={{
                                fontSize: 18,
                                fontWeight: 800,
                                color: col.netProfitVnd >= 0 ? 'var(--ok)' : 'var(--err)'
                              }}
                            >
                              {fmtMoney(col.netProfitVnd)}
                            </div>
                            <div className="muted tnum" style={{ fontSize: 11.5, fontWeight: 700 }}>
                              Biên ròng: {col.marginPct}%
                            </div>
                          </div>

                          <div className="kv-grid" style={{ gap: 7 }}>
                            <div>
                              <div className="kv-label">Vốn nhập hàng</div>
                              <div className="kv-val mono tnum" style={{ fontSize: 12 }}>{fmtMoney(col.landedVnd)}</div>
                            </div>
                            <div>
                              <div className="kv-label">Thuế phải nộp</div>
                              <div className="kv-val mono tnum" style={{ fontSize: 12 }}>{fmtMoney(col.taxVnd)}</div>
                            </div>
                            <div>
                              <div className="kv-label">VAT khấu trừ</div>
                              <div className="kv-val mono tnum" style={{ fontSize: 12, color: col.deductibleVatVnd > 0 ? 'var(--ok)' : 'var(--text-muted)' }}>
                                {fmtMoney(col.deductibleVatVnd)}
                              </div>
                            </div>
                            <div>
                              <div className="kv-label">Tiết kiệm Form E</div>
                              <div className="kv-val mono tnum" style={{ fontSize: 12, color: col.coSavingsVnd > 0 ? 'var(--ok)' : 'var(--text-muted)' }}>
                                {fmtMoney(col.coSavingsVnd)}
                              </div>
                            </div>
                          </div>

                          <div style={{ fontSize: 11.8, color: 'var(--text)', lineHeight: 1.4 }}>
                            <strong>Hóa đơn &amp; Kênh:</strong> {col.invoiceCapability}
                          </div>
                          <div className="muted" style={{ fontSize: 11.5, lineHeight: 1.4 }}>
                            <strong>Lưu ý rủi ro:</strong> {col.customsRisk}
                          </div>
                        </div>
                      ))}
                    </div>

                    <div className="comp-table-wrap">
                      <table>
                        <thead>
                          <tr>
                            <th>Tiêu chí đối chiếu</th>
                            <th>Tiểu ngạch / Bao thuế</th>
                            <th>Chính ngạch HKD (2026)</th>
                            <th>Công ty TNHH (C/O Form E + VAT)</th>
                          </tr>
                        </thead>
                        <tbody>
                          <tr>
                            <td style={{ fontWeight: 600 }}>Thuế NK ưu đãi C/O Form E</td>
                            <td className="muted">Không áp dụng (gộp phí bao thuế)</td>
                            <td>0% nếu đứng tên ủy thác/tự NK</td>
                            <td style={{ color: 'var(--ok)', fontWeight: 700 }}>0% (Tiết kiệm {fmtMoney(b.coFormEDutySavingsVnd)})</td>
                          </tr>
                          <tr>
                            <td style={{ fontWeight: 600 }}>Khấu trừ VAT đầu vào (8–10%)</td>
                            <td style={{ color: 'var(--err)' }}>0đ (Không có tờ khai / HĐ)</td>
                            <td className="muted">0đ (Không khấu trừ VAT NK)</td>
                            <td style={{ color: 'var(--ok)', fontWeight: 700 }}>{fmtMoney(threeAngles.cols[2].deductibleVatVnd)}</td>
                          </tr>
                          <tr>
                            <td style={{ fontWeight: 600 }}>Chứng từ bán B2B / Sàn Mall</td>
                            <td style={{ color: 'var(--err)' }}>Không hợp lệ</td>
                            <td>Hóa đơn bán hàng HKD</td>
                            <td style={{ color: 'var(--ok)', fontWeight: 700 }}>HĐĐT QinvoiceLite + Tờ khai HQ</td>
                          </tr>
                          <tr>
                            <td style={{ fontWeight: 600 }}>Kê khai sàn TMĐT (NĐ 117/2025)</td>
                            <td className="muted">Dễ bị khóa dòng tiền / truy thu</td>
                            <td>Sàn khấu trừ 1.5% tại nguồn</td>
                            <td>Tự kê khai khấu trừ theo quý TT200/133</td>
                          </tr>
                        </tbody>
                      </table>
                    </div>
                  </div>

                  {/* Bull vs Bear Customs & Cashflow Cards */}
                  <div className="angle-grid-2">
                    <div className="bull-card">
                      <div className="row" style={{ justifyContent: 'space-between' }}>
                        <strong style={{ color: 'var(--ok)', fontSize: 14 }}>
                          BULL CASE — Lợi thế Chính ngạch Công ty + Form E
                        </strong>
                        <span className="badge success">Khuyến nghị Scale</span>
                      </div>
                      <ul style={{ margin: 0, paddingLeft: 18, fontSize: 12.4, display: 'flex', flexDirection: 'column', gap: 6 }}>
                        <li>
                          Miễn thuế nhập khẩu 0% với C/O Form E giúp tiết kiệm ngay <strong className="mono">{fmtMoney(b.coFormEDutySavingsVnd)}</strong> cho lô {activeBatch.batchCode}.
                        </li>
                        <li>
                          Thu hồi <strong className="mono">{fmtMoney(threeAngles.cols[2].deductibleVatVnd)}</strong> thuế GTGT đầu vào để bù trừ VAT bán ra thay vì mất trắng vào chi phí.
                        </li>
                        <li>
                          Đủ hồ sơ tờ khai hải quan + tem phụ NĐ 43 + HĐĐT QinvoiceLite để vào Shopee Mall, TikTok Mall và bán lô quà tặng B2B.
                        </li>
                      </ul>
                    </div>

                    <div className="bear-card">
                      <div className="row" style={{ justifyContent: 'space-between' }}>
                        <strong style={{ color: 'var(--err)', fontSize: 14 }}>
                          BEAR CASE — Rủi ro Dòng tiền &amp; Hải quan cần chặn
                        </strong>
                        <span className="badge danger">Kiểm soát Stop-Loss</span>
                      </div>
                      <ul style={{ margin: 0, paddingLeft: 18, fontSize: 12.4, display: 'flex', flexDirection: 'column', gap: 6 }}>
                        <li>
                          Chính ngạch đòi hỏi tạm ứng trước VAT NK ({activeBatch.importVatRatePct}%) tại cửa khẩu; cần vòng quay tồn kho &lt; 45 ngày để không đọng vốn.
                        </li>
                        <li>
                          Sai lệch tên hàng, chất liệu hoặc thiếu C/O Form E hợp lệ tại {activeBatch.borderGateName} sẽ làm phát sinh phí lưu bãi DEM/DET và áp thuế MFN ({activeBatch.importDutyRatePct}%).
                        </li>
                        <li>
                          Hàng tiểu ngạch tuy giải ngân nhanh với lô test &lt;50kg nhưng không thể scale &gt;500kg hoặc xuất hóa đơn khi cơ quan thuế đối soát dữ liệu sàn 2026.
                        </li>
                      </ul>
                    </div>
                  </div>
                </>
              )}

              {/* ── Sub-tab 2: So sánh 7 Chế độ Thuế 2026 ────────────────────── */}
              {activeSubTab === 'regimes' && (
                <div className="card" style={{ marginBottom: 0 }}>
                  <div className="card-header">
                    <div>
                      <h3 className="card-title">
                        <Icon name="calculator" size={16} />
                        <span>Bộ mô phỏng & So sánh 7 Chế độ Thuế Việt Nam 2026</span>
                      </h3>
                      <div className="muted" style={{ fontSize: 12 }}>
                        Tự động nạp từ lô {activeBatch.batchCode} — chỉnh tham số bên dưới để giả lập tức thì.
                      </div>
                    </div>
                    <div className="row">
                      <button
                        type="button"
                        className="btn ghost sm"
                        onClick={() => onNavigateSubView?.('playbooks')}
                      >
                        <Icon name="externalLink" size={14} />
                        <span>Xem chi tiết luật tại Playbook Thuế</span>
                      </button>
                    </div>
                  </div>

                  {/* Simulator Form */}
                  <form onSubmit={handleRunTaxComparison} className="filter-bar" style={{ alignItems: 'flex-end' }}>
                    <div className="f-item" style={{ minWidth: 100 }}>
                      <label htmlFor="sim-qty">Số lượng</label>
                      <input
                        id="sim-qty"
                        type="number"
                        min={1}
                        value={simReq.quantityOrdered}
                        onChange={(e) => setSimReq({ ...simReq, quantityOrdered: e.target.value })}
                      />
                    </div>
                    <div className="f-item" style={{ minWidth: 110 }}>
                      <label htmlFor="sim-cny">Giá xưởng CNY</label>
                      <input
                        id="sim-cny"
                        type="number"
                        step="0.1"
                        min={0}
                        value={simReq.factoryUnitPriceCny}
                        onChange={(e) => setSimReq({ ...simReq, factoryUnitPriceCny: e.target.value })}
                      />
                    </div>
                    <div className="f-item" style={{ minWidth: 100 }}>
                      <label htmlFor="sim-fx">Tỷ giá CNY/VND</label>
                      <input
                        id="sim-fx"
                        type="number"
                        min={1000}
                        value={simReq.cnyRate}
                        onChange={(e) => setSimReq({ ...simReq, cnyRate: e.target.value })}
                      />
                    </div>
                    <div className="f-item" style={{ minWidth: 130 }}>
                      <label htmlFor="sim-price">Giá bán VN (VND)</label>
                      <input
                        id="sim-price"
                        type="number"
                        min={1000}
                        value={simReq.expectedUnitSalePriceVnd}
                        onChange={(e) => setSimReq({ ...simReq, expectedUnitSalePriceVnd: e.target.value })}
                      />
                    </div>
                    <div className="f-item" style={{ minWidth: 95 }}>
                      <label htmlFor="sim-plat">Phí sàn %</label>
                      <input
                        id="sim-plat"
                        type="number"
                        step="0.5"
                        min={0}
                        max={100}
                        value={simReq.platformFeePct}
                        onChange={(e) => setSimReq({ ...simReq, platformFeePct: e.target.value })}
                      />
                    </div>
                    <div className="f-item" style={{ minWidth: 125 }}>
                      <label htmlFor="sim-ads">Ngân sách Ads (VND)</label>
                      <input
                        id="sim-ads"
                        type="number"
                        min={0}
                        value={simReq.adsBudgetVnd}
                        onChange={(e) => setSimReq({ ...simReq, adsBudgetVnd: e.target.value })}
                      />
                    </div>
                    <div className="f-item" style={{ minWidth: 95 }}>
                      <label htmlFor="sim-cod">Hoàn COD %</label>
                      <input
                        id="sim-cod"
                        type="number"
                        step="0.5"
                        min={0}
                        max={100}
                        value={simReq.returnRatePct}
                        onChange={(e) => setSimReq({ ...simReq, returnRatePct: e.target.value })}
                      />
                    </div>
                    <div className="f-item" style={{ minWidth: 185 }}>
                      <label htmlFor="sim-act">Loại hình doanh thu</label>
                      <select
                        id="sim-act"
                        value={simReq.activityType}
                        onChange={(e) => setSimReq({ ...simReq, activityType: e.target.value })}
                      >
                        <option value="GOODS">Hàng hóa TMĐT (1.5%)</option>
                        <option value="AFFILIATE_SERVICE">Affiliate / Dịch vụ (7%)</option>
                        <option value="MANUFACTURING_TRANSPORT">Sản xuất / Vận tải (4.5%)</option>
                      </select>
                    </div>

                    <div className="row" style={{ width: '100%', justifyContent: 'space-between', paddingTop: 4 }}>
                      <div className="row" style={{ gap: 16 }}>
                        <label className="row" style={{ gap: 6, margin: 0, cursor: 'pointer' }}>
                          <input
                            type="checkbox"
                            checked={Boolean(simReq.hasCoFormE)}
                            onChange={(e) => setSimReq({ ...simReq, hasCoFormE: e.target.checked })}
                          />
                          <span>Có C/O Form E (Miễn thuế NK 0%)</span>
                        </label>
                        <label className="row" style={{ gap: 6, margin: 0, cursor: 'pointer' }}>
                          <input
                            type="checkbox"
                            checked={Boolean(simReq.includeForeignAdsFct)}
                            onChange={(e) => setSimReq({ ...simReq, includeForeignAdsFct: e.target.checked })}
                          />
                          <span>Tính Thuế Nhà thầu Ads FCT (5% GTGT + 5% TNDN)</span>
                        </label>
                      </div>
                      <div className="row" style={{ gap: 8 }}>
                        <button
                          type="button"
                          className="btn gray sm"
                          onClick={() => setSimReq(buildSimReqFromBatch(activeBatch))}
                        >
                          <Icon name="refresh" size={13} />
                          <span>Nạp lại từ lô</span>
                        </button>
                        <button type="submit" className="btn sm" disabled={compareLoading}>
                          <Icon name="play" size={13} />
                          <span>{compareLoading ? 'Đang tính...' : 'Chạy so sánh 7 chế độ'}</span>
                        </button>
                      </div>
                    </div>
                  </form>

                  {/* Winner Summary Strip */}
                  {compareRes && (
                    <div className="econ-bar" style={{ marginBottom: 12 }}>
                      <div className="econ-bar-item">
                        <span className="econ-bar-label">Phương án tối ưu nhất</span>
                        <strong style={{ color: 'var(--ok)', fontSize: 13.5 }}>{compareRes.bestRegimeName}</strong>
                      </div>
                      <div className="econ-bar-item">
                        <span className="econ-bar-label">Lãi ròng cao nhất</span>
                        <strong className="mono tnum" style={{ fontSize: 15, color: 'var(--ok)' }}>
                          {fmtMoney(compareRes.bestNetProfitAfterTaxVnd)}
                        </strong>
                      </div>
                      <div className="econ-bar-item">
                        <span className="econ-bar-label">Chênh lệch vs phương án thấp nhất</span>
                        <strong className="mono tnum" style={{ fontSize: 15, color: 'var(--brand)' }}>
                          +{fmtMoney(compareRes.netProfitAdvantageVnd)}
                        </strong>
                      </div>
                      <div className="econ-bar-item">
                        <span className="econ-bar-label">Tiết kiệm thuế tối đa</span>
                        <strong className="mono tnum" style={{ fontSize: 15 }}>
                          {fmtMoney(compareRes.bestRegimeTaxSavingsVnd)}
                        </strong>
                      </div>
                    </div>
                  )}

                  {/* 7-Regime Comparison Table (compact 5-col zero horizontal overflow at 1440px) */}
                  <div className="table-wrap">
                    <table>
                      <thead>
                        <tr>
                          <th>Chế độ thuế 2026</th>
                          <th>Ngưỡng, Pháp lý &amp; VAT NK</th>
                          <th className="right">Tổng thuế phải nộp</th>
                          <th className="right">Lãi ròng &amp; Biên %</th>
                          <th className="right">Chênh lệch LN</th>
                        </tr>
                      </thead>
                      <tbody>
                        {(compareRes?.regimes || []).map((r) => {
                          const bd = r.breakdown || {};
                          const isSelected = r.regimeCode === selectedRegimeCode;
                          return (
                            <tr
                              key={r.regimeCode}
                              className={`row-clickable${r.isHighestNetProfit ? ' slv-regime-best' : ''}`}
                              style={isSelected && !r.isHighestNetProfit ? { background: '#f0fdfa' } : undefined}
                              onClick={() => setSelectedRegimeCode(r.regimeCode)}
                            >
                              <td style={{ maxWidth: 215 }}>
                                <div className="row" style={{ gap: 5 }}>
                                  <strong style={{ fontSize: 12.2, lineHeight: 1.35 }}>{r.regimeName}</strong>
                                  {r.isHighestNetProfit && (
                                    <span className="badge success" style={{ fontSize: 9.8, padding: '1px 5px' }}>Lãi cao nhất</span>
                                  )}
                                  {r.regimeCode === activeBatch.taxEntityType && (
                                    <span className="badge primary" style={{ fontSize: 9.8, padding: '1px 5px' }}>Đang chọn</span>
                                  )}
                                </div>
                              </td>
                              <td style={{ maxWidth: 195 }}>
                                <div className="row" style={{ gap: 4, marginBottom: 3 }}>
                                  <span className="badge secondary" style={{ fontSize: 10, padding: '1px 5px' }}>
                                    {r.revenueTierLabel}
                                  </span>
                                  <span className={`badge ${r.vatDeductionEligible ? 'success' : 'secondary'}`} style={{ fontSize: 10, padding: '1px 5px' }}>
                                    {r.vatDeductionEligible ? 'Khấu trừ VAT' : 'Không KT VAT'}
                                  </span>
                                </div>
                                <div className="muted" style={{ fontSize: 10.6, lineHeight: 1.3 }}>{r.lawCitation}</div>
                              </td>
                              <td className="right mono tnum" style={{ whiteSpace: 'nowrap', fontSize: 12 }}>
                                {fmtMoney(bd.totalTaxPayableVnd)}
                              </td>
                              <td className="right mono tnum" style={{ whiteSpace: 'nowrap' }}>
                                <div
                                  style={{
                                    fontWeight: 800,
                                    fontSize: 12.5,
                                    color: Number(bd.netProfitAfterTaxVnd || 0) >= 0 ? 'var(--ok)' : 'var(--err)'
                                  }}
                                >
                                  {fmtMoney(bd.netProfitAfterTaxVnd)}
                                </div>
                                <div className="muted" style={{ fontSize: 10.6, fontWeight: 700 }}>
                                  Biên {fmtPct(bd.netMarginAfterTaxPct)}
                                </div>
                              </td>
                              <td className="right mono tnum" style={{ color: 'var(--brand)', fontWeight: 700, whiteSpace: 'nowrap', fontSize: 12 }}>
                                +{fmtMoney(r.netProfitDiffVsWorstVnd)}
                                {Number(r.taxSavingsVsHighestTaxVnd || 0) > 0 && (
                                  <div className="muted" style={{ fontSize: 10, fontWeight: 500 }}>
                                    Giảm {fmtMoney(r.taxSavingsVsHighestTaxVnd)}
                                  </div>
                                )}
                              </td>
                            </tr>
                          );
                        })}
                        {(compareRes?.regimes || []).length === 0 && (
                          <tr>
                            <td colSpan={5} className="center muted" style={{ padding: 20 }}>
                              {compareLoading ? 'Đang chạy so sánh 7 chế độ thuế...' : 'Chưa có dữ liệu so sánh.'}
                            </td>
                          </tr>
                        )}
                      </tbody>
                    </table>
                  </div>

                  {/* Selected Regime Law & Withholding Note */}
                  {selectedRegimeBreakdown?.breakdown && (
                    <div className="drawer-section" style={{ marginTop: 12 }}>
                      <div className="drawer-section-title">
                        Lưu ý pháp lý & Khấu trừ sàn TMĐT — {selectedRegimeBreakdown.regimeName}
                      </div>
                      {selectedRegimeBreakdown.breakdown.platformWithholdingNote && (
                        <div style={{ fontSize: 12.5, marginBottom: 6 }}>
                          <strong>Sàn TMĐT (NĐ 117/2025):</strong> {selectedRegimeBreakdown.breakdown.platformWithholdingNote}
                        </div>
                      )}
                      {selectedRegimeBreakdown.breakdown.fctWarning && (
                        <div className="login-error-alert" style={{ marginBottom: 8 }}>
                          <Icon name="alertTriangle" size={14} />
                          <span>{selectedRegimeBreakdown.breakdown.fctWarning}</span>
                        </div>
                      )}
                      <ul style={{ margin: 0, paddingLeft: 18, fontSize: 12, color: 'var(--text-secondary)' }}>
                        {(selectedRegimeBreakdown.breakdown.legalNotes || []).map((n, idx) => (
                          <li key={idx}>{n}</li>
                        ))}
                      </ul>
                    </div>
                  )}

                  {simDetailRes?.hkdComparison && simDetailRes?.corpComparison && (
                    <div className="dash-grid-equal" style={{ marginTop: 12, marginBottom: 0 }}>
                      <div className="drawer-section">
                        <div className="drawer-section-title">Đối chiếu nhanh: Hộ KD (NĐ 117/2025)</div>
                        <div className="kv-grid">
                          <div>
                            <div className="kv-label">Tổng thuế HKD</div>
                            <div className="kv-val mono tnum">{fmtMoney(simDetailRes.hkdComparison.totalTaxPayableVnd)}</div>
                          </div>
                          <div>
                            <div className="kv-label">Lãi ròng sau thuế</div>
                            <div className="kv-val mono tnum" style={{ color: 'var(--brand)' }}>
                              {fmtMoney(simDetailRes.hkdComparison.netProfitAfterTaxVnd)}
                            </div>
                          </div>
                        </div>
                      </div>
                      <div className="drawer-section">
                        <div className="drawer-section-title">Đối chiếu nhanh: Công ty (Khấu trừ VAT NK)</div>
                        <div className="kv-grid">
                          <div>
                            <div className="kv-label">VAT đầu vào được khấu trừ</div>
                            <div className="kv-val mono tnum">{fmtMoney(simDetailRes.corpComparison.deductibleInputVatVnd)}</div>
                          </div>
                          <div>
                            <div className="kv-label">Lãi ròng sau thuế</div>
                            <div className="kv-val mono tnum" style={{ color: 'var(--ok)' }}>
                              {fmtMoney(simDetailRes.corpComparison.netProfitAfterTaxVnd)}
                            </div>
                          </div>
                        </div>
                      </div>
                    </div>
                  )}
                </div>
              )}

              {/* ── Sub-tab 3: Kế toán kép & Chi phí phát sinh ──────────────── */}
              {activeSubTab === 'accounting' && (
                <>
                  {/* 7 Double-Entry Accounting Entries */}
                  <div className="card" style={{ marginBottom: 0 }}>
                    <div className="card-header">
                      <h3 className="card-title">
                        <Icon name="listChecks" size={16} />
                        <span>7 Bút toán Kế toán kép (Thông tư 200 / 133 — MiniAccounting)</span>
                      </h3>
                      <span className="badge success mono tnum">
                        Cân đối Nợ / Có: {fmtMoney(accountingTotals.totalDebit)} = {fmtMoney(accountingTotals.totalCredit)}
                      </span>
                    </div>

                    <div className="table-wrap">
                      <table>
                        <thead>
                          <tr>
                            <th className="center">STT</th>
                            <th>Chứng từ</th>
                            <th>Giai đoạn</th>
                            <th>TK Nợ</th>
                            <th>TK Có</th>
                            <th>Diễn giải</th>
                            <th className="right">Số tiền (VND)</th>
                          </tr>
                        </thead>
                        <tbody>
                          {(activeBatch.accountingEntries || []).map((entry) => (
                            <tr key={entry.lineNo}>
                              <td className="center mono">{entry.lineNo}</td>
                              <td className="mono" style={{ fontWeight: 700, color: 'var(--brand)' }}>{entry.voucherCode}</td>
                              <td style={{ fontWeight: 600 }}>{entry.stageLabel}</td>
                              <td><span className="badge info mono">{entry.debitAccount}</span></td>
                              <td><span className="badge primary mono">{entry.creditAccount}</span></td>
                              <td style={{ fontSize: 12.2, color: 'var(--text-secondary)' }}>{entry.description}</td>
                              <td className="right mono tnum" style={{ fontWeight: 700 }}>{fmtMoney(entry.amountVnd)}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>

                    {/* Legal Notes */}
                    {(b.legalNotes || []).length > 0 && (
                      <div className="drawer-section" style={{ marginTop: 12 }}>
                        <div className="drawer-section-title">Ghi chú Pháp lý & Quy định hạch toán</div>
                        {b.platformWithholdingNote && (
                          <div style={{ fontSize: 12.3, marginBottom: 6 }}>
                            <strong>Khấu trừ tại nguồn:</strong> {b.platformWithholdingNote}
                          </div>
                        )}
                        <ul style={{ margin: 0, paddingLeft: 18, fontSize: 12.2, color: 'var(--text-secondary)' }}>
                          {(b.legalNotes || []).map((note, idx) => (
                            <li key={idx}>{note}</li>
                          ))}
                        </ul>
                      </div>
                    )}
                  </div>

                  {/* Incidental Expenses Panel */}
                  <div className="card" style={{ marginBottom: 0 }}>
                    <div className="card-header">
                      <h3 className="card-title">
                        <Icon name="wallet" size={16} />
                        <span>Chi phí phát sinh theo lô hàng</span>
                      </h3>
                      <span className="badge primary tnum">
                        Tổng: {fmtMoney(b.totalIncidentalExpensesVnd)} ({(activeBatch.expenses || []).length} khoản)
                      </span>
                    </div>

                    {isAdmin ? (
                      <form onSubmit={handleAddExpense} className="filter-bar" style={{ marginBottom: 12 }}>
                        <div className="f-item" style={{ minWidth: 180 }}>
                          <label htmlFor="exp-type">Loại chi phí</label>
                          <select
                            id="exp-type"
                            value={expenseForm.expenseType}
                            onChange={(e) => setExpenseForm({ ...expenseForm, expenseType: e.target.value })}
                          >
                            {EXPENSE_TYPES.map((t) => (
                              <option key={t} value={t}>{t}</option>
                            ))}
                          </select>
                        </div>
                        <div className="f-item" style={{ minWidth: 200 }}>
                          <label htmlFor="exp-desc">Mô tả chi tiết</label>
                          <input
                            id="exp-desc"
                            placeholder="VD: Phí lưu cont cảng Cát Lái 2 ngày"
                            value={expenseForm.description}
                            onChange={(e) => setExpenseForm({ ...expenseForm, description: e.target.value })}
                          />
                        </div>
                        <div className="f-item" style={{ minWidth: 130 }}>
                          <label htmlFor="exp-amt">Số tiền (VND) *</label>
                          <input
                            id="exp-amt"
                            type="number"
                            min={1}
                            required
                            placeholder="500000"
                            value={expenseForm.amountVnd}
                            onChange={(e) => setExpenseForm({ ...expenseForm, amountVnd: e.target.value })}
                          />
                        </div>
                        <div className="row" style={{ gap: 10 }}>
                          <label className="row" style={{ gap: 6, margin: 0, cursor: 'pointer' }}>
                            <input
                              type="checkbox"
                              checked={expenseForm.hasVatInvoice}
                              onChange={(e) => setExpenseForm({ ...expenseForm, hasVatInvoice: e.target.checked })}
                            />
                            <span>Có HĐ VAT</span>
                          </label>
                          <button type="submit" className="btn sm" disabled={savingExpense}>
                            <Icon name="plus" size={14} />
                            <span>{savingExpense ? 'Đang lưu...' : 'Thêm chi phí'}</span>
                          </button>
                        </div>
                      </form>
                    ) : (
                      <div className="login-info-banner" style={{ marginBottom: 12, justifyContent: 'space-between', alignItems: 'center' }}>
                        <div className="row" style={{ gap: 8 }}>
                          <Icon name="lock" size={15} />
                          <span>Chế độ khách chỉ xem danh sách chi phí phát sinh. Đăng nhập Admin để thêm hoặc xóa khoản phí.</span>
                        </div>
                        <button type="button" className="btn xs" onClick={() => onRequireLogin?.()}>
                          Đăng nhập Admin
                        </button>
                      </div>
                    )}

                    <div className="table-wrap">
                      <table>
                        <thead>
                          <tr>
                            <th>Loại phí</th>
                            <th>Mô tả</th>
                            <th className="center">HĐ VAT</th>
                            <th>Ngày phát sinh</th>
                            <th className="right">Số tiền</th>
                            {isAdmin && <th className="center">Thao tác</th>}
                          </tr>
                        </thead>
                        <tbody>
                          {(activeBatch.expenses || []).map((exp) => (
                            <tr key={exp.id}>
                              <td style={{ fontWeight: 600 }}>{exp.expenseType}</td>
                              <td style={{ color: 'var(--text-secondary)' }}>{exp.description || '—'}</td>
                              <td className="center">
                                <span className={`badge ${exp.hasVatInvoice ? 'success' : 'secondary'}`}>
                                  {exp.hasVatInvoice ? 'Có HĐ VAT' : 'Không HĐ'}
                                </span>
                              </td>
                              <td className="mono" style={{ fontSize: 11.5 }}>{fmtDate(exp.incurredAtUtc)}</td>
                              <td className="right mono tnum" style={{ fontWeight: 700 }}>{fmtMoney(exp.amountVnd)}</td>
                              {isAdmin && (
                                <td className="center">
                                  <button
                                    type="button"
                                    className="btn xs danger-ghost"
                                    disabled={deletingExpenseId === exp.id}
                                    onClick={() => handleDeleteExpense(exp.id)}
                                    title="Xóa chi phí này"
                                  >
                                    <Icon name="trash" size={12} />
                                  </button>
                                </td>
                              )}
                            </tr>
                          ))}
                          {(activeBatch.expenses || []).length === 0 && (
                            <tr>
                              <td colSpan={isAdmin ? 6 : 5} className="center muted" style={{ padding: 18 }}>
                                Chưa ghi nhận khoản chi phí phát sinh nào cho lô hàng này.
                              </td>
                            </tr>
                          )}
                        </tbody>
                      </table>
                    </div>
                  </div>
                </>
              )}

              {/* ── Sub-tab 4: Kho vận MiniWMS & Đồng bộ Hệ sinh thái ────────── */}
              {activeSubTab === 'wms_sync' && (
                <>
                  {/* Stock Summary Bar & Movements */}
                  <div className="card" style={{ marginBottom: 0 }}>
                    <div className="card-header">
                      <h3 className="card-title">
                        <Icon name="store" size={16} />
                        <span>Tồn kho & Nhật ký Xuất Nhập Tồn MiniWMS</span>
                      </h3>
                      <span className="badge primary">{activeBatch.destinationWarehouse}</span>
                    </div>

                    <div className="econ-bar" style={{ gridTemplateColumns: 'repeat(auto-fit, minmax(135px, 1fr))' }}>
                      <div className="econ-bar-item">
                        <span className="econ-bar-label">Đặt xưởng</span>
                        <strong className="mono tnum" style={{ fontSize: 16 }}>{activeBatch.quantityOrdered} sp</strong>
                      </div>
                      <div className="econ-bar-item">
                        <span className="econ-bar-label">Đã nhập kho</span>
                        <strong className="mono tnum" style={{ fontSize: 16, color: 'var(--brand)' }}>{activeBatch.quantityReceived} sp</strong>
                      </div>
                      <div className="econ-bar-item">
                        <span className="econ-bar-label">Đã xuất bán</span>
                        <strong className="mono tnum" style={{ fontSize: 16, color: 'var(--info)' }}>{activeBatch.quantitySold} sp</strong>
                      </div>
                      <div className="econ-bar-item">
                        <span className="econ-bar-label">Lỗi / Hủy</span>
                        <strong className="mono tnum" style={{ fontSize: 16, color: 'var(--err)' }}>{activeBatch.quantityDamaged} sp</strong>
                      </div>
                      <div className="econ-bar-item">
                        <span className="econ-bar-label">Tồn khả dụng</span>
                        <strong className="mono tnum" style={{ fontSize: 17, color: 'var(--ok)' }}>{activeBatch.stockAvailable} sp</strong>
                      </div>
                    </div>

                    {isAdmin ? (
                      <form onSubmit={handleAddMovement} className="filter-bar" style={{ marginBottom: 12 }}>
                        <div className="f-item" style={{ minWidth: 165 }}>
                          <label htmlFor="mv-type">Loại biến động</label>
                          <select
                            id="mv-type"
                            value={movementForm.movementType}
                            onChange={(e) => setMovementForm({ ...movementForm, movementType: e.target.value })}
                          >
                            {MOVEMENT_TYPES.map((t) => (
                              <option key={t} value={t}>{t}</option>
                            ))}
                          </select>
                        </div>
                        <div className="f-item" style={{ minWidth: 170 }}>
                          <label htmlFor="mv-wh">Kho thao tác</label>
                          <input
                            id="mv-wh"
                            value={movementForm.warehouseName}
                            onChange={(e) => setMovementForm({ ...movementForm, warehouseName: e.target.value })}
                          />
                        </div>
                        <div className="f-item" style={{ minWidth: 95 }}>
                          <label htmlFor="mv-qty">Số lượng *</label>
                          <input
                            id="mv-qty"
                            type="number"
                            min={1}
                            required
                            value={movementForm.quantity}
                            onChange={(e) => setMovementForm({ ...movementForm, quantity: e.target.value })}
                          />
                        </div>
                        <div className="f-item" style={{ minWidth: 130 }}>
                          <label htmlFor="mv-ref">Mã phiếu</label>
                          <input
                            id="mv-ref"
                            placeholder="VD: PXK-2612-01"
                            value={movementForm.referenceCode}
                            onChange={(e) => setMovementForm({ ...movementForm, referenceCode: e.target.value })}
                          />
                        </div>
                        <div className="f-item" style={{ minWidth: 170 }}>
                          <label htmlFor="mv-note">Ghi chú</label>
                          <input
                            id="mv-note"
                            placeholder="Lý do xuất/nhập..."
                            value={movementForm.note}
                            onChange={(e) => setMovementForm({ ...movementForm, note: e.target.value })}
                          />
                        </div>
                        <div>
                          <button type="submit" className="btn sm" disabled={savingMovement}>
                            <Icon name="plus" size={14} />
                            <span>{savingMovement ? 'Đang ghi...' : 'Ghi phiếu kho'}</span>
                          </button>
                        </div>
                      </form>
                    ) : (
                      <div className="login-info-banner" style={{ marginBottom: 12, justifyContent: 'space-between', alignItems: 'center' }}>
                        <div className="row" style={{ gap: 8 }}>
                          <Icon name="lock" size={15} />
                          <span>Đăng nhập Admin để tạo phiếu Nhập kho / Xuất bán / Hoàn COD / Điều chuyển kho.</span>
                        </div>
                        <button type="button" className="btn xs" onClick={() => onRequireLogin?.()}>
                          Đăng nhập Admin
                        </button>
                      </div>
                    )}

                    <div className="table-wrap">
                      <table>
                        <thead>
                          <tr>
                            <th>Loại biến động</th>
                            <th>Kho</th>
                            <th className="right">Số lượng</th>
                            <th>Mã phiếu</th>
                            <th>Ghi chú</th>
                            <th>Thời gian</th>
                          </tr>
                        </thead>
                        <tbody>
                          {(activeBatch.movements || []).map((m) => (
                            <tr key={m.id}>
                              <td>
                                <span className={`badge ${movementBadgeClass(m.movementType)}`}>{m.movementType}</span>
                              </td>
                              <td style={{ fontWeight: 600 }}>{m.warehouseName}</td>
                              <td className="right mono tnum" style={{ fontWeight: 700 }}>{m.quantity} sp</td>
                              <td className="mono">{m.referenceCode || '—'}</td>
                              <td style={{ color: 'var(--text-secondary)', fontSize: 12.2 }}>{m.note || '—'}</td>
                              <td className="mono" style={{ fontSize: 11.5 }}>{fmtDate(m.movedAtUtc)}</td>
                            </tr>
                          ))}
                          {(activeBatch.movements || []).length === 0 && (
                            <tr>
                              <td colSpan={6} className="center muted" style={{ padding: 18 }}>
                                Chưa có biến động kho nào được ghi nhận cho lô này.
                              </td>
                            </tr>
                          )}
                        </tbody>
                      </table>
                    </div>
                  </div>

                  {/* Phase 2 Cross-App Live Sync Panel */}
                  <div className="card" style={{ marginBottom: 0 }}>
                    <div className="card-header">
                      <div>
                        <h3 className="card-title">
                          <Icon name="send" size={16} />
                          <span>Đồng bộ Hệ sinh thái 8 Ứng dụng (Phase 2 Cross-App Live Sync)</span>
                        </h3>
                        <div className="muted" style={{ fontSize: 12 }}>
                          Xem trước JSON Payload chuẩn hóa (Dry-Run) hoặc đẩy trực tiếp dữ liệu lô {activeBatch.batchCode} sang ứng dụng đích.
                        </div>
                      </div>
                      <span className="badge info">{ecoTargets.length} đích tích hợp</span>
                    </div>

                    {isAdmin ? (
                      <div className="filter-bar" style={{ marginBottom: 12 }}>
                        <div className="f-item" style={{ minWidth: 230 }}>
                          <label htmlFor="eco-token">SSO Bearer Token (tuỳ chọn · chỉ giữ trong RAM phiên hiện tại)</label>
                          <input
                            id="eco-token"
                            type="password"
                            autoComplete="off"
                            placeholder="eyJ... (để trống nếu đích cho phép nội bộ/public)"
                            value={ecoBearerToken}
                            onChange={(e) => setEcoBearerToken(e.target.value)}
                          />
                        </div>
                        <div className="f-item" style={{ minWidth: 220 }}>
                          <label htmlFor="eco-note">Ghi chú đồng bộ</label>
                          <input
                            id="eco-note"
                            placeholder="VD: Đẩy chứng từ lô hàng đợt 1"
                            value={ecoNote}
                            onChange={(e) => setEcoNote(e.target.value)}
                          />
                        </div>
                      </div>
                    ) : (
                      <div className="login-info-banner" style={{ marginBottom: 12, justifyContent: 'space-between', alignItems: 'center' }}>
                        <div className="row" style={{ gap: 8 }}>
                          <Icon name="lock" size={15} />
                          <span>Khách có thể xem danh sách 8 ứng dụng và schema tích hợp. Đăng nhập Admin để chạy Dry-Run hoặc Đẩy dữ liệu Live.</span>
                        </div>
                        <button type="button" className="btn xs" onClick={() => onRequireLogin?.()}>
                          Đăng nhập Admin
                        </button>
                      </div>
                    )}

                    <div className="launchpad-grid">
                      <div className="slv-eco-grid">
                        {ecoLoading && ecoTargets.length === 0 ? (
                          <div className="muted">Đang tải danh sách 8 ứng dụng hệ sinh thái...</div>
                        ) : (
                          ecoTargets.map((target) => {
                            const liveHref = safeHttpUrl(target.liveUrl);
                            const isDryLoading = ecoDispatchingKey === `${target.targetKey}:dry`;
                            const isLiveLoading = ecoDispatchingKey === `${target.targetKey}:live`;
                            return (
                              <div key={target.targetKey} className="slv-eco-card">
                                <div>
                                  <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
                                    <strong style={{ fontSize: 13.5, color: 'var(--brand)' }}>{target.targetName}</strong>
                                    <span className="badge secondary" style={{ fontSize: 10 }}>{target.cluster}</span>
                                  </div>
                                  <div style={{ fontWeight: 600, fontSize: 12, marginBottom: 3 }}>{target.title}</div>
                                  <div className="muted" style={{ fontSize: 11.5, lineHeight: 1.4 }}>{target.description}</div>
                                  <div className="code-box" style={{ marginTop: 6 }} title={target.endpointPath}>
                                    {target.endpointPath}
                                  </div>
                                </div>

                                <div className="row" style={{ justifyContent: 'space-between', paddingTop: 4 }}>
                                  {liveHref ? (
                                    <a
                                      href={liveHref}
                                      target="_blank"
                                      rel="noopener noreferrer"
                                      className="btn xs ghost"
                                    >
                                      <Icon name="externalLink" size={11} />
                                      <span>Mở App</span>
                                    </a>
                                  ) : <span />}

                                  <div className="row" style={{ gap: 5 }}>
                                    <button
                                      type="button"
                                      className="btn xs gray"
                                      disabled={Boolean(ecoDispatchingKey)}
                                      onClick={() => handleDispatchSync(target.targetKey, true)}
                                    >
                                      <Icon name={isAdmin ? 'eye' : 'lock'} size={11} />
                                      <span>{isDryLoading ? 'Đang tạo...' : 'Dry-Run'}</span>
                                    </button>
                                    <button
                                      type="button"
                                      className="btn xs"
                                      disabled={Boolean(ecoDispatchingKey)}
                                      onClick={() => handleDispatchSync(target.targetKey, false)}
                                    >
                                      <Icon name={isAdmin ? 'send' : 'lock'} size={11} />
                                      <span>{isLiveLoading ? 'Đang đẩy...' : 'Đẩy Live'}</span>
                                    </button>
                                  </div>
                                </div>
                              </div>
                            );
                          })
                        )}
                      </div>

                      {/* Console Output Inspector */}
                      <div className="console-card">
                        <div className="console-head">
                          <div className="row" style={{ gap: 7 }}>
                            <span className="dot-live" />
                            <span style={{ fontWeight: 700, fontSize: 12.5 }}>Ecosystem Sync Console</span>
                          </div>
                          {bridgeResult && (
                            <span className={`badge ${bridgeResult.dryRun ? 'info' : bridgeResult.success ? 'success' : 'danger'}`}>
                              {bridgeResult.dryRun ? 'DRY-RUN' : `HTTP ${bridgeResult.statusCode || 0}`} · {bridgeResult.latencyMs || 0}ms
                            </span>
                          )}
                        </div>
                        <div className="console-body">
                          {!bridgeResult ? (
                            <div style={{ color: '#94a3b8', lineHeight: 1.55 }}>
                              Chọn <strong>Dry-Run</strong> hoặc <strong>Đẩy Live</strong> trên một trong 8 ứng dụng bên trái để kiểm tra Payload JSON và phản hồi HTTP thực tế.
                            </div>
                          ) : (
                            <>
                              <div>
                                <div style={{ fontWeight: 700, color: '#fff', marginBottom: 2 }}>
                                  {bridgeResult.targetName} ({bridgeResult.targetKey})
                                </div>
                                <div className="mono" style={{ fontSize: 11, color: '#94a3b8', wordBreak: 'break-all' }}>
                                  {bridgeResult.endpointUrl}
                                </div>
                                <div style={{ marginTop: 4, color: bridgeResult.dryRun || bridgeResult.success ? '#6ee7b7' : '#fca5a5' }}>
                                  {bridgeResult.message}
                                </div>
                              </div>

                              <div>
                                <div style={{ fontSize: 11, color: '#94a3b8', marginBottom: 4 }}>PAYLOAD PREVIEW</div>
                                <pre className="console-pre">
                                  {typeof bridgeResult.payloadPreview === 'string'
                                    ? bridgeResult.payloadPreview
                                    : JSON.stringify(bridgeResult.payloadPreview, null, 2)}
                                </pre>
                              </div>

                              {bridgeResult.upstreamSnippet && (
                                <div>
                                  <div style={{ fontSize: 11, color: '#94a3b8', marginBottom: 4 }}>UPSTREAM HTTP RESPONSE</div>
                                  <pre className="console-pre" style={{ color: '#bae6fd' }}>
                                    {bridgeResult.upstreamSnippet}
                                  </pre>
                                </div>
                              )}
                            </>
                          )}
                        </div>
                      </div>
                    </div>
                  </div>
                </>
              )}
            </>
          )}
        </section>
      </div>

      {/* ── Create Batch Modal (Admin) ───────────────────────────────────────── */}
      {createOpen && (
        <div
          className="modal-bg"
          role="dialog"
          aria-modal="true"
          aria-labelledby="create-batch-title"
          onMouseDown={(e) => { createBackdropRef.current = e.target === e.currentTarget; }}
          onClick={(e) => {
            if (createBackdropRef.current && e.target === e.currentTarget) setCreateOpen(false);
            createBackdropRef.current = false;
          }}
        >
          <div className="modal wide" onClick={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <h2 id="create-batch-title">Tạo Lô hàng Nhập khẩu Mới</h2>
              <button type="button" className="btn xs ghost" onClick={() => setCreateOpen(false)}>
                <Icon name="x" size={14} />
              </button>
            </div>
            <form onSubmit={handleCreateBatch}>
              <div className="modal-body">
                <div className="form-grid">
                  <div>
                    <label htmlFor="nb-code">Mã lô hàng *</label>
                    <input
                      id="nb-code"
                      required
                      placeholder="LOT-202612-004"
                      value={batchForm.batchCode}
                      onChange={(e) => setBatchForm({ ...batchForm, batchCode: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-sku">Mã SKU *</label>
                    <input
                      id="nb-sku"
                      required
                      placeholder="OFF-LIGHTBAR-PRO"
                      value={batchForm.skuCode}
                      onChange={(e) => setBatchForm({ ...batchForm, skuCode: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-name">Tên sản phẩm *</label>
                    <input
                      id="nb-name"
                      required
                      placeholder="Đèn treo màn hình Pro"
                      value={batchForm.productName}
                      onChange={(e) => setBatchForm({ ...batchForm, productName: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-sup">Nhà cung cấp / Xưởng</label>
                    <input
                      id="nb-sup"
                      placeholder="Xưởng Thâm Quyến"
                      value={batchForm.supplierName}
                      onChange={(e) => setBatchForm({ ...batchForm, supplierName: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-tax">Chế độ thuế 2026</label>
                    <select
                      id="nb-tax"
                      value={batchForm.taxEntityType}
                      onChange={(e) => setBatchForm({ ...batchForm, taxEntityType: e.target.value })}
                    >
                      {TAX_REGIME_OPTIONS.filter((o) => o.value !== 'ALL').map((o) => (
                        <option key={o.value} value={o.value}>{o.label}</option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="nb-hs">Mã HS Code</label>
                    <input
                      id="nb-hs"
                      value={batchForm.hsCode}
                      onChange={(e) => setBatchForm({ ...batchForm, hsCode: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-qty">Số lượng đặt *</label>
                    <input
                      id="nb-qty"
                      type="number"
                      min={1}
                      required
                      value={batchForm.quantityOrdered}
                      onChange={(e) => setBatchForm({ ...batchForm, quantityOrdered: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-cny">Giá xưởng (CNY) *</label>
                    <input
                      id="nb-cny"
                      type="number"
                      step="0.1"
                      min={0}
                      required
                      value={batchForm.factoryUnitPriceCny}
                      onChange={(e) => setBatchForm({ ...batchForm, factoryUnitPriceCny: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-fx">Tỷ giá CNY/VND</label>
                    <input
                      id="nb-fx"
                      type="number"
                      min={1000}
                      value={batchForm.cnyRate}
                      onChange={(e) => setBatchForm({ ...batchForm, cnyRate: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-sale">Giá bán dự kiến (VND) *</label>
                    <input
                      id="nb-sale"
                      type="number"
                      min={1000}
                      required
                      value={batchForm.expectedUnitSalePriceVnd}
                      onChange={(e) => setBatchForm({ ...batchForm, expectedUnitSalePriceVnd: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-cnship">Ship nội địa TQ (VND)</label>
                    <input
                      id="nb-cnship"
                      type="number"
                      min={0}
                      value={batchForm.domesticCnFreightVnd}
                      onChange={(e) => setBatchForm({ ...batchForm, domesticCnFreightVnd: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-intl">Cước QT (VND)</label>
                    <input
                      id="nb-intl"
                      type="number"
                      min={0}
                      value={batchForm.internationalFreightVnd}
                      onChange={(e) => setBatchForm({ ...batchForm, internationalFreightVnd: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-broker">Phí khai quan (VND)</label>
                    <input
                      id="nb-broker"
                      type="number"
                      min={0}
                      value={batchForm.customsBrokerFeeVnd}
                      onChange={(e) => setBatchForm({ ...batchForm, customsBrokerFeeVnd: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-duty">Thuế suất NK thông thường (%)</label>
                    <input
                      id="nb-duty"
                      type="number"
                      step="0.5"
                      min={0}
                      value={batchForm.importDutyRatePct}
                      onChange={(e) => setBatchForm({ ...batchForm, importDutyRatePct: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-vat">VAT NK (%)</label>
                    <input
                      id="nb-vat"
                      type="number"
                      step="0.5"
                      min={0}
                      value={batchForm.importVatRatePct}
                      onChange={(e) => setBatchForm({ ...batchForm, importVatRatePct: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-plat">Phí sàn (%) / Ads (VND)</label>
                    <div className="row" style={{ gap: 6 }}>
                      <input
                        id="nb-plat"
                        type="number"
                        step="0.5"
                        min={0}
                        value={batchForm.platformFeePct}
                        onChange={(e) => setBatchForm({ ...batchForm, platformFeePct: e.target.value })}
                        style={{ width: 80 }}
                      />
                      <input
                        type="number"
                        min={0}
                        value={batchForm.adsBudgetVnd}
                        onChange={(e) => setBatchForm({ ...batchForm, adsBudgetVnd: e.target.value })}
                        aria-label="Ngân sách Ads VND"
                      />
                    </div>
                  </div>
                  <div>
                    <label htmlFor="nb-orig">Điểm xuất phát (TQ)</label>
                    <input
                      id="nb-orig"
                      value={batchForm.originHubName}
                      onChange={(e) => setBatchForm({ ...batchForm, originHubName: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-gate">Cửa khẩu thông quan</label>
                    <input
                      id="nb-gate"
                      value={batchForm.borderGateName}
                      onChange={(e) => setBatchForm({ ...batchForm, borderGateName: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-dest">Kho đích VN</label>
                    <input
                      id="nb-dest"
                      value={batchForm.destinationWarehouse}
                      onChange={(e) => setBatchForm({ ...batchForm, destinationWarehouse: e.target.value })}
                    />
                  </div>
                  <div>
                    <label htmlFor="nb-car">Đơn vị vận chuyển & Mã vận đơn</label>
                    <div className="row" style={{ gap: 6 }}>
                      <input
                        id="nb-car"
                        value={batchForm.carrierName}
                        onChange={(e) => setBatchForm({ ...batchForm, carrierName: e.target.value })}
                      />
                      <input
                        placeholder="Mã vận đơn"
                        value={batchForm.trackingCode}
                        onChange={(e) => setBatchForm({ ...batchForm, trackingCode: e.target.value })}
                      />
                    </div>
                  </div>
                </div>

                <div style={{ marginTop: 12 }}>
                  <label className="row" style={{ gap: 8, cursor: 'pointer' }}>
                    <input
                      type="checkbox"
                      checked={batchForm.hasCoFormE}
                      onChange={(e) => setBatchForm({ ...batchForm, hasCoFormE: e.target.checked })}
                    />
                    <span>Có C/O Form E (Miễn thuế nhập khẩu 0% chính ngạch ASEAN - Trung Quốc)</span>
                  </label>
                </div>
              </div>
              <div className="modal-foot">
                <button type="button" className="btn gray sm" onClick={() => setCreateOpen(false)}>Hủy</button>
                <button type="submit" className="btn sm" disabled={creatingBatch}>
                  <Icon name="plus" size={14} />
                  <span>{creatingBatch ? 'Đang tạo...' : 'Tạo lô hàng'}</span>
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      <Tt78XmlPreviewModal
        open={tt78ModalOpen && !!activeBatch}
        onClose={() => setTt78ModalOpen(false)}
        title={`HĐĐT TT78 2.1.0 & Payload Hilo · Lô ${activeBatch?.batchCode || ''}`}
        subtitle={activeBatch ? `${activeBatch.skuCode} · ${activeBatch.productName}` : ''}
        previewKey={activeBatch ? `batch-${activeBatch.id}` : 'batch-none'}
        loadPreview={() => api.export.batchTt78Preview(activeBatch.id)}
        downloadUrl={() => api.export.batchTt78XmlUrl(activeBatch.id)}
        fallbackFilename={`PersonalOps_TT78_Hilo_${activeBatch?.batchCode || activeBatch?.id || 'batch'}.xml`}
        notify={notify}
      />
    </div>
  );
}
