import React, { useEffect, useMemo, useRef, useState } from 'react';
import L from 'leaflet';
import 'leaflet/dist/leaflet.css';

const BASE_LAYERS = {
  street: {
    label: 'Bản đồ Địa lý',
    url: 'https://server.arcgisonline.com/ArcGIS/rest/services/World_Street_Map/MapServer/tile/{z}/{y}/{x}',
    attribution: '&copy; Esri &amp; GIS Community'
  },
  osm: {
    label: 'Đường bộ OSM',
    url: 'https://tile.openstreetmap.org/{z}/{x}/{y}.png',
    attribution: '&copy; OpenStreetMap contributors'
  },
  satellite: {
    label: 'Vệ tinh',
    url: 'https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}',
    attribution: '&copy; Esri World Imagery'
  }
};

function haversineKm(a, b) {
  const toRad = (deg) => (deg * Math.PI) / 180;
  const R = 6371;
  const dLat = toRad(b.lat - a.lat);
  const dLng = toRad(b.lng - a.lng);
  const s =
    Math.sin(dLat / 2) * Math.sin(dLat / 2) +
    Math.cos(toRad(a.lat)) * Math.cos(toRad(b.lat)) * Math.sin(dLng / 2) * Math.sin(dLng / 2);
  return 2 * R * Math.atan2(Math.sqrt(s), Math.sqrt(1 - s));
}

function interpolateCurvedSegment(p1, p2, steps = 20) {
  const pts = [];
  const midLat = (p1.lat + p2.lat) / 2;
  const midLng = (p1.lng + p2.lng) / 2;
  const dLat = p2.lat - p1.lat;
  const dLng = p2.lng - p1.lng;
  // Subtle westward/inland curve so route follows land corridor cleanly
  const ctrlLat = midLat + dLng * 0.08;
  const ctrlLng = midLng - dLat * 0.08;
  for (let i = 0; i <= steps; i += 1) {
    const t = i / steps;
    const inv = 1 - t;
    const lat = inv * inv * p1.lat + 2 * inv * t * ctrlLat + t * t * p2.lat;
    const lng = inv * inv * p1.lng + 2 * inv * t * ctrlLng + t * t * p2.lng;
    pts.push([lat, lng]);
  }
  return pts;
}

function waypointColor(order) {
  switch (order) {
    case 1:
      return { bg: '#2563eb', ring: 'rgba(37,99,235,0.28)', tag: 'Xưởng TQ' };
    case 2:
      return { bg: '#d97706', ring: 'rgba(217,119,6,0.28)', tag: 'Cửa khẩu' };
    case 3:
      return { bg: '#00703c', ring: 'rgba(0,112,60,0.34)', tag: 'GPS Live', pulse: true };
    default:
      return { bg: '#059669', ring: 'rgba(5,150,105,0.28)', tag: 'Kho VN' };
  }
}

function escHtml(str) {
  return String(str ?? '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;');
}

export default function CrossBorderLogisticsMap({
  waypoints = [],
  selectedOrder = 3,
  onSelectOrder,
  carrierName = '',
  trackingCode = ''
}) {
  const containerRef = useRef(null);
  const mapRef = useRef(null);
  const tileLayerRef = useRef(null);
  const overlayGroupRef = useRef(null);
  const markersRef = useRef({});
  const [layerKey, setLayerKey] = useState('street');

  const validPoints = useMemo(() => {
    const cleaned = (waypoints || [])
      .map((wp, idx) => ({
        order: Number(wp.order || idx + 1),
        role: wp.role || `Điểm ${idx + 1}`,
        name: wp.name || 'Điểm trung chuyển',
        status: wp.status || 'Đang theo dõi',
        lat: Number(wp.lat),
        lng: Number(wp.lng)
      }))
      .filter((wp) => Number.isFinite(wp.lat) && Number.isFinite(wp.lng));

    if (cleaned.length >= 2) return cleaned;
    return [
      { order: 1, role: 'Xưởng sản xuất TQ', name: 'Thâm Quyến (Quảng Đông)', status: 'Đã xuất xưởng', lat: 22.5431, lng: 114.0579 },
      { order: 2, role: 'Cửa khẩu thông quan', name: 'Cửa khẩu Hữu Nghị (Lạng Sơn)', status: 'Đã thông quan C/O', lat: 21.9736, lng: 106.7126 },
      { order: 3, role: 'Vị trí GPS Live', name: 'Trạm trung chuyển Đà Nẵng', status: 'Đang vận chuyển', lat: 16.0544, lng: 108.2022 },
      { order: 4, role: 'Kho đích Việt Nam', name: 'Kho Thủ Đức - TP.HCM', status: 'Chờ nhập kho', lat: 10.8494, lng: 106.7718 }
    ];
  }, [waypoints]);

  const totalKm = useMemo(() => {
    let sum = 0;
    for (let i = 0; i < validPoints.length - 1; i += 1) {
      sum += haversineKm(validPoints[i], validPoints[i + 1]);
    }
    return Math.round(sum);
  }, [validPoints]);

  // Initialize Leaflet map once
  useEffect(() => {
    if (!containerRef.current || mapRef.current) return undefined;

    const map = L.map(containerRef.current, {
      center: [17.2, 108.5],
      zoom: 5,
      minZoom: 4,
      maxZoom: 15,
      zoomControl: true,
      scrollWheelZoom: true,
      zoomAnimation: false,
      fadeAnimation: false,
      markerZoomAnimation: false
    });

    const cfg = BASE_LAYERS.street;
    tileLayerRef.current = L.tileLayer(cfg.url, {
      attribution: cfg.attribution,
      maxZoom: 18
    }).addTo(map);

    overlayGroupRef.current = L.layerGroup().addTo(map);
    mapRef.current = map;

    const ro = typeof ResizeObserver !== 'undefined'
      ? new ResizeObserver(() => {
          try {
            if (mapRef.current && mapRef.current._loaded && mapRef.current._mapPane && containerRef.current?.isConnected) {
              mapRef.current.invalidateSize(false);
            }
          } catch (err) { console.warn('[VinaCore]', err?.message || err); }
        })
      : null;
    if (ro && containerRef.current) ro.observe(containerRef.current);

    return () => {
      if (ro) ro.disconnect();
      mapRef.current = null;
      tileLayerRef.current = null;
      overlayGroupRef.current = null;
      markersRef.current = {};
      try { map.stop(); map.remove(); } catch (err) { console.warn('[VinaCore]', err?.message || err); }
    };
  }, []);

  // Switch tile basemap layer
  useEffect(() => {
    const map = mapRef.current;
    if (!map) return;
    if (tileLayerRef.current) {
      map.removeLayer(tileLayerRef.current);
    }
    const cfg = BASE_LAYERS[layerKey] || BASE_LAYERS.street;
    tileLayerRef.current = L.tileLayer(cfg.url, {
      attribution: cfg.attribution,
      maxZoom: 18
    }).addTo(map);
  }, [layerKey]);

  // Draw routes & markers when waypoints or selection change
  useEffect(() => {
    const map = mapRef.current;
    const group = overlayGroupRef.current;
    if (!map || !group) return;

    group.clearLayers();
    markersRef.current = {};

    // Curved route polylines: completed (1->2->3) vs upcoming (3->4)
    const gpsIdx = validPoints.findIndex((p) => p.order === 3);
    const splitAt = gpsIdx > 0 ? gpsIdx : Math.max(1, validPoints.length - 2);

    for (let i = 0; i < validPoints.length - 1; i += 1) {
      const seg = interpolateCurvedSegment(validPoints[i], validPoints[i + 1], 22);
      const isCompleted = i < splitAt;
      // Outer soft glow
      L.polyline(seg, {
        color: isCompleted ? '#00703c' : '#0284c7',
        weight: 8,
        opacity: 0.18,
        lineCap: 'round'
      }).addTo(group);
      // Crisp foreground corridor
      L.polyline(seg, {
        color: isCompleted ? '#00703c' : '#0284c7',
        weight: 3.2,
        opacity: 0.92,
        dashArray: isCompleted ? null : '8 7',
        lineCap: 'round'
      }).addTo(group);
    }

    // Waypoint markers
    validPoints.forEach((pt) => {
      const st = waypointColor(pt.order);
      const active = pt.order === selectedOrder;
      const size = active ? 32 : 26;
      const pulseRing = st.pulse
        ? `<span style="position:absolute;inset:-6px;border-radius:999px;border:2.5px solid ${st.bg};opacity:0.65;animation:slvLeafletPulse 1.8s ease-out infinite;"></span>`
        : '';

      const icon = L.divIcon({
        className: 'slv-leaflet-pin',
        iconSize: [size, size],
        iconAnchor: [size / 2, size / 2],
        popupAnchor: [0, -size / 2 - 4],
        html: `
          <div style="position:relative;width:${size}px;height:${size}px;border-radius:999px;background:${st.bg};color:#fff;font-weight:800;font-size:${active ? 13 : 11.5}px;display:flex;align-items:center;justify-content:center;border:2.5px solid #fff;box-shadow:0 4px 12px ${st.ring},0 2px 5px rgba(15,23,42,0.28);font-family:'Be Vietnam Pro', system-ui, sans-serif;">
            ${pulseRing}
            <span>${pt.order}</span>
          </div>
        `
      });

      const marker = L.marker([pt.lat, pt.lng], { icon }).addTo(group);
      marker.bindTooltip(
        `<div style="font-family:'Be Vietnam Pro', system-ui, sans-serif;font-size:11.5px;line-height:1.35;"><strong>${escHtml(st.tag)}:</strong> ${escHtml(pt.name)}</div>`,
        { direction: 'top', offset: [0, -14], opacity: 0.96 }
      );
      marker.bindPopup(`
        <div style="font-family:'Be Vietnam Pro', system-ui, sans-serif;min-width:190px;line-height:1.45;">
          <div style="font-size:11px;font-weight:700;color:${st.bg};text-transform:uppercase;letter-spacing:0.03em;">${escHtml(pt.role)}</div>
          <div style="font-size:13.5px;font-weight:800;color:#0f172a;margin:2px 0 4px;">${escHtml(pt.name)}</div>
          <div style="font-size:11.5px;color:#334155;">Trạng thái: <strong>${escHtml(pt.status)}</strong></div>
          <div style="font-size:11px;color:#64748b;font-family:'JetBrains Mono',monospace;margin-top:4px;">${pt.lat.toFixed(4)}°N, ${pt.lng.toFixed(4)}°E</div>
        </div>
      `);
      marker.on('click', () => {
        onSelectOrder?.(pt.order);
      });
      markersRef.current[pt.order] = marker;
    });

    const bounds = L.latLngBounds(validPoints.map((p) => [p.lat, p.lng]));
    try {
      if (map._loaded && map._mapPane && containerRef.current?.isConnected) {
        map.fitBounds(bounds, { padding: [38, 38], maxZoom: 7, animate: false });
      }
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
  }, [validPoints]);

  // Smooth pan + open popup when selectedOrder changes via sidebar cards
  useEffect(() => {
    const marker = markersRef.current[selectedOrder];
    const map = mapRef.current;
    if (marker && map && map._loaded && map._mapPane && containerRef.current?.isConnected) {
      try {
        const ll = marker.getLatLng();
        map.panTo(ll, { animate: false });
      } catch (err) { console.warn('[VinaCore]', err?.message || err); }
    }
  }, [selectedOrder]);

  function handleResetBounds() {
    const map = mapRef.current;
    if (!map || !validPoints.length || !map._loaded || !map._mapPane) return;
    try {
      const bounds = L.latLngBounds(validPoints.map((p) => [p.lat, p.lng]));
      map.fitBounds(bounds, { padding: [38, 38], maxZoom: 7, animate: false });
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
  }

  return (
    <div style={{ position: 'relative', borderRadius: 12, overflow: 'hidden', border: '1px solid #cbd5e1', background: '#dbeafe', minHeight: 480, height: '100%' }}>
      <style>{`
        @keyframes slvLeafletPulse {
          0% { transform: scale(0.95); opacity: 0.85; }
          100% { transform: scale(1.75); opacity: 0; }
        }
        .slv-leaflet-pin { background: transparent !important; border: none !important; }
      `}</style>

      {/* Top HUD Overlay: Route Telemetry & Basemap Switcher */}
      <div
        style={{
          position: 'absolute',
          top: 10,
          left: 52,
          right: 10,
          zIndex: 500,
          display: 'flex',
          flexWrap: 'wrap',
          alignItems: 'center',
          justifyContent: 'space-between',
          gap: 8,
          pointerEvents: 'none'
        }}
      >
        <div
          style={{
            pointerEvents: 'auto',
            background: 'rgba(255,255,255,0.94)',
            backdropFilter: 'blur(8px)',
            border: '1px solid #cbd5e1',
            borderRadius: 9,
            padding: '5px 10px',
            fontSize: 11.5,
            fontWeight: 700,
            color: '#0f172a',
            boxShadow: '0 4px 12px rgba(15,23,42,0.08)',
            display: 'inline-flex',
            alignItems: 'center',
            gap: 8
          }}
        >
          <span style={{ width: 8, height: 8, borderRadius: '50%', background: '#00703c', display: 'inline-block' }} />
          <span>Tuyến TQ → VN · ~{totalKm.toLocaleString('vi-VN')} km</span>
          {carrierName && <span style={{ color: '#64748b', fontWeight: 600 }}>· {carrierName}</span>}
          {trackingCode && <span className="mono" style={{ color: '#00703c' }}>{trackingCode}</span>}
        </div>

        <div
          style={{
            pointerEvents: 'auto',
            display: 'inline-flex',
            alignItems: 'center',
            gap: 4,
            background: 'rgba(255,255,255,0.94)',
            backdropFilter: 'blur(8px)',
            border: '1px solid #cbd5e1',
            borderRadius: 9,
            padding: 3,
            boxShadow: '0 4px 12px rgba(15,23,42,0.08)'
          }}
        >
          {Object.entries(BASE_LAYERS).map(([k, cfg]) => (
            <button
              key={k}
              type="button"
              onClick={() => setLayerKey(k)}
              style={{
                border: 'none',
                borderRadius: 6,
                padding: '4px 8px',
                fontSize: 11,
                fontWeight: 700,
                cursor: 'pointer',
                background: layerKey === k ? 'var(--vc-brand)' : 'transparent',
                color: layerKey === k ? '#ffffff' : '#334155'
              }}
            >
              {cfg.label}
            </button>
          ))}
          <button
            type="button"
            onClick={handleResetBounds}
            title="Căn giữa toàn tuyến TQ - VN"
            style={{
              border: '1px solid #cbd5e1',
              borderRadius: 6,
              padding: '3px 8px',
              fontSize: 11,
              fontWeight: 700,
              cursor: 'pointer',
              background: '#f8fafc',
              color: '#0f172a'
            }}
          >
            Toàn tuyến
          </button>
        </div>
      </div>

      {/* Real Leaflet Interactive Geographic Map Canvas */}
      <div
        ref={containerRef}
        style={{ width: '100%', height: '100%', minHeight: 480 }}
        aria-label="Bản đồ địa lý hành trình xuyên biên giới Trung Quốc - Việt Nam"
      />

      {/* Bottom Legend */}
      <div
        style={{
          position: 'absolute',
          bottom: 10,
          left: 10,
          zIndex: 500,
          background: 'rgba(255,255,255,0.92)',
          backdropFilter: 'blur(6px)',
          border: '1px solid #cbd5e1',
          borderRadius: 8,
          padding: '4px 10px',
          fontSize: 11,
          color: '#334155',
          display: 'flex',
          alignItems: 'center',
          gap: 12,
          flexWrap: 'wrap'
        }}
      >
        <span><strong style={{ color: '#2563eb' }}>● 1</strong> Xưởng TQ</span>
        <span><strong style={{ color: '#d97706' }}>● 2</strong> Cửa khẩu</span>
        <span><strong style={{ color: '#00703c' }}>● 3</strong> GPS Live</span>
        <span><strong style={{ color: '#059669' }}>● 4</strong> Kho VN</span>
      </div>
    </div>
  );
}
