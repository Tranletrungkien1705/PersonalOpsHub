import { safeHttpUrl } from './safety';

export const SOURCING_CATEGORIES = [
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

export const DEFAULT_2026_FEE_BASELINE = [
  {
    platform: 'Shopee VN (2026 + PiShip)',
    fixedFee: '1.5% – 17% (đã gộp FSX)',
    paymentFee: '6% giao dịch + 3.000đ hạ tầng + PiShip 1.650–2.300đ',
    extraNote: 'Ô tô 3.5%, Mẹ & Bé 10–10.5%, VPP/Điện tử 11–16%, Làm đẹp 15.5–17%. PiShip miễn 100% ship hoàn; Voucher Xtra +2–5.5%.'
  },
  {
    platform: 'TikTok Shop VN (2026)',
    fixedFee: '8.5% – 15.5% (Mall 12.5–20%)',
    paymentFee: '6% giao dịch (09/05/2026) + 3.000đ xử lý đơn',
    extraNote: 'Tổng phí sàn + Voucher/FSX có thể lên 22–35% GMV trước Ads/KOC (10–20%). Non-Mall tự chịu 100% ship hoàn.'
  },
  {
    platform: 'Lazada VN (2026)',
    fixedFee: '3% – 4.4% (0% 90 ngày đầu)',
    paymentFee: '3.99% thanh toán + ~4.9–6% xử lý đơn',
    extraNote: 'LazMall 5–12%; Freeship Max tùy chọn 5–9%. Phù hợp hàng gia dụng/cồng kềnh giá trị > 250k, hoàn COD thấp.'
  },
  {
    platform: 'Ads Landing Page / ZNS',
    fixedFee: '0% phí sàn',
    paymentFee: '2% cổng thanh toán + 25–28k ship 3PL',
    extraNote: 'Chi phí Ads 22–28%, hoàn COD tự chịu ship 2 chiều ~28k. Cần VietQR trả trước hoặc ZNS để kéo hoàn < 10%.'
  }
];

export function build8LiveSearchLinks(keyword = '', cnKeyword = '', rawLinks = null) {
  if (Array.isArray(rawLinks) && rawLinks.length >= 4) {
    const cleaned = rawLinks
      .map((item, idx) => {
        const url = safeHttpUrl(item?.url || item?.href || item?.link);
        if (!url) return null;
        return {
          key: item?.key || `link-${idx}`,
          platform: item?.platform || item?.platformName || item?.label || `Nền tảng ${idx + 1}`,
          label: item?.label || item?.platform || `Tìm trên ${item?.platformName || 'Sàn'}`,
          url,
          badge: item?.purpose || item?.badge || item?.role || 'Live Search'
        };
      })
      .filter(Boolean);
    if (cleaned.length >= 4) return cleaned;
  }

  const q = encodeURIComponent(String(keyword || 'phụ kiện bàn làm việc').trim());
  const qCn = encodeURIComponent(String(cnKeyword || keyword || '办公桌收纳').trim());

  const defaults = [
    {
      key: 'shopee',
      platform: 'Shopee VN',
      label: 'Shopee VN',
      url: `https://shopee.vn/search?keyword=${q}`,
      badge: 'Giá sàn VN'
    },
    {
      key: 'tiktok',
      platform: 'TikTok Shop / Video',
      label: 'TikTok VN',
      url: `https://www.tiktok.com/search?q=${q}`,
      badge: 'Trend & KOC'
    },
    {
      key: 'lazada',
      platform: 'Lazada VN',
      label: 'Lazada VN',
      url: `https://www.lazada.vn/catalog/?q=${q}`,
      badge: 'Đối chiếu Mall'
    },
    {
      key: 'tiki',
      platform: 'Tiki VN',
      label: 'Tiki Trading',
      url: `https://tiki.vn/search?q=${q}`,
      badge: 'Chuẩn chính hãng'
    },
    {
      key: '1688',
      platform: '1688 (Xưởng TQ)',
      label: '1688.com',
      url: `https://s.1688.com/selloffer/offer_search.htm?keywords=${qCn}`,
      badge: 'Xưởng gốc'
    },
    {
      key: 'taobao',
      platform: 'Taobao / Tmall',
      label: 'Taobao',
      url: `https://s.taobao.com/search?q=${qCn}`,
      badge: 'Mẫu mới & Review'
    },
    {
      key: 'google',
      platform: 'Google Shopping VN',
      label: 'Google Shopping',
      url: `https://www.google.com/search?tbm=shop&q=${q}`,
      badge: 'So giá web'
    },
    {
      key: 'youtube',
      platform: 'YouTube Review VN',
      label: 'YouTube Review',
      url: `https://www.youtube.com/results?search_query=${q}+review`,
      badge: 'Nỗi đau 1-2★'
    }
  ];

  return defaults
    .map((d) => ({ ...d, url: safeHttpUrl(d.url) }))
    .filter((d) => Boolean(d.url));
}

export function normalizeCompetitorList(rawCompetitors = []) {
  return (Array.isArray(rawCompetitors) ? rawCompetitors : []).map((c, idx) => ({
    id: c?.id || `comp-${idx}`,
    shopName: c?.competitorName || c?.shopName || c?.name || `Đối thủ #${idx + 1}`,
    platform: c?.channel || c?.platform || 'Shopee / TikTok',
    packSpec: c?.typicalPackSize || c?.packSpec || c?.packSize || c?.unitSpec || 'Lẻ 1 bộ',
    priceRangeLabel: c?.priceRangeLabel || '',
    priceVnd: Number(c?.priceVnd ?? c?.listedPriceVnd ?? c?.estimatedPriceVnd ?? 0),
    monthlySales: c?.monthlyDemandSignal || c?.monthlySales || c?.salesBadge || 'Đang theo dõi',
    rating: c?.edgeOverUs || c?.rating || c?.trustScore || '4.7★',
    weaknessGap: c?.weaknessToExploit || c?.weaknessGap || c?.painPoint || c?.note || 'Chưa đóng combo / thiếu hướng dẫn VN'
  }));
}

export function normalizeProbePayload(data, query, category, fallbackOffers = []) {
  const rawSignals = data?.liveSignals || data?.rssSignals || data?.headlines || data?.signals || data?.articles || [];
  const rssSignals = (Array.isArray(rawSignals) ? rawSignals : []).map((s, idx) => ({
    id: s?.id || `sig-${idx}`,
    title: s?.title || s?.headline || s?.summary || 'Tín hiệu thị trường',
    source: s?.source || s?.publisher || s?.channel || 'Google News / RSS',
    signalTag: s?.signalTag || '',
    publishedAt: s?.publishedAtUtc || s?.publishedAt || s?.pubDate || s?.date || '',
    url: safeHttpUrl(s?.url || s?.link),
    snippet: s?.snippet || s?.summary || s?.description || ''
  }));

  let competitors = normalizeCompetitorList(data?.competitors || data?.namedCompetitors || []);

  if (competitors.length === 0 && Array.isArray(fallbackOffers) && fallbackOffers.length > 0) {
    const qLower = String(query || '').trim().toLowerCase();
    const catLower = String(category || '').trim().toLowerCase();
    const matched = fallbackOffers
      .filter((o) => {
        const nameOk = !qLower || String(o.productName || '').toLowerCase().includes(qLower) || String(o.subNiche || '').toLowerCase().includes(qLower);
        const catOk = !catLower || catLower === 'tất cả' || String(o.category || '').toLowerCase() === catLower;
        return nameOk && catOk;
      })
      .slice(0, 5);
    competitors = matched.map((o, idx) => ({
      id: `local-${o.id || idx}`,
      shopName: `Benchmark ${o.skuCode} (${o.supplierRegion || 'VN'})`,
      platform: o.bestPlatforms?.[0] || 'TikTok Shop VN',
      packSpec: o.moq > 1 ? `MOQ ${o.moq} · ${o.weightKg}kg` : 'Lẻ 1 cái',
      priceRangeLabel: '',
      priceVnd: Number(o.marketPriceTikTokVn || o.targetSalePriceVnd || 0),
      monthlySales: `Hệ số ${Number(o.priceMultiple || 0).toFixed(2)}x`,
      rating: `${Number(o.trustScore || 4.7).toFixed(1)}★`,
      weaknessGap: o.weaknesses?.[0] || o.comboIdea || 'Cơ hội tối ưu combo AOV'
    }));
  }

  let feeBaseline = DEFAULT_2026_FEE_BASELINE;
  const mb = data?.marketBaseline;
  if (mb && (mb.shopeeFee2026 || mb.tikTokFee2026 || mb.lazadaFee2026)) {
    feeBaseline = [
      {
        platform: 'Shopee VN (Phí 2026 + PiShip)',
        fixedFee: '4% – 10% + PiShip',
        paymentFee: mb.shopeeFee2026 || '5% thanh toán + PiShip',
        extraNote: `HS: ${mb.hsCodeHint || '—'} · ${mb.importDutyMfnVsFormE || ''}`
      },
      {
        platform: 'TikTok Shop VN (2026)',
        fixedFee: '13% – 14% + Affiliate',
        paymentFee: mb.tikTokFee2026 || 'Phí sàn + giao dịch + KOC',
        extraNote: `Hoàn COD chuẩn: ${mb.typicalCodReturnBand || '8%–15%'}`
      },
      {
        platform: 'Lazada VN (2026)',
        fixedFee: 'LazMall / Thường',
        paymentFee: mb.lazadaFee2026 || '4% – 8% + thanh toán',
        extraNote: mb.specializedInspection || ''
      },
      {
        platform: 'Đóng gói, Bảo hành & NĐ 43',
        fixedFee: 'Chuẩn vận hành',
        paymentFee: mb.packagingAndWarrantyNote || 'Đóng gói chống sốc + Tem phụ NĐ 43',
        extraNote: data?.liveSourceSummary || ''
      }
    ];
  } else {
    const rawFees = data?.feeBaseline || data?.fees2026 || data?.platformFees || [];
    if (Array.isArray(rawFees) && rawFees.length > 0) {
      feeBaseline = rawFees.map((f) => ({
        platform: f?.platform || f?.name || 'Sàn TMĐT',
        fixedFee: f?.fixedFee || f?.commission || `${f?.feePct ?? 14}%`,
        paymentFee: f?.paymentFee || f?.adsOrShip || 'Theo đơn',
        extraNote: f?.extraNote || f?.note || ''
      }));
    }
  }

  const liveSearchLinks = build8LiveSearchLinks(
    query || data?.query,
    data?.cnKeyword,
    data?.searchLinks || data?.liveSearchLinks
  );

  return {
    query: data?.query || query || '',
    category: data?.matchedCategory || data?.category || category || 'Tất cả',
    isLive: Boolean(data?.isLive ?? rssSignals.length > 0),
    fetchedAt: data?.fetchedAtUtc || data?.fetchedAt || new Date().toISOString(),
    summaryNote: data?.liveSourceSummary || data?.summary || data?.summaryNote || '',
    rssSignals,
    competitors,
    feeBaseline,
    liveSearchLinks
  };
}

export function buildPackSizeWarning(offer) {
  const apiWarn = offer?.multiAngle?.packSizeWarning;
  if (apiWarn) return apiWarn;

  const name = String(offer?.productName || '').toLowerCase();
  const combo = String(offer?.comboIdea || '').toLowerCase();
  const hasPackCue = /(bộ|set|combo|hộp|túi|cuộn|chiếc|cái|tờ|cặp|đôi|pack|\d+\s*(món|cái|chiếc|tờ|cuộn))/i.test(name);
  if (hasPackCue || (offer?.moq && Number(offer.moq) >= 10)) {
    return `Kiểm tra kỹ quy cách đóng gói trước khi so giá: "${offer?.productName}" có thể được đối thủ bán theo Pack/Set hoặc MOQ ${offer?.moq || 1}. Luôn quy đổi về giá vốn 1 đơn vị chuẩn (đ/cái hoặc đ/bộ).`;
  }
  if (combo) {
    return `Đối thủ thường ghép combo 2–3 món để né cuộc đua giá 1 chiếc. Khi đối chiếu giá sàn ${Number(offer?.marketPriceTikTokVn || 0).toLocaleString('vi-VN')}đ, cần xác nhận ảnh bìa đối thủ là 1 cái hay cả bộ.`;
  }
  return 'Luôn kiểm tra đơn vị tính (1 cái vs Set 2-5 cái) và trọng lượng quy đổi (D×R×C / 6000) trước khi chốt giá sàn so sánh.';
}

export function buildDefaultComplianceOps(offer) {
  const existing = offer?.multiAngle?.complianceOps;
  if (existing && typeof existing === 'object' && (existing.hsCodeHint || existing.hsCode)) {
    return {
      hsCode: existing.hsCodeHint || existing.hsCode,
      importDutyMfnVsFormE: existing.importDutyMfnVsFormE || `${existing.mfnDutyPct || '10%'} vs ${existing.formEDutyPct || '0%'}`,
      specializedInspection: existing.specializedInspection || existing.certifications || '',
      shopeeFee2026: existing.shopeeFee2026 || 'Shopee VN 2026: 12%–15% (Cố định + Thanh toán + PiShip)',
      tikTokFee2026: existing.tikTokFee2026 || 'TikTok Shop VN 2026: 13%–14% + Affiliate 8–15%',
      lazadaFee2026: existing.lazadaFee2026 || 'Lazada VN 2026: 4%–8% + phí thanh toán 3.5%–4.5%',
      typicalCodReturnBand: existing.typicalCodReturnBand || existing.codReturnBand || '8% – 14%',
      packagingAndWarrantyNote: existing.packagingAndWarrantyNote || existing.packagingWarranty || ''
    };
  }

  const cat = String(offer?.category || '').toLowerCase();
  const isElec = cat.includes('công nghệ') || cat.includes('smart home') || cat.includes('livestream') || cat.includes('ô tô');
  const isHealth = cat.includes('mẹ & bé') || cat.includes('chăm sóc') || cat.includes('sức khỏe');
  const isToy = cat.includes('đồ chơi') || cat.includes('stem');

  return {
    hsCode: isElec ? '8504.40.90 / 8543.70.90' : isHealth ? '3924.90.90 / 9019.10' : isToy ? '9503.00.99' : '3926.10.00 / 7323.99',
    importDutyMfnVsFormE: isElec
      ? 'MFN 10%–15% ➔ 0% nếu có C/O Form E (ACFTA) + VAT NK 8%–10%'
      : isToy
      ? 'MFN 15%–20% ➔ 0% nếu có C/O Form E (ACFTA) + VAT NK 8%–10%'
      : 'MFN 12%–20% ➔ 0% nếu có C/O Form E (ACFTA) + VAT NK 8%–10%',
    specializedInspection: isElec
      ? 'Kiểm tra QCVN nếu có adapter nguồn AC / phát sóng Wi-Fi-Bluetooth; hàng dùng cổng USB 5V thường miễn công bố hợp quy CR. Bắt buộc nhãn phụ NĐ 43.'
      : isToy
      ? 'Đồ chơi trẻ em cần chứng nhận hợp quy CR (QCVN 3:2019/BKHCN), tem CR và nhãn phụ NĐ 43/2017 khi bán Mall/B2B.'
      : isHealth
      ? 'Nhóm tiếp xúc thực phẩm/cơ thể cần test an toàn vật liệu (BPA-free / TCB công bố ATTP hoặc mỹ phẩm nếu có dung dịch) + nhãn phụ NĐ 43.'
      : 'Hàng gia dụng/văn phòng thông thường: bắt buộc dán nhãn phụ tiếng Việt theo NĐ 43/2017/NĐ-CP (tên hàng, xuất xứ, đơn vị NK, HDSD).',
    shopeeFee2026: 'Shopee VN 2026: Cố định 4–10% + Thanh toán 5% + PiShip 1.620–3.000đ/đơn + Khấu trừ thuế NĐ 117/2025 (1.5%).',
    tikTokFee2026: 'TikTok Shop VN 2026: Phí sàn 4–8.5% + Giao dịch 5% + Affiliate KOC 10–15% + Khấu trừ thuế NĐ 117/2025.',
    lazadaFee2026: 'Lazada VN 2026: Cố định 4–8% + Thanh toán 3.5–4.5% (tỷ lệ hoàn COD thấp hơn kênh video 3–5%).',
    typicalCodReturnBand: isElec ? '8% – 13% (cần QC test nguồn & video HDSD)' : '6% – 12% (ưu tiên combo > 220k + VietQR)',
    packagingAndWarrantyNote: 'Bọc xốp hơi 2 lớp + hộp carton 3 lớp + tem QR MiniStamp hướng dẫn sử dụng & bảo hành đổi mới 7 ngày.'
  };
}

export function computeScenarioEconomics({
  landedVnd = 0,
  salePriceVnd = 0,
  qty = 1,
  platformFeePct = 14,
  adsPct = 8,
  localShipVnd = 18000,
  returnRatePct = 15,
  codReturnLossVnd = 28000
}) {
  const safeQty = Math.max(1, Number(qty) || 1);
  const unitLanded = Math.max(0, Number(landedVnd) || 0);
  const orderLanded = unitLanded * safeQty;
  const orderRevenue = Math.max(1, Number(salePriceVnd) || 1);
  const pFee = Math.max(0, Number(platformFeePct) || 0) / 100;
  const aFee = Math.max(0, Number(adsPct) || 0) / 100;
  const rRate = Math.min(0.6, Math.max(0, (Number(returnRatePct) || 0) / 100));

  const adsSpend = orderRevenue * aFee;
  const platFee = orderRevenue * pFee;
  const returnShipLoss = codReturnLossVnd * rRate;
  const netProfit = Math.round(
    (orderRevenue - orderLanded - platFee - localShipVnd) * (1 - rRate) - adsSpend - returnShipLoss
  );
  const netMarginPct = Number(((netProfit / orderRevenue) * 100).toFixed(1));
  const priceMultiple = orderLanded > 0 ? Number((orderRevenue / orderLanded).toFixed(2)) : 0;
  const roiPct = orderLanded > 0 ? Number(((netProfit / orderLanded) * 100).toFixed(1)) : 0;

  return {
    qty: safeQty,
    orderLanded,
    orderRevenue,
    adsSpend: Math.round(adsSpend),
    platFee: Math.round(platFee),
    returnShipLoss: Math.round(returnShipLoss),
    netProfit,
    netMarginPct,
    priceMultiple,
    roiPct
  };
}
