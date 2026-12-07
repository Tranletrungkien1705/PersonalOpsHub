import React, { useEffect, useMemo, useState } from 'react';
import DetailDrawer from '../DetailDrawer';
import Icon from '../Icons';
import { api, fmtDate, fmtMoney } from '../../api/client';
import { safeHttpUrl } from '../../utils/safety';
import {
  build8LiveSearchLinks,
  buildDefaultComplianceOps,
  buildPackSizeWarning,
  computeScenarioEconomics,
  normalizeCompetitorList,
  normalizeProbePayload
} from '../../utils/sourcingProbe';

const TABS = [
  { id: 'competitors', label: 'Đối thủ & Giá sàn', icon: 'globe' },
  { id: 'scenarios', label: '4 Kịch bản & Giả lập', icon: 'sliders' },
  { id: 'bull_bear', label: 'Phản biện Bull / Bear', icon: 'gitBranch' },
  { id: 'compliance', label: 'Pháp lý & Hải quan 2026', icon: 'shieldCheck' },
  { id: 'cost_down', label: 'NCC & Hành động', icon: 'award' }
];

function getVerdictBadgeClass(verdict) {
  if (verdict === 'NÊN LÀM') return 'success';
  if (verdict === 'COMBO / GOM LÔ') return 'warning';
  return 'danger';
}

function getDefaultAdsPct(channel) {
  if (channel === 'ads_landing') return 26;
  if (channel === 'shopee_search') return 12;
  return 18;
}

function getDefaultPlatFeePct(channel) {
  if (channel === 'ads_landing') return 2;
  if (channel === 'shopee_search') return 13.5;
  return 14;
}

function buildFallbackPainPoints(offer) {
  const cat = String(offer?.category || '').toLowerCase();
  if (cat.includes('công nghệ') || cat.includes('smart home') || cat.includes('livestream')) {
    return [
      {
        complaint: 'Đánh giá 1–2★: Dây nguồn lỏng, đèn nhấp nháy hoặc nóng sau 30 phút sử dụng.',
        counterMove: 'Test nguồn 100% trước khi xuất kho, dán tem kiểm tra QC + kèm dây cáp bọc dù chịu tải.',
        impactLabel: 'Giảm 40% đơn hoàn lỗi kỹ thuật'
      },
      {
        complaint: 'Đánh giá 1–2★: Không biết cách lắp/ghép nối, thiếu hướng dẫn tiếng Việt.',
        counterMove: 'In thẻ QR MiniStamp dẫn tới video 30 giây hướng dẫn lắp đặt đặt ngay trên nắp hộp.',
        impactLabel: 'Tăng tỷ lệ đánh giá 5★ > 94%'
      },
      {
        complaint: 'Đánh giá 1–2★: Hộp móp méo khi vận chuyển, khách từ chối nhận hàng COD.',
        counterMove: 'Đóng gói hộp carton 3 lớp + xốp góc bảo vệ, niêm phong tem chống khui hàng.',
        impactLabel: 'Kéo tỷ lệ hoàn COD xuống < 10%'
      }
    ];
  }
  if (cat.includes('mẹ & bé') || cat.includes('chăm sóc') || cat.includes('sức khỏe')) {
    return [
      {
        complaint: 'Đánh giá 1–2★: Có mùi nhựa mới hoặc chi tiết nhựa ba via sắc cạnh.',
        counterMove: 'Yêu cầu xưởng Đầu Trâu kiểm mẫu vật liệu BPA-free/silicone cấp thực phẩm trước khi chốt lô.',
        impactLabel: 'Giữ uy tín Shop Mall / tái mua'
      },
      {
        complaint: 'Đánh giá 1–2★: Giao thiếu phụ kiện nhỏ đi kèm hoặc sai phân loại màu.',
        counterMove: 'Pre-kitting đóng sẵn túi zip từng bộ & cân kiểm trọng lượng trước khi bàn giao ĐVVC.',
        impactLabel: 'Triệt tiêu khiếu nại giao thiếu'
      },
      {
        complaint: 'Đánh giá 1–2★: Thiếu tem nhãn phụ tiếng Việt nên khách nghi hàng trôi nổi.',
        counterMove: 'Dán nhãn phụ NĐ 43/2017 rõ xuất xứ, HDSD và hotline đổi trả 7 ngày.',
        impactLabel: 'Tăng chuyển đổi đơn trả trước'
      }
    ];
  }
  return [
    {
      complaint: 'Đánh giá 1–2★: Sản phẩm thực tế mỏng/nhỏ hơn ảnh quảng cáo đã chỉnh sửa.',
      counterMove: 'Quay video cận cảnh so kích thước với vật dụng quen thuộc (bàn tay/thước) + ghi rõ kích thước cm.',
      impactLabel: 'Giảm hoàn đơn do lệch kỳ vọng'
    },
    {
      complaint: 'Đánh giá 1–2★: Giá 1 chiếc rẻ nhưng phí ship cao, mua 1 món không đủ công năng.',
      counterMove: `Đóng gói ${offer?.comboIdea || 'Combo 2-3 món cùng tông'} để tăng AOV > 220k và miễn phí vận chuyển.`,
      impactLabel: 'Thoát cuộc đua phá giá 1 chiếc'
    },
    {
      complaint: 'Đánh giá 1–2★: Shop xử lý bảo hành/đổi trả chậm khi hàng gặp lỗi vận chuyển.',
      counterMove: 'Cam kết đổi mới trong 48h không cần gửi hàng lỗi về với lỗi dưới 50k để giữ điểm Shop.',
      impactLabel: 'Giữ tỷ lệ phản hồi & 4.9★'
    }
  ];
}

export default function SkuAnalysis360Drawer({
  offer,
  open,
  onClose,
  cnyRate = 3550,
  mode = 'retail',
  channel = 'tiktok_affiliate',
  returnRatePct = 15,
  isAdmin = false,
  promotingId = null,
  onRequireLogin,
  onEdit,
  onDelete,
  onPromoteToSku,
  onJumpVideo,
  onJumpLedger,
  onJumpPlaybooks,
  notify
}) {
  const [activeTab, setActiveTab] = useState('competitors');

  // Live Competitor Probe state inside Tab 1
  const [probeLoading, setProbeLoading] = useState(false);
  const [probeData, setProbeData] = useState(null);
  const [probeError, setProbeError] = useState('');

  // What-If sliders inside Tab 2
  const [comboQty, setComboQty] = useState(2);
  const [comboSalePrice, setComboSalePrice] = useState(399000);
  const [simAdsPct, setSimAdsPct] = useState(getDefaultAdsPct(channel));
  const [simReturnPct, setSimReturnPct] = useState(returnRatePct);
  const [exportingPdf, setExportingPdf] = useState(false);

  useEffect(() => {
    if (!offer) return;
    setActiveTab('competitors');
    setProbeData(null);
    setProbeError('');
    const basePrice = Number(offer.targetSalePriceVnd || offer.marketPriceTikTokVn || 249000);
    setComboQty(2);
    setComboSalePrice(Math.max(50000, Math.round((basePrice * 1.85) / 1000) * 1000));
    setSimAdsPct(getDefaultAdsPct(channel));
    setSimReturnPct(Number(returnRatePct ?? 15));
  }, [offer?.id, offer?.skuCode, channel, returnRatePct]);

  const multiAngle = offer?.multiAngle || {};

  const packSizeWarning = useMemo(() => (offer ? buildPackSizeWarning(offer) : ''), [offer]);

  // 6-platform grid (5 from backend + 1 Lazada/B2B if backend sent 5)
  const sixPlatforms = useMemo(() => {
    if (!offer) return [];
    const base = Array.isArray(offer.platformBenchmarks) ? [...offer.platformBenchmarks] : [];
    if (base.length === 5) {
      const tiktokPrice = Number(offer.marketPriceTikTokVn || offer.targetSalePriceVnd || 0);
      base.push({
        platformName: 'Lazada VN (LazMall / Sỉ B2B)',
        roleLabel: 'Kênh dự phòng & Đấu thầu giá sỉ',
        estimatedPriceVnd: Math.round(tiktokPrice * 1.03),
        leadTimeLabel: 'Giao 2–4 ngày toàn quốc',
        trustLevel: 'Hoàn đơn thấp hơn 3–5%',
        note: 'Phù hợp đẩy đơn Combo > 250k và tệp khách tìm kiếm có chủ đích ít bùng COD.'
      });
    }
    return base.slice(0, 6);
  }, [offer]);

  // Named VN competitors table (from multiAngle.competitors or live probe or benchmark fallback)
  const competitorRows = useMemo(() => {
    if (!offer) return [];
    if (Array.isArray(probeData?.competitors) && probeData.competitors.length > 0) {
      return probeData.competitors;
    }
    if (Array.isArray(multiAngle?.competitors) && multiAngle.competitors.length > 0) {
      return normalizeCompetitorList(multiAngle.competitors);
    }
    const mkt = Number(offer.marketPriceTikTokVn || offer.targetSalePriceVnd || 250000);
    return [
      {
        id: 'ref-shopee-top',
        shopName: `Top Search Shopee (${offer.category})`,
        platform: 'Shopee VN',
        packSpec: 'Lẻ 1 đơn vị',
        priceVnd: Math.round(mkt * 0.92),
        monthlySales: '~800–1.500/tháng',
        rating: '4.8★ (1.2k đánh giá)',
        weaknessGap: 'Phí sàn 2026 + PiShip ăn mòn biên lãi nếu không bán kèm combo.'
      },
      {
        id: 'ref-tiktok-koc',
        shopName: 'Shop Mall / KOC Viral TikTok',
        platform: 'TikTok Shop VN',
        packSpec: 'Bản tiêu chuẩn',
        priceVnd: Math.round(mkt),
        monthlySales: '~1.200+/tháng',
        rating: '4.7★',
        weaknessGap: offer.weaknesses?.[0] || 'Chưa có bảo hành đổi mới 48h & video QR hướng dẫn.'
      },
      {
        id: 'ref-lazada-combo',
        shopName: 'Gian hàng LazMall / Combo Set',
        platform: 'Lazada VN',
        packSpec: 'Combo 2 món / Set quà',
        priceVnd: Math.round(mkt * 1.65),
        monthlySales: '~300–600/tháng',
        rating: '4.9★',
        weaknessGap: 'Giá cao nhưng giao chậm hơn kho HN/HCM; dễ chiếm thị phần nếu giao <24h.'
      }
    ];
  }, [offer, multiAngle, probeData]);

  // 8 Direct search links
  const eightSearchLinks = useMemo(() => {
    if (!offer) return [];
    const raw = probeData?.liveSearchLinks || multiAngle?.liveSearchLinks;
    return build8LiveSearchLinks(offer.productName, offer.searchKeywordCn, raw);
  }, [offer, multiAngle, probeData]);

  // Tab 2: 4 Scenarios + What-If simulation
  const scenarioCards = useMemo(() => {
    if (!offer) return [];
    const retailLanded = Number(offer.landedCostRetailVnd || offer.activeLandedCostVnd || 0);
    const bulkLanded = Number(offer.landedCostBulkVnd || Math.round(retailLanded * 0.82));
    const singlePrice = Number(offer.targetSalePriceVnd || offer.marketPriceTikTokVn || 100000);
    const defaultPlatFee = getDefaultPlatFeePct(channel);
    const defaultAds = getDefaultAdsPct(channel);

    const backendScenarios = Array.isArray(multiAngle?.scenarios) ? multiAngle.scenarios : [];
    const byCode = (code) => backendScenarios.find((x) => x.scenarioCode === code);
    const platFeePct = Number(offer.platformFeePctApplied || getDefaultPlatFeePct(channel));
    const fixedFeeVnd = Number(offer.fixedOrderFeeVnd ?? (channel === 'ads_landing' ? 0 : channel === 'shopee_search' ? 5000 : 3000));
    const packShipVnd = channel === 'ads_landing' ? 26000 : 2000;
    const returnLossBase = channel === 'ads_landing' ? 28000 : channel === 'shopee_search' ? 3000 : 18000;

    const toEcon = (be, fallback) => {
      if (!be) return fallback;
      const orderRevenue = Number(be.salePriceVnd || 0);
      const orderLanded = Number(be.unitLandedCostVnd || 0) * Math.max(1, Number(be.packSize || 1));
      const netProfit = Number(be.netProfitPerOrderVnd || 0);
      const netMarginPct = Number(be.netMarginPct || 0);
      const roiPct = orderLanded > 0 ? Number(((netProfit / orderLanded) * 100).toFixed(1)) : 0;
      const priceMultiple = orderLanded > 0 ? Number((orderRevenue / orderLanded).toFixed(2)) : 0;
      return {
        orderRevenue,
        orderLanded,
        netProfit,
        netMarginPct,
        roiPct,
        priceMultiple,
        returnLoss: Number(be.returnLossVnd || 0)
      };
    };

    const s1Fallback = computeScenarioEconomics({
      landedVnd: retailLanded,
      salePriceVnd: singlePrice,
      qty: 1,
      platformFeePct: platFeePct,
      adsPct: defaultAds,
      localShipVnd: packShipVnd + fixedFeeVnd,
      returnRatePct: Number(returnRatePct || 15),
      codReturnLossVnd: returnLossBase
    });
    const s1 = toEcon(byCode('SC-RETAIL'), s1Fallback);

    const s2 = computeScenarioEconomics({
      landedVnd: Number(offer.activeLandedCostVnd || retailLanded),
      salePriceVnd: Number(comboSalePrice || singlePrice * 2),
      qty: Number(comboQty || 2),
      platformFeePct: platFeePct,
      adsPct: Number(simAdsPct || defaultAds),
      localShipVnd: packShipVnd + fixedFeeVnd,
      returnRatePct: Number(simReturnPct ?? 12),
      codReturnLossVnd: returnLossBase
    });

    const s3Fallback = computeScenarioEconomics({
      landedVnd: bulkLanded,
      salePriceVnd: singlePrice,
      qty: 1,
      platformFeePct: platFeePct,
      adsPct: 7,
      localShipVnd: packShipVnd + fixedFeeVnd,
      returnRatePct: Math.max(5, Number(returnRatePct || 15) - 4),
      codReturnLossVnd: returnLossBase
    });
    const s3 = toEcon(byCode('SC-BULK-FORME'), s3Fallback);

    const b2bUnitPrice = Math.round(singlePrice * 0.78);
    const s4Fallback = computeScenarioEconomics({
      landedVnd: bulkLanded,
      salePriceVnd: b2bUnitPrice * 50,
      qty: 50,
      platformFeePct: 0,
      adsPct: 8,
      localShipVnd: 175000,
      returnRatePct: 1.5,
      codReturnLossVnd: 0
    });
    const beB2b = byCode('SC-B2B');
    const b2bQty = Math.max(1, Number(beB2b?.packSize || 50));
    const s4 = toEcon(beB2b, s4Fallback);

    return [
      {
        id: 'retail-1',
        title: '1. Lẻ 1 cái (Test thị trường)',
        badge: 'Vốn tối thiểu',
        badgeTone: 'info',
        desc: 'Nhập line lẻ 5–10 mẫu để kiểm chứng video & tỷ lệ giữ chân 3 giây trước khi ôm lô.',
        econ: s1,
        extra: `Vốn test 10 mẫu: ${fmtMoney(retailLanded * 10)}`
      },
      {
        id: 'combo-aov',
        title: `2. Combo ${comboQty} cái (Giả lập What-If)`,
        badge: s2.netMarginPct >= 18 ? 'Khuyến nghị Scale' : 'Tối ưu giá Combo',
        badgeTone: s2.netMarginPct >= 18 ? 'success' : 'warning',
        desc: 'Tăng AOV đơn hàng trên 1 lần tốn phí ship & Ads, kéo dãn biên lãi so với bán lẻ 1 món.',
        econ: s2,
        extra: `Chênh lệch vs bán lẻ 1 cái: ${s2.netProfit - s1.netProfit >= 0 ? '+' : ''}${fmtMoney(s2.netProfit - s1.netProfit)}/đơn`
      },
      {
        id: 'co-form-e',
        title: '3. Lô Chính ngạch C/O Form E (>500kg)',
        badge: '0% Thuế NK + VAT',
        badgeTone: 'primary',
        desc: 'Ép giá xưởng -12%, cước ghép cont 18k/kg, miễn thuế NK theo Form E & xuất HĐĐT hợp lệ.',
        econ: s3,
        extra: `Hạ giá vốn: -${fmtMoney(Math.max(0, retailLanded - bulkLanded))}/sp`
      },
      {
        id: 'b2b-lot',
        title: `4. Lô B2B Doanh nghiệp / Quà tặng (${b2bQty} sp)`,
        badge: '0% Phí sàn',
        badgeTone: 'success',
        desc: 'Bán sỉ/in logo doanh nghiệp qua Email & Zalo; không mất 14% phí sàn, hoàn đơn ~1%.',
        econ: s4,
        extra: `Lãi cả đơn B2B ${b2bQty} sp: ${fmtMoney(s4.netProfit)}`
      }
    ];
  }, [offer, channel, returnRatePct, comboQty, comboSalePrice, simAdsPct, simReturnPct]);

  // Tab 3: Bull vs Bear + Pain Points
  const bullPoints = useMemo(() => {
    if (!offer) return [];
    const custom = Array.isArray(multiAngle?.bullCase)
      ? multiAngle.bullCase
      : Array.isArray(multiAngle?.bullPoints)
      ? multiAngle.bullPoints
      : [];
    const base = Array.isArray(offer.strengths) ? offer.strengths : [];
    const merged = Array.from(new Set([...custom, ...base].filter(Boolean)));
    if (merged.length > 0) return merged.slice(0, 6);
    return [
      `Hệ số giá đạt x${Number(offer.priceMultiple || 0).toFixed(2)} tạo dư địa chạy KOC Affiliate & Ads.`,
      `NCC ${offer.supplierName} đạt ${Number(offer.trustScore || 4.8).toFixed(1)}★ với ${offer.yearsInBusiness || 3} năm thâm niên.`
    ];
  }, [offer, multiAngle]);

  const bearPoints = useMemo(() => {
    if (!offer) return [];
    const custom = Array.isArray(multiAngle?.bearCase)
      ? multiAngle.bearCase
      : Array.isArray(multiAngle?.bearPoints)
      ? multiAngle.bearPoints
      : [];
    const base = Array.isArray(offer.weaknesses) ? offer.weaknesses : [];
    const merged = Array.from(new Set([...custom, ...base].filter(Boolean)));
    if (merged.length > 0) return merged.slice(0, 6);
    return [
      `Rủi ro hoàn COD ${returnRatePct}% (tổn thất ${fmtMoney(offer.returnLossPerOrderVnd)}/đơn).`,
      'Cạnh tranh sao chép ảnh bìa trên Shopee/TikTok cần gói combo hoặc nhãn riêng.'
    ];
  }, [offer, multiAngle, returnRatePct]);

  const painPoints = useMemo(() => {
    if (!offer) return [];
    const raw = multiAngle?.buyerPainPoints;
    if (Array.isArray(raw) && raw.length > 0) {
      return raw.map((p) => ({
        complaint: p.complaint || p.pain || p.issue || 'Phản hồi 1–2★ từ người mua',
        counterMove: p.winningCounterMove || p.counterMove || p.solution || 'Chuẩn hóa QC & đóng gói chống sốc',
        impactLabel: p.frequencyLabel || p.impactLabel || p.impact || 'Giảm hoàn đơn'
      }));
    }
    return buildFallbackPainPoints(offer);
  }, [offer, multiAngle]);

  const complianceOps = useMemo(() => (offer ? buildDefaultComplianceOps(offer) : {}), [offer]);

  async function handleLiveProbe() {
    if (!offer || probeLoading) return;
    setProbeLoading(true);
    setProbeError('');
    try {
      const res = await api.probeCompetitors({
        q: offer.productName,
        category: offer.category
      });
      const normalized = normalizeProbePayload(res, offer.productName, offer.category, [offer]);
      setProbeData(normalized);
      notify?.(
        `Đã quét Live cho ${offer.skuCode}: ${normalized.rssSignals.length} tín hiệu RSS & ${normalized.competitors.length} đối thủ.`,
        'ok'
      );
    } catch (err) {
      const msg = err?.message || 'Chưa kết nối được API Live Probe; đang hiển thị liên kết tìm kiếm trực tiếp.';
      setProbeError(msg);
      setProbeData(normalizeProbePayload(null, offer.productName, offer.category, [offer]));
      notify?.(msg, 'err');
    } finally {
      setProbeLoading(false);
    }
  }

  async function handleCopyKeyword() {
    if (!offer?.searchKeywordCn) return;
    try {
      await navigator.clipboard.writeText(offer.searchKeywordCn);
      notify?.('Đã sao chép từ khóa tiếng Trung 1688.', 'ok');
    } catch {
      notify?.('Trình duyệt không cho phép sao chép tự động.', 'err');
    }
  }

  const safeSourceLink = safeHttpUrl(offer?.sourceUrl);
  const safeTikTokLink = safeHttpUrl(offer?.tikTokBenchmarkUrl);

  const subHeaderNode = offer ? (
    <>
      <div className="drawer-kpi-strip" aria-label="4 chỉ số cốt lõi SKU">
        <div className="drawer-kpi-cell">
          <div className="kv-label">Landed Cost Đang tính ({mode === 'bulk' ? 'Lô' : mode === 'vn_warehouse' ? 'Kho VN' : 'Lẻ'})</div>
          <div className="mono tnum" style={{ fontSize: 16.5, fontWeight: 800, color: 'var(--text)' }}>
            {fmtMoney(offer.activeLandedCostVnd)}
          </div>
          <div className="muted tnum" style={{ fontSize: 11 }}>
            Lẻ {fmtMoney(offer.landedCostRetailVnd)} · Lô {fmtMoney(offer.landedCostBulkVnd)}
          </div>
        </div>

        <div className="drawer-kpi-cell">
          <div className="kv-label">Giá bán Mục tiêu &amp; Hệ số</div>
          <div className="mono tnum" style={{ fontSize: 16.5, fontWeight: 800, color: 'var(--brand)' }}>
            {fmtMoney(offer.targetSalePriceVnd)} ({Number(offer.priceMultiple || 0).toFixed(2)}x)
          </div>
          <div className="muted tnum" style={{ fontSize: 11 }}>
            Giá TikTok VN: {fmtMoney(offer.marketPriceTikTokVn)} · Biên gộp {Number(offer.grossMarginPct || 0).toFixed(1)}%
          </div>
        </div>

        <div className="drawer-kpi-cell">
          <div className="kv-label">Lãi ròng / đơn (Hoàn {returnRatePct}%)</div>
          <div
            className="mono tnum"
            style={{
              fontSize: 16.5,
              fontWeight: 800,
              color: Number(offer.netProfitVnd || 0) >= 0 ? 'var(--ok)' : 'var(--err)'
            }}
          >
            {Number(offer.netProfitVnd || 0) > 0 ? '+' : ''}{fmtMoney(offer.netProfitVnd)}
          </div>
          <div className="muted tnum" style={{ fontSize: 11, fontWeight: 700 }}>
            Biên ròng: {Number(offer.netMarginPct || 0).toFixed(1)}% · Tỷ giá 1¥ = {Number(cnyRate).toLocaleString('vi-VN')}đ
          </div>
        </div>

        <div className="drawer-kpi-cell">
          <div className="kv-label">Rủi ro hoàn COD &amp; Uy tín NCC</div>
          <div className="mono tnum" style={{ fontSize: 16.5, fontWeight: 800, color: 'var(--warn)' }}>
            -{fmtMoney(offer.returnLossPerOrderVnd)}/đơn
          </div>
          <div className="muted tnum" style={{ fontSize: 11 }}>
            {Number(offer.trustScore || 0).toFixed(1)}★ · {offer.yearsInBusiness} năm · Quay lại {offer.repeatBuyerRatePct}%
          </div>
        </div>
      </div>

      <div className="drawer-tabs" role="tablist" aria-label="Phân tích 360 độ SKU">
        {TABS.map((t) => (
          <button
            key={t.id}
            type="button"
            role="tab"
            aria-selected={activeTab === t.id}
            className={`drawer-tab ${activeTab === t.id ? 'active' : ''}`}
            onClick={() => setActiveTab(t.id)}
          >
            <Icon name={t.icon} size={14} />
            <span>{t.label}</span>
          </button>
        ))}
      </div>
    </>
  ) : null;

  const footerNode = offer ? (
    <div style={{ width: '100%', display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 10, flexWrap: 'wrap' }}>
      <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
        <button
          type="button"
          className="btn ghost xs"
          disabled={exportingPdf}
          onClick={async () => {
            if (!offer?.id || exportingPdf) return;
            setExportingPdf(true);
            try {
              await api.export.skuReportPdf(offer.id, { cnyRate, mode, channel, returnRatePct });
              notify?.(`Đã tải Báo cáo 360° (.pdf) cho ${offer.skuCode}.`, 'ok');
            } catch (err) {
              notify?.(err?.message || 'Không thể tải báo cáo PDF SKU.', 'err');
            } finally {
              setExportingPdf(false);
            }
          }}
        >
          <Icon name="download" size={13} />
          <span>{exportingPdf ? 'Đang tạo PDF...' : 'Tải Báo cáo 360° (.pdf)'}</span>
        </button>
        <button type="button" className="btn ghost xs" onClick={() => onJumpVideo?.(offer.skuCode)}>
          <Icon name="play" size={13} />
          <span>Render Video</span>
        </button>
        <button type="button" className="btn ghost xs" onClick={() => onJumpLedger?.(offer)}>
          <Icon name="calculator" size={13} />
          <span>Sổ P&amp;L &amp; Thuế 2026</span>
        </button>
        <button type="button" className="btn ghost xs" onClick={() => onJumpPlaybooks?.()}>
          <Icon name="shieldCheck" size={13} />
          <span>Luật &amp; 35 App</span>
        </button>
      </div>

      <div className="row" style={{ gap: 8 }}>
        {isAdmin ? (
          <>
            <button type="button" className="btn danger-ghost sm" onClick={() => onDelete?.(offer)}>
              <Icon name="trash" size={14} />
              <span>Xóa</span>
            </button>
            <button type="button" className="btn ghost sm" onClick={() => onEdit?.(offer)}>
              <Icon name="edit" size={14} />
              <span>Sửa</span>
            </button>
            <button
              type="button"
              className="btn sm"
              disabled={promotingId === offer.id}
              onClick={() => onPromoteToSku?.(offer)}
            >
              <Icon name="package" size={14} />
              <span>{promotingId === offer.id ? 'Đang đồng bộ...' : 'Đẩy vào Danh mục SKU TMĐT'}</span>
            </button>
          </>
        ) : (
          <button type="button" className="btn ghost sm" onClick={() => onRequireLogin?.()}>
            <Icon name="lock" size={14} />
            <span>Đăng nhập Quản trị để sửa / xóa / đẩy SKU</span>
          </button>
        )}
      </div>
    </div>
  ) : null;

  return (
    <DetailDrawer
      open={open && Boolean(offer)}
      onClose={onClose}
      size="xl"
      eyebrow={offer?.skuCode}
      title={offer?.productName}
      subtitle={offer ? `${offer.category} · ${offer.subNiche || 'Micro-Niche'} · ${offer.weightKg}kg · MOQ ${offer.moq}` : ''}
      badge={offer ? (
        <div className="row" style={{ gap: 6 }}>
          <span className={`badge ${getVerdictBadgeClass(offer.verdict)}`}>{offer.verdict}</span>
          {offer.isRedOceanTrap && <span className="badge danger">Bẫy Đại Dương Đỏ</span>}
        </div>
      ) : null}
      subHeader={subHeaderNode}
      footer={footerNode}
    >
      {offer && (
        <>
          {/* ═══════════════════════════════════════════════════════════════ */}
          {/* TAB 1: ĐỐI THỦ & GIÁ SÀN                                        */}
          {/* ═══════════════════════════════════════════════════════════════ */}
          {activeTab === 'competitors' && (
            <>
              {/* Pack-size Warning Callout */}
              <div
                style={{
                  display: 'flex',
                  alignItems: 'flex-start',
                  gap: 10,
                  padding: '11px 14px',
                  borderRadius: 10,
                  background: 'var(--warn-bg)',
                  border: '1px solid var(--warn-border)',
                  color: '#92400e',
                  minWidth: 0
                }}
                role="note"
              >
                <Icon name="alertTriangle" size={17} />
                <div style={{ fontSize: 12.5, lineHeight: 1.45, minWidth: 0, flex: 1, overflowWrap: 'anywhere' }}>
                  <strong>Cảnh báo đối chiếu Quy cách / Pack-size:</strong> {packSizeWarning}
                </div>
              </div>

              {/* Named VN Competitor Table */}
              <div className="drawer-section" style={{ background: '#ffffff', minWidth: 0 }}>
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10, flexWrap: 'wrap', gap: 8 }}>
                  <div className="drawer-section-title" style={{ marginBottom: 0, minWidth: 0 }}>
                    Bảng Đối thủ Định danh tại Thị trường VN
                  </div>
                  <button
                    type="button"
                    className="btn sm"
                    style={{ whiteSpace: 'normal', maxWidth: '100%' }}
                    disabled={probeLoading}
                    onClick={handleLiveProbe}
                  >
                    <Icon name={probeLoading ? 'refresh' : 'globe'} size={14} />
                    <span>{probeLoading ? 'Đang quét đối thủ Live...' : 'Quét đối thủ Live (RSS & Giá sàn)'}</span>
                  </button>
                </div>

                <div style={{ display: 'flex', flexDirection: 'column', gap: 10, minWidth: 0 }}>
                  {competitorRows.map((c) => (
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
                        <div style={{ minWidth: 0, flex: '1 1 200px', overflowWrap: 'anywhere' }}>
                          <div className="row" style={{ gap: 7, flexWrap: 'wrap', marginBottom: 3, minWidth: 0 }}>
                            <strong style={{ fontSize: 13.5, color: 'var(--text)', overflowWrap: 'anywhere' }}>{c.shopName}</strong>
                            <span className="badge info" style={{ fontSize: 10.5, overflowWrap: 'anywhere' }}>{c.platform}</span>
                          </div>
                          <div className="muted" style={{ fontSize: 11.8, overflowWrap: 'anywhere' }}>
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
                      <div style={{ background: '#ecfdf5', border: '1px solid #a7f3d0', borderRadius: 8, padding: '8px 10px', fontSize: 12, lineHeight: 1.45, color: '#064e3b', overflowWrap: 'anywhere' }}>
                        <strong style={{ color: '#065f46' }}>Điểm yếu đối thủ &amp; Khe hở ta đánh vào:</strong> {c.weaknessGap}
                      </div>
                    </div>
                  ))}
                </div>

                {probeError && (
                  <div className="muted" style={{ marginTop: 8, fontSize: 11.8, color: 'var(--warn)', overflowWrap: 'anywhere' }}>
                    {probeError}
                  </div>
                )}

                {probeData && probeData.rssSignals.length > 0 && (
                  <div style={{ marginTop: 12, paddingTop: 10, borderTop: '1px solid var(--border)', minWidth: 0 }}>
                    <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8, flexWrap: 'wrap', gap: 6 }}>
                      <strong style={{ fontSize: 12.5, color: 'var(--brand)' }}>
                        Tín hiệu thị trường Live RSS ({probeData.rssSignals.length} tin mới nhất)
                      </strong>
                      <span className="muted" style={{ fontSize: 11 }}>
                        Cập nhật: {fmtDate(probeData.fetchedAt)}
                      </span>
                    </div>
                    <div className="angle-grid-2">
                      {probeData.rssSignals.slice(0, 6).map((sig) => (
                        <div
                          key={sig.id}
                          style={{
                            border: '1px solid var(--border)',
                            borderRadius: 9,
                            padding: '9px 11px',
                            background: 'var(--surface-subtle)',
                            minWidth: 0,
                            overflowWrap: 'anywhere'
                          }}
                        >
                          <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4, flexWrap: 'wrap', gap: 6 }}>
                            <span className="badge secondary" style={{ fontSize: 10.5, overflowWrap: 'anywhere' }}>{sig.source}</span>
                            {sig.publishedAt && <span className="muted" style={{ fontSize: 10.5 }}>{fmtDate(sig.publishedAt)}</span>}
                          </div>
                          <div style={{ fontWeight: 700, fontSize: 12.3, lineHeight: 1.35, marginBottom: 4, overflowWrap: 'anywhere' }}>
                            {sig.title}
                          </div>
                          {sig.snippet && (
                            <div className="muted" style={{ fontSize: 11.5, lineHeight: 1.35, marginBottom: 5, overflowWrap: 'anywhere' }}>
                              {sig.snippet}
                            </div>
                          )}
                          {sig.url && (
                            <a
                              href={sig.url}
                              target="_blank"
                              rel="noopener noreferrer"
                              style={{ fontSize: 11.5, fontWeight: 700, color: 'var(--brand)', textDecoration: 'none', overflowWrap: 'anywhere' }}
                            >
                              Mở nguồn tin ↗
                            </a>
                          )}
                        </div>
                      ))}
                    </div>
                  </div>
                )}
              </div>

              {/* 6-Platform 3x2 Price Comparison Grid */}
              <div className="drawer-section" style={{ background: '#ffffff', minWidth: 0 }}>
                <div className="drawer-section-title">
                  Đối chiếu Giá &amp; Độ tin cậy 6 Nền tảng (3×2)
                </div>
                <div className="angle-grid-3">
                  {sixPlatforms.map((pb, idx) => (
                    <div
                      key={`${pb.platformName}-${idx}`}
                      style={{
                        border: '1px solid var(--border)',
                        borderRadius: 10,
                        padding: '11px 12px',
                        background: 'var(--surface-subtle)',
                        display: 'flex',
                        flexDirection: 'column',
                        justifyContent: 'space-between',
                        gap: 6,
                        minWidth: 0,
                        overflowWrap: 'anywhere'
                      }}
                    >
                      <div style={{ minWidth: 0 }}>
                        <div className="row" style={{ justifyContent: 'space-between', gap: 6, marginBottom: 4, flexWrap: 'wrap', minWidth: 0 }}>
                          <strong style={{ fontSize: 12.5, lineHeight: 1.3, overflowWrap: 'anywhere' }}>{pb.platformName}</strong>
                        </div>
                        <div className="muted" style={{ fontSize: 11, marginBottom: 5, overflowWrap: 'anywhere' }}>{pb.roleLabel}</div>
                        <div className="mono tnum" style={{ fontSize: 15, fontWeight: 800, color: 'var(--brand)', overflowWrap: 'anywhere' }}>
                          {fmtMoney(pb.estimatedPriceVnd)}
                        </div>
                      </div>
                      <div style={{ minWidth: 0 }}>
                        <div className="row" style={{ gap: 5, marginBottom: 4, flexWrap: 'wrap', minWidth: 0 }}>
                          <span className="badge info" style={{ fontSize: 10, maxWidth: '100%', overflowWrap: 'anywhere' }}>{pb.trustLevel}</span>
                          <span className="badge secondary" style={{ fontSize: 10, maxWidth: '100%', overflowWrap: 'anywhere' }}>{pb.leadTimeLabel}</span>
                        </div>
                        <div className="muted" style={{ fontSize: 11.2, lineHeight: 1.35, overflowWrap: 'anywhere' }}>{pb.note}</div>
                      </div>
                    </div>
                  ))}
                </div>
              </div>

              {/* 8 Direct 1-Click Platform Search Buttons */}
              <div className="drawer-section" style={{ background: '#ffffff', minWidth: 0 }}>
                <div className="drawer-section-title">
                  8 Liên kết Quét Đối thủ &amp; Nguồn gốc 1-Click
                </div>
                <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(150px, 1fr))', gap: 8, minWidth: 0 }}>
                  {eightSearchLinks.map((lnk) => (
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
            </>
          )}

          {/* ═══════════════════════════════════════════════════════════════ */}
          {/* TAB 2: 4 KỊCH BẢN P&L & GIẢ LẬP                                 */}
          {/* ═══════════════════════════════════════════════════════════════ */}
          {activeTab === 'scenarios' && (
            <>
              {/* Interactive What-If Sliders */}
              <div className="drawer-section" style={{ background: '#ffffff' }}>
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
                  <div className="drawer-section-title" style={{ marginBottom: 0 }}>
                    Bộ Giả lập What-If (Combo AOV, Ads % &amp; Hoàn COD %)
                  </div>
                  <span className="badge primary">Cập nhật trực tiếp Kịch bản #2</span>
                </div>

                <div className="angle-grid-2">
                  <div>
                    <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
                      <label htmlFor="sku-sl-qty" style={{ marginBottom: 0 }}>Số lượng trong Combo</label>
                      <strong className="mono tnum">{comboQty} sản phẩm</strong>
                    </div>
                    <input
                      id="sku-sl-qty"
                      type="range"
                      min={1}
                      max={8}
                      step={1}
                      value={comboQty}
                      onChange={(e) => {
                        const nextQty = Number(e.target.value);
                        setComboQty(nextQty);
                        const base = Number(offer.targetSalePriceVnd || offer.marketPriceTikTokVn || 200000);
                        setComboSalePrice(Math.round((base * nextQty * (nextQty === 1 ? 1 : 0.92)) / 1000) * 1000);
                      }}
                    />
                  </div>

                  <div>
                    <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
                      <label htmlFor="sku-sl-price" style={{ marginBottom: 0 }}>Giá bán Combo (VND)</label>
                      <strong className="mono tnum" style={{ color: 'var(--brand)' }}>{fmtMoney(comboSalePrice)}</strong>
                    </div>
                    {(() => {
                      const minComboPrice = Math.max(
                        comboQty === 1 ? 5000 : 25000,
                        Math.round(Number(offer.activeLandedCostVnd || 5000) * comboQty)
                      );
                      const maxComboPrice = Math.max(
                        minComboPrice + 100000,
                        500000,
                        Math.round(Number(offer.targetSalePriceVnd || 250000) * comboQty * 1.8)
                      );
                      return (
                        <input
                          id="sku-sl-price"
                          type="range"
                          min={minComboPrice}
                          max={maxComboPrice}
                          step={5000}
                          value={Math.min(maxComboPrice, Math.max(minComboPrice, comboSalePrice))}
                          onChange={(e) => setComboSalePrice(Number(e.target.value))}
                        />
                      );
                    })()}
                  </div>

                  <div>
                    <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
                      <label htmlFor="sku-sl-ads" style={{ marginBottom: 0 }}>Ngân sách Ads / KOC (%)</label>
                      <strong className="mono tnum">{simAdsPct}% doanh thu</strong>
                    </div>
                    <input
                      id="sku-sl-ads"
                      type="range"
                      min={0}
                      max={40}
                      step={1}
                      value={simAdsPct}
                      onChange={(e) => setSimAdsPct(Number(e.target.value))}
                    />
                  </div>

                  <div>
                    <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
                      <label htmlFor="sku-sl-cod" style={{ marginBottom: 0 }}>Tỷ lệ hoàn COD (%)</label>
                      <strong className="mono tnum" style={{ color: simReturnPct > 15 ? 'var(--err)' : 'var(--ok)' }}>
                        {simReturnPct}%
                      </strong>
                    </div>
                    <input
                      id="sku-sl-cod"
                      type="range"
                      min={0}
                      max={35}
                      step={1}
                      value={simReturnPct}
                      onChange={(e) => setSimReturnPct(Number(e.target.value))}
                    />
                  </div>
                </div>
              </div>

              {/* 2x2 Scenario Matrix */}
              <div className="scenario-grid">
                {scenarioCards.map((sc) => (
                  <div
                    key={sc.id}
                    className="card"
                    style={{
                      marginBottom: 0,
                      borderColor: sc.id === 'combo-aov' ? 'var(--brand)' : 'var(--border)',
                      background: sc.id === 'combo-aov' ? 'var(--brand-soft)' : '#ffffff'
                    }}
                  >
                    <div className="row" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
                      <strong style={{ fontSize: 13.5 }}>{sc.title}</strong>
                      <span className={`badge ${sc.badgeTone}`}>{sc.badge}</span>
                    </div>
                    <p className="muted" style={{ margin: '0 0 10px', fontSize: 12 }}>{sc.desc}</p>

                    <div className="kv-grid" style={{ background: '#ffffff', padding: '10px 12px', borderRadius: 9, border: '1px solid var(--border)' }}>
                      <div>
                        <div className="kv-label">Doanh thu / đơn</div>
                        <div className="kv-val mono tnum">{fmtMoney(sc.econ.orderRevenue)}</div>
                      </div>
                      <div>
                        <div className="kv-label">Tổng vốn hàng</div>
                        <div className="kv-val mono tnum">{fmtMoney(sc.econ.orderLanded)}</div>
                      </div>
                      <div>
                        <div className="kv-label">Lãi ròng / đơn</div>
                        <div
                          className="kv-val mono tnum"
                          style={{ color: sc.econ.netProfit >= 0 ? 'var(--ok)' : 'var(--err)', fontWeight: 800 }}
                        >
                          {sc.econ.netProfit > 0 ? '+' : ''}{fmtMoney(sc.econ.netProfit)}
                        </div>
                      </div>
                      <div>
                        <div className="kv-label">Biên ròng / ROI vốn</div>
                        <div className="kv-val mono tnum">
                          {sc.econ.netMarginPct}% · {sc.econ.roiPct}% ROI
                        </div>
                      </div>
                    </div>

                    <div className="row" style={{ justifyContent: 'space-between', marginTop: 9, fontSize: 11.5 }}>
                      <span className="muted">Hệ số giá: <strong className="mono">{sc.econ.priceMultiple}x</strong></span>
                      <span style={{ fontWeight: 700, color: 'var(--brand)' }}>{sc.extra}</span>
                    </div>
                  </div>
                ))}
              </div>
            </>
          )}

          {/* ═══════════════════════════════════════════════════════════════ */}
          {/* TAB 3: PHẢN BIỆN 2 CHIỀU (BULL VS BEAR)                         */}
          {/* ═══════════════════════════════════════════════════════════════ */}
          {activeTab === 'bull_bear' && (
            <>
              <div className="angle-grid-2">
                <div className="bull-card">
                  <div className="row" style={{ justifyContent: 'space-between' }}>
                    <strong style={{ color: 'var(--ok)', fontSize: 14 }}>
                      Luận điểm Ủng hộ (BULL CASE)
                    </strong>
                    <span className="badge success">{bullPoints.length} lợi thế</span>
                  </div>
                  <ul style={{ margin: 0, paddingLeft: 18, fontSize: 12.5, display: 'flex', flexDirection: 'column', gap: 6 }}>
                    {bullPoints.map((pt, idx) => <li key={idx}>{pt}</li>)}
                  </ul>
                  <div
                    style={{
                      marginTop: 'auto',
                      padding: '10px 12px',
                      borderRadius: 9,
                      background: '#ffffff',
                      border: '1px solid var(--ok-border)'
                    }}
                  >
                    <div style={{ fontSize: 11, fontWeight: 700, textTransform: 'uppercase', color: 'var(--ok)', marginBottom: 3 }}>
                      Điều kiện GO (Xuống tiền Test)
                    </div>
                    <div style={{ fontSize: 12.2, lineHeight: 1.4 }}>
                      {multiAngle?.goCriteria || multiAngle?.goCondition ||
                        `Test 10 mẫu (vốn ${fmtMoney(Number(offer.landedCostRetailVnd || 0) * 10)}) · Giữ biên ròng >= 15% (${fmtMoney(offer.netProfitVnd)}/đơn) & CTR video 3s đầu >= 2.5%.`}
                    </div>
                  </div>
                </div>

                <div className="bear-card">
                  <div className="row" style={{ justifyContent: 'space-between' }}>
                    <strong style={{ color: 'var(--err)', fontSize: 14 }}>
                      Phản biện &amp; Rủi ro (BEAR CASE)
                    </strong>
                    <span className="badge danger">{bearPoints.length} điểm nghẽn</span>
                  </div>
                  <ul style={{ margin: 0, paddingLeft: 18, fontSize: 12.5, display: 'flex', flexDirection: 'column', gap: 6 }}>
                    {bearPoints.map((pt, idx) => <li key={idx}>{pt}</li>)}
                  </ul>
                  <div
                    style={{
                      marginTop: 'auto',
                      padding: '10px 12px',
                      borderRadius: 9,
                      background: '#ffffff',
                      border: '1px solid var(--err-border)'
                    }}
                  >
                    <div style={{ fontSize: 11, fontWeight: 700, textTransform: 'uppercase', color: 'var(--err)', marginBottom: 3 }}>
                      Ngưỡng STOP-LOSS (Cắt lỗ ngay)
                    </div>
                    <div style={{ fontSize: 12.2, lineHeight: 1.4 }}>
                      {multiAngle?.stopLossCriteria || multiAngle?.stopLossCondition ||
                        `Dừng Ads/nhập thêm nếu tỷ lệ hoàn COD vượt ${Math.min(25, Number(returnRatePct || 15) + 5)}% hoặc chi phí đơn hàng (CPA) vượt ${fmtMoney(Math.max(25000, Math.round(Number(offer.targetSalePriceVnd || 200000) * 0.25)))} sau 72 giờ.`}
                    </div>
                  </div>
                </div>
              </div>

              {/* Buyer Pain Points (1-2 star complaints -> winning counter-moves) */}
              <div className="drawer-section" style={{ background: '#ffffff' }}>
                <div className="drawer-section-title">
                  Khai thác Đánh giá 1–2★ của Đối thủ ➔ Đòn phản công thắng
                </div>
                <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
                  {painPoints.map((pp, idx) => (
                    <div key={idx} className="pain-card">
                      <div className="row" style={{ justifyContent: 'space-between' }}>
                        <span style={{ fontWeight: 700, fontSize: 12.8, color: '#92400e' }}>
                          {pp.complaint}
                        </span>
                        <span className="badge success">{pp.impactLabel}</span>
                      </div>
                      <div style={{ fontSize: 12.4, color: 'var(--text)' }}>
                        <strong style={{ color: 'var(--brand)' }}>Giải pháp khắc chế:</strong> {pp.counterMove}
                      </div>
                    </div>
                  ))}
                </div>
              </div>
            </>
          )}

          {/* ═══════════════════════════════════════════════════════════════ */}
          {/* TAB 4: PHÁP LÝ, HẢI QUAN & VẬN HÀNH 2026                        */}
          {/* ═══════════════════════════════════════════════════════════════ */}
          {activeTab === 'compliance' && (
            <>
              <div className="angle-grid-2">
                <div className="drawer-section" style={{ background: '#ffffff' }}>
                  <div className="drawer-section-title">Mã HS, Thuế NK &amp; Ưu đãi C/O Form E</div>
                  <div className="kv-grid">
                    <div>
                      <div className="kv-label">Mã HS Code tham chiếu</div>
                      <div className="kv-val mono">{complianceOps.hsCode}</div>
                    </div>
                    <div>
                      <div className="kv-label">Thuế NK MFN vs C/O Form E</div>
                      <div className="kv-val" style={{ fontSize: 12.2 }}>{complianceOps.importDutyMfnVsFormE}</div>
                    </div>
                  </div>
                </div>

                <div className="drawer-section" style={{ background: '#ffffff' }}>
                  <div className="drawer-section-title">Kiểm tra chuyên ngành, QCVN &amp; Nhãn phụ NĐ 43</div>
                  <div style={{ fontSize: 12.6, lineHeight: 1.5, color: 'var(--text-secondary)' }}>
                    {complianceOps.specializedInspection}
                  </div>
                </div>

                <div className="drawer-section" style={{ background: '#ffffff' }}>
                  <div className="drawer-section-title">Biểu phí sàn 2026 &amp; Khấu trừ Thuế NĐ 117/2025</div>
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 5, fontSize: 12.3, lineHeight: 1.45, color: 'var(--text-secondary)' }}>
                    <div><strong>Shopee VN:</strong> {complianceOps.shopeeFee2026}</div>
                    <div><strong>TikTok Shop:</strong> {complianceOps.tikTokFee2026}</div>
                    <div><strong>Lazada VN:</strong> {complianceOps.lazadaFee2026}</div>
                  </div>
                </div>

                <div className="drawer-section" style={{ background: '#ffffff' }}>
                  <div className="drawer-section-title">Dải hoàn COD, Đóng gói &amp; Bảo hành</div>
                  <div style={{ fontSize: 12.5, marginBottom: 6 }}>
                    <strong>Dải hoàn COD mục tiêu:</strong> {complianceOps.typicalCodReturnBand}
                  </div>
                  <div style={{ fontSize: 12.5, color: 'var(--text-secondary)' }}>
                    <strong>Đóng gói &amp; Bảo hành:</strong> {complianceOps.packagingAndWarrantyNote}
                  </div>
                </div>
              </div>

              <div className="drawer-section">
                <div className="row" style={{ justifyContent: 'space-between' }}>
                  <div>
                    <div style={{ fontWeight: 700, fontSize: 13 }}>Cần tính chi tiết 7 chế độ thuế 2026 &amp; 7 bút toán TT200/133?</div>
                    <div className="muted" style={{ fontSize: 12 }}>
                      Mở Sổ cái Lô hàng để so sánh Cá nhân &lt;= 1 tỷ vs HKD NĐ 117/2025 vs Công ty TNHH khấu trừ VAT.
                    </div>
                  </div>
                  <button type="button" className="btn sm" onClick={() => onJumpLedger?.(offer)}>
                    <Icon name="calculator" size={14} />
                    <span>Mở P&amp;L Thuế 2026</span>
                  </button>
                </div>
              </div>
            </>
          )}

          {/* ═══════════════════════════════════════════════════════════════ */}
          {/* TAB 5: NCC, COST-DOWN & HÀNH ĐỘNG                               */}
          {/* ═══════════════════════════════════════════════════════════════ */}
          {activeTab === 'cost_down' && (
            <>
              <div className="angle-grid-2">
                <div className="drawer-section" style={{ background: '#ffffff' }}>
                  <div className="drawer-section-title">Hồ sơ Nhà cung cấp &amp; Độ tin cậy</div>
                  <div className="kv-grid">
                    <div>
                      <div className="kv-label">Tên xưởng / Shop</div>
                      <div className="kv-val">{offer.supplierName}</div>
                    </div>
                    <div>
                      <div className="kv-label">Cụm xưởng / Khu vực</div>
                      <div className="kv-val">{offer.supplierRegion || 'Trung Quốc / Nội địa'}</div>
                    </div>
                    <div>
                      <div className="kv-label">Nền tảng &amp; Huy hiệu</div>
                      <div className="kv-val">{offer.sourcePlatform} · {offer.badgeTier}</div>
                    </div>
                    <div>
                      <div className="kv-label">Uy tín / Thâm niên / Quay lại</div>
                      <div className="kv-val mono">
                        {Number(offer.trustScore || 0).toFixed(1)}★ · {offer.yearsInBusiness} năm · {offer.repeatBuyerRatePct}%
                      </div>
                    </div>
                    <div>
                      <div className="kv-label">Giá xuất xưởng / Kho VN</div>
                      <div className="kv-val mono">
                        {offer.factoryPriceCny > 0
                          ? `${Number(offer.factoryPriceCny).toFixed(1)}¥ (+${Number(offer.domesticCnShipCny).toFixed(1)}¥ ship TQ)`
                          : fmtMoney(offer.localWholesaleVnd)}
                      </div>
                    </div>
                    <div>
                      <div className="kv-label">Cân nặng / MOQ</div>
                      <div className="kv-val mono">{offer.weightKg} kg · MOQ {offer.moq}</div>
                    </div>
                  </div>
                </div>

                <div className="drawer-section" style={{ background: '#ffffff' }}>
                  <div className="drawer-section-title">Từ khóa 1688 &amp; Link gốc NCC</div>
                  <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
                    <code className="code-box" style={{ flex: 1 }}>{offer.searchKeywordCn || 'Chưa có từ khóa tiếng Trung'}</code>
                    <button
                      type="button"
                      className="btn ghost xs"
                      onClick={handleCopyKeyword}
                      disabled={!offer.searchKeywordCn}
                    >
                      <Icon name="copy" size={13} />
                      <span>Copy</span>
                    </button>
                  </div>
                  <div className="row" style={{ gap: 8, marginBottom: 10 }}>
                    {safeSourceLink && (
                      <a className="btn ghost xs" href={safeSourceLink} target="_blank" rel="noopener noreferrer">
                        <Icon name="externalLink" size={13} />
                        <span>Mở nguồn 1688 / Kho</span>
                      </a>
                    )}
                    {safeTikTokLink && (
                      <a className="btn ghost xs" href={safeTikTokLink} target="_blank" rel="noopener noreferrer">
                        <Icon name="externalLink" size={13} />
                        <span>Đối chiếu TikTok VN</span>
                      </a>
                    )}
                  </div>
                  <div className="muted" style={{ fontSize: 11.8 }}>
                    <strong>Nhận định hệ thống:</strong> {offer.verdictReason || '—'}
                  </div>
                </div>
              </div>

              <div className="drawer-section" style={{ background: '#ffffff' }}>
                <div className="drawer-section-title">Chiến lược Cost-Down &amp; Combo B2B</div>
                <div className="angle-grid-2">
                  <div style={{ padding: '10px 12px', borderRadius: 9, background: 'var(--surface-subtle)', border: '1px solid var(--border)' }}>
                    <div style={{ fontWeight: 700, fontSize: 12, color: 'var(--brand)', marginBottom: 4 }}>
                      Đàm phán Hạ giá vốn (Cost-Down)
                    </div>
                    <div style={{ fontSize: 12.5, lineHeight: 1.45 }}>{offer.costDownStrategy || 'Đàm phán bỏ hộp màu, gom lô >500kg hoặc lấy OEM trắng từ MOQ 50.'}</div>
                  </div>
                  <div style={{ padding: '10px 12px', borderRadius: 9, background: 'var(--surface-subtle)', border: '1px solid var(--border)' }}>
                    <div style={{ fontWeight: 700, fontSize: 12, color: 'var(--brand)', marginBottom: 4 }}>
                      Ý tưởng Combo / Set Quà B2B
                    </div>
                    <div style={{ fontSize: 12.5, lineHeight: 1.45 }}>{offer.comboIdea || 'Gộp 2–3 phụ kiện cùng xưởng thành Combo AOV > 250k để tối ưu phí vận chuyển.'}</div>
                  </div>
                </div>
                <div className="muted" style={{ fontSize: 12, marginTop: 10 }}>
                  <strong>Ghi chú thị trường:</strong> {offer.notes || '—'} · Cập nhật: {fmtDate(offer.updatedAt)}
                </div>
              </div>

              <div className="drawer-section">
                <div className="drawer-section-title">Chuyển tiếp nhanh sang Các Module Vận hành</div>
                <div className="row" style={{ gap: 8 }}>
                  <button type="button" className="btn sm" onClick={() => onJumpVideo?.(offer.skuCode)}>
                    <Icon name="play" size={14} />
                    <span>Mở Studio Kịch bản &amp; Render Video</span>
                  </button>
                  <button type="button" className="btn ghost sm" onClick={() => onJumpLedger?.(offer)}>
                    <Icon name="calculator" size={14} />
                    <span>Mở Sổ P&amp;L Lô hàng &amp; Bản đồ GPS</span>
                  </button>
                  <button type="button" className="btn ghost sm" onClick={() => onJumpPlaybooks?.()}>
                    <Icon name="shieldCheck" size={14} />
                    <span>Mở 12 Playbook Luật &amp; 35 App</span>
                  </button>
                </div>
              </div>
            </>
          )}
        </>
      )}
    </DetailDrawer>
  );
}
