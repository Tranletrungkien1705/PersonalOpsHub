import React from 'react';
import Icon from './Icons';

const FIELD_LABELS = {
  taxCode: 'MST',
  phone: 'SĐT/Hotline',
  email: 'Email',
  domain: 'Tên miền',
  name: 'Tên doanh nghiệp'
};

export default function DuplicateScannerBanner({
  clusters = [],
  duplicateLeadCount = 0,
  threshold = 0.75,
  loading = false,
  onThresholdChange,
  onRescan,
  onOpenMerge
}) {
  const hasClusters = Array.isArray(clusters) && clusters.length > 0;
  const topCluster = hasClusters ? clusters[0] : null;

  return (
    <div
      className={`b2b-dup-banner${hasClusters ? ' has-dups' : ''}`}
      data-testid="b2b-duplicate-scanner-banner"
    >
      <div className="b2b-dup-banner-info">
        <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
          <span className={`badge ${hasClusters ? 'warning' : 'success'}`}>
            <Icon name={hasClusters ? 'alertTriangle' : 'checkCircle'} size={13} />
            <span>
              {loading
                ? 'Đang quét trùng lặp...'
                : hasClusters
                  ? `Phát hiện ${clusters.length} cụm trùng lặp (${duplicateLeadCount} hồ sơ dư)`
                  : 'Không có hồ sơ trùng lặp'}
            </span>
          </span>
          {topCluster && (
            <span className="badge info tnum">
              Độ khớp cao nhất: {Math.round((topCluster.similarityScore || 0) * 100)}%
            </span>
          )}
          {topCluster && (topCluster.matchedFields || []).map((f) => (
            <span key={f} className="pill" style={{ fontSize: 11 }}>
              Khớp {FIELD_LABELS[f] || f}
            </span>
          ))}
        </div>
        <div className="muted" style={{ fontSize: 11.8, marginTop: 4 }}>
          {hasClusters
            ? `Cụm ưu tiên: "${topCluster.leads?.[0]?.companyName}" (${(topCluster.matchReasons || []).join(' · ')}). Gộp nguyên tử sẽ giữ nguyên lịch sử gửi mail, chuỗi Drip & hợp đồng.`
            : 'Hệ thống chuẩn hóa SĐT (+84/0), Email, Domain, MST & Trigram tên doanh nghiệp để phát hiện hồ sơ trùng.'}
        </div>
      </div>

      <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
        <label htmlFor="b2b-dup-threshold" className="muted" style={{ fontSize: 11.5, margin: 0 }}>
          Ngưỡng khớp:
        </label>
        <select
          id="b2b-dup-threshold"
          aria-label="Ngưỡng phát hiện trùng lặp"
          style={{ width: 'auto', minWidth: 94, height: 32, padding: '4px 8px', fontSize: 12 }}
          value={threshold}
          onChange={(e) => onThresholdChange?.(Number(e.target.value))}
          disabled={loading}
        >
          <option value={0.65}>65% (Rộng)</option>
          <option value={0.75}>75% (Chuẩn)</option>
          <option value={0.85}>85% (Chặt)</option>
          <option value={0.95}>95% (Rất chặt)</option>
        </select>

        <button
          type="button"
          className="btn ghost sm"
          onClick={() => onRescan?.(threshold)}
          disabled={loading}
          data-testid="b2b-dup-rescan-btn"
        >
          <Icon name="refresh" size={14} />
          <span>{loading ? 'Đang quét...' : 'Quét trùng lặp'}</span>
        </button>

        {hasClusters && (
          <button
            type="button"
            className="btn sm"
            onClick={() => onOpenMerge?.(topCluster, 0)}
            data-testid="b2b-open-merge-modal-btn"
          >
            <Icon name="layers" size={14} />
            <span>So sánh &amp; Gộp ({clusters.length})</span>
          </button>
        )}
      </div>
    </div>
  );
}
