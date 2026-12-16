import React, { useEffect, useMemo, useRef, useState } from 'react';
import Icon from '../Icons';
import { api, fmtMoney } from '../../api/client';
import { useVinaPageExport } from '../../vinacore-ui';

const FORMAT_OPTIONS = [
  { id: 'tiktok_review_30s', label: 'TikTok Review 30s' },
  { id: 'before_after_20s', label: 'Before / After 20s' },
  { id: 'compare_trap_30s', label: 'So sánh Bẫy đỏ 30s' },
  { id: 'livestream_60s', label: 'Kịch bản Livestream 60s' }
];

const TONE_OPTIONS = [
  { id: 'honest_deal', label: 'Chân thật & Săn deal' },
  { id: 'expert_review', label: 'Chuyên gia phân tích' },
  { id: 'genz_trend', label: 'Gen Z / Bắt trend' }
];

const ACCENT_SWATCHES = [
  '#14b8a6',
  '#f97316',
  '#ec4899',
  '#6366f1',
  '#eab308',
  '#10b981',
  '#ef4444',
  '#0ea5e9'
];

const RENDER_SPEED_OPTIONS = [
  { id: 'quick', label: 'Nhanh (8 giây — 2s/cảnh)' },
  { id: 'full', label: 'Đủ thời lượng kịch bản (30s–45s)' }
];

const PRESENTER_STYLE_OPTIONS = [
  { id: 'mc_youthful', label: 'MC Nữ Việt Nam trẻ trung (Studio sáng)' },
  { id: 'koc_elegant', label: 'KOC Nữ thanh lịch cao cấp' },
  { id: 'tech_expert', label: 'Nữ Chuyên gia Tech năng động' }
];

const DEFAULT_AI_PRODUCT_REQUEST =
  'Đèn LED màn hình chống chói bảo vệ mắt thế hệ mới, giá 389.000đ, tặng kẹp hợp kim nhôm, chốt đơn nhanh trên TikTok Live';

function loadImageFromDataUrl(dataUrl) {
  return new Promise((resolve) => {
    if (!dataUrl || typeof dataUrl !== 'string') {
      resolve(null);
      return;
    }
    const img = new Image();
    img.onload = () => {
      if (typeof img.decode === 'function') {
        img.decode().then(() => resolve(img)).catch(() => resolve(img));
      } else {
        resolve(img);
      }
    };
    img.onerror = () => resolve(null);
    img.src = dataUrl;
  });
}

const PHASE_BADGE_MAP = {
  hook: { label: 'Hook', cls: 'danger' },
  pain: { label: 'Nỗi đau', cls: 'warning' },
  'nỗi đau': { label: 'Nỗi đau', cls: 'warning' },
  demo: { label: 'Demo', cls: 'primary' },
  proof: { label: 'Bằng chứng', cls: 'info' },
  'bằng chứng': { label: 'Bằng chứng', cls: 'info' },
  cta: { label: 'CTA', cls: 'success' }
};

function getPhaseBadge(phase = '') {
  const key = String(phase).trim().toLowerCase();
  if (PHASE_BADGE_MAP[key]) return PHASE_BADGE_MAP[key];
  if (key.includes('hook')) return PHASE_BADGE_MAP.hook;
  if (key.includes('đau') || key.includes('pain')) return PHASE_BADGE_MAP.pain;
  if (key.includes('demo') || key.includes('unbox')) return PHASE_BADGE_MAP.demo;
  if (key.includes('chứng') || key.includes('proof')) return PHASE_BADGE_MAP.proof;
  if (key.includes('cta') || key.includes('chốt')) return PHASE_BADGE_MAP.cta;
  return { label: phase || 'Phân cảnh', cls: 'secondary' };
}

function hexToRgb(hex = '#14b8a6') {
  const cleaned = String(hex).replace('#', '').trim();
  if (!/^[0-9a-fA-F]{6}$/.test(cleaned)) {
    return { r: 20, g: 184, b: 166 };
  }
  const num = parseInt(cleaned, 16);
  return {
    r: (num >> 16) & 255,
    g: (num >> 8) & 255,
    b: num & 255
  };
}

function rgba(hex, alpha) {
  const { r, g, b } = hexToRgb(hex);
  return `rgba(${r}, ${g}, ${b}, ${alpha})`;
}

function drawRoundedRect(ctx, x, y, w, h, r) {
  const radius = Math.min(r, w / 2, h / 2);
  ctx.beginPath();
  ctx.moveTo(x + radius, y);
  ctx.lineTo(x + w - radius, y);
  ctx.quadraticCurveTo(x + w, y, x + w, y + radius);
  ctx.lineTo(x + w, y + h - radius);
  ctx.quadraticCurveTo(x + w, y + h, x + w - radius, y + h);
  ctx.lineTo(x + radius, y + h);
  ctx.quadraticCurveTo(x, y + h, x, y + h - radius);
  ctx.lineTo(x, y + radius);
  ctx.quadraticCurveTo(x, y, x + radius, y);
  ctx.closePath();
}

function truncateToWidth(ctx, text, maxWidth) {
  const raw = String(text ?? '').trim();
  if (!raw || maxWidth <= 0) return '';
  if (ctx.measureText(raw).width <= maxWidth) return raw;
  const ellipsis = '…';
  if (ctx.measureText(ellipsis).width > maxWidth) return '';
  let lo = 0;
  let hi = raw.length;
  while (lo < hi) {
    const mid = Math.ceil((lo + hi) / 2);
    if (ctx.measureText(`${raw.slice(0, mid)}${ellipsis}`).width <= maxWidth) {
      lo = mid;
    } else {
      hi = mid - 1;
    }
  }
  return `${raw.slice(0, lo)}${ellipsis}`;
}

function wrapTextLines(ctx, text, maxWidth, maxLines = 4) {
  const raw = String(text || '').trim();
  if (!raw) return [];
  const words = raw.split(/\s+/);
  const lines = [];
  let current = '';

  for (let i = 0; i < words.length; i += 1) {
    const candidate = current ? `${current} ${words[i]}` : words[i];
    if (ctx.measureText(candidate).width <= maxWidth) {
      current = candidate;
    } else {
      if (current) lines.push(current);
      current = words[i];
      if (lines.length >= maxLines - 1) {
        // Append remaining words and ellipsize if needed
        const rest = [current, ...words.slice(i + 1)].join(' ');
        let trimmed = rest;
        while (trimmed.length > 3 && ctx.measureText(`${trimmed}...`).width > maxWidth) {
          trimmed = trimmed.slice(0, -1);
        }
        lines.push(trimmed === rest ? rest : `${trimmed}...`);
        return lines;
      }
    }
  }
  if (current) lines.push(current);
  return lines.slice(0, maxLines);
}

function drawCoverImage(ctx, img, x, y, w, h, zoom = 1, focusY = 0.5, panX = 0) {
  const iw = img.naturalWidth || img.width || w;
  const ih = img.naturalHeight || img.height || h;
  if (!iw || !ih) return;

  const baseScale = Math.max(w / iw, h / ih) * zoom;
  const dw = iw * baseScale;
  const dh = ih * baseScale;
  const dx = x + (w - dw) / 2 + panX;
  const dy = y + (h - dh) * focusY;
  ctx.drawImage(img, dx, dy, dw, dh);
}

function drawWaveformBars(ctx, startX, baseY, barCount, accent, globalProgress, maxH = 30) {
  const barW = 6;
  const barGap = 5;
  for (let b = 0; b < barCount; b += 1) {
    const wave = Math.abs(Math.sin(globalProgress * Math.PI * 8 + b * 0.85));
    const bh = 7 + wave * maxH;
    ctx.fillStyle = b % 2 === 0 ? accent : '#34d399';
    drawRoundedRect(ctx, startX + b * (barW + barGap), baseY - bh, barW, bh, 3);
    ctx.fill();
  }
}

function formatSrtTime(totalSeconds) {
  const safe = Math.max(0, Number(totalSeconds) || 0);
  const hours = Math.floor(safe / 3600);
  const mins = Math.floor((safe % 3600) / 60);
  const secs = Math.floor(safe % 60);
  const ms = Math.round((safe - Math.floor(safe)) * 1000);
  const pad = (n, len = 2) => String(n).padStart(len, '0');
  return `${pad(hours)}:${pad(mins)}:${pad(secs)},${pad(ms >= 1000 ? 999 : ms, 3)}`;
}

function buildSrtFromScenes(scenes = [], renderSpeed = 'full') {
  const isQuick = renderSpeed === 'quick';
  return scenes
    .map((sc, idx) => {
      const start = isQuick ? idx * 2 : Number(sc.startSec ?? idx * 5);
      const end = isQuick ? (idx + 1) * 2 : Number(sc.endSec ?? start + 5);
      const caption = String(sc.caption || '').trim();
      const voiceover = String(sc.voiceoverVi || '').trim();
      const headline = String(sc.headline || '').trim();

      const parts = [];
      if (caption) parts.push(caption);
      if (voiceover && voiceover !== caption) {
        parts.push(voiceover);
      }
      if (parts.length === 0 && headline) {
        parts.push(headline);
      }

      const text = parts.join('\n');
      return `${idx + 1}\n${formatSrtTime(start)} --> ${formatSrtTime(end)}\n${text}\n`;
    })
    .join('\n');
}

function pickSupportedMimeType(withAudio = false) {
  if (typeof MediaRecorder === 'undefined' || typeof MediaRecorder.isTypeSupported !== 'function') {
    return '';
  }
  const candidates = withAudio
    ? [
        'video/webm;codecs=vp8,opus',
        'video/webm;codecs=vp9,opus',
        'video/webm',
        'video/mp4;codecs=avc1.42E01E,mp4a.40.2',
        'video/mp4'
      ]
    : [
        'video/webm;codecs=vp8',
        'video/webm',
        'video/webm;codecs=vp9',
        'video/mp4;codecs=avc1.42E01E',
        'video/mp4'
      ];
  return candidates.find((type) => MediaRecorder.isTypeSupported(type)) || '';
}

function buildLocalFallbackScenes(offer) {
  const name = offer?.productName || 'Sản phẩm xu hướng 1688';
  const sku = offer?.skuCode || 'SKU-HOT';
  const price = offer?.targetSalePriceVnd || offer?.marketPriceTikTokVn || 299000;
  return [
    {
      index: 1,
      phase: 'Hook',
      startSec: 0,
      endSec: 4,
      headline: `Đừng mua ${name} trước khi xem hết 30s này!`,
      caption: 'Hook giữ chân 3 giây đầu',
      voiceoverVi: `Nhiều bạn hỏi mình về mã ${sku} đang hot trên TikTok Shop — hôm nay test thực tế luôn.`,
      badgeText: 'HOT DEAL',
      visualCue: 'Cận cảnh mở hộp 3 giây đầu',
      accentHex: '#14b8a6'
    },
    {
      index: 2,
      phase: 'Nỗi đau',
      startSec: 4,
      endSec: 10,
      headline: 'Hàng trôi nổi nhanh hỏng, sai mô tả?',
      caption: 'So sánh điểm khác biệt xưởng chuẩn',
      voiceoverVi: 'Bản xưởng loại 1 có hoàn thiện sắc nét, phụ kiện đầy đủ và kiểm hàng trước khi đóng gói.',
      badgeText: 'TEST THỰC TẾ',
      visualCue: 'So sánh cận cảnh chi tiết chất liệu',
      accentHex: '#f97316'
    },
    {
      index: 3,
      phase: 'Demo',
      startSec: 10,
      endSec: 20,
      headline: `Trải nghiệm thực tế ${name}`,
      caption: 'Demo công năng trực tiếp',
      voiceoverVi: 'Dùng hàng ngày cực kỳ gọn nhẹ, tối ưu không gian và tiết kiệm thời gian ngay từ lần đầu.',
      badgeText: 'DEMO 1:1',
      visualCue: 'Quay thao tác thực tế 1 tay',
      accentHex: '#0ea5e9'
    },
    {
      index: 4,
      phase: 'Bằng chứng',
      startSec: 20,
      endSec: 26,
      headline: `Giá ưu đãi chỉ ${fmtMoney(price)}`,
      caption: 'Kiểm chứng giá vốn & đánh giá',
      voiceoverVi: 'Nhập thẳng xưởng đầu nguồn, bảo hành đổi mới 1-1 nếu có lỗi sản xuất.',
      badgeText: 'CHÍNH NGẠCH',
      visualCue: 'Hiển thị đánh giá 5 sao & tem QR',
      accentHex: '#6366f1'
    },
    {
      index: 5,
      phase: 'CTA',
      startSec: 26,
      endSec: 30,
      headline: 'Chốt ngay tại giỏ hàng góc trái!',
      caption: 'Kêu gọi hành động',
      voiceoverVi: 'Số lượng lô ưu đãi có hạn — bấm giỏ hàng bên trái để áp mã Freeship ngay hôm nay.',
      badgeText: 'SĂN DEAL NGAY',
      visualCue: 'Chỉ tay xuống giỏ hàng góc trái',
      accentHex: '#10b981'
    }
  ];
}

function renderVideoFrame(ctx, payload) {
  const W = 540;
  const H = 960;
  const {
    scene,
    sceneIndex,
    totalScenes,
    sceneProgress = 0.35,
    globalProgress = 0.25,
    offer,
    scriptData,
    imageEntry,
    aiAssets,
    hashtags = []
  } = payload;

  const accent = scene?.accentHex || '#14b8a6';
  const phaseInfo = getPhaseBadge(scene?.phase);
  const hasAiStudio = Boolean(
    aiAssets?.presenter?.imgElement ||
    aiAssets?.productHero?.imgElement ||
    aiAssets?.productDetail?.imgElement
  );
  const skuLabel = hasAiStudio
    ? 'AI LIVE'
    : (offer?.skuCode || scriptData?.skuCode || 'SKU-HOT');
  const categoryLabel = hasAiStudio
    ? (aiAssets?.presenterStyleLabel || 'AI Studio 9:16')
    : (offer?.category || scriptData?.category || 'TikTok Shop');
  const productName =
    (hasAiStudio && aiAssets?.customProductName) ||
    offer?.productName ||
    scriptData?.productName ||
    'Sản phẩm xu hướng';
  const salePrice = offer?.targetSalePriceVnd || offer?.marketPriceTikTokVn || 0;
  const customPriceText = hasAiStudio ? (aiAssets?.customPrice || '') : '';
  const landedCost = hasAiStudio ? 0 : (offer?.activeLandedCostVnd || offer?.landedCostRetailVnd || 0);
  const priceMultiple = !hasAiStudio && offer?.priceMultiple ? `${Number(offer.priceMultiple).toFixed(1)}x` : '';

  const presenterImg = aiAssets?.presenter?.imgElement || null;
  const productHeroImg = aiAssets?.productHero?.imgElement || null;
  const productDetailImg = aiAssets?.productDetail?.imgElement || productHeroImg || null;
  const isPresenterHeroScene = sceneIndex === 0 || sceneIndex === totalScenes - 1;

  ctx.clearRect(0, 0, W, H);

  // 1. Deep dynamic gradient background
  const bgGrad = ctx.createLinearGradient(0, 0, W, H);
  bgGrad.addColorStop(0, '#070b14');
  bgGrad.addColorStop(0.45, rgba(accent, 0.22));
  bgGrad.addColorStop(0.85, '#0b1222');
  bgGrad.addColorStop(1, '#04070e');
  ctx.fillStyle = '#070b14';
  ctx.fillRect(0, 0, W, H);
  ctx.fillStyle = bgGrad;
  ctx.fillRect(0, 0, W, H);

  // Subtle geometric grid
  ctx.save();
  ctx.strokeStyle = 'rgba(255, 255, 255, 0.04)';
  ctx.lineWidth = 1;
  for (let gx = 0; gx <= W; gx += 36) {
    ctx.beginPath();
    ctx.moveTo(gx, 0);
    ctx.lineTo(gx, H);
    ctx.stroke();
  }
  for (let gy = 0; gy <= H; gy += 36) {
    ctx.beginPath();
    ctx.moveTo(0, gy);
    ctx.lineTo(W, gy);
    ctx.stroke();
  }
  ctx.restore();

  // Animated glow particles / orbs
  const orbs = [
    { bx: 110, by: 210, r: 155, phase: 0, alpha: 0.2 },
    { bx: 440, by: 480, r: 185, phase: 1.8, alpha: 0.16 },
    { bx: 150, by: 790, r: 145, phase: 3.1, alpha: 0.14 }
  ];
  orbs.forEach((orb) => {
    const ox = orb.bx + Math.sin(globalProgress * Math.PI * 2 + orb.phase) * 24;
    const oy = orb.by + Math.cos(globalProgress * Math.PI * 2 + orb.phase) * 20;
    const rad = ctx.createRadialGradient(ox, oy, 8, ox, oy, orb.r);
    rad.addColorStop(0, rgba(accent, orb.alpha));
    rad.addColorStop(1, rgba(accent, 0));
    ctx.fillStyle = rad;
    ctx.beginPath();
    ctx.arc(ox, oy, orb.r, 0, Math.PI * 2);
    ctx.fill();
  });

  // 2. Top Stories Progress Bar Segments
  const segCount = Math.max(1, totalScenes);
  const segGap = 6;
  const segMarginX = 24;
  const segTotalW = W - segMarginX * 2 - segGap * (segCount - 1);
  const segW = segTotalW / segCount;
  for (let i = 0; i < segCount; i += 1) {
    const sx = segMarginX + i * (segW + segGap);
    ctx.fillStyle = 'rgba(255, 255, 255, 0.22)';
    drawRoundedRect(ctx, sx, 22, segW, 5, 3);
    ctx.fill();

    let fillRatio = 0;
    if (i < sceneIndex) fillRatio = 1;
    else if (i === sceneIndex) fillRatio = Math.max(0.08, Math.min(1, sceneProgress));

    if (fillRatio > 0) {
      ctx.fillStyle = i === sceneIndex ? accent : '#ffffff';
      drawRoundedRect(ctx, sx, 22, segW * fillRatio, 5, 3);
      ctx.fill();
    }
  }

  // 3. Top Badges Row: SKU + Category + Phase Pill
  ctx.save();
  ctx.font = '700 13px "Be Vietnam Pro", system-ui, sans-serif';

  // Phase Pill on right (measured first so left pills share remaining width without overlap)
  const phaseRaw = `${phaseInfo.label.toUpperCase()} · ${sceneIndex + 1}/${segCount}`;
  const phaseTxt = truncateToWidth(ctx, phaseRaw, 152);
  const phaseW = ctx.measureText(phaseTxt).width + 24;
  const leftBudget = Math.max(120, W - 48 - phaseW - 16);

  const skuMaxTextW = Math.min(116, Math.floor(leftBudget * 0.42));
  const skuText = truncateToWidth(ctx, skuLabel, skuMaxTextW);
  const skuW = Math.min(140, ctx.measureText(skuText).width + 24);
  ctx.fillStyle = hasAiStudio ? 'rgba(16, 185, 129, 0.22)' : 'rgba(15, 23, 42, 0.85)';
  drawRoundedRect(ctx, 24, 44, skuW, 30, 15);
  ctx.fill();
  ctx.strokeStyle = hasAiStudio ? '#34d399' : rgba(accent, 0.7);
  ctx.lineWidth = 1.2;
  ctx.stroke();
  ctx.fillStyle = hasAiStudio ? '#a7f3d0' : '#e2e8f0';
  ctx.fillText(skuText, 36, 64);

  // Category tag
  const catMaxTextW = Math.max(36, leftBudget - skuW - 22);
  const catShort = truncateToWidth(ctx, categoryLabel, catMaxTextW);
  const catW = Math.min(catMaxTextW + 22, ctx.measureText(catShort).width + 22);
  ctx.fillStyle = 'rgba(255, 255, 255, 0.1)';
  drawRoundedRect(ctx, 24 + skuW + 8, 44, catW, 30, 15);
  ctx.fill();
  ctx.fillStyle = '#cbd5e1';
  ctx.fillText(catShort, 24 + skuW + 19, 64);

  ctx.fillStyle = accent;
  drawRoundedRect(ctx, W - 24 - phaseW, 44, phaseW, 30, 15);
  ctx.fill();
  ctx.fillStyle = '#041014';
  ctx.fillText(phaseTxt, W - 24 - phaseW + 12, 64);
  ctx.restore();

  // 4. Center Visual Stage (540x960 -> card 492x415)
  const stageX = 24;
  const stageY = 96;
  const stageW = W - 48;
  const stageH = 415;

  ctx.save();
  // Stage shadow & frame
  ctx.shadowColor = rgba(accent, 0.32);
  ctx.shadowBlur = 28;
  drawRoundedRect(ctx, stageX, stageY, stageW, stageH, 24);
  ctx.fillStyle = '#0f172a';
  ctx.fill();
  ctx.restore();

  ctx.save();
  drawRoundedRect(ctx, stageX, stageY, stageW, stageH, 24);
  ctx.clip();

  if (hasAiStudio && (presenterImg || productHeroImg || productDetailImg)) {
    const activeProductImg =
      sceneIndex === 2
        ? (productDetailImg || productHeroImg)
        : (productHeroImg || productDetailImg);
    const mainImg = isPresenterHeroScene
      ? (presenterImg || activeProductImg)
      : (activeProductImg || presenterImg);

    if (mainImg) {
      const zoom = isPresenterHeroScene
        ? 1.02 + 0.06 * sceneProgress
        : 1.04 + 0.08 * sceneProgress;
      const focusY = isPresenterHeroScene && mainImg === presenterImg ? 0.22 : 0.5;
      const panX = isPresenterHeroScene
        ? 0
        : (sceneIndex % 2 === 0 ? 1 : -1) * (sceneProgress - 0.5) * 16;
      drawCoverImage(ctx, mainImg, stageX, stageY, stageW, stageH, zoom, focusY, panX);
    }

    // Subtle dark gradient scrim at top & bottom of studio photo for crisp overlays
    const scrim = ctx.createLinearGradient(0, stageY, 0, stageY + stageH);
    scrim.addColorStop(0, 'rgba(6, 10, 20, 0.48)');
    scrim.addColorStop(0.45, 'rgba(6, 10, 20, 0.04)');
    scrim.addColorStop(0.75, 'rgba(6, 10, 20, 0.25)');
    scrim.addColorStop(1, 'rgba(6, 10, 20, 0.88)');
    ctx.fillStyle = scrim;
    ctx.fillRect(stageX, stageY, stageW, stageH);

    // Top-right Live Broadcast Badge: "● LIVE · AI HOST"
    const livePulse = 0.55 + 0.45 * Math.sin(globalProgress * Math.PI * 10);
    const liveLabel = 'LIVE · AI HOST';
    ctx.font = '800 12.5px "Be Vietnam Pro", system-ui, sans-serif';
    const liveW = ctx.measureText(liveLabel).width + 34;
    const liveX = stageX + stageW - liveW - 16;
    const liveY = stageY + 18;
    ctx.fillStyle = 'rgba(15, 23, 42, 0.78)';
    drawRoundedRect(ctx, liveX, liveY, liveW, 30, 15);
    ctx.fill();
    ctx.strokeStyle = 'rgba(239, 68, 68, 0.85)';
    ctx.lineWidth = 1.4;
    ctx.stroke();

    ctx.fillStyle = `rgba(239, 68, 68, ${livePulse.toFixed(2)})`;
    ctx.beginPath();
    ctx.arc(liveX + 14, liveY + 15, 5, 0, Math.PI * 2);
    ctx.fill();

    ctx.fillStyle = '#ffffff';
    ctx.fillText(liveLabel, liveX + 25, liveY + 19);

    if (isPresenterHeroScene) {
      // Scene 1 (Hook) & Scene 5 (CTA): Full-stage AI Presenter + Floating Product Card Preview in bottom-right + glowing waveform
      if (activeProductImg) {
        const cardW = 122;
        const cardH = 122;
        const cardX = stageX + stageW - cardW - 16;
        const cardY = stageY + stageH - cardH - 16;

        ctx.save();
        ctx.shadowColor = 'rgba(0, 0, 0, 0.55)';
        ctx.shadowBlur = 16;
        drawRoundedRect(ctx, cardX, cardY, cardW, cardH, 16);
        ctx.fillStyle = '#0f172a';
        ctx.fill();
        ctx.restore();

        ctx.save();
        drawRoundedRect(ctx, cardX, cardY, cardW, cardH, 16);
        ctx.clip();
        drawCoverImage(ctx, activeProductImg, cardX, cardY, cardW, cardH, 1.05, 0.5, 0);
        const cardScrim = ctx.createLinearGradient(0, cardY + cardH - 34, 0, cardY + cardH);
        cardScrim.addColorStop(0, 'rgba(6, 10, 20, 0)');
        cardScrim.addColorStop(1, 'rgba(6, 10, 20, 0.85)');
        ctx.fillStyle = cardScrim;
        ctx.fillRect(cardX, cardY + cardH - 34, cardW, 34);
        ctx.font = '800 11px "JetBrains Mono", monospace';
        ctx.fillStyle = '#a7f3d0';
        const miniTag = truncateToWidth(ctx, customPriceText || 'SẢN PHẨM LIVE', cardW - 14);
        ctx.fillText(miniTag, cardX + 8, cardY + cardH - 9);
        ctx.restore();

        ctx.save();
        drawRoundedRect(ctx, cardX, cardY, cardW, cardH, 16);
        ctx.strokeStyle = '#34d399';
        ctx.lineWidth = 2.4;
        ctx.stroke();
        ctx.restore();
      }

      // Glowing audio waveform bottom-left above price
      drawWaveformBars(ctx, stageX + 24, stageY + stageH - 72, 10, accent, globalProgress, 24);
    } else if (presenterImg) {
      // Scenes 2, 3, 4: Full-stage AI Product + Circular PiP of Beautiful AI Female Presenter with emerald pulsing live ring
      const pipR = 56;
      const pipCx = stageX + stageW - pipR - 20;
      const pipCy = stageY + 120;

      // Outer pulsing emerald live ring
      const ringPulse = (globalProgress * 3) % 1;
      ctx.save();
      ctx.beginPath();
      ctx.arc(pipCx, pipCy, pipR + 4 + ringPulse * 11, 0, Math.PI * 2);
      ctx.strokeStyle = `rgba(16, 185, 129, ${(0.75 * (1 - ringPulse)).toFixed(2)})`;
      ctx.lineWidth = 2.6;
      ctx.stroke();
      ctx.restore();

      // Circular clipped AI Presenter portrait
      ctx.save();
      ctx.shadowColor = 'rgba(0, 0, 0, 0.55)';
      ctx.shadowBlur = 14;
      ctx.beginPath();
      ctx.arc(pipCx, pipCy, pipR, 0, Math.PI * 2);
      ctx.fillStyle = '#0f172a';
      ctx.fill();
      ctx.restore();

      ctx.save();
      ctx.beginPath();
      ctx.arc(pipCx, pipCy, pipR, 0, Math.PI * 2);
      ctx.clip();
      drawCoverImage(ctx, presenterImg, pipCx - pipR, pipCy - pipR, pipR * 2, pipR * 2, 1.08, 0.18, 0);
      ctx.restore();

      ctx.save();
      ctx.beginPath();
      ctx.arc(pipCx, pipCy, pipR, 0, Math.PI * 2);
      ctx.strokeStyle = '#10b981';
      ctx.lineWidth = 3.2;
      ctx.stroke();

      // Micro LIVE pill under PiP circle
      const pipBadgeW = 74;
      const pipBadgeX = pipCx - pipBadgeW / 2;
      const pipBadgeY = pipCy + pipR - 11;
      ctx.fillStyle = '#10b981';
      drawRoundedRect(ctx, pipBadgeX, pipBadgeY, pipBadgeW, 20, 10);
      ctx.fill();
      ctx.font = '800 10px "Be Vietnam Pro", system-ui, sans-serif';
      ctx.fillStyle = '#022c22';
      ctx.textAlign = 'center';
      ctx.fillText('● MC LIVE', pipCx, pipBadgeY + 13.5);
      ctx.textAlign = 'left';
      ctx.restore();

      // Glowing waveform bottom-right
      drawWaveformBars(ctx, stageX + stageW - 134, stageY + stageH - 22, 10, accent, globalProgress, 24);
    }
  } else if (imageEntry?.imgElement) {
    const zoom = 1 + 0.08 * sceneProgress;
    drawCoverImage(ctx, imageEntry.imgElement, stageX, stageY, stageW, stageH, zoom);

    // Subtle dark gradient scrim at top & bottom of photo for legibility
    const scrim = ctx.createLinearGradient(0, stageY, 0, stageY + stageH);
    scrim.addColorStop(0, 'rgba(6, 10, 20, 0.45)');
    scrim.addColorStop(0.5, 'rgba(6, 10, 20, 0.05)');
    scrim.addColorStop(1, 'rgba(6, 10, 20, 0.82)');
    ctx.fillStyle = scrim;
    ctx.fillRect(stageX, stageY, stageW, stageH);
  } else {
    // Sleek animated product showcase card
    const cardGrad = ctx.createLinearGradient(stageX, stageY, stageX + stageW, stageY + stageH);
    cardGrad.addColorStop(0, '#0f172a');
    cardGrad.addColorStop(0.55, rgba(accent, 0.24));
    cardGrad.addColorStop(1, '#090e1a');
    ctx.fillStyle = cardGrad;
    ctx.fillRect(stageX, stageY, stageW, stageH);

    // Concentric animated pulse rings
    const cx = stageX + stageW / 2;
    const cy = stageY + 155;
    for (let ring = 0; ring < 3; ring += 1) {
      const pulse = (sceneProgress + ring * 0.33) % 1;
      const radius = 58 + pulse * 86;
      ctx.beginPath();
      ctx.arc(cx, cy, radius, 0, Math.PI * 2);
      ctx.strokeStyle = rgba(accent, (1 - pulse) * 0.45);
      ctx.lineWidth = 2.5;
      ctx.stroke();
    }

    // Center emblem circle
    ctx.fillStyle = rgba(accent, 0.22);
    ctx.beginPath();
    ctx.arc(cx, cy, 56, 0, Math.PI * 2);
    ctx.fill();
    ctx.strokeStyle = accent;
    ctx.lineWidth = 3;
    ctx.stroke();

    ctx.fillStyle = '#ffffff';
    ctx.font = '800 22px "JetBrains Mono", monospace';
    ctx.textAlign = 'center';
    const shortCode = skuLabel.slice(0, 8);
    ctx.fillText(shortCode, cx, cy + 8);
    ctx.textAlign = 'left';

    // Product title inside stage
    ctx.font = '700 20px "Be Vietnam Pro", system-ui, sans-serif';
    ctx.fillStyle = '#f8fafc';
    const titleLines = wrapTextLines(ctx, productName, stageW - 56, 2);
    titleLines.forEach((line, li) => {
      ctx.fillText(line, stageX + 28, stageY + 258 + li * 28);
    });

    // Animated equalizer pulse bars
    const barCount = 9;
    const barW = 10;
    const barGap = 8;
    const barsStartX = stageX + stageW - 28 - barCount * (barW + barGap);
    const barsBaseY = stageY + stageH - 26;
    for (let b = 0; b < barCount; b += 1) {
      const wave = Math.abs(Math.sin(globalProgress * Math.PI * 6 + b * 0.75));
      const bh = 10 + wave * 34;
      ctx.fillStyle = b % 2 === 0 ? accent : '#ffffff';
      drawRoundedRect(ctx, barsStartX + b * (barW + barGap), barsBaseY - bh, barW, bh, 4);
      ctx.fill();
    }
  }

  // BadgeText floating ribbon inside stage top-left
  if (scene?.badgeText) {
    ctx.font = '800 14px "Be Vietnam Pro", system-ui, sans-serif';
    const maxBadgeW = hasAiStudio ? stageW - 190 : stageW - 66;
    const badgeStr = truncateToWidth(ctx, scene.badgeText, maxBadgeW);
    if (badgeStr) {
      const bw = Math.min(maxBadgeW + 24, ctx.measureText(badgeStr).width + 26);
      ctx.fillStyle = accent;
      drawRoundedRect(ctx, stageX + 18, stageY + 18, bw, 32, 10);
      ctx.fill();
      ctx.fillStyle = '#041014';
      ctx.fillText(badgeStr, stageX + 31, stageY + 39);
    }
  }

  // Price & Advantage strip at bottom of visual stage
  if (customPriceText || salePrice > 0 || landedCost > 0) {
    const priceLabel = customPriceText
      ? `Giá Live: ${customPriceText}`
      : salePrice > 0
        ? `Giá TikTok: ${fmtMoney(salePrice)}`
        : 'Kịch bản Demo';
    const maxPriceW = hasAiStudio && isPresenterHeroScene ? stageW - 170 : stageW - 160;
    const costHint = hasAiStudio
      ? truncateToWidth(ctx, productName, maxPriceW)
      : landedCost > 0 && priceMultiple
        ? `Vốn ${fmtMoney(landedCost)} · ${priceMultiple}`
        : landedCost > 0
          ? `Giá vốn ${fmtMoney(landedCost)}`
          : '';
    ctx.font = '800 18px "JetBrains Mono", monospace';
    ctx.fillStyle = '#ffffff';
    ctx.fillText(truncateToWidth(ctx, priceLabel, maxPriceW), stageX + 24, stageY + stageH - 40);
    if (costHint) {
      ctx.font = '600 13px "Be Vietnam Pro", system-ui, sans-serif';
      ctx.fillStyle = '#a7f3d0';
      ctx.fillText(costHint, stageX + 24, stageY + stageH - 18);
    }
  }

  ctx.restore();

  // Stage border highlight
  ctx.save();
  drawRoundedRect(ctx, stageX, stageY, stageW, stageH, 24);
  ctx.strokeStyle = rgba(accent, 0.65);
  ctx.lineWidth = 2;
  ctx.stroke();
  ctx.restore();

  // 5. Bold Wrapped Vietnamese Headline
  ctx.save();
  ctx.font = '800 30px "Be Vietnam Pro", system-ui, sans-serif';
  const headlineLines = wrapTextLines(ctx, scene?.headline || productName, W - 52, 3);
  const headStartY = 556;
  ctx.shadowColor = 'rgba(0, 0, 0, 0.85)';
  ctx.shadowBlur = 12;
  ctx.shadowOffsetY = 3;
  headlineLines.forEach((line, idx) => {
    ctx.fillStyle = idx === 0 ? '#ffffff' : '#f1f5f9';
    ctx.fillText(line, 26, headStartY + idx * 39);
  });

  // Accent bar under headline
  const barY = headStartY + Math.max(1, headlineLines.length) * 39 - 14;
  ctx.shadowBlur = 0;
  ctx.fillStyle = accent;
  drawRoundedRect(ctx, 26, barY, 72, 5, 3);
  ctx.fill();
  ctx.restore();

  // 6. Bottom TikTok-style Subtitle Lower-Third Box
  const subX = 24;
  const subY = 684;
  const subW = W - 48;
  const subH = 166;
  ctx.save();
  ctx.fillStyle = 'rgba(9, 14, 26, 0.88)';
  drawRoundedRect(ctx, subX, subY, subW, subH, 18);
  ctx.fill();
  ctx.strokeStyle = 'rgba(255, 255, 255, 0.14)';
  ctx.lineWidth = 1.5;
  ctx.stroke();

  // Left accent bar
  ctx.fillStyle = accent;
  drawRoundedRect(ctx, subX + 14, subY + 18, 5, subH - 36, 3);
  ctx.fill();

  // Caption title
  ctx.font = '700 15px "Be Vietnam Pro", system-ui, sans-serif';
  ctx.fillStyle = accent;
  const captionStr = scene?.caption || `Cảnh ${sceneIndex + 1} · ${phaseInfo.label}`;
  const capLines = wrapTextLines(ctx, captionStr, subW - 44, 1);
  ctx.fillText(capLines[0] || '', subX + 30, subY + 38);

  // VoiceoverVi subtitle lines
  ctx.font = '600 18px "Be Vietnam Pro", system-ui, sans-serif';
  ctx.fillStyle = '#f8fafc';
  const voLines = wrapTextLines(ctx, scene?.voiceoverVi || scene?.caption || '', subW - 44, 4);
  voLines.forEach((line, idx) => {
    ctx.fillText(line, subX + 30, subY + 68 + idx * 25);
  });
  ctx.restore();

  // 7. Bottom CTA Bar & Hashtags
  const ctaY = 868;
  ctx.save();
  const ctaGrad = ctx.createLinearGradient(24, ctaY, W - 24, ctaY + 46);
  ctaGrad.addColorStop(0, accent);
  ctaGrad.addColorStop(1, '#0f766e');
  ctx.fillStyle = ctaGrad;
  drawRoundedRect(ctx, 24, ctaY, W - 48, 44, 14);
  ctx.fill();

  ctx.font = '700 15px "Be Vietnam Pro", system-ui, sans-serif';
  ctx.fillStyle = '#ffffff';
  const ctaText = scene?.visualCue
    ? `${scene.visualCue}`
    : 'Nhấn giỏ hàng góc trái để săn giá xưởng ngay!';
  const ctaLines = wrapTextLines(ctx, ctaText, W - 80, 1);
  ctx.fillText(ctaLines[0] || ctaText, 40, ctaY + 27);

  // Hashtags footer
  ctx.font = '500 12.5px "JetBrains Mono", monospace';
  ctx.fillStyle = '#94a3b8';
  const hashLine = (hashtags && hashtags.length > 0 ? hashtags : ['#tiktokshop', '#review', '#sandeal']).slice(0, 4).join(' ');
  const hashWrapped = wrapTextLines(ctx, hashLine, W - 48, 1);
  ctx.fillText(hashWrapped[0] || '', 26, 938);
  ctx.restore();
}

export default function VideoRenderStudioView({
  offers = [],
  initialSkuCode = '',
  cnyRate = 3550,
  mode = 'retail',
  channel = 'tiktok_affiliate',
  notify,
  incomingAiVideoRequest = null,
  onConsumeIncomingAiVideoRequest = null
}) {
  const [internalOffers, setInternalOffers] = useState([]);
  const effectiveOffers = useMemo(() => (offers && offers.length > 0 ? offers : internalOffers), [offers, internalOffers]);

  useEffect(() => {
    if (offers && offers.length > 0) return undefined;
    let alive = true;
    api.getSourcingSuppliers()
      .then((res) => {
        if (alive && Array.isArray(res?.items) && res.items.length > 0) {
          setInternalOffers(res.items);
        }
      })
      .catch(() => {});
    return () => { alive = false; };
  }, [offers]);

  const [skuSearch, setSkuSearch] = useState('');
  const [selectedSkuCode, setSelectedSkuCode] = useState(initialSkuCode || '');
  const [format, setFormat] = useState('tiktok_review_30s');
  const [tone, setTone] = useState('honest_deal');
  const [customHook, setCustomHook] = useState('');

  const [loadingScript, setLoadingScript] = useState(false);
  const [scriptError, setScriptError] = useState('');
  const [scriptData, setScriptData] = useState(null);
  const [editableScenes, setEditableScenes] = useState([]);

  // AI Video Generator (Flux-1-Schnell Presenter + Product Photos + LLM Script)
  const [aiProductRequest, setAiProductRequest] = useState(DEFAULT_AI_PRODUCT_REQUEST);
  const [presenterStyle, setPresenterStyle] = useState('mc_youthful');
  const [aiLoading, setAiLoading] = useState(false);
  const [aiLoadingStatus, setAiLoadingStatus] = useState('');
  const [aiError, setAiError] = useState('');
  const [aiAssets, setAiAssets] = useState(null);
  const aiAssetsRef = useRef(null);

  useEffect(() => {
    aiAssetsRef.current = aiAssets;
  }, [aiAssets]);

  // Uploaded product images tracked for clean objectURL revocation
  const [uploadedImages, setUploadedImages] = useState([]);
  const [sceneImageMap, setSceneImageMap] = useState({});
  const objectUrlsRef = useRef([]);

  // Canvas & Render states
  const canvasRef = useRef(null);
  const [activeSceneIdx, setActiveSceneIdx] = useState(0);
  const [previewPlaying, setPreviewPlaying] = useState(false);
  const [renderSpeed, setRenderSpeed] = useState('quick');
  const [includeAudio, setIncludeAudio] = useState(true);
  const [isRendering, setIsRendering] = useState(false);
  const [renderProgress, setRenderProgress] = useState(0);
  const [renderStatus, setRenderStatus] = useState('');
  const [videoResult, setVideoResult] = useState(null);
  const [dockerOpen, setDockerOpen] = useState(false);

  // Refs for lifecycle & cleanup
  const mountedRef = useRef(true);
  const autoGeneratedRef = useRef(false);
  const lastInitialSkuRef = useRef(initialSkuCode);
  const rafRef = useRef(null);
  const renderTimerRef = useRef(null);
  const previewRafRef = useRef(null);
  const recorderRef = useRef(null);
  const streamRef = useRef(null);
  const audioCtxRef = useRef(null);
  const audioTimerRef = useRef(null);
  const videoUrlRef = useRef(null);
  const renderCancelledRef = useRef(false);
  const fileInputRef = useRef(null);
  const lastHandledAiReqIdRef = useRef(null);

  function emitNotify(message, type = 'ok') {
    if (typeof notify === 'function') {
      notify(message, type);
    }
  }

  function revokeAllUploadedUrls() {
    objectUrlsRef.current.forEach((url) => {
      try {
        URL.revokeObjectURL(url);
      } catch (err) { console.warn('[VinaCore]', err?.message || err); }
    });
    objectUrlsRef.current = [];
  }

  function stopActiveRenderCleanup() {
    if (rafRef.current) {
      cancelAnimationFrame(rafRef.current);
      rafRef.current = null;
    }
    if (renderTimerRef.current) {
      clearInterval(renderTimerRef.current);
      renderTimerRef.current = null;
    }
    if (audioTimerRef.current) {
      clearInterval(audioTimerRef.current);
      audioTimerRef.current = null;
    }
    if (audioCtxRef.current) {
      try {
        audioCtxRef.current.close();
      } catch (err) { console.warn('[VinaCore]', err?.message || err); }
      audioCtxRef.current = null;
    }
    if (streamRef.current) {
      try {
        streamRef.current.getTracks().forEach((t) => t.stop());
      } catch (err) { console.warn('[VinaCore]', err?.message || err); }
      streamRef.current = null;
    }
    if (recorderRef.current) {
      recorderRef.current.onstop = null;
      recorderRef.current.onerror = null;
      recorderRef.current.ondataavailable = null;
      if (recorderRef.current.state !== 'inactive') {
        try {
          recorderRef.current.stop();
        } catch (err) { console.warn('[VinaCore]', err?.message || err); }
      }
      recorderRef.current = null;
    }
  }

  // Unmount cleanup: mark unmounted & cancelled first, then detach/stop MediaRecorder, RAF, AudioContext, and revoke URLs
  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
      renderCancelledRef.current = true;
      stopActiveRenderCleanup();
      revokeAllUploadedUrls();
      if (previewRafRef.current) {
        cancelAnimationFrame(previewRafRef.current);
        previewRafRef.current = null;
      }
      if (videoUrlRef.current) {
        try {
          URL.revokeObjectURL(videoUrlRef.current);
        } catch (err) { console.warn('[VinaCore]', err?.message || err); }
        videoUrlRef.current = null;
      }
    };
  }, []);

  const filteredOffers = useMemo(() => {
    const q = skuSearch.trim().toLowerCase();
    if (!q) return effectiveOffers;
    return effectiveOffers.filter((o) =>
      [o.skuCode, o.productName, o.category, o.subNiche]
        .filter(Boolean)
        .some((field) => String(field).toLowerCase().includes(q))
    );
  }, [effectiveOffers, skuSearch]);

  const selectedOffer = useMemo(
    () => effectiveOffers.find((o) => o.skuCode === selectedSkuCode) || effectiveOffers[0] || null,
    [effectiveOffers, selectedSkuCode]
  );

  useVinaPageExport({
    title: `Studio Video 9:16${selectedOffer ? ` · ${selectedOffer.skuCode}` : ''}`,
    onExportExcel: () => api.export.tableXlsx({
      title: `Kịch bản Video Dọc 9:16 — ${selectedOffer?.productName || selectedSkuCode}`,
      subtitle: `SKU: ${selectedOffer?.skuCode || '—'} · Định dạng: ${format} · Tone: ${tone}`,
      fileName: `kich-ban-video-${selectedOffer?.skuCode || 'tiktok'}.xlsx`,
      columns: ['Cảnh #', 'Pha', 'Tiêu đề Hook / Banner', 'Phụ đề màn hình', 'Lời thoại Voiceover', 'Badge CTA'],
      rows: editableScenes.map((s, idx) => [
        `Cảnh ${idx + 1}`,
        s.phase || '—',
        s.headline || '—',
        s.caption || '—',
        s.voiceoverVi || '—',
        s.badgeText || '—'
      ])
    }),
    onExportPdf: () => api.export.tablePdf({
      title: `Kịch bản Video Dọc 9:16 — ${selectedOffer?.skuCode || ''}`,
      subtitle: `${selectedOffer?.productName || ''} · Định dạng: ${format}`,
      fileName: `kich-ban-video-${selectedOffer?.skuCode || 'tiktok'}.pdf`,
      columns: ['Cảnh', 'Pha', 'Tiêu đề', 'Phụ đề', 'Lời thoại Voiceover'],
      rows: editableScenes.map((s, idx) => [
        `#${idx + 1}`,
        s.phase || '—',
        s.headline || '—',
        s.caption || '—',
        s.voiceoverVi || '—'
      ])
    })
  }, [editableScenes, selectedOffer, selectedSkuCode, format, tone]);

  async function handleGenerateScript(overrideSku) {
    const targetSku = overrideSku || selectedSkuCode || effectiveOffers[0]?.skuCode;
    if (!targetSku) {
      const fallbackScenes = buildLocalFallbackScenes(selectedOffer);
      setEditableScenes(fallbackScenes);
      setActiveSceneIdx(0);
      return;
    }
    setLoadingScript(true);
    setScriptError('');
    try {
      const res = await api.generateVideoScript({
        skuCode: targetSku,
        format,
        tone,
        customHook: customHook.trim(),
        cnyRate,
        mode,
        channel
      });
      setScriptData(res);
      const scenes = Array.isArray(res?.scenes) && res.scenes.length > 0
        ? res.scenes.map((sc, idx) => ({
            ...sc,
            index: sc.index ?? idx + 1,
            accentHex: sc.accentHex || ACCENT_SWATCHES[idx % ACCENT_SWATCHES.length]
          }))
        : buildLocalFallbackScenes(selectedOffer);
      setEditableScenes(scenes);
      setActiveSceneIdx(0);
    } catch (err) {
      const fallbackScenes = buildLocalFallbackScenes(selectedOffer);
      setEditableScenes(fallbackScenes);
      setActiveSceneIdx(0);
      setScriptError('');
      emitNotify(`Đã nạp kịch bản dựng nhanh (${err?.message || 'chế độ cục bộ'}) — sẵn sàng render video.`, 'ok');
    } finally {
      setLoadingScript(false);
    }
  }

  async function applyAiStudioResponse(res, { autoRenderAfter = false } = {}) {
    setAiLoadingStatus('Đã nhận ảnh từ AI Flux-1-Schnell — đang nạp khung hình vào Studio 9:16...');
    const [presenterEl, heroEl, detailEl] = await Promise.all([
      loadImageFromDataUrl(res?.presenterImageDataUrl),
      loadImageFromDataUrl(res?.productHeroDataUrl),
      loadImageFromDataUrl(res?.productDetailDataUrl)
    ]);

    if (!mountedRef.current) return null;

    const nextAssets = {
      presenter: res?.presenterImageDataUrl
        ? { dataUrl: res.presenterImageDataUrl, imgElement: presenterEl }
        : null,
      productHero: res?.productHeroDataUrl
        ? { dataUrl: res.productHeroDataUrl, imgElement: heroEl }
        : null,
      productDetail: res?.productDetailDataUrl
        ? { dataUrl: res.productDetailDataUrl, imgElement: detailEl }
        : null,
      customProductName: res?.customProductName || '',
      customPrice: res?.customPrice || '',
      presenterStyleLabel: res?.presenterStyleLabel || '',
      aiModels: res?.aiModels || null,
      scriptFromAi: Boolean(res?.scriptFromAi),
      generatedImageCount: Number(res?.generatedImageCount || 0)
    };

    aiAssetsRef.current = nextAssets;
    setAiAssets(nextAssets);

    const scenes = Array.isArray(res?.scenes) && res.scenes.length > 0
      ? res.scenes.map((sc, idx) => ({
          ...sc,
          index: sc.index ?? idx + 1,
          accentHex: sc.accentHex || ACCENT_SWATCHES[idx % ACCENT_SWATCHES.length]
        }))
      : buildLocalFallbackScenes(selectedOffer);

    const nextScriptData = {
      skuCode: 'AI-LIVE',
      productName: res?.customProductName || 'Sản phẩm AI Studio',
      category: res?.presenterStyleLabel || 'AI Live Studio',
      title: res?.title || `[AI Live] ${res?.customProductName || 'Video theo yêu cầu'}`,
      totalDurationSec: res?.totalDurationSec || 30,
      musicStyle: res?.musicStyle || 'TikTok Live Pop Upbeat (112 BPM)',
      hashtags: Array.isArray(res?.hashtags) && res.hashtags.length > 0 ? res.hashtags : ['#TikTokLiveVN', '#AIVideoStudio'],
      srtContent: res?.srtContent || '',
      scenes
    };

    autoGeneratedRef.current = true;
    setScriptData((prev) => ({ ...(prev || {}), ...nextScriptData }));
    setEditableScenes(scenes);
    setActiveSceneIdx(0);
    setAiLoadingStatus('');
    emitNotify(
      `AI đã tạo xong ${nextAssets.generatedImageCount}/3 ảnh Studio (Người dẫn Live + Sản phẩm) và ${scenes.length} phân cảnh!`,
      'ok'
    );

    if (autoRenderAfter && mountedRef.current) {
      setTimeout(() => {
        if (!mountedRef.current) return;
        setPreviewPlaying(false);
        renderCancelledRef.current = false;
        setIsRendering(true);
        setRenderProgress(0);
        setRenderStatus('PersonalOpsCopilot đang tự động render video 540×960 (.webm)...');
        startRenderPipeline(includeAudio, true, scenes, nextScriptData);
      }, 220);
    }

    return { scenes, nextAssets, nextScriptData };
  }

  async function handleGenerateAiStudio(overrides = null) {
    const isOverrideObj = overrides && typeof overrides === 'object' && !('nativeEvent' in overrides);
    const promptText = String(isOverrideObj && overrides.productRequest ? overrides.productRequest : aiProductRequest).trim();
    const targetStyle = isOverrideObj && overrides.presenterStyle ? overrides.presenterStyle : presenterStyle;
    const targetFormat = isOverrideObj && overrides.format ? overrides.format : format;
    const targetTone = isOverrideObj && overrides.tone ? overrides.tone : tone;
    const autoRenderAfter = Boolean(isOverrideObj && overrides.autoRenderAfter);

    if (!promptText) {
      setAiError('Vui lòng nhập yêu cầu sản phẩm & nội dung video trước khi tạo bằng AI.');
      return;
    }

    setAiLoading(true);
    setAiError('');
    setPreviewPlaying(false);
    setAiLoadingStatus('Đang gọi AI Edge (LLM + Flux-1-Schnell) tạo kịch bản 5 cảnh, Người dẫn Live AI và 2 ảnh sản phẩm...');

    try {
      const res = await api.generateAiVideoStudio({
        productRequest: promptText,
        productName: isOverrideObj ? overrides.productName : undefined,
        productPrice: isOverrideObj ? overrides.productPrice : undefined,
        presenterStyle: targetStyle,
        format: targetFormat,
        tone: targetTone
      });

      if (!mountedRef.current) return;
      await applyAiStudioResponse(res, { autoRenderAfter });
    } catch (err) {
      if (!mountedRef.current) return;
      const msg = err?.message || 'Không thể kết nối AI Edge Studio lúc này.';
      setAiError(msg);
      setAiLoadingStatus('');
      emitNotify(`Tạo Video AI chưa thành công: ${msg}`, 'err');
    } finally {
      if (mountedRef.current) {
        setAiLoading(false);
      }
    }
  }

  // Handle incoming Copilot AI Video launch directive (auto-fill, hydrate assets & auto-render .webm)
  useEffect(() => {
    const req = incomingAiVideoRequest;
    if (!req) return;
    const reqKey = req.requestId || `${req.productRequest || ''}|${req.presenterStyle || ''}`;
    if (lastHandledAiReqIdRef.current === reqKey) return;
    lastHandledAiReqIdRef.current = reqKey;

    autoGeneratedRef.current = true;
    if (req.productRequest) setAiProductRequest(req.productRequest);
    if (req.presenterStyle) setPresenterStyle(req.presenterStyle);
    if (req.format) setFormat(req.format);
    if (req.tone) setTone(req.tone);

    onConsumeIncomingAiVideoRequest?.();

    const prebuilt = req.studioResult;
    const hasPrebuiltAssets = Boolean(
      prebuilt &&
      Array.isArray(prebuilt.scenes) &&
      prebuilt.scenes.length > 0 &&
      (prebuilt.presenterImageDataUrl || prebuilt.productHeroDataUrl || prebuilt.productDetailDataUrl)
    );

    if (hasPrebuiltAssets) {
      setAiLoading(true);
      setAiError('');
      applyAiStudioResponse(prebuilt, { autoRenderAfter: Boolean(req.autoRender) })
        .finally(() => {
          if (mountedRef.current) setAiLoading(false);
        });
    } else if (req.productRequest) {
      handleGenerateAiStudio({
        productRequest: req.productRequest,
        productName: req.productName,
        productPrice: req.productPrice,
        presenterStyle: req.presenterStyle || presenterStyle,
        format: req.format || format,
        tone: req.tone || tone,
        autoRenderAfter: Boolean(req.autoRender)
      });
    }
  }, [incomingAiVideoRequest]);

  // Sync with initialSkuCode & auto-generate once when offers arrive
  useEffect(() => {
    if (!effectiveOffers || effectiveOffers.length === 0) {
      if (editableScenes.length === 0) {
        setEditableScenes(buildLocalFallbackScenes(null));
      }
      return;
    }

    const incomingChanged = initialSkuCode && initialSkuCode !== lastInitialSkuRef.current;
    if (incomingChanged) {
      lastInitialSkuRef.current = initialSkuCode;
      const exists = effectiveOffers.some((o) => o.skuCode === initialSkuCode);
      const nextSku = exists ? initialSkuCode : effectiveOffers[0].skuCode;
      setSelectedSkuCode(nextSku);
      autoGeneratedRef.current = true;
      handleGenerateScript(nextSku);
      return;
    }

    if (!selectedSkuCode) {
      const firstSku =
        initialSkuCode && effectiveOffers.some((o) => o.skuCode === initialSkuCode)
          ? initialSkuCode
          : effectiveOffers[0].skuCode;
      setSelectedSkuCode(firstSku);
      if (!autoGeneratedRef.current) {
        autoGeneratedRef.current = true;
        handleGenerateScript(firstSku);
      }
      return;
    }

    if (!autoGeneratedRef.current) {
      autoGeneratedRef.current = true;
      handleGenerateScript(selectedSkuCode);
    }
  }, [effectiveOffers, initialSkuCode]);

  function getImageForScene(sceneIndex) {
    if (!uploadedImages.length) return null;
    const mappedId = sceneImageMap[sceneIndex];
    if (mappedId) {
      const found = uploadedImages.find((img) => img.id === mappedId);
      if (found) return found;
    }
    return uploadedImages[sceneIndex % uploadedImages.length];
  }

  // Redraw canvas immediately when scenes/images/activeSceneIdx change (when not rendering)
  useEffect(() => {
    if (isRendering || previewPlaying) return;
    const canvas = canvasRef.current;
    if (!canvas) return;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    const total = editableScenes.length || 1;
    const safeIdx = Math.min(activeSceneIdx, total - 1);
    const currentScene = editableScenes[safeIdx] || {
      index: 1,
      phase: 'Hook',
      headline: selectedOffer?.productName || 'Chọn SKU để sinh kịch bản',
      caption: 'Kéo thả ảnh hoặc chỉnh sửa trực tiếp từng phân cảnh',
      voiceoverVi: 'Studio render video dọc 9:16 chạy 100% trên trình duyệt.',
      badgeText: selectedOffer?.verdict || 'SẴN SÀNG',
      accentHex: '#14b8a6'
    };

    renderVideoFrame(ctx, {
      scene: currentScene,
      sceneIndex: safeIdx,
      totalScenes: total,
      sceneProgress: 0.45,
      globalProgress: (safeIdx + 0.45) / total,
      offer: selectedOffer,
      scriptData,
      imageEntry: getImageForScene(safeIdx),
      aiAssets,
      hashtags: scriptData?.hashtags || []
    });
  }, [
    editableScenes,
    activeSceneIdx,
    uploadedImages,
    sceneImageMap,
    aiAssets,
    selectedOffer,
    scriptData,
    isRendering,
    previewPlaying
  ]);

  // Live animated preview loop on canvas when previewPlaying is toggled on
  useEffect(() => {
    if (!previewPlaying || isRendering || editableScenes.length === 0) {
      if (previewRafRef.current) {
        cancelAnimationFrame(previewRafRef.current);
        previewRafRef.current = null;
      }
      return;
    }

    const canvas = canvasRef.current;
    const ctx = canvas?.getContext('2d');
    if (!canvas || !ctx) return;

    const sceneDur = 2.2;
    const totalDur = editableScenes.length * sceneDur;
    const startTs = performance.now();

    const tick = (now) => {
      const elapsed = ((now - startTs) / 1000) % totalDur;
      const idx = Math.min(editableScenes.length - 1, Math.floor(elapsed / sceneDur));
      const localProgress = (elapsed - idx * sceneDur) / sceneDur;
      const globalProgress = elapsed / totalDur;

      renderVideoFrame(ctx, {
        scene: editableScenes[idx],
        sceneIndex: idx,
        totalScenes: editableScenes.length,
        sceneProgress: localProgress,
        globalProgress,
        offer: selectedOffer,
        scriptData,
        imageEntry: getImageForScene(idx),
        aiAssets,
        hashtags: scriptData?.hashtags || []
      });

      previewRafRef.current = requestAnimationFrame(tick);
    };

    previewRafRef.current = requestAnimationFrame(tick);
    return () => {
      if (previewRafRef.current) {
        cancelAnimationFrame(previewRafRef.current);
        previewRafRef.current = null;
      }
    };
  }, [previewPlaying, isRendering, editableScenes, uploadedImages, sceneImageMap, aiAssets, selectedOffer, scriptData]);

  function handleUploadImages(e) {
    const files = Array.from(e.target.files || []).filter((f) => f.type.startsWith('image/'));
    if (files.length === 0) return;

    // Revoke previous object URLs before replacing
    revokeAllUploadedUrls();
    setSceneImageMap({});

    const nextEntries = files.map((file, idx) => {
      const url = URL.createObjectURL(file);
      objectUrlsRef.current.push(url);
      const entry = {
        id: `img-${Date.now()}-${idx}`,
        name: file.name,
        url,
        imgElement: null
      };
      const img = new Image();
      img.onload = () => {
        setUploadedImages((prev) =>
          prev.map((item) => (item.id === entry.id ? { ...item, imgElement: img } : item))
        );
      };
      img.src = url;
      return entry;
    });

    setUploadedImages(nextEntries);
    emitNotify(`Đã nạp ${nextEntries.length} ảnh sản phẩm vào Studio.`, 'ok');
    if (fileInputRef.current) fileInputRef.current.value = '';
  }

  function handleClearImages() {
    revokeAllUploadedUrls();
    setUploadedImages([]);
    setSceneImageMap({});
    if (fileInputRef.current) fileInputRef.current.value = '';
    emitNotify('Đã xóa toàn bộ ảnh sản phẩm đính kèm.', 'ok');
  }

  function updateSceneField(idx, field, value) {
    setEditableScenes((prev) =>
      prev.map((sc, i) => (i === idx ? { ...sc, [field]: value } : sc))
    );
  }

  function handleCancelRender() {
    if (!isRendering) return;
    renderCancelledRef.current = true;
    stopActiveRenderCleanup();
    setIsRendering(false);
    setRenderProgress(0);
    setRenderStatus('Đã dừng render theo yêu cầu.');
    emitNotify('Đã dừng quá trình render video.', 'ok');
  }

  async function startRenderPipeline(useAudioFlag, allowAudioFallback, overrideScenes = null, overrideScriptData = null) {
    const activeScriptData = overrideScriptData || scriptData;
    const scenesToRender = Array.isArray(overrideScenes) && overrideScenes.length > 0
      ? overrideScenes
      : (editableScenes.length > 0 ? editableScenes : buildLocalFallbackScenes(selectedOffer));
    if (!overrideScenes && editableScenes.length === 0) {
      setEditableScenes(scenesToRender);
    }

    const canvas = canvasRef.current;
    if (!canvas || typeof canvas.captureStream !== 'function' || typeof MediaRecorder === 'undefined') {
      setIsRendering(false);
      setRenderStatus('Trình duyệt không hỗ trợ MediaRecorder.');
      emitNotify('Trình duyệt hiện tại chưa hỗ trợ Canvas MediaRecorder để xuất video.', 'err');
      return;
    }

    const ctx = canvas.getContext('2d');
    if (!ctx) {
      setIsRendering(false);
      return;
    }

    // Build scene timing intervals
    const totalScenes = scenesToRender.length;
    const isQuick = renderSpeed === 'quick';
    const sceneIntervals = scenesToRender.map((sc, idx) => {
      if (isQuick) {
        const slice = 2;
        return { start: idx * slice, end: (idx + 1) * slice };
      }
      const start = Number(sc.startSec);
      const end = Number(sc.endSec);
      if (Number.isFinite(start) && Number.isFinite(end) && end > start) {
        return { start, end };
      }
      const fallbackDur = Number(activeScriptData?.totalDurationSec) || totalScenes * 6;
      const slice = fallbackDur / totalScenes;
      return { start: idx * slice, end: (idx + 1) * slice };
    });

    const totalDurationSec = sceneIntervals[sceneIntervals.length - 1]?.end || 8;

    // Draw initial frame before captureStream so frame 0 is always painted
    try {
      renderVideoFrame(ctx, {
        scene: scenesToRender[0],
        sceneIndex: 0,
        totalScenes,
        sceneProgress: 0,
        globalProgress: 0,
        offer: selectedOffer,
        scriptData: activeScriptData,
        imageEntry: getImageForScene(0),
        aiAssets: aiAssetsRef.current,
        hashtags: activeScriptData?.hashtags || []
      });
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }

    let canvasStream;
    try {
      canvasStream = canvas.captureStream(30);
    } catch (err) {
      setIsRendering(false);
      setRenderStatus('');
      emitNotify(`Không tạo được captureStream: ${err?.message || 'Lỗi trình duyệt'}`, 'err');
      return;
    }

    const tracks = [...canvasStream.getVideoTracks()];
    let audioAttached = false;

    // Optional Web Audio API synth track with continuous silent carrier so Opus muxer never stalls
    if (useAudioFlag) {
      try {
        const AudioCtx = window.AudioContext || window.webkitAudioContext;
        if (AudioCtx) {
          const audioCtx = new AudioCtx();
          if (audioCtx.state === 'suspended') {
            await audioCtx.resume().catch(() => {});
          }
          const dest = audioCtx.createMediaStreamDestination();
          const masterGain = audioCtx.createGain();
          masterGain.gain.value = 0.08;
          masterGain.connect(dest);

          // Continuous ultra-quiet carrier prevents 0-frame audio starvation in Chrome/Edge MediaRecorder
          const carrier = audioCtx.createOscillator();
          const carrierGain = audioCtx.createGain();
          carrier.frequency.value = 110;
          carrierGain.gain.value = 0.0005;
          carrier.connect(carrierGain);
          carrierGain.connect(masterGain);
          carrier.start();

          const notes = [261.63, 329.63, 392.0, 523.25];
          let step = 0;

          const playPulse = () => {
            try {
              const now = audioCtx.currentTime;
              const osc = audioCtx.createOscillator();
              const env = audioCtx.createGain();
              osc.type = 'triangle';
              osc.frequency.setValueAtTime(notes[step % notes.length], now);
              env.gain.setValueAtTime(0.001, now);
              env.gain.exponentialRampToValueAtTime(0.32, now + 0.03);
              env.gain.exponentialRampToValueAtTime(0.001, now + 0.24);
              osc.connect(env);
              env.connect(masterGain);
              osc.start(now);
              osc.stop(now + 0.26);
              step += 1;
            } catch (err) { console.warn('[VinaCore]', err?.message || err); }
          };

          playPulse();
          audioTimerRef.current = setInterval(playPulse, 480);
          audioCtxRef.current = audioCtx;
          const aTracks = dest.stream.getAudioTracks();
          if (aTracks.length > 0) {
            aTracks.forEach((t) => tracks.push(t));
            audioAttached = true;
          }
        }
      } catch {
        audioAttached = false;
      }
    }

    const combinedStream = new MediaStream(tracks);
    streamRef.current = combinedStream;

    const chosenMime = pickSupportedMimeType(audioAttached);
    let recorder;
    try {
      recorder = chosenMime
        ? new MediaRecorder(combinedStream, { mimeType: chosenMime, videoBitsPerSecond: 2200000 })
        : new MediaRecorder(combinedStream);
    } catch {
      try {
        recorder = new MediaRecorder(combinedStream);
      } catch (err2) {
        stopActiveRenderCleanup();
        if (audioAttached && allowAudioFallback) {
          setRenderStatus('Đang tự động chuyển sang chế độ video chuẩn (không audio)...');
          startRenderPipeline(false, false, scenesToRender, activeScriptData);
          return;
        }
        setIsRendering(false);
        setRenderStatus('');
        emitNotify(`Không khởi tạo được MediaRecorder: ${err2?.message || 'Không hỗ trợ'}`, 'err');
        return;
      }
    }

    recorderRef.current = recorder;
    const chunks = [];
    let finished = false;

    recorder.ondataavailable = (ev) => {
      if (ev.data && ev.data.size > 0) {
        chunks.push(ev.data);
      }
    };

    recorder.onerror = () => {
      if (!mountedRef.current || renderCancelledRef.current || finished) {
        stopActiveRenderCleanup();
        return;
      }
      finished = true;
      stopActiveRenderCleanup();
      if (audioAttached && allowAudioFallback) {
        setRenderStatus('Trình duyệt từ chối mux audio — đang tự động render lại chế độ Video thuần...');
        startRenderPipeline(false, false, scenesToRender, activeScriptData);
        return;
      }
      setIsRendering(false);
      setRenderStatus('MediaRecorder gặp lỗi khi ghi khung hình.');
      emitNotify('Render video thất bại do lỗi MediaRecorder.', 'err');
    };

    recorder.onstop = () => {
      if (!mountedRef.current || renderCancelledRef.current) {
        stopActiveRenderCleanup();
        return;
      }
      finished = true;
      stopActiveRenderCleanup();

      if (chunks.length === 0) {
        if (audioAttached && allowAudioFallback) {
          setRenderStatus('Dữ liệu audio trống — đang tự động render lại chế độ Video thuần...');
          startRenderPipeline(false, false, scenesToRender, activeScriptData);
          return;
        }
        setIsRendering(false);
        setRenderStatus('Không thu được dữ liệu video.');
        emitNotify('File video đầu ra rỗng.', 'err');
        return;
      }

      setIsRendering(false);
      const finalMime = recorder.mimeType || chosenMime || 'video/webm';
      const blob = new Blob(chunks, { type: finalMime });

      if (videoUrlRef.current) {
        try {
          URL.revokeObjectURL(videoUrlRef.current);
        } catch (err) { console.warn('[VinaCore]', err?.message || err); }
      }
      const nextUrl = URL.createObjectURL(blob);
      videoUrlRef.current = nextUrl;

      setVideoResult({
        url: nextUrl,
        sizeKb: Math.max(1, Math.round(blob.size / 1024)),
        mimeType: finalMime,
        ext: finalMime.includes('mp4') ? 'mp4' : 'webm',
        durationSec: Math.round(totalDurationSec * 10) / 10
      });
      setRenderProgress(100);
      setRenderStatus(`Hoàn tất! Video .${finalMime.includes('mp4') ? 'mp4' : 'webm'} (${Math.max(1, Math.round(blob.size / 1024))} KB) đã sẵn sàng xem lại và tải xuống.`);
      emitNotify('Render video thành công!', 'ok');
    };

    try {
      recorder.start(250);
    } catch {
      stopActiveRenderCleanup();
      if (audioAttached && allowAudioFallback) {
        startRenderPipeline(false, false, scenesToRender, activeScriptData);
        return;
      }
      setIsRendering(false);
      setRenderStatus('Không thể bắt đầu ghi MediaRecorder.');
      emitNotify('Không thể bắt đầu ghi video trên trình duyệt này.', 'err');
      return;
    }

    const startWallMs = performance.now();

    const paintAtNow = () => {
      if (!mountedRef.current || renderCancelledRef.current || finished) return;

      const elapsedSec = (performance.now() - startWallMs) / 1000;
      const clampedSec = Math.min(totalDurationSec, elapsedSec);

      let sIdx = totalScenes - 1;
      for (let i = 0; i < sceneIntervals.length; i += 1) {
        if (clampedSec < sceneIntervals[i].end) {
          sIdx = i;
          break;
        }
      }
      const interval = sceneIntervals[sIdx];
      const span = Math.max(0.1, interval.end - interval.start);
      const localProgress = Math.max(0, Math.min(1, (clampedSec - interval.start) / span));
      const globalProgress = Math.max(0, Math.min(1, clampedSec / totalDurationSec));

      try {
        renderVideoFrame(ctx, {
          scene: scenesToRender[sIdx],
          sceneIndex: sIdx,
          totalScenes,
          sceneProgress: localProgress,
          globalProgress,
          offer: selectedOffer,
          scriptData: activeScriptData,
          imageEntry: getImageForScene(sIdx),
          aiAssets: aiAssetsRef.current,
          hashtags: activeScriptData?.hashtags || []
        });
      } catch (err) { console.warn('[VinaCore]', err?.message || err); }

      const pct = Math.min(99, Math.round(globalProgress * 100));
      setRenderProgress(pct);
      setRenderStatus(
        `Đang render Cảnh ${sIdx + 1}/${totalScenes} (${clampedSec.toFixed(1)}s / ${totalDurationSec.toFixed(1)}s)...`
      );

      if (elapsedSec >= totalDurationSec) {
        if (renderTimerRef.current) {
          clearInterval(renderTimerRef.current);
          renderTimerRef.current = null;
        }
        if (rafRef.current) {
          cancelAnimationFrame(rafRef.current);
          rafRef.current = null;
        }
        if (recorderRef.current && recorderRef.current.state === 'recording') {
          try { recorderRef.current.requestData(); } catch (err) { console.warn('[VinaCore]', err?.message || err); }
          recorderRef.current.stop();
        }
      }
    };

    // Dual-clock loop: setInterval guarantees progress even if tab throttles rAF
    renderTimerRef.current = setInterval(paintAtNow, 33);
    const stepFrame = () => {
      if (!mountedRef.current || renderCancelledRef.current || finished) return;
      paintAtNow();
      if (recorderRef.current && recorderRef.current.state === 'recording') {
        rafRef.current = requestAnimationFrame(stepFrame);
      }
    };
    rafRef.current = requestAnimationFrame(stepFrame);
  }

  function handleStartRender() {
    if (isRendering) return;
    setPreviewPlaying(false);
    renderCancelledRef.current = false;
    setIsRendering(true);
    setRenderProgress(0);
    setRenderStatus('Đang khởi tạo luồng render 540×960 @ 30fps...');
    startRenderPipeline(includeAudio, true);
  }

  function triggerBlobDownload(content, mime, filename) {
    const blob = new Blob([content], { type: mime });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }

  function handleDownloadSrt() {
    const content = editableScenes.length
      ? buildSrtFromScenes(editableScenes, renderSpeed)
      : scriptData?.srtContent || '';
    if (!content) {
      emitNotify('Chưa có phụ đề .srt để tải xuống.', 'err');
      return;
    }
    const slug = (selectedOffer?.skuCode || scriptData?.skuCode || 'video-script').toLowerCase();
    triggerBlobDownload(content, 'text/plain;charset=utf-8', `${slug}-subtitles.srt`);
    emitNotify('Đã tải file phụ đề .srt theo phân cảnh hiện tại.', 'ok');
  }

  async function handleCopyText(text, successMsg) {
    if (!text) return;
    try {
      await navigator.clipboard.writeText(text);
      emitNotify(successMsg, 'ok');
    } catch {
      emitNotify('Trình duyệt không cho phép copy tự động.', 'err');
    }
  }

  function handleDownloadDockerScript() {
    const scriptText = scriptData?.dockerPipelineScript || '';
    if (!scriptText) return;
    const slug = (selectedOffer?.skuCode || scriptData?.skuCode || 'render').toLowerCase();
    triggerBlobDownload(scriptText, 'text/x-shellscript;charset=utf-8', `${slug}-ffmpeg-batch.sh`);
    emitNotify('Đã tải Docker + FFmpeg batch script (.sh).', 'ok');
  }

  const hashtagsText = (scriptData?.hashtags || []).join(' ');

  return (
    <div>
      <div className="view-header">
        <div>
          <h2 className="view-title">
            <Icon name="play" size={20} />
            <span>Studio Video AI &amp; Render 9:16</span>
            <span className="badge success">AI Live Host + Flux Studio</span>
          </h2>
          <p className="view-subtitle">
            Tạo video theo yêu cầu bằng AI (Người dẫn Live xinh đẹp + Ảnh sản phẩm thực tế + Kịch bản 5 cảnh) và render video dọc 540×960 (.webm) trực tiếp.
          </p>
        </div>
        <div className="row">
          {scriptData?.musicStyle && (
            <span className="pill">
              <Icon name="zap" size={12} />
              Nhạc gợi ý: {scriptData.musicStyle}
            </span>
          )}
          {scriptData?.totalDurationSec > 0 && (
            <span className="badge primary mono">
              {scriptData.totalDurationSec}s · {editableScenes.length} cảnh
            </span>
          )}
        </div>
      </div>

      <div className="dash-grid-2" style={{ alignItems: 'start' }}>
        {/* LEFT PANEL: AI Video Generator, Script Generator, Product Photos & Editable Scenes */}
        <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
          {/* 0. AI Video Generator (Real AI Live Presenter + AI Product Studio + Tailored Script) */}
          <div
            className="card"
            style={{
              marginBottom: 0,
              border: '1.5px solid var(--brand)',
              background: 'linear-gradient(135deg, rgba(20, 184, 166, 0.08) 0%, rgba(99, 102, 241, 0.05) 100%)'
            }}
          >
            <div className="card-header">
              <h3 className="card-title">
                <Icon name="zap" size={16} />
                <span>✨ Tạo Video AI theo yêu cầu (Người dẫn Live xinh đẹp + Ảnh Sản phẩm AI)</span>
              </h3>
              <span className="badge success">AI Flux + LLM</span>
            </div>

            <div className="form-grid">
              <div className="f-item" style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="vrs-ai-request">Yêu cầu sản phẩm &amp; nội dung video</label>
                <textarea
                  id="vrs-ai-request"
                  rows={3}
                  disabled={aiLoading}
                  placeholder="Nhập mô tả sản phẩm, giá ưu đãi, quà tặng và phong cách chốt đơn bạn muốn AI tạo..."
                  value={aiProductRequest}
                  onChange={(e) => setAiProductRequest(e.target.value)}
                />
              </div>

              <div className="f-item" style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="vrs-presenter-style">Phong cách Người dẫn Live AI</label>
                <div className="row" style={{ gap: 10, alignItems: 'stretch', flexWrap: 'wrap' }}>
                  <select
                    id="vrs-presenter-style"
                    style={{ flex: '1 1 240px' }}
                    disabled={aiLoading}
                    value={presenterStyle}
                    onChange={(e) => setPresenterStyle(e.target.value)}
                  >
                    {PRESENTER_STYLE_OPTIONS.map((opt) => (
                      <option key={opt.id} value={opt.id}>{opt.label}</option>
                    ))}
                  </select>
                  <button
                    id="vrs-ai-generate-btn"
                    type="button"
                    className="btn"
                    style={{ flex: '1 1 260px', justifyContent: 'center' }}
                    disabled={aiLoading || isRendering}
                    onClick={handleGenerateAiStudio}
                  >
                    <Icon name={aiLoading ? 'refresh' : 'zap'} size={15} />
                    <span>
                      {aiLoading
                        ? 'AI đang tạo Người dẫn Live & Sản phẩm...'
                        : '✨ AI Tạo Người dẫn + Sản phẩm + Kịch bản'}
                    </span>
                  </button>
                </div>
              </div>
            </div>

            {aiLoadingStatus && (
              <div
                style={{
                  marginTop: 10,
                  padding: '8px 12px',
                  borderRadius: 8,
                  background: 'var(--brand-soft)',
                  border: '1px solid var(--brand-border)',
                  fontSize: 12.2,
                  fontWeight: 600
                }}
              >
                ⏳ {aiLoadingStatus}
              </div>
            )}

            {aiError && (
              <div className="login-error-alert" style={{ marginTop: 10 }}>
                <Icon name="alertTriangle" size={15} />
                <span>{aiError}</span>
              </div>
            )}

            {aiAssets && (
              <div style={{ marginTop: 12 }}>
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8, flexWrap: 'wrap', gap: 6 }}>
                  <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
                    <span className="badge primary">
                      {aiAssets.customProductName || 'Sản phẩm AI'}
                    </span>
                    {aiAssets.customPrice && (
                      <span className="badge success mono">{aiAssets.customPrice}</span>
                    )}
                    <span className="pill" style={{ fontSize: 11 }}>
                      ● LIVE HOST: {aiAssets.presenterStyleLabel || 'MC Nữ AI'}
                    </span>
                  </div>
                  {aiAssets.aiModels?.imageModel && (
                    <span className="muted mono" style={{ fontSize: 10.5 }}>
                      {aiAssets.aiModels.imageModel}
                    </span>
                  )}
                </div>

                <div
                  style={{
                    display: 'grid',
                    gridTemplateColumns: 'repeat(3, minmax(0, 1fr))',
                    gap: 10
                  }}
                >
                  {[
                    {
                      key: 'presenter',
                      label: '● Người dẫn Live AI',
                      sub: 'Cảnh 1, 5 Full + PiP mọi cảnh',
                      asset: aiAssets.presenter
                    },
                    {
                      key: 'product-hero',
                      label: 'Sản phẩm AI · Hero',
                      sub: 'Cảnh 2, 4 + Thẻ góc phải',
                      asset: aiAssets.productHero
                    },
                    {
                      key: 'product-detail',
                      label: 'Sản phẩm AI · Cận cảnh',
                      sub: 'Cảnh 3 Demo thực tế',
                      asset: aiAssets.productDetail
                    }
                  ].map((item) => (
                    <div
                      key={item.key}
                      data-ai-asset={item.key}
                      style={{
                        borderRadius: 10,
                        border: '1px solid var(--brand-border)',
                        overflow: 'hidden',
                        background: '#0f172a',
                        color: '#f8fafc'
                      }}
                    >
                      {item.asset?.dataUrl ? (
                        <img
                          src={item.asset.dataUrl}
                          alt={item.label}
                          style={{
                            width: '100%',
                            height: 132,
                            objectFit: 'cover',
                            objectPosition: item.key === 'presenter' ? 'center 20%' : 'center',
                            display: 'block'
                          }}
                        />
                      ) : (
                        <div
                          className="center muted"
                          style={{ height: 132, fontSize: 11, padding: 8 }}
                        >
                          Chưa có ảnh
                        </div>
                      )}
                      <div style={{ padding: '6px 8px' }}>
                        <div style={{ fontSize: 11.5, fontWeight: 700, color: '#a7f3d0' }}>
                          {item.label}
                        </div>
                        <div style={{ fontSize: 10.2, color: '#cbd5e1' }}>
                          {item.sub}
                        </div>
                      </div>
                    </div>
                  ))}
                </div>
              </div>
            )}
          </div>

          {/* 1. Script Generator Configuration */}
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">
                <Icon name="sliders" size={16} />
                <span>1. Cấu hình sinh kịch bản</span>
              </h3>
              <button
                type="button"
                className="btn sm"
                disabled={loadingScript || effectiveOffers.length === 0}
                onClick={() => handleGenerateScript()}
              >
                <Icon name="refresh" size={14} />
                <span>{loadingScript ? 'Đang sinh...' : 'Sinh kịch bản từ SKU'}</span>
              </button>
            </div>

            <div className="form-grid">
              <div className="f-item" style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="vrs-sku-filter">Lọc nhanh SKU / Tên sản phẩm</label>
                <div className="input-icon-wrap" style={{ marginBottom: 6 }}>
                  <span className="input-icon-left">
                    <Icon name="search" size={14} />
                  </span>
                  <input
                    id="vrs-sku-filter"
                    type="text"
                    style={{ paddingLeft: 32 }}
                    placeholder="Gõ mã SKU, tên sản phẩm hoặc ngành hàng..."
                    value={skuSearch}
                    onChange={(e) => setSkuSearch(e.target.value)}
                  />
                </div>
                <label htmlFor="vrs-sku-select">Chọn SKU ({filteredOffers.length}/{effectiveOffers.length})</label>
                <select
                  id="vrs-sku-select"
                  value={selectedSkuCode}
                  onChange={(e) => setSelectedSkuCode(e.target.value)}
                >
                  {filteredOffers.length === 0 ? (
                    <option value="">Không có SKU khớp bộ lọc</option>
                  ) : (
                    filteredOffers.map((o) => (
                      <option key={o.skuCode} value={o.skuCode}>
                        [{o.skuCode}] {o.productName} · {fmtMoney(o.targetSalePriceVnd)} ({o.verdict})
                      </option>
                    ))
                  )}
                </select>
              </div>

              <div className="f-item">
                <label htmlFor="vrs-format">Định dạng video</label>
                <select id="vrs-format" value={format} onChange={(e) => setFormat(e.target.value)}>
                  {FORMAT_OPTIONS.map((f) => (
                    <option key={f.id} value={f.id}>{f.label}</option>
                  ))}
                </select>
              </div>

              <div className="f-item">
                <label htmlFor="vrs-tone">Tông giọng &amp; Nhịp dựng</label>
                <select id="vrs-tone" value={tone} onChange={(e) => setTone(e.target.value)}>
                  {TONE_OPTIONS.map((t) => (
                    <option key={t.id} value={t.id}>{t.label}</option>
                  ))}
                </select>
              </div>

              <div className="f-item" style={{ gridColumn: '1 / -1' }}>
                <label htmlFor="vrs-custom-hook">Hook tùy chỉnh 3 giây đầu (tùy chọn)</label>
                <input
                  id="vrs-custom-hook"
                  type="text"
                  placeholder="Ví dụ: Đừng mua giá đỡ cũ nếu chưa xem hết clip test tải 5kg này..."
                  value={customHook}
                  onChange={(e) => setCustomHook(e.target.value)}
                />
              </div>
            </div>

            {selectedOffer && (
              <div
                style={{
                  marginTop: 12,
                  padding: '9px 12px',
                  borderRadius: 9,
                  background: 'var(--brand-soft)',
                  border: '1px solid var(--brand-border)',
                  display: 'flex',
                  flexWrap: 'wrap',
                  gap: 10,
                  alignItems: 'center',
                  justifyContent: 'space-between'
                }}
              >
                <div style={{ fontSize: 12.2 }}>
                  <strong>{selectedOffer.productName}</strong>{' '}
                  <span className="muted">({selectedOffer.category})</span>
                </div>
                <div className="row mono" style={{ fontSize: 11.5 }}>
                  <span>Vốn: {fmtMoney(selectedOffer.activeLandedCostVnd)}</span>
                  <span>·</span>
                  <span>Bán: {fmtMoney(selectedOffer.targetSalePriceVnd)}</span>
                  <span>·</span>
                  <span style={{ color: 'var(--ok)', fontWeight: 700 }}>
                    Biên {Number(selectedOffer.netMarginPct || 0).toFixed(1)}%
                  </span>
                </div>
              </div>
            )}

            {scriptError && (
              <div className="login-error-alert" style={{ marginTop: 10 }}>
                <Icon name="alertTriangle" size={15} />
                <span>{scriptError}</span>
              </div>
            )}
          </div>

          {/* 2. Optional Product Photos */}
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">
                <Icon name="eye" size={16} />
                <span>2. Ảnh sản phẩm tùy chọn ({uploadedImages.length})</span>
              </h3>
              {uploadedImages.length > 0 && (
                <button type="button" className="btn danger-ghost xs" onClick={handleClearImages}>
                  <Icon name="trash" size={12} />
                  <span>Xóa hết ảnh</span>
                </button>
              )}
            </div>

            <div className="row" style={{ justifyContent: 'space-between', marginBottom: uploadedImages.length ? 10 : 0 }}>
              <div style={{ flex: 1, minWidth: 220 }}>
                <input
                  ref={fileInputRef}
                  type="file"
                  accept="image/*"
                  multiple
                  aria-label="Tải ảnh sản phẩm gắn vào phân cảnh"
                  onChange={handleUploadImages}
                />
                <div className="muted" style={{ fontSize: 11.5, marginTop: 4 }}>
                  Hỗ trợ nhiều ảnh (JPG, PNG, WebP). Studio tự áp hiệu ứng Ken Burns zoom-in theo từng cảnh.
                </div>
              </div>
            </div>

            {uploadedImages.length > 0 && (
              <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8 }}>
                {uploadedImages.map((img, i) => (
                  <div
                    key={img.id}
                    style={{
                      width: 72,
                      borderRadius: 8,
                      border: '1px solid var(--border)',
                      overflow: 'hidden',
                      background: 'var(--surface-subtle)'
                    }}
                  >
                    <img
                      src={img.url}
                      alt={img.name}
                      style={{ width: '100%', height: 64, objectFit: 'cover', display: 'block' }}
                    />
                    <div
                      className="mono"
                      style={{
                        fontSize: 10,
                        padding: '2px 4px',
                        textAlign: 'center',
                        overflow: 'hidden',
                        textOverflow: 'ellipsis',
                        whiteSpace: 'nowrap'
                      }}
                    >
                      Ảnh #{i + 1}
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>

          {/* 3. Editable Scenes List */}
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">
                <Icon name="edit" size={16} />
                <span>3. Phân cảnh chỉnh sửa trực tiếp ({editableScenes.length})</span>
              </h3>
              {scriptData?.title && (
                <span className="muted" style={{ fontSize: 11.8 }}>
                  {scriptData.title}
                </span>
              )}
            </div>

            {editableScenes.length === 0 ? (
              <div className="center muted" style={{ padding: '24px 12px' }}>
                {loadingScript
                  ? 'Đang tạo phân cảnh từ dữ liệu SKU...'
                  : 'Chọn SKU và bấm "Sinh kịch bản từ SKU" để bắt đầu chỉnh sửa phân cảnh.'}
              </div>
            ) : (
              <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
                {editableScenes.map((sc, idx) => {
                  const phaseInfo = getPhaseBadge(sc.phase);
                  const isActive = activeSceneIdx === idx;
                  return (
                    <div
                      key={`${sc.index ?? idx}-${idx}`}
                      onClick={() => setActiveSceneIdx(idx)}
                      style={{
                        border: `1.5px solid ${isActive ? sc.accentHex || 'var(--brand)' : 'var(--border)'}`,
                        borderRadius: 12,
                        padding: 12,
                        background: isActive ? 'var(--surface-subtle)' : '#fff',
                        transition: 'border-color .14s, background .14s'
                      }}
                    >
                      <div
                        className="row"
                        style={{ justifyContent: 'space-between', marginBottom: 10 }}
                      >
                        <div className="row" style={{ gap: 6 }}>
                          <span className="wf-step-num">Cảnh {idx + 1}</span>
                          <span className={`badge ${phaseInfo.cls}`}>{phaseInfo.label}</span>
                          <span className="mono muted" style={{ fontSize: 11.5 }}>
                            {sc.startSec ?? 0}s → {sc.endSec ?? 0}s
                          </span>
                        </div>

                        <div className="row" style={{ gap: 4 }}>
                          {uploadedImages.length > 0 && (
                            <select
                              aria-label={`Chọn ảnh cho Cảnh ${idx + 1}`}
                              value={sceneImageMap[idx] || ''}
                              onClick={(e) => e.stopPropagation()}
                              onChange={(e) =>
                                setSceneImageMap((prev) => ({
                                  ...prev,
                                  [idx]: e.target.value
                                }))
                              }
                              style={{ width: 'auto', padding: '3px 6px', fontSize: 11 }}
                            >
                              <option value="">Tự động (Ảnh #{(idx % uploadedImages.length) + 1})</option>
                              {uploadedImages.map((img, imgIdx) => (
                                <option key={img.id} value={img.id}>
                                  Ảnh #{imgIdx + 1}
                                </option>
                              ))}
                            </select>
                          )}
                          {ACCENT_SWATCHES.map((hex) => (
                            <button
                              key={hex}
                              type="button"
                              aria-label={`Chọn màu nhấn ${hex} cho Cảnh ${idx + 1}`}
                              onClick={(e) => {
                                e.stopPropagation();
                                updateSceneField(idx, 'accentHex', hex);
                              }}
                              style={{
                                width: 16,
                                height: 16,
                                borderRadius: '50%',
                                border:
                                  sc.accentHex === hex
                                    ? '2px solid #0f172a'
                                    : '1px solid rgba(15,23,42,0.2)',
                                background: hex,
                                cursor: 'pointer',
                                padding: 0
                              }}
                            />
                          ))}
                        </div>
                      </div>

                      <div className="form-grid" style={{ gap: 8 }}>
                        <div className="f-item">
                          <label>Headline (Chữ lớn trên video)</label>
                          <input
                            type="text"
                            value={sc.headline || ''}
                            onChange={(e) => updateSceneField(idx, 'headline', e.target.value)}
                          />
                        </div>
                        <div className="f-item">
                          <label>Badge nhãn nổi</label>
                          <input
                            type="text"
                            value={sc.badgeText || ''}
                            onChange={(e) => updateSceneField(idx, 'badgeText', e.target.value)}
                          />
                        </div>
                        <div className="f-item" style={{ gridColumn: '1 / -1' }}>
                          <label>Caption (Nhãn phụ đề)</label>
                          <input
                            type="text"
                            value={sc.caption || ''}
                            onChange={(e) => updateSceneField(idx, 'caption', e.target.value)}
                          />
                        </div>
                        <div className="f-item" style={{ gridColumn: '1 / -1' }}>
                          <label>Lời thoại / Phụ đề tiếng Việt (VoiceoverVi)</label>
                          <textarea
                            rows={2}
                            value={sc.voiceoverVi || ''}
                            onChange={(e) => updateSceneField(idx, 'voiceoverVi', e.target.value)}
                          />
                        </div>
                      </div>
                    </div>
                  );
                })}
              </div>
            )}
          </div>
        </div>

        {/* RIGHT PANEL: Real 9:16 Canvas Preview + WebM Renderer + Exports */}
        <div style={{ display: 'flex', flexDirection: 'column', gap: 16, position: 'sticky', top: 72 }}>
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">
                <Icon name="zap" size={16} />
                <span>Studio Render 9:16 (540×960)</span>
              </h3>
              <button
                type="button"
                className={`btn xs ${previewPlaying ? 'danger-ghost' : 'ghost'}`}
                disabled={isRendering || editableScenes.length === 0}
                onClick={() => setPreviewPlaying((p) => !p)}
              >
                <Icon name={previewPlaying ? 'power' : 'play'} size={12} />
                <span>{previewPlaying ? 'Dừng xem thử' : 'Xem thử chuyển động'}</span>
              </button>
            </div>

            {/* Scene Scrubber Tabs */}
            {editableScenes.length > 0 && (
              <div className="pill-tabs" style={{ justifyContent: 'center', marginBottom: 14 }}>
                {editableScenes.map((sc, idx) => (
                  <button
                    key={`tab-${idx}`}
                    type="button"
                    className={`pill-tab ${activeSceneIdx === idx ? 'active' : ''}`}
                    onClick={() => {
                      setPreviewPlaying(false);
                      setActiveSceneIdx(idx);
                    }}
                  >
                    <span>Cảnh {idx + 1}</span>
                  </button>
                ))}
              </div>
            )}

            {/* Phone Bezel Frame holding 540x960 Canvas scaled cleanly to 270x480 */}
            <div style={{ display: 'flex', justifyContent: 'center', marginBottom: 14 }}>
              <div
                style={{
                  padding: 10,
                  borderRadius: 28,
                  background: '#0f172a',
                  border: '2px solid #334155',
                  boxShadow: '0 18px 36px -10px rgba(15, 23, 42, 0.45)',
                  display: 'inline-flex',
                  flexDirection: 'column',
                  alignItems: 'center'
                }}
              >
                <div
                  style={{
                    width: 64,
                    height: 5,
                    borderRadius: 99,
                    background: '#1e293b',
                    marginBottom: 8
                  }}
                />
                <canvas
                  ref={canvasRef}
                  width={540}
                  height={960}
                  style={{
                    width: 270,
                    height: 480,
                    borderRadius: 18,
                    display: 'block',
                    background: '#070b14'
                  }}
                />
              </div>
            </div>

            {/* Speed / Audio Options & Render Trigger */}
            <div className="filter-bar" style={{ marginBottom: 12 }}>
              <div className="f-item" style={{ flex: 2 }}>
                <label htmlFor="vrs-render-speed">Chế độ thời lượng xuất</label>
                <select
                  id="vrs-render-speed"
                  value={renderSpeed}
                  disabled={isRendering}
                  onChange={(e) => setRenderSpeed(e.target.value)}
                >
                  {RENDER_SPEED_OPTIONS.map((opt) => (
                    <option key={opt.id} value={opt.id}>{opt.label}</option>
                  ))}
                </select>
              </div>
              <div className="f-item" style={{ flex: 1, minWidth: 140, justifyContent: 'flex-end' }}>
                <label style={{ display: 'flex', alignItems: 'center', gap: 6, cursor: 'pointer', marginBottom: 8 }}>
                  <input
                    type="checkbox"
                    checked={includeAudio}
                    disabled={isRendering}
                    onChange={(e) => setIncludeAudio(e.target.checked)}
                  />
                  <span>Nhạc nền Synth</span>
                </label>
              </div>
            </div>

            <div className="row" style={{ gap: 8 }}>
              <button
                id="vrs-render-btn"
                type="button"
                className="btn"
                style={{ flex: 1 }}
                disabled={isRendering || aiLoading || editableScenes.length === 0}
                onClick={handleStartRender}
              >
                <Icon name="play" size={15} />
                <span>{isRendering ? `Đang render ${renderProgress}%...` : 'Render Video .webm ngay'}</span>
              </button>
              {isRendering && (
                <button
                  type="button"
                  className="btn danger-ghost"
                  onClick={handleCancelRender}
                >
                  <Icon name="xCircle" size={15} />
                  <span>Dừng render</span>
                </button>
              )}
            </div>

            {/* Progress Bar */}
            {(isRendering || renderProgress > 0 || renderStatus) && (
              <div style={{ marginTop: 12 }}>
                <div className="match-wrap" style={{ marginBottom: 4 }}>
                  <div className="match-bar-track" style={{ height: 9 }}>
                    <div
                      className="match-bar-fill"
                      style={{ width: `${renderProgress}%`, transition: 'width .12s linear' }}
                    />
                  </div>
                  <span className="mono" style={{ fontSize: 12, fontWeight: 700, minWidth: 38, textAlign: 'right' }}>
                    {renderProgress}%
                  </span>
                </div>
                {renderStatus && (
                  <div className="muted" style={{ fontSize: 11.8 }}>
                    {renderStatus}
                  </div>
                )}
              </div>
            )}

            {/* Rendered Video Player & Download */}
            {videoResult?.url && (
              <div
                style={{
                  marginTop: 14,
                  padding: 12,
                  borderRadius: 12,
                  border: '1px solid var(--ok-border)',
                  background: 'var(--ok-bg)'
                }}
              >
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
                  <div className="row" style={{ gap: 6 }}>
                    <Icon name="checkCircle" size={16} />
                    <strong style={{ color: 'var(--ok)' }}>Video .{videoResult.ext || 'webm'} đã xuất xong</strong>
                  </div>
                  <span className="mono" style={{ fontSize: 11.5 }}>
                    {videoResult.sizeKb} KB · {videoResult.durationSec}s
                  </span>
                </div>
                <div className="muted mono" style={{ fontSize: 10.8, marginBottom: 8 }}>
                  Codec: {videoResult.mimeType}
                </div>
                <video
                  id="vrs-rendered-video"
                  controls
                  playsInline
                  src={videoResult.url}
                  style={{
                    width: '100%',
                    maxHeight: 340,
                    borderRadius: 10,
                    background: '#000',
                    marginBottom: 10
                  }}
                />
                <a
                  href={videoResult.url}
                  download={`${aiAssets ? 'ai-live-video' : (selectedOffer?.skuCode || 'video').toLowerCase()}-9x16.${videoResult.ext || 'webm'}`}
                  className="btn"
                  style={{ width: '100%' }}
                >
                  <Icon name="download" size={15} />
                  <span>Tải Video .{videoResult.ext || 'webm'}</span>
                </a>
              </div>
            )}
          </div>

          {/* Export SRT, Hashtags & Docker FFmpeg Blueprint */}
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h3 className="card-title">
                <Icon name="download" size={16} />
                <span>Xuất Phụ đề, Hashtags &amp; Pipeline Batch</span>
              </h3>
            </div>

            <div className="row" style={{ gap: 8, marginBottom: hashtagsText ? 10 : 0 }}>
              <button
                type="button"
                className="btn ghost sm"
                disabled={!editableScenes.length && !scriptData?.srtContent}
                onClick={handleDownloadSrt}
              >
                <Icon name="download" size={14} />
                <span>Tải phụ đề .srt</span>
              </button>
              <button
                type="button"
                className="btn ghost sm"
                disabled={!hashtagsText}
                onClick={() => handleCopyText(hashtagsText, 'Đã copy bộ Hashtags.')}
              >
                <Icon name="copy" size={14} />
                <span>Copy Hashtags</span>
              </button>
              <button
                type="button"
                className="btn gray sm"
                disabled={!scriptData?.dockerPipelineScript}
                onClick={() => setDockerOpen((v) => !v)}
              >
                <Icon name="terminal" size={14} />
                <span>Docker + FFmpeg Batch Blueprint</span>
              </button>
            </div>

            {hashtagsText && (
              <div className="code-box" title={hashtagsText} style={{ marginBottom: dockerOpen ? 10 : 0 }}>
                {hashtagsText}
              </div>
            )}

            {dockerOpen && scriptData?.dockerPipelineScript && (
              <div style={{ marginTop: 10 }}>
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
                  <span className="muted" style={{ fontSize: 11.5 }}>
                    Script batch render phía máy chủ (FFmpeg + Docker)
                  </span>
                  <div className="row" style={{ gap: 6 }}>
                    <button
                      type="button"
                      className="btn ghost xs"
                      onClick={() =>
                        handleCopyText(
                          scriptData.dockerPipelineScript,
                          'Đã copy Docker + FFmpeg Batch Script.'
                        )
                      }
                    >
                      <Icon name="copy" size={12} />
                      <span>Copy</span>
                    </button>
                    <button
                      type="button"
                      className="btn ghost xs"
                      onClick={handleDownloadDockerScript}
                    >
                      <Icon name="download" size={12} />
                      <span>Tải .sh</span>
                    </button>
                  </div>
                </div>
                <pre className="console-pre" style={{ maxHeight: 240, overflowY: 'auto' }}>
                  {scriptData.dockerPipelineScript}
                </pre>
              </div>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
