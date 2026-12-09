import React, { useEffect, useMemo, useRef, useState } from 'react';
import Icon from '../Icons';
import KpiCard from '../KpiCard';
import { api, fmtDate, fmtMoney } from '../../api/client';
import { normalizeProbePayload, SOURCING_CATEGORIES } from '../../utils/sourcingProbe';
import { useVinaPageExport } from '../../vinacore-ui';

const ORDER_PRESETS = [50, 150, 300, 1000];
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

const MODE_LABELS = {
  retail: 'Nhập lẻ test',
  bulk: 'Gom lô >500kg',
  vn_warehouse: 'Tổng kho VN / Ghép cont'
};

const CHANNEL_LABELS = {
  tiktok_affiliate: 'TikTok + KOC',
  tiktok_ads: 'TikTok Ads',
  shopee_search: 'Shopee VN (Phí 2026 + PiShip)',
  shopee_mall: 'Shopee Mall',
  ads_landing: 'Ads Landing Page',
  b2b: 'B2B / Quà tặng'
};

function getVerdictBadgeClass(verdict) {
  if (verdict === 'NÊN LÀM') return 'success';
  if (verdict === 'COMBO / GOM LÔ') return 'warning';
  return 'danger';
}

function getTagTone(tag) {
  const normalized = String(tag || '').toLowerCase();
  if (normalized.includes('bẫy đỏ') || normalized.includes('cảnh báo') || normalized.includes('rủi ro')) {
    return { badge: 'danger', border: '#fecaca', bg: '#fff5f5', accent: '#dc2626' };
  }
  if (normalized.includes('vốn rẻ') || normalized.includes('rẻ nhất')) {
    return { badge: 'info', border: '#bae6fd', bg: '#f8fcff', accent: '#0369a1' };
  }
  if (normalized.includes('biên cao') || normalized.includes('thắng')) {
    return { badge: 'success', border: '#a7f3d0', bg: '#f6fef9', accent: '#059669' };
  }
  return { badge: 'primary', border: 'var(--brand-border)', bg: 'var(--brand-soft)', accent: 'var(--brand)' };
}

function getStepStatusBadgeClass(statusTag) {
  const normalized = String(statusTag || '').toLowerCase();
  if (normalized.includes('đạt chuẩn') || normalized.includes('tốt') || normalized.includes('sẵn sàng')) {
    return 'success';
  }
  if (normalized.includes('cảnh báo') || normalized.includes('rủi ro') || normalized.includes('lỗ')) {
    return 'danger';
  }
  if (normalized.includes('tối ưu') || normalized.includes('lưu ý')) {
    return 'warning';
  }
  return 'secondary';
}

function formatRate(val) {
  const num = Number(val);
  if (!num || Number.isNaN(num)) return '3.550đ';
  return `${Math.round(num).toLocaleString('vi-VN')}đ`;
}

export default function MarketScannerWorkflowView({
  offers = [],
  cnyRate = 3550,
  mode = 'retail',
  channel = 'tiktok_affiliate',
  returnRatePct = 15,
  notify,
  onOpenVideoStudio
}) {
  const [scanner, setScanner] = useState(null);
  const [scannerLoading, setScannerLoading] = useState(true);
  const [runningScan, setRunningScan] = useState(false);
  const [cooldownSecondsLeft, setCooldownSecondsLeft] = useState(0);

  const [workflows, setWorkflows] = useState([]);
  const [workflowsLoading, setWorkflowsLoading] = useState(true);
  const [selectedWorkflowCode, setSelectedWorkflowCode] = useState('WF-SRC-01');

  const [skuSearch, setSkuSearch] = useState('');
  const [selectedSkuCode, setSelectedSkuCode] = useState('');
  const [monthlyOrders, setMonthlyOrders] = useState(150);

  const [simulating, setSimulating] = useState(false);
  const [simResult, setSimResult] = useState(null);
  const [simError, setSimError] = useState('');
  const [warmupAttempt, setWarmupAttempt] = useState(0);

  // Live Multi-Source Competitor & Price Probe state
  const [probeQuery, setProbeQuery] = useState('Đèn treo màn hình');
  const [probeCategory, setProbeCategory] = useState('Tất cả');
  const [probeLoading, setProbeLoading] = useState(false);
  const [probeResult, setProbeResult] = useState(() =>
    normalizeProbePayload(null, 'Đèn treo màn hình', 'Tất cả', offers)
  );
  const [probeError, setProbeError] = useState('');

  const simSectionRef = useRef(null);
  const simSeqRef = useRef(0);
  const hasAutoSimulatedRef = useRef(false);
  const prevEconomicsRef = useRef({ cnyRate, mode, channel, returnRatePct });
  const probeAbortRef = useRef(null);

  // ── Initial Load (Public Scanner + 4 Workflows) with cancellation ─────────
  useEffect(() => {
    let cancelled = false;
    let warmupTimer = null;

    async function loadInitial(attempt = 0) {
      if (attempt === 0) {
        setScannerLoading(true);
        setWorkflowsLoading(true);
      }

      const [scanRes, wfRes] = await Promise.allSettled([
        api.getSourcingScanner(),
        api.getSourcingWorkflows()
      ]);

      if (cancelled) return;

      if (scanRes.status === 'fulfilled' && scanRes.value) {
        const data = scanRes.value;
        setScanner(data);
        setCooldownSecondsLeft(Math.max(0, Number(data.cooldownRemainingSeconds) || 0));
        if (data.warmingUp) {
          if (attempt < MAX_WARMUP_RETRIES) {
            const nextAttempt = attempt + 1;
            setWarmupAttempt(nextAttempt);
            warmupTimer = setTimeout(() => {
              if (!cancelled) loadInitial(nextAttempt);
            }, WARMUP_RETRY_DELAY_MS);
          }
        } else {
          setWarmupAttempt(0);
        }
      } else if (scanRes.status === 'rejected') {
        if (attempt < MAX_TRANSIENT_RETRIES && isTransientColdStartError(scanRes.reason)) {
          const nextAttempt = attempt + 1;
          setWarmupAttempt(nextAttempt);
          warmupTimer = setTimeout(() => {
            if (!cancelled) loadInitial(nextAttempt);
          }, WARMUP_RETRY_DELAY_MS);
        } else {
          notify?.(scanRes.reason?.message || 'Không tải được trạng thái Job Quét thị trường.', 'err');
        }
      }
      setScannerLoading(false);

      if (wfRes.status === 'fulfilled' && wfRes.value) {
        const list = Array.isArray(wfRes.value.items) ? wfRes.value.items : [];
        setWorkflows(list);
        if (list.length > 0) {
          setSelectedWorkflowCode((prev) =>
            list.some((w) => w.code === prev) ? prev : list[0].code
          );
        }
      } else if (wfRes.status === 'rejected') {
        if (!(attempt < MAX_TRANSIENT_RETRIES && isTransientColdStartError(wfRes.reason))) {
          notify?.(wfRes.reason?.message || 'Không tải được danh sách Workflow SKU.', 'err');
        }
      }
      setWorkflowsLoading(false);
    }

    loadInitial(0);

    return () => {
      cancelled = true;
      if (warmupTimer) clearTimeout(warmupTimer);
    };
  }, []);

  // ── Cooldown Countdown Timer ────────────────────────────────────────────
  useEffect(() => {
    if (cooldownSecondsLeft <= 0) return undefined;
    const timer = setInterval(() => {
      setCooldownSecondsLeft((prev) => (prev > 1 ? prev - 1 : 0));
    }, 1000);
    return () => clearInterval(timer);
  }, [cooldownSecondsLeft]);

  // ── Pick Default Top Winner SKU when offers/scanner ready ───────────────
  const defaultWinnerSku = useMemo(() => {
    if (offers.length > 0) {
      const winners = offers
        .filter((o) => o.verdict === 'NÊN LÀM')
        .sort((a, b) => Number(b.netMarginPct || 0) - Number(a.netMarginPct || 0));
      if (winners.length > 0) return winners[0].skuCode;
      return offers[0].skuCode || '';
    }
    const moverWinner = scanner?.topMovers?.find((m) => m.verdict === 'NÊN LÀM');
    return moverWinner?.skuCode || scanner?.topMovers?.[0]?.skuCode || '';
  }, [offers, scanner]);

  useEffect(() => {
    if (!selectedSkuCode && defaultWinnerSku) {
      setSelectedSkuCode(defaultWinnerSku);
    }
  }, [selectedSkuCode, defaultWinnerSku]);

  // ── Searchable SKU List & Category Grouping across all 117 SKUs ─────────
  const skuSourceList = useMemo(() => {
    if (offers.length > 0) return offers;
    return Array.isArray(scanner?.topMovers) ? scanner.topMovers : [];
  }, [offers, scanner]);

  const filteredSkus = useMemo(() => {
    const q = skuSearch.trim().toLowerCase();
    if (!q) return skuSourceList;
    return skuSourceList.filter((item) => {
      const code = String(item.skuCode || '').toLowerCase();
      const name = String(item.productName || '').toLowerCase();
      const cat = String(item.category || '').toLowerCase();
      const plat = String(item.sourcePlatform || '').toLowerCase();
      return code.includes(q) || name.includes(q) || cat.includes(q) || plat.includes(q);
    });
  }, [skuSourceList, skuSearch]);

  const groupedSkus = useMemo(() => {
    const map = new Map();
    filteredSkus.forEach((item) => {
      const cat = item.category || 'Khác';
      if (!map.has(cat)) map.set(cat, []);
      map.get(cat).push(item);
    });
    return Array.from(map.entries());
  }, [filteredSkus]);

  const selectedSkuDetail = useMemo(() => {
    return skuSourceList.find((item) => item.skuCode === selectedSkuCode) || null;
  }, [skuSourceList, selectedSkuCode]);

  useVinaPageExport({
    title: 'Quét Thị trường & Mô phỏng Workflow',
    onExportExcel: () => {
      const compRows = (probeResult?.competitors || []).map((c) => [
        c.sourceName || c.platform || 'Thị trường VN',
        c.title || c.productName || probeQuery,
        fmtMoney(c.priceVnd || c.salePriceVnd || 0),
        c.soldText || c.shopName || '—',
        c.verdict || c.note || 'Đối thủ trực tiếp'
      ]);
      const moverRows = (scanner?.topMovers || []).map((m) => [
        m.skuCode,
        m.productName,
        fmtMoney(m.netProfitVnd || 0),
        `${Number(m.netMarginPct || 0).toFixed(1)}%`,
        m.verdict || '—'
      ]);
      return api.export.tableXlsx({
        title: 'Quét Thị trường Live, Đối thủ VN & Top Biến động SKU',
        subtitle: `Từ khóa: "${probeQuery}" · Danh mục: ${probeCategory} · Workflow: ${selectedWorkflowCode}`,
        fileName: 'quet-thi-truong-doi-thu-live.xlsx',
        columns: ['Nguồn / SKU', 'Sản phẩm / Tên tin', 'Giá / Lãi ròng', 'Shop / Biên lãi', 'Ghi chú / Kết luận'],
        rows: [...compRows, ...moverRows]
      });
    },
    onExportPdf: () => {
      const compRows = (probeResult?.competitors || []).slice(0, 30).map((c) => [
        c.sourceName || c.platform || 'Sàn VN',
        c.title || c.productName || probeQuery,
        fmtMoney(c.priceVnd || c.salePriceVnd || 0),
        c.soldText || c.shopName || '—'
      ]);
      const moverRows = (scanner?.topMovers || []).slice(0, 20).map((m) => [
        m.skuCode,
        m.productName,
        fmtMoney(m.netProfitVnd || 0),
        m.verdict || '—'
      ]);
      return api.export.tablePdf({
        title: 'Quét Thị trường Live & Đối chiếu Giá Đối thủ VN',
        subtitle: `Từ khóa "${probeQuery}" · ${compRows.length} đối thủ + ${moverRows.length} SKU biến động`,
        fileName: 'quet-thi-truong-doi-thu-live.pdf',
        columns: ['Nguồn / SKU', 'Sản phẩm', 'Giá / Lãi ròng', 'Thông tin / Kết luận'],
        rows: [...compRows, ...moverRows]
      });
    }
  }, [probeResult, scanner, probeQuery, probeCategory, selectedWorkflowCode, simResult]);

  // ── Run Simulation Helper ───────────────────────────────────────────────
  async function executeSimulation({
    wfCode = selectedWorkflowCode,
    sku = selectedSkuCode,
    orders = monthlyOrders,
    silent = false
  } = {}) {
    if (!wfCode || !sku) return;
    const reqId = ++simSeqRef.current;
    const safeOrders = Math.max(1, Math.round(Number(orders) || 150));
    const safeRate = Number(cnyRate) || 3550;
    const safeReturn = Number.isNaN(Number(returnRatePct)) ? 15 : Math.max(0, Number(returnRatePct));

    setSimulating(true);
    setSimError('');
    try {
      const res = await api.simulateSourcingWorkflow({
        workflowCode: wfCode,
        skuCode: sku,
        monthlyOrders: safeOrders,
        mode,
        channel,
        returnRatePct: safeReturn,
        cnyRate: safeRate
      });
      if (reqId !== simSeqRef.current) return;
      setSimResult(res);
      if (!silent) {
        notify?.(`Đã mô phỏng ${res?.workflowCode || wfCode} cho SKU ${sku}.`, 'ok');
      }
    } catch (err) {
      if (reqId !== simSeqRef.current) return;
      const msg = err?.message || 'Không thể chạy mô phỏng quy trình cho SKU này.';
      setSimError(msg);
      if (!silent) notify?.(msg, 'err');
    } finally {
      if (reqId === simSeqRef.current) {
        setSimulating(false);
      }
    }
  }

  // ── Auto-run once on first load when both workflows & offers are ready ──
  useEffect(() => {
    if (
      hasAutoSimulatedRef.current ||
      workflows.length === 0 ||
      offers.length === 0 ||
      !selectedWorkflowCode ||
      !selectedSkuCode
    ) {
      return;
    }
    hasAutoSimulatedRef.current = true;
    executeSimulation({
      wfCode: selectedWorkflowCode,
      sku: selectedSkuCode,
      orders: monthlyOrders,
      silent: true
    });
  }, [workflows.length, offers.length, selectedWorkflowCode, selectedSkuCode]);

  // ── Re-run simulation when Unit Economics props change ─────────────────
  useEffect(() => {
    const prev = prevEconomicsRef.current;
    const changed =
      prev.cnyRate !== cnyRate ||
      prev.mode !== mode ||
      prev.channel !== channel ||
      prev.returnRatePct !== returnRatePct;
    prevEconomicsRef.current = { cnyRate, mode, channel, returnRatePct };
    if (!changed) return;
    if (hasAutoSimulatedRef.current && selectedSkuCode && selectedWorkflowCode) {
      executeSimulation({
        wfCode: selectedWorkflowCode,
        sku: selectedSkuCode,
        orders: monthlyOrders,
        silent: true
      });
    }
  }, [cnyRate, mode, channel, returnRatePct]);

  // ── Auto-trigger Live Competitor Probe ONCE on initial mount ────────────
  useEffect(() => {
    const controller = new AbortController();
    handleRunProbe(null, 'Đèn treo màn hình', 'Tất cả', {
      signal: controller.signal,
      silent: true
    });
    return () => {
      controller.abort();
    };
  }, []);

  // ── Public Manual Market Scan Handler ───────────────────────────────────
  async function handleRunProbe(e, overrideQuery = null, overrideCategory = null, opts = {}) {
    if (e) e.preventDefault();
    const { signal: externalSignal = null, silent = false } = opts;
    const qVal = (overrideQuery !== null ? overrideQuery : probeQuery).trim();
    const catVal = overrideCategory !== null ? overrideCategory : probeCategory;
    if (!qVal) {
      if (!silent) notify?.('Vui lòng nhập từ khóa sản phẩm để quét đối thủ Live.', 'err');
      return;
    }

    if (probeAbortRef.current) probeAbortRef.current.abort();
    const controller = new AbortController();
    probeAbortRef.current = controller;

    const onExternalAbort = () => controller.abort();
    if (externalSignal) {
      if (externalSignal.aborted) {
        controller.abort();
        return;
      }
      externalSignal.addEventListener('abort', onExternalAbort, { once: true });
    }

    setProbeLoading(true);
    setProbeError('');
    try {
      const res = await api.probeCompetitors(
        { q: qVal, category: catVal },
        { signal: controller.signal }
      );
      if (controller.signal.aborted) return;
      const normalized = normalizeProbePayload(res, qVal, catVal, offers);
      setProbeResult(normalized);
      if (!silent) {
        notify?.(
          `Đã quét Live "${qVal}": ${normalized.rssSignals.length} tin RSS & ${normalized.competitors.length} đối thủ VN.`,
          'ok'
        );
      }
    } catch (err) {
      if (err?.name === 'AbortError' || controller.signal.aborted) return;
      const msg = err?.message || 'Không gọi được API Quét đối thủ Live; hiển thị dữ liệu đối chiếu & 8 link tìm kiếm trực tiếp.';
      setProbeError(msg);
      setProbeResult(normalizeProbePayload(null, qVal, catVal, offers));
      if (!silent) notify?.(msg, 'err');
    } finally {
      if (externalSignal) {
        externalSignal.removeEventListener('abort', onExternalAbort);
      }
      if (probeAbortRef.current === controller) {
        setProbeLoading(false);
      }
    }
  }

  async function handleRunScanner() {
    if (runningScan) return;
    setRunningScan(true);
    try {
      const res = await api.runSourcingScanner();
      if (res) {
        setScanner(res);
        const cd = Math.max(0, Number(res.cooldownRemainingSeconds) || 0);
        setCooldownSecondsLeft(cd);
        if (res.throttled) {
          notify?.(res.message || `Đang trong thời gian chờ (${cd}s). Vui lòng thử lại sau.`, 'err');
        } else {
          notify?.(
            res.message ||
              `Đã quét ${res.totalSkus ?? 0} SKU: ${res.winnerCount ?? 0} mã NÊN LÀM, lọc ${res.trapCount ?? 0} bẫy đỏ.`,
            'ok'
          );
        }
      }
    } catch (err) {
      const msg = err?.message || 'Không thể chạy quét thị trường lúc này (giới hạn 4 lần/phút).';
      notify?.(msg, 'err');
      try {
        const latest = await api.getSourcingScanner();
        if (latest) {
          setScanner(latest);
          setCooldownSecondsLeft(Math.max(0, Number(latest.cooldownRemainingSeconds) || 0));
        }
      } catch {
        // Bỏ qua nếu refresh trạng thái nền thất bại
      }
    } finally {
      setRunningScan(false);
    }
  }

  function handleSelectMoverForSim(skuCode) {
    if (!skuCode) return;
    setSkuSearch('');
    setSelectedSkuCode(skuCode);
    if (simSectionRef.current) {
      simSectionRef.current.scrollIntoView({ behavior: 'smooth', block: 'start' });
    }
    executeSimulation({
      wfCode: selectedWorkflowCode,
      sku: skuCode,
      orders: monthlyOrders,
      silent: false
    });
  }

  function handleSelectWorkflowCard(wfCode) {
    setSelectedWorkflowCode(wfCode);
    if (selectedSkuCode) {
      executeSimulation({
        wfCode,
        sku: selectedSkuCode,
        orders: monthlyOrders,
        silent: true
      });
    }
  }

  const topMovers = Array.isArray(scanner?.topMovers) ? scanner.topMovers : [];
  const recentLogs = Array.isArray(scanner?.recentLogs) ? scanner.recentLogs : [];
  const fxInfo = scanner?.liveFx;
  const activeCooldown = cooldownSecondsLeft > 0 || Boolean(scanner?.throttled);

  return (
    <div className="ops-scanner-view" style={{ minWidth: 0, maxWidth: '100%' }}>
      <style>{`
        @keyframes opsScannerSpin {
          from { transform: rotate(0deg); }
          to { transform: rotate(360deg); }
        }
        .ops-spin {
          animation: opsScannerSpin 0.9s linear infinite;
        }
        .scanner-kpi-grid {
          display: grid;
          grid-template-columns: repeat(4, minmax(0, 1fr));
          gap: 12px;
          margin-bottom: 16px;
        }
        .scanner-movers-grid {
          display: grid;
          grid-template-columns: repeat(3, minmax(0, 1fr));
          gap: 12px;
          margin-bottom: 18px;
        }
        .wf-template-grid {
          display: grid;
          grid-template-columns: repeat(4, minmax(0, 1fr));
          gap: 12px;
          margin-bottom: 14px;
        }
        .sim-step-grid {
          display: grid;
          grid-template-columns: repeat(2, minmax(0, 1fr));
          gap: 12px;
        }
        .sim-controls-grid {
          display: grid;
          grid-template-columns: minmax(0, 1.6fr) minmax(0, 1fr) auto;
          gap: 12px;
          align-items: end;
        }
        @media (max-width: 1220px) {
          .scanner-movers-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); }
          .wf-template-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); }
        }
        @media (max-width: 960px) {
          .scanner-kpi-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); }
          .sim-controls-grid { grid-template-columns: 1fr; }
          .sim-step-grid { grid-template-columns: 1fr; }
        }
        @media (max-width: 640px) {
          .scanner-kpi-grid,
          .scanner-movers-grid,
          .wf-template-grid { grid-template-columns: 1fr; }
        }
      `}</style>

      {/* ═══════════════════════════════════════════════════════════════════ */}
      {/* TOP PANEL — TRA CỨU ĐỐI THỦ & GIÁ SÀN LIVE (ĐA NGUỒN)               */}
      {/* ═══════════════════════════════════════════════════════════════════ */}
      <section className="card" aria-label="Tra cứu Đối thủ và Giá sàn Live đa nguồn">
        <div className="card-header" style={{ gap: 12 }}>
          <div style={{ minWidth: 0, flex: '1 1 380px' }}>
            <div className="row" style={{ gap: 7, marginBottom: 4 }}>
              <span className="badge primary">
                <Icon name="globe" size={12} />
                <span>Live Competitor Probe</span>
              </span>
              <span className="badge info">RSS Thị trường + Đối thủ VN + Phí sàn 2026 + 8 Link quét</span>
            </div>
            <h2 className="card-title" style={{ fontSize: 16.5 }}>
              <Icon name="search" size={18} />
              <span>Tra cứu Đối thủ &amp; Giá sàn Live (Đa nguồn)</span>
            </h2>
            <p className="muted" style={{ margin: '3px 0 0' }}>
              Nhập bất kỳ từ khóa sản phẩm &amp; ngành hàng để quét tín hiệu tin tức RSS thực, đối chiếu giá sàn đối thủ VN, khung phí sàn 2026 và mở nhanh 8 sàn TMĐT.
            </p>
          </div>
        </div>

        <form onSubmit={(e) => handleRunProbe(e)} className="filter-bar" style={{ marginBottom: 12 }}>
          <div className="f-item" style={{ flex: 2, minWidth: 240 }}>
            <label htmlFor="probe-query">Từ khóa sản phẩm cần quét đối thủ *</label>
            <input
              id="probe-query"
              type="text"
              placeholder="VD: Đèn treo màn hình, Kệ gác chân công thái học, Máy hút bụi mini..."
              value={probeQuery}
              onChange={(e) => setProbeQuery(e.target.value)}
            />
          </div>
          <div className="f-item" style={{ flex: 1, minWidth: 190 }}>
            <label htmlFor="probe-cat">Ngành hàng tham chiếu</label>
            <select
              id="probe-cat"
              value={probeCategory}
              onChange={(e) => setProbeCategory(e.target.value)}
            >
              {SOURCING_CATEGORIES.map((c) => (
                <option key={c} value={c}>{c}</option>
              ))}
            </select>
          </div>
          <div style={{ display: 'flex', alignItems: 'flex-end' }}>
            <button type="submit" className="btn" disabled={probeLoading} style={{ padding: '8px 16px' }}>
              <span className={probeLoading ? 'ops-spin' : ''} style={{ display: 'inline-flex' }}>
                <Icon name={probeLoading ? 'refresh' : 'zap'} size={15} />
              </span>
              <span>{probeLoading ? 'Đang quét đối thủ...' : 'Quét đối thủ Live'}</span>
            </button>
          </div>
        </form>

        <div className="row" style={{ gap: 6, marginBottom: 14 }}>
          <span className="muted" style={{ fontSize: 11.5 }}>Gợi ý nhanh:</span>
          {['Đèn treo màn hình', 'Giá đỡ laptop nhôm', 'Gác chân công thái học', 'Bơm lốp ô tô mini'].map((kw) => (
            <button
              key={kw}
              type="button"
              className="pill-tab"
              style={{ padding: '3px 9px', fontSize: 11.5 }}
              onClick={() => {
                setProbeQuery(kw);
                handleRunProbe(null, kw, probeCategory);
              }}
            >
              {kw}
            </button>
          ))}
        </div>

        {probeError && (
          <div className="login-info-banner" style={{ marginBottom: 12 }}>
            <Icon name="alertTriangle" size={15} />
            <span>{probeError}</span>
          </div>
        )}

        <div className="angle-grid-2" style={{ marginBottom: 14 }}>
          {/* Live RSS Headlines */}
          <div className="drawer-section" style={{ background: '#ffffff' }}>
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
              <div className="drawer-section-title" style={{ marginBottom: 0 }}>
                Tín hiệu Thị trường &amp; Tin RSS Live ({probeResult.rssSignals.length})
              </div>
              <span className="muted tnum" style={{ fontSize: 11 }}>{fmtDate(probeResult.fetchedAt)}</span>
            </div>
            {probeResult.rssSignals.length === 0 ? (
              <div className="muted" style={{ fontSize: 12.2, lineHeight: 1.5 }}>
                {probeLoading ? (
                  <span className="row" style={{ gap: 7 }}>
                    <span className="ops-spin" style={{ display: 'inline-flex' }}>
                      <Icon name="refresh" size={14} />
                    </span>
                    <span>Đang quét tín hiệu thị trường RSS Live cho từ khóa <strong>"{probeQuery}"</strong>...</span>
                  </span>
                ) : (
                  <>Nhấn <strong>Quét đối thủ Live</strong> để kéo tin tức thị trường RSS trực tiếp theo từ khóa <strong>"{probeQuery}"</strong>.</>
                )}
              </div>
            ) : (
              <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                {probeResult.rssSignals.slice(0, 5).map((sig) => (
                  <div
                    key={sig.id}
                    style={{
                      padding: '8px 10px',
                      borderRadius: 8,
                      border: '1px solid var(--border)',
                      background: 'var(--surface-subtle)'
                    }}
                  >
                    <div className="row" style={{ justifyContent: 'space-between', marginBottom: 3 }}>
                      <span className="badge info" style={{ fontSize: 10 }}>{sig.source}</span>
                      {sig.publishedAt && <span className="muted" style={{ fontSize: 10.5 }}>{fmtDate(sig.publishedAt)}</span>}
                    </div>
                    <div style={{ fontWeight: 700, fontSize: 12.4, lineHeight: 1.35 }}>{sig.title}</div>
                    {sig.url && (
                      <a
                        href={sig.url}
                        target="_blank"
                        rel="noopener noreferrer"
                        style={{ fontSize: 11.5, fontWeight: 700, color: 'var(--brand)', textDecoration: 'none' }}
                      >
                        Đọc chi tiết ↗
                      </a>
                    )}
                  </div>
                ))}
              </div>
            )}
          </div>

          {/* 2026 Fee Baseline */}
          <div className="drawer-section" style={{ background: '#ffffff' }}>
            <div className="drawer-section-title">Khung Phí Sàn &amp; Thuế Tham chiếu 2026</div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
              {probeResult.feeBaseline.map((fb, idx) => (
                <div
                  key={`${fb.platform}-${idx}`}
                  style={{
                    padding: '8px 10px',
                    borderRadius: 8,
                    border: '1px solid var(--border)',
                    background: 'var(--surface-subtle)'
                  }}
                >
                  <div className="row" style={{ justifyContent: 'space-between', marginBottom: 2 }}>
                    <strong style={{ fontSize: 12.5 }}>{fb.platform}</strong>
                    <span className="badge primary" style={{ fontSize: 10.5 }}>{fb.fixedFee}</span>
                  </div>
                  <div style={{ fontSize: 11.8, fontWeight: 600, color: 'var(--text-secondary)' }}>{fb.paymentFee}</div>
                  {fb.extraNote && <div className="muted" style={{ fontSize: 11.2, marginTop: 2 }}>{fb.extraNote}</div>}
                </div>
              ))}
            </div>
          </div>
        </div>

        {/* Named VN Competitor Cards (zero-overflow matching SkuAnalysis360Drawer) */}
        <div style={{ marginBottom: 14, minWidth: 0 }}>
          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
            <strong style={{ fontSize: 13.5 }}>Bảng Đối thủ Định danh &amp; Khoảng Giá sàn VN</strong>
            <span className="muted" style={{ fontSize: 11.5 }}>{probeResult.competitors.length} điểm đối chiếu</span>
          </div>
          {probeResult.competitors.length === 0 ? (
            <div
              className="center muted"
              style={{
                padding: 16,
                border: '1px solid var(--border)',
                borderRadius: 10,
                background: 'var(--surface-subtle)'
              }}
            >
              {probeLoading
                ? 'Đang tải danh sách đối thủ định danh...'
                : <>Chưa có đối thủ khớp từ khóa. Nhấn <strong>Quét đối thủ Live</strong> hoặc kiểm tra 8 liên kết sàn bên dưới.</>}
            </div>
          ) : (
            <div style={{ display: 'flex', flexDirection: 'column', gap: 10, minWidth: 0 }}>
              {probeResult.competitors.map((c) => (
                <div
                  key={c.id}
                  style={{
                    border: '1px solid var(--border)',
                    borderRadius: 10,
                    padding: '12px 14px',
                    background: 'var(--surface-subtle)',
                    display: 'flex',
                    flexDirection: 'column',
                    gap: 8,
                    minWidth: 0,
                    overflowWrap: 'anywhere'
                  }}
                >
                  <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 10, flexWrap: 'wrap', minWidth: 0 }}>
                    <div style={{ minWidth: 0, flex: '1 1 220px', overflowWrap: 'anywhere' }}>
                      <div className="row" style={{ gap: 7, flexWrap: 'wrap', marginBottom: 3 }}>
                        <strong style={{ fontSize: 13.5, color: 'var(--text)' }}>{c.shopName}</strong>
                        <span className="badge info" style={{ fontSize: 10.5 }}>{c.platform}</span>
                      </div>
                      <div className="muted" style={{ fontSize: 11.8 }}>
                        Quy cách: <strong style={{ color: 'var(--text-secondary)' }}>{c.packSpec}</strong>
                        {c.monthlySales ? ` · ${c.monthlySales}` : ''}
                        {c.rating ? ` · ${c.rating}` : ''}
                      </div>
                    </div>
                    <div style={{ textAlign: 'right', minWidth: 0, maxWidth: '100%' }}>
                      <div className="kv-label">Khoảng giá thực tế</div>
                      <div
                        className="mono tnum"
                        style={{
                          fontWeight: 800,
                          fontSize: 13.5,
                          color: 'var(--brand)',
                          overflowWrap: 'anywhere',
                          whiteSpace: 'normal'
                        }}
                      >
                        {c.priceRangeLabel || (c.priceVnd > 0 ? fmtMoney(c.priceVnd) : '—')}
                      </div>
                    </div>
                  </div>
                  <div
                    style={{
                      background: '#ecfdf5',
                      border: '1px solid #a7f3d0',
                      borderRadius: 8,
                      padding: '8px 10px',
                      fontSize: 12,
                      lineHeight: 1.45,
                      color: '#064e3b',
                      overflowWrap: 'anywhere'
                    }}
                  >
                    <strong style={{ color: '#065f46' }}>Điểm yếu đối thủ &amp; Khe hở ta đánh vào:</strong> {c.weaknessGap}
                  </div>
                </div>
              ))}
            </div>
          )}
        </div>

        {/* 8 Direct Platform Deep-Search Links */}
        <div style={{ minWidth: 0 }}>
          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
            <strong style={{ fontSize: 13.2 }}>8 Liên kết Mở nhanh Tìm kiếm Trực tiếp Đa sàn</strong>
            <span className="muted" style={{ fontSize: 11.5 }}>Từ khóa: {probeQuery || '—'}</span>
          </div>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(150px, 1fr))', gap: 8 }}>
            {probeResult.liveSearchLinks.map((lnk) => (
              <a
                key={lnk.key}
                href={lnk.url}
                target="_blank"
                rel="noopener noreferrer"
                className="btn ghost sm"
                style={{
                  justifyContent: 'space-between',
                  padding: '8px 11px',
                  minWidth: 0,
                  whiteSpace: 'normal',
                  flexWrap: 'wrap',
                  gap: 6,
                  overflowWrap: 'anywhere'
                }}
              >
                <span style={{ fontWeight: 700, minWidth: 0, overflowWrap: 'anywhere' }}>{lnk.label}</span>
                <span className="row" style={{ gap: 4, flexShrink: 0 }}>
                  <span className="badge secondary" style={{ fontSize: 10, padding: '1px 6px' }}>{lnk.badge}</span>
                  <Icon name="externalLink" size={12} />
                </span>
              </a>
            ))}
          </div>
        </div>
      </section>

      {/* ═══════════════════════════════════════════════════════════════════ */}
      {/* SECTION A — PUBLIC MARKET SCANNER JOB PANEL                         */}
      {/* ═══════════════════════════════════════════════════════════════════ */}
      <section className="card" aria-label="Job Quét Thị Trường Công Khai">
        <div className="card-header" style={{ gap: 12 }}>
          <div style={{ minWidth: 0, flex: '1 1 360px' }}>
            <div className="row" style={{ gap: 8, marginBottom: 4 }}>
              <span className="badge primary">
                <Icon name="zap" size={12} />
                <span>Công khai • Không cần đăng nhập</span>
              </span>
              <span className="badge info">
                <Icon name="clock" size={12} />
                <span>{scanner?.scheduleLabel || 'Mỗi 6 giờ + Quét theo yêu cầu'}</span>
              </span>
              {fxInfo && (
                <span className="fx-live-pill" title={`Nguồn tỷ giá: ${fxInfo.source || fxInfo.provider || 'open.er-api.com'}`}>
                  <span className="dot-live" />
                  <span className="tnum">
                    Live FX: 1¥ = {formatRate(fxInfo.cnyToVnd || cnyRate)}
                    {fxInfo.isLive ? ' (Trực tiếp)' : ' (Tham chiếu)'}
                  </span>
                </span>
              )}
            </div>
            <h2 className="card-title" style={{ fontSize: 16.5 }}>
              <Icon name="globe" size={18} />
              <span>{scanner?.jobName || 'Job Quét Thị Trường 1688 & TikTok Shop'}</span>
            </h2>
            <p className="muted" style={{ margin: '3px 0 0' }}>
              Tự động rà soát toàn bộ danh mục SKU theo tỷ giá CNY/VND thực, tách nhóm cơ hội biên cao, vốn test rẻ và lọc mã bẫy đỏ cạnh tranh giá.
            </p>
          </div>

          <div className="row" style={{ gap: 8, flexShrink: 0 }}>
            {activeCooldown && (
              <span className="badge warning tnum" role="status">
                <Icon name="clock" size={12} />
                <span>
                  {cooldownSecondsLeft > 0
                    ? `Chờ cooldown: ${cooldownSecondsLeft}s`
                    : 'Đang giới hạn nhịp quét (4 lần/phút)'}
                </span>
              </span>
            )}

            <button
              type="button"
              className="btn"
              onClick={handleRunScanner}
              disabled={runningScan}
              style={{ padding: '9px 16px', fontSize: 13 }}
            >
              <span className={runningScan ? 'ops-spin' : ''} style={{ display: 'inline-flex' }}>
                <Icon name={runningScan ? 'refresh' : 'play'} size={15} />
              </span>
              <span>{runningScan ? 'Đang quét thị trường...' : 'Quét thị trường ngay'}</span>
            </button>
          </div>
        </div>

        {(scanner?.warmingUp || (!scanner && warmupAttempt > 0)) && (
          <div
            role="status"
            style={{
              display: 'flex',
              alignItems: 'center',
              justifyContent: 'space-between',
              gap: 10,
              padding: '9px 12px',
              marginBottom: 14,
              borderRadius: 9,
              background: 'var(--info-bg)',
              border: '1px solid var(--info-border)',
              color: 'var(--info)',
              fontSize: 12.5,
              fontWeight: 600
            }}
          >
            <span className="row" style={{ gap: 7 }}>
              <span className="ops-spin" style={{ display: 'inline-flex' }}>
                <Icon name="refresh" size={15} />
              </span>
              <span>
                {scanner?.message || 'Hệ thống đang khởi tạo dữ liệu quét thị trường, tự động đồng bộ lại mỗi 2,5 giây'}
                {warmupAttempt > 0 ? ` (lần thử ${warmupAttempt}/${MAX_WARMUP_RETRIES})` : ''}...
              </span>
            </span>
          </div>
        )}

        {/* 4 KPI Cards */}
        <div className="scanner-kpi-grid">
          <KpiCard
            label="Tổng SKU quét"
            value={scannerLoading && !scanner ? '...' : String(scanner?.totalSkus ?? offers.length ?? 0)}
            sub="Rà soát toàn danh mục nguồn hàng"
            iconName="package"
            tone="brand"
          />
          <KpiCard
            label="Mã NÊN LÀM"
            value={scannerLoading && !scanner ? '...' : String(scanner?.winnerCount ?? 0)}
            sub="Đạt ngưỡng biên lãi & hệ số giá"
            iconName="checkCircle"
            tone="ok"
          />
          <KpiCard
            label="Biên lãi TB mã thắng"
            value={
              scannerLoading && !scanner
                ? '...'
                : `${Number(scanner?.avgWinnerMarginPct ?? 0).toFixed(1)}%`
            }
            sub="Sau phí sàn, ads & hoàn đơn"
            iconName="trendingUp"
            tone="info"
          />
          <KpiCard
            label="Mã bẫy đỏ đã lọc"
            value={scannerLoading && !scanner ? '...' : String(scanner?.trapCount ?? 0)}
            sub="Cảnh báo biên mỏng / phá giá"
            iconName="alertTriangle"
            tone="warn"
          />
        </div>

        {/* Top Movers Grid */}
        <div style={{ marginBottom: 18 }}>
          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
            <div>
              <strong style={{ fontSize: 14, color: 'var(--text)' }}>
                Cơ hội nổi bật & Cảnh báo từ lần quét gần nhất
              </strong>
              <span className="muted" style={{ marginLeft: 8 }}>
                ({topMovers.length} điểm nhấn thị trường)
              </span>
            </div>
            {(fxInfo?.fetchedAtUtc || fxInfo?.updatedAtUtc) && (
              <span className="muted tnum" style={{ fontSize: 11.5 }}>
                Cập nhật FX: {fmtDate(fxInfo.fetchedAtUtc || fxInfo.updatedAtUtc)}
              </span>
            )}
          </div>

          {scannerLoading && topMovers.length === 0 ? (
            <div className="muted" style={{ padding: '18px 0' }}>
              Đang tải dữ liệu quét thị trường...
            </div>
          ) : topMovers.length === 0 ? (
            <div
              style={{
                padding: '16px',
                borderRadius: 10,
                border: '1px dashed var(--border-strong)',
                background: 'var(--surface-subtle)',
                color: 'var(--text-muted)',
                fontSize: 12.5
              }}
            >
              Chưa có dữ liệu Top Movers. Nhấn <strong>Quét thị trường ngay</strong> để tổng hợp các mã nổi bật.
            </div>
          ) : (
            <div className="scanner-movers-grid">
              {topMovers.map((m) => {
                const tone = getTagTone(m.tag);
                const isTrap = m.verdict === 'LOẠI' || String(m.tag || '').toLowerCase().includes('bẫy đỏ');
                return (
                  <div
                    key={`${m.skuCode}-${m.tag || 'mover'}`}
                    style={{
                      border: `1px solid ${tone.border}`,
                      background: tone.bg,
                      borderRadius: 12,
                      padding: '13px 14px',
                      display: 'flex',
                      flexDirection: 'column',
                      justifyContent: 'space-between',
                      gap: 10,
                      minWidth: 0
                    }}
                  >
                    <div>
                      <div className="row" style={{ justifyContent: 'space-between', gap: 6, marginBottom: 6 }}>
                        <span className={`badge ${tone.badge}`}>
                          <Icon name={isTrap ? 'alertTriangle' : 'award'} size={11} />
                          <span>{m.tag || 'Cơ hội nổi bật'}</span>
                        </span>
                        <span className={`badge ${getVerdictBadgeClass(m.verdict)}`}>
                          {m.verdict || 'THEO DÕI'}
                        </span>
                      </div>

                      <div className="row" style={{ gap: 6, marginBottom: 3 }}>
                        <span className="mono" style={{ fontSize: 11.5, fontWeight: 700, color: 'var(--brand)' }}>
                          {m.skuCode}
                        </span>
                        <span className="muted" style={{ fontSize: 11 }}>
                          • {m.sourcePlatform || '1688'}
                        </span>
                      </div>

                      <div
                        style={{
                          fontWeight: 700,
                          fontSize: 13.5,
                          color: 'var(--text)',
                          lineHeight: 1.35,
                          marginBottom: 4
                        }}
                      >
                        {m.productName}
                      </div>

                      <div className="muted" style={{ fontSize: 11.5 }}>
                        Ngành: {m.category || 'Tổng hợp'}
                      </div>
                    </div>

                    <div
                      style={{
                        display: 'grid',
                        gridTemplateColumns: 'repeat(2, minmax(0, 1fr))',
                        gap: 8,
                        padding: '9px 10px',
                        borderRadius: 8,
                        background: '#ffffff',
                        border: '1px solid var(--border)'
                      }}
                    >
                      <div>
                        <div className="kv-label">Landed Cost</div>
                        <div className="tnum" style={{ fontWeight: 700, fontSize: 12.5 }}>
                          {fmtMoney(m.activeLandedCostVnd)}
                        </div>
                      </div>
                      <div>
                        <div className="kv-label">Giá bán mục tiêu</div>
                        <div className="tnum" style={{ fontWeight: 700, fontSize: 12.5 }}>
                          {fmtMoney(m.targetSalePriceVnd)}
                        </div>
                      </div>
                      <div>
                        <div className="kv-label">Lãi ròng / đơn</div>
                        <div
                          className="tnum"
                          style={{
                            fontWeight: 700,
                            fontSize: 12.5,
                            color: Number(m.netProfitVnd || 0) >= 0 ? 'var(--ok)' : 'var(--err)'
                          }}
                        >
                          {fmtMoney(m.netProfitVnd)}
                        </div>
                      </div>
                      <div>
                        <div className="kv-label">Biên lãi / Hệ số</div>
                        <div className="tnum" style={{ fontWeight: 700, fontSize: 12.5 }}>
                          {Number(m.netMarginPct || 0).toFixed(1)}% •{' '}
                          <span style={{ color: 'var(--brand)' }}>
                            {Number(m.priceMultiple || 0).toFixed(2)}x
                          </span>
                        </div>
                      </div>
                    </div>

                    <div className="row" style={{ gap: 7 }}>
                      <button
                        type="button"
                        className="btn sm"
                        style={{ flex: 1 }}
                        onClick={() => handleSelectMoverForSim(m.skuCode)}
                      >
                        <Icon name="sliders" size={13} />
                        <span>Mô phỏng Workflow</span>
                      </button>
                      <button
                        type="button"
                        className="btn ghost sm"
                        onClick={() => onOpenVideoStudio?.(m.skuCode)}
                        title="Mở Studio Kịch bản & Render Video cho SKU này"
                      >
                        <Icon name="play" size={13} />
                        <span>Làm Video</span>
                      </button>
                    </div>
                  </div>
                );
              })}
            </div>
          )}
        </div>

        {/* Recent Logs Compact Table */}
        <div>
          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
            <strong className="row" style={{ fontSize: 13.5, gap: 6 }}>
              <Icon name="history" size={15} />
              <span>Lịch sử chạy Job Quét</span>
            </strong>
            <span className="muted tnum" style={{ fontSize: 11.5 }}>
              Hiển thị {recentLogs.length} lần chạy gần nhất
            </span>
          </div>

          <div className="table-wrap">
            <table className="data-table">
              <thead>
                <tr>
                  <th>Thời điểm</th>
                  <th>Nguồn chạy</th>
                  <th className="right">Tỷ giá CNY</th>
                  <th>Số SKU / Thắng / Bẫy</th>
                  <th>SKU nổi bật</th>
                  <th className="right">Thời gian chạy</th>
                  <th>Trạng thái</th>
                </tr>
              </thead>
              <tbody>
                {recentLogs.length === 0 ? (
                  <tr>
                    <td colSpan={7} className="center muted" style={{ padding: 18 }}>
                      {scannerLoading ? 'Đang tải nhật ký quét...' : 'Chưa có lịch sử chạy Job Quét.'}
                    </td>
                  </tr>
                ) : (
                  recentLogs.map((log, idx) => {
                    const statusText = String(log.status || 'Hoàn tất');
                    const highlightText =
                      Array.isArray(log.highlights) && log.highlights.length > 0
                        ? log.highlights.map((h) => h?.skuCode || h?.productName).filter(Boolean).join(', ')
                        : '';
                    const summaryText = log.topOpportunitySummary || highlightText || '—';
                    const isOk =
                      statusText.toLowerCase().includes('thành công') ||
                      statusText.toLowerCase().includes('ok') ||
                      statusText.toLowerCase().includes('hoàn tất') ||
                      statusText.toLowerCase().includes('success');
                    return (
                      <tr key={log.id ?? `${log.scannedAtUtc}-${idx}`}>
                        <td className="tnum" style={{ whiteSpace: 'nowrap' }}>
                          {fmtDate(log.scannedAtUtc)}
                        </td>
                        <td>
                          <span className="badge secondary">{log.triggerSource || 'Lịch 6h'}</span>
                        </td>
                        <td className="right mono">{formatRate(log.cnyRateUsed)}</td>
                        <td className="tnum">
                          <strong>{log.totalSkusScanned ?? 0}</strong>
                          {' / '}
                          <span style={{ color: 'var(--ok)', fontWeight: 700 }}>
                            {log.winnerCount ?? 0}
                          </span>
                          {' / '}
                          <span style={{ color: 'var(--err)', fontWeight: 700 }}>
                            {log.trapCount ?? 0}
                          </span>
                          {log.avgWinnerMarginPct !== undefined && log.avgWinnerMarginPct !== null && (
                            <span className="muted" style={{ marginLeft: 6, fontSize: 11 }}>
                              (TB {Number(log.avgWinnerMarginPct).toFixed(1)}%)
                            </span>
                          )}
                        </td>
                        <td style={{ maxWidth: 340 }}>
                          <div className="row" style={{ gap: 6 }}>
                            {log.topOpportunitySku && (
                              <span className="mono badge primary" style={{ fontSize: 10.8 }}>
                                {log.topOpportunitySku}
                              </span>
                            )}
                            <span style={{ fontSize: 12, color: 'var(--text-secondary)' }}>
                              {summaryText}
                            </span>
                          </div>
                        </td>
                        <td className="right mono">{Number(log.durationMs ?? 0).toLocaleString('vi-VN')} ms</td>
                        <td>
                          <span className={`badge ${isOk ? 'success' : 'warning'}`}>{statusText}</span>
                        </td>
                      </tr>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>
        </div>
      </section>

      {/* ═══════════════════════════════════════════════════════════════════ */}
      {/* SECTION B — INTERACTIVE 4-WORKFLOW SKU SIMULATOR                    */}
      {/* ═══════════════════════════════════════════════════════════════════ */}
      <section
        id="sourcing-workflow-sim-section"
        ref={simSectionRef}
        className="card"
        aria-label="Mô phỏng 4 Workflow Vận hành SKU"
      >
        <div className="card-header">
          <div>
            <div className="row" style={{ gap: 7, marginBottom: 4 }}>
              <span className="badge primary">
                <Icon name="gitBranch" size={12} />
                <span>4 Quy trình thực thi chuẩn</span>
              </span>
              <span className="badge secondary tnum">
                {MODE_LABELS[mode] || mode} • {CHANNEL_LABELS[channel] || channel} • Hoàn {returnRatePct}% • 1¥ = {formatRate(cnyRate)}
              </span>
            </div>
            <h2 className="card-title" style={{ fontSize: 16.5 }}>
              <Icon name="layers" size={18} />
              <span>Bộ Mô Phỏng 4 Workflow Cho Từng SKU (117 Mã Nguồn Hàng)</span>
            </h2>
            <p className="muted" style={{ margin: '3px 0 0' }}>
              Chọn mẫu Workflow và bất kỳ SKU nào để tính tự động vốn test mẫu, doanh thu, lãi ròng tháng, điểm hòa vốn và KPI từng bước.
            </p>
          </div>
        </div>

        {/* 4 Clickable Workflow Template Cards */}
        {workflowsLoading && workflows.length === 0 ? (
          <div className="muted" style={{ padding: '12px 0' }}>
            Đang tải 4 mẫu Workflow vận hành SKU...
          </div>
        ) : (
          <div className="wf-template-grid">
            {workflows.map((wf) => {
              const active = wf.code === selectedWorkflowCode;
              const kpis = Array.isArray(wf.keyKpis) ? wf.keyKpis : [];
              return (
                <button
                  key={wf.code}
                  type="button"
                  onClick={() => handleSelectWorkflowCard(wf.code)}
                  style={{
                    textAlign: 'left',
                    fontFamily: 'inherit',
                    cursor: 'pointer',
                    borderRadius: 12,
                    padding: '13px 14px',
                    border: active ? '2px solid var(--brand)' : '1px solid var(--border)',
                    background: active ? 'var(--brand-soft)' : '#ffffff',
                    boxShadow: active ? 'var(--shadow-sm)' : 'var(--shadow-xs)',
                    display: 'flex',
                    flexDirection: 'column',
                    justifyContent: 'space-between',
                    gap: 8,
                    transition: 'all .14s ease',
                    minWidth: 0
                  }}
                >
                  <div>
                    <div className="row" style={{ justifyContent: 'space-between', gap: 6, marginBottom: 6 }}>
                      <span className="mono badge primary" style={{ fontSize: 11 }}>
                        {wf.code}
                      </span>
                      <span className="badge secondary" style={{ fontSize: 10.8 }}>
                        <Icon name="clock" size={11} />
                        <span>{wf.durationLabel}</span>
                      </span>
                    </div>

                    <div style={{ fontWeight: 800, fontSize: 13.5, color: 'var(--text)', lineHeight: 1.35, marginBottom: 4 }}>
                      {wf.name}
                    </div>
                    <div style={{ fontSize: 12, color: 'var(--text-secondary)', lineHeight: 1.4 }}>
                      {wf.targetGoal}
                    </div>
                  </div>

                  <div>
                    <div className="row" style={{ gap: 5, marginBottom: 6 }}>
                      {wf.bestForMode && (
                        <span className="badge info" style={{ fontSize: 10.5 }}>
                          {MODE_LABELS[wf.bestForMode] || wf.bestForMode}
                        </span>
                      )}
                      {wf.bestForChannel && (
                        <span className="badge secondary" style={{ fontSize: 10.5 }}>
                          {CHANNEL_LABELS[wf.bestForChannel] || wf.bestForChannel}
                        </span>
                      )}
                    </div>
                    {kpis.length > 0 && (
                      <div className="row" style={{ gap: 4 }}>
                        {kpis.slice(0, 3).map((kpi) => (
                          <span
                            key={kpi}
                            style={{
                              fontSize: 10.5,
                              fontWeight: 600,
                              padding: '2px 7px',
                              borderRadius: 6,
                              background: active ? '#ffffff' : '#f1f5f9',
                              border: '1px solid var(--border)',
                              color: 'var(--text-secondary)'
                            }}
                          >
                            {kpi}
                          </span>
                        ))}
                      </div>
                    )}
                  </div>
                </button>
              );
            })}
          </div>
        )}

        {/* Simulator Controls Bar */}
        <div className="filter-bar" style={{ marginBottom: 16 }}>
          <div className="sim-controls-grid" style={{ width: '100%' }}>
            {/* Searchable SKU Selector */}
            <div style={{ display: 'flex', flexDirection: 'column', gap: 6, minWidth: 0 }}>
              <div className="row" style={{ justifyContent: 'space-between' }}>
                <label htmlFor="wf-sku-search" style={{ marginBottom: 0 }}>
                  Chọn SKU mô phỏng ({filteredSkus.length}/{skuSourceList.length} mã khả dụng)
                </label>
                {selectedSkuDetail && (
                  <span className={`badge ${getVerdictBadgeClass(selectedSkuDetail.verdict)}`} style={{ fontSize: 10.5 }}>
                    {selectedSkuDetail.verdict} • Biên {Number(selectedSkuDetail.netMarginPct || 0).toFixed(1)}%
                  </span>
                )}
              </div>

              <div className="sim-sku-filter-row">
                <div className="input-icon-wrap">
                  <span className="input-icon-left">
                    <Icon name="search" size={14} />
                  </span>
                  <input
                    id="wf-sku-search"
                    type="text"
                    value={skuSearch}
                    onChange={(e) => setSkuSearch(e.target.value)}
                    placeholder="Lọc mã SKU, tên SP, ngành..."
                    style={{ paddingLeft: 30 }}
                  />
                </div>

                <select
                  aria-label="Danh sách SKU theo ngành hàng"
                  value={selectedSkuCode}
                  onChange={(e) => setSelectedSkuCode(e.target.value)}
                >
                  {filteredSkus.length === 0 ? (
                    <option value="">Không có SKU khớp từ khóa lọc</option>
                  ) : (
                    groupedSkus.map(([cat, list]) => (
                      <optgroup key={cat} label={`${cat} (${list.length})`}>
                        {list.map((item) => (
                          <option key={item.skuCode} value={item.skuCode}>
                            {item.skuCode} — {item.productName} ({item.verdict || 'N/A'} • {Number(item.netMarginPct || 0).toFixed(1)}%)
                          </option>
                        ))}
                      </optgroup>
                    ))
                  )}
                </select>
              </div>
            </div>

            {/* Monthly Orders Input + Quick Presets */}
            <div style={{ display: 'flex', flexDirection: 'column', gap: 6, minWidth: 0 }}>
              <label htmlFor="wf-monthly-orders" style={{ marginBottom: 0 }}>
                Sản lượng mục tiêu / tháng (đơn)
              </label>
              <div className="row" style={{ gap: 6, flexWrap: 'nowrap' }}>
                <input
                  id="wf-monthly-orders"
                  type="number"
                  min={1}
                  max={100000}
                  step={10}
                  value={monthlyOrders}
                  onChange={(e) => setMonthlyOrders(e.target.value)}
                  style={{ width: 108, flexShrink: 0 }}
                />
                <div className="row" style={{ gap: 4, flexWrap: 'wrap' }}>
                  {ORDER_PRESETS.map((preset) => {
                    const active = Number(monthlyOrders) === preset;
                    return (
                      <button
                        key={preset}
                        type="button"
                        className={`pill-tab tnum ${active ? 'active' : ''}`}
                        style={{ padding: '4px 8px', fontSize: 11.5 }}
                        onClick={() => setMonthlyOrders(preset)}
                      >
                        {preset}
                      </button>
                    );
                  })}
                </div>
              </div>
            </div>

            {/* Primary Simulate Button */}
            <div style={{ display: 'flex', alignItems: 'flex-end' }}>
              <button
                type="button"
                className="btn"
                onClick={() =>
                  executeSimulation({
                    wfCode: selectedWorkflowCode,
                    sku: selectedSkuCode,
                    orders: monthlyOrders,
                    silent: false
                  })
                }
                disabled={simulating || !selectedWorkflowCode || !selectedSkuCode}
                style={{ width: '100%', padding: '8.5px 16px' }}
              >
                <span className={simulating ? 'ops-spin' : ''} style={{ display: 'inline-flex' }}>
                  <Icon name={simulating ? 'refresh' : 'calculator'} size={15} />
                </span>
                <span>{simulating ? 'Đang tính toán...' : 'Chạy mô phỏng quy trình'}</span>
              </button>
            </div>
          </div>
        </div>

        {/* Simulation Error Alert */}
        {simError && (
          <div className="login-error-alert" style={{ marginBottom: 14 }} role="alert">
            <Icon name="alertTriangle" size={16} />
            <span>{simError}</span>
          </div>
        )}

        {/* Simulation Result Panel */}
        {!simResult && simulating ? (
          <div className="muted" style={{ padding: '20px 0' }}>
            Đang mô phỏng quy trình vận hành và Unit Economics cho SKU...
          </div>
        ) : simResult ? (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
            {/* Verdict Banner */}
            <div
              style={{
                borderRadius: 12,
                padding: '13px 16px',
                border:
                  simResult.verdict === 'NÊN LÀM'
                    ? '1px solid var(--ok-border)'
                    : simResult.verdict === 'COMBO / GOM LÔ'
                    ? '1px solid var(--warn-border)'
                    : '1px solid var(--err-border)',
                background:
                  simResult.verdict === 'NÊN LÀM'
                    ? 'var(--ok-bg)'
                    : simResult.verdict === 'COMBO / GOM LÔ'
                    ? 'var(--warn-bg)'
                    : 'var(--err-bg)',
                display: 'flex',
                flexWrap: 'wrap',
                alignItems: 'center',
                justifyContent: 'space-between',
                gap: 12
              }}
            >
              <div style={{ minWidth: 0, flex: '1 1 420px' }}>
                <div className="row" style={{ gap: 7, marginBottom: 4 }}>
                  <span className={`badge ${getVerdictBadgeClass(simResult.verdict)}`}>
                    <Icon
                      name={simResult.verdict === 'NÊN LÀM' ? 'checkCircle' : 'alertTriangle'}
                      size={12}
                    />
                    <span>Kết luận: {simResult.verdict}</span>
                  </span>
                  <span className="mono badge primary">{simResult.workflowCode}</span>
                  <span className="mono badge secondary">{simResult.skuCode}</span>
                  <span className="muted" style={{ fontSize: 12 }}>
                    • {simResult.category} • {Number(simResult.monthlyOrders || monthlyOrders).toLocaleString('vi-VN')} đơn/tháng
                  </span>
                </div>
                <div style={{ fontWeight: 800, fontSize: 14.5, color: 'var(--text)', marginBottom: 2 }}>
                  {simResult.workflowName} — {simResult.productName}
                </div>
                <div style={{ fontSize: 12.8, color: 'var(--text-secondary)', fontWeight: 500 }}>
                  {simResult.recommendedAction}
                </div>
              </div>

              <button
                type="button"
                className="btn"
                onClick={() => onOpenVideoStudio?.(simResult.skuCode)}
                style={{ flexShrink: 0 }}
              >
                <Icon name="send" size={14} />
                <span>Chuyển SKU này sang Studio Kịch bản & Render Video</span>
              </button>
            </div>

            {/* 4 Result KPIs */}
            <div className="scanner-kpi-grid" style={{ marginBottom: 2 }}>
              <KpiCard
                label="Vốn test mẫu ước tính"
                value={fmtMoney(simResult.estimatedSampleBudgetVnd)}
                sub="Chi phí nhập mẫu & test ban đầu"
                iconName="wallet"
                tone="info"
              />
              <KpiCard
                label="Doanh thu / tháng"
                value={fmtMoney(simResult.monthlyRevenueVnd)}
                sub={`Tại mức ${Number(simResult.monthlyOrders || 0).toLocaleString('vi-VN')} đơn/tháng`}
                iconName="barChart"
                tone="brand"
              />
              <KpiCard
                label="Lãi ròng / tháng"
                value={fmtMoney(simResult.monthlyNetProfitVnd)}
                sub="Sau giá vốn, vận chuyển, sàn & hoàn"
                iconName="trendingUp"
                tone={Number(simResult.monthlyNetProfitVnd || 0) >= 0 ? 'ok' : 'warn'}
              />
              <KpiCard
                label="Điểm hòa vốn đơn"
                value={`${Number(simResult.breakEvenOrders ?? 0).toLocaleString('vi-VN')} đơn`}
                sub="Số đơn tối thiểu để thu hồi vốn test"
                iconName="target"
                tone="warn"
              />
            </div>

            {/* Visual Step-by-Step Execution Timeline */}
            <div>
              <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
                <strong className="row" style={{ fontSize: 13.8, gap: 6 }}>
                  <Icon name="listChecks" size={16} />
                  <span>Lộ trình thực thi từng bước ({Array.isArray(simResult.steps) ? simResult.steps.length : 0} bước)</span>
                </strong>
                <span className="muted" style={{ fontSize: 12 }}>
                  Số liệu từng bước tự động tính theo tham số Unit Economics hiện tại
                </span>
              </div>

              <div className="sim-step-grid">
                {(Array.isArray(simResult.steps) ? simResult.steps : []).map((step) => {
                  const statusClass = getStepStatusBadgeClass(step.statusTag);
                  return (
                    <div
                      key={`${step.stepOrder}-${step.title}`}
                      style={{
                        border: '1px solid var(--border)',
                        borderRadius: 12,
                        padding: '13px 14px',
                        background: 'var(--surface-subtle)',
                        display: 'flex',
                        flexDirection: 'column',
                        justifyContent: 'space-between',
                        gap: 9,
                        minWidth: 0
                      }}
                    >
                      <div>
                        <div className="row" style={{ justifyContent: 'space-between', gap: 8, marginBottom: 7 }}>
                          <div className="row" style={{ gap: 7 }}>
                            <span className="wf-step-num tnum">Bước {step.stepOrder}</span>
                            {step.ownerRole && (
                              <span className="badge info" style={{ fontSize: 11 }}>
                                <Icon name="users" size={11} />
                                <span>{step.ownerRole}</span>
                              </span>
                            )}
                          </div>
                          {step.statusTag && (
                            <span className={`badge ${statusClass}`}>{step.statusTag}</span>
                          )}
                        </div>

                        <div style={{ fontWeight: 700, fontSize: 13.5, color: 'var(--text)', marginBottom: 4 }}>
                          {step.title}
                        </div>
                        <div style={{ fontSize: 12.4, color: 'var(--text-secondary)', lineHeight: 1.45 }}>
                          {step.actionSummary}
                        </div>
                      </div>

                      {step.computedMetric && (
                        <div
                          style={{
                            display: 'inline-flex',
                            alignItems: 'center',
                            gap: 6,
                            padding: '6px 10px',
                            borderRadius: 8,
                            background: '#ffffff',
                            border: '1px solid var(--brand-border)',
                            color: 'var(--brand)',
                            fontSize: 12,
                            fontWeight: 700
                          }}
                        >
                          <Icon name="zap" size={13} />
                          <span className="tnum">{step.computedMetric}</span>
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            </div>

            {/* Bottom 1-click CTA */}
            <div
              className="row"
              style={{
                justifyContent: 'space-between',
                paddingTop: 10,
                borderTop: '1px solid var(--border)'
              }}
            >
              <span className="muted" style={{ fontSize: 12 }}>
                Sẵn sàng sản xuất nội dung bán hàng? Đẩy thẳng <strong>{simResult.skuCode}</strong> sang Studio để tạo kịch bản 3 góc quay & render video.
              </span>
              <button
                type="button"
                className="btn"
                onClick={() => onOpenVideoStudio?.(simResult.skuCode)}
              >
                <Icon name="play" size={14} />
                <span>Chuyển SKU này sang Studio Kịch bản & Render Video</span>
                <Icon name="arrowRight" size={14} />
              </button>
            </div>
          </div>
        ) : (
          <div className="muted" style={{ padding: '14px 0' }}>
            Chọn một mẫu Workflow và SKU phía trên, sau đó nhấn <strong>Chạy mô phỏng quy trình</strong> để xem kết quả chi tiết.
          </div>
        )}
      </section>
    </div>
  );
}
