import React, { useEffect, useMemo, useState } from 'react';
import Icon from './Icons';
import { fmtMoney } from '../api/client';

const MERGE_FIELDS = [
  { key: 'companyName', label: 'Tên doanh nghiệp' },
  { key: 'taxCode', label: 'Mã số thuế (MST)' },
  { key: 'industry', label: 'Ngành nghề' },
  { key: 'province', label: 'Tỉnh / Thành phố' },
  { key: 'address', label: 'Địa chỉ trụ sở' },
  { key: 'website', label: 'Website' },
  { key: 'publicEmail', label: 'Email công khai' },
  { key: 'publicHotline', label: 'Hotline / SĐT' },
  { key: 'companySize', label: 'Quy mô' },
  { key: 'stage', label: 'Giai đoạn phễu' },
  { key: 'estimatedDealVnd', label: 'Giá trị cơ hội (VNĐ)' },
  { key: 'notes', label: 'Ghi chú chăm sóc' }
];

export function EnrichCompanyButton({
  leadId,
  busy = false,
  size = 'xs',
  variant = 'ghost',
  label = 'Enrich MST/Domain',
  onEnrich
}) {
  return (
    <button
      type="button"
      className={`btn ${variant} ${size}`}
      disabled={busy || !leadId}
      onClick={(e) => {
        e.stopPropagation();
        onEnrich?.(leadId);
      }}
      title="Làm giàu thông tin MST, vùng miền & tên miền doanh nghiệp Việt Nam"
      data-testid={`b2b-enrich-btn-${leadId}`}
      style={{ whiteSpace: 'nowrap' }}
    >
      <Icon name="zap" size={13} />
      <span>{busy ? 'Đang làm giàu...' : label}</span>
    </button>
  );
}

export function SelectWinnerField({
  fieldKey,
  candidates = [],
  selectedValue,
  onSelect
}) {
  return (
    <div className="b2b-winner-options">
      {candidates.map((c) => {
        const rawVal = c[fieldKey];
        const strVal = rawVal === null || rawVal === undefined ? '' : String(rawVal);
        const displayVal = fieldKey === 'estimatedDealVnd'
          ? fmtMoney(rawVal)
          : (strVal || '— (Trống)');
        const isChecked = String(selectedValue ?? '') === strVal;
        return (
          <label
            key={`${fieldKey}-${c.id}`}
            className={`b2b-winner-option${isChecked ? ' selected' : ''}`}
          >
            <input
              type="radio"
              name={`winner-${fieldKey}`}
              checked={isChecked}
              onChange={() => onSelect(fieldKey, strVal)}
            />
            <span className="b2b-winner-text">
              <strong style={{ fontSize: 10.5, color: 'var(--text-muted)' }}>#{c.id}:</strong>{' '}
              <span>{displayVal}</span>
            </span>
          </label>
        );
      })}
    </div>
  );
}

export function SideBySideMergeModal({
  open,
  clusters = [],
  initialClusterIndex = 0,
  onClose,
  onMergeSubmit,
  onEnrichLead,
  enrichingLeadId = null,
  merging = false
}) {
  const [clusterIdx, setClusterIdx] = useState(initialClusterIndex);
  const [survivorId, setSurvivorId] = useState(null);
  const [fieldOverrides, setFieldOverrides] = useState({});

  const activeCluster = clusters[clusterIdx] || clusters[0] || null;
  const candidates = activeCluster?.leads || [];

  useEffect(() => {
    setClusterIdx(initialClusterIndex);
  }, [initialClusterIndex, open]);

  useEffect(() => {
    if (!activeCluster || candidates.length === 0) return;
    const defaultSurvivor = activeCluster.suggestedSurvivorId || candidates[0].id;
    setSurvivorId(defaultSurvivor);

    const survivorObj = candidates.find((c) => c.id === defaultSurvivor) || candidates[0];
    const initialOverrides = {};
    MERGE_FIELDS.forEach((f) => {
      const sVal = survivorObj[f.key];
      if (sVal !== null && sVal !== undefined && String(sVal).trim() !== '' && !(f.key === 'estimatedDealVnd' && Number(sVal) <= 0)) {
        initialOverrides[f.key] = String(sVal);
      } else {
        const fallback = candidates.find((c) => {
          const v = c[f.key];
          return v !== null && v !== undefined && String(v).trim() !== '' && !(f.key === 'estimatedDealVnd' && Number(v) <= 0);
        });
        initialOverrides[f.key] = fallback ? String(fallback[f.key]) : '';
      }
    });
    setFieldOverrides(initialOverrides);
  }, [activeCluster, candidates]);

  const relinkPreview = useMemo(() => {
    const dups = candidates.filter((c) => c.id !== survivorId);
    return {
      duplicateCount: dups.length,
      outreachLogs: dups.reduce((s, d) => s + Number(d.outreachCount || 0), 0),
      dripEnrollments: dups.reduce((s, d) => s + Number(d.dripEnrollmentCount || 0), 0),
      contractDeals: dups.reduce((s, d) => s + Number(d.contractDealCount || 0), 0),
      notesCount: dups.filter((d) => String(d.notes || '').trim() !== '').length
    };
  }, [candidates, survivorId]);

  if (!open || !activeCluster) return null;

  const duplicateIds = candidates.filter((c) => c.id !== survivorId).map((c) => c.id);

  const handleFieldPick = (key, val) => {
    setFieldOverrides((prev) => ({ ...prev, [key]: val }));
  };

  const handleConfirm = async () => {
    if (!survivorId || duplicateIds.length === 0 || merging) return;
    await onMergeSubmit?.({
      entityType: 'Lead',
      survivorId,
      duplicateIds,
      fieldOverrides
    });
  };

  return (
    <div
      className="vc-modal-backdrop"
      role="presentation"
      onClick={() => { if (!merging) onClose?.(); }}
    >
      <div
        className="vc-modal b2b-merge-modal"
        role="dialog"
        aria-modal="true"
        aria-label="So sánh và gộp hồ sơ doanh nghiệp trùng lặp"
        data-testid="b2b-side-by-side-merge-modal"
        onClick={(e) => e.stopPropagation()}
      >
        <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-start', marginBottom: 10 }}>
          <div style={{ minWidth: 0 }}>
            <div className="row" style={{ gap: 6, flexWrap: 'wrap', marginBottom: 4 }}>
              <span className="badge warning">
                Độ tương đồng {Math.round((activeCluster.similarityScore || 0) * 100)}%
              </span>
              {(activeCluster.matchedFields || []).map((f) => (
                <span key={f} className="pill" style={{ fontSize: 11 }}>{f}</span>
              ))}
            </div>
            <h3 style={{ margin: 0, fontSize: 16, fontWeight: 800 }}>
              So sánh &amp; Gộp hồ sơ doanh nghiệp trùng lặp
            </h3>
            <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
              Chọn hồ sơ chính (Survivor) và chọn giá trị thắng cho từng trường trước khi gộp nguyên tử.
            </div>
          </div>
          <button
            type="button"
            className="btn gray xs"
            disabled={merging}
            onClick={onClose}
            aria-label="Đóng cửa sổ gộp hồ sơ"
          >
            <Icon name="x" size={14} />
          </button>
        </div>

        {clusters.length > 1 && (
          <div className="pill-tabs" style={{ marginBottom: 10 }}>
            {clusters.map((c, idx) => (
              <button
                key={c.clusterId}
                type="button"
                className={`pill-tab${idx === clusterIdx ? ' active' : ''}`}
                onClick={() => setClusterIdx(idx)}
              >
                Cụm #{idx + 1} ({c.leads?.length || 0} DN · {Math.round((c.similarityScore || 0) * 100)}%)
              </button>
            ))}
          </div>
        )}

        {/* Chọn hồ sơ chính & Enrich 1 chạm */}
        <div className="b2b-merge-survivor-bar">
          <div style={{ fontSize: 12, fontWeight: 700, marginBottom: 6 }}>
            1. Chọn hồ sơ chính giữ lại (Survivor):
          </div>
          <div className="b2b-merge-survivor-grid">
            {candidates.map((c) => {
              const isSurv = c.id === survivorId;
              return (
                <div
                  key={c.id}
                  className={`b2b-survivor-card${isSurv ? ' active' : ''}`}
                  onClick={() => setSurvivorId(c.id)}
                >
                  <div className="row" style={{ justifyContent: 'space-between', gap: 6 }}>
                    <label className="row" style={{ gap: 6, margin: 0, cursor: 'pointer', fontWeight: 700 }}>
                      <input
                        type="radio"
                        name="merge-survivor"
                        checked={isSurv}
                        onChange={() => setSurvivorId(c.id)}
                      />
                      <span>#{c.id} · {c.companyName}</span>
                    </label>
                    <span className="badge info">{c.aiScore}đ</span>
                  </div>
                  <div className="muted" style={{ fontSize: 11.2, marginTop: 4 }}>
                    MST: <span className="mono">{c.taxCode || 'Thiếu'}</span> · {c.province} · Giai đoạn: {c.stage}
                  </div>
                  <div className="row" style={{ justifyContent: 'space-between', marginTop: 6, gap: 6 }}>
                    <span className="muted" style={{ fontSize: 11 }}>
                      {isSurv ? '✓ Giữ làm hồ sơ chính' : 'Sẽ đánh dấu MERGED'}
                    </span>
                    <EnrichCompanyButton
                      leadId={c.id}
                      busy={enrichingLeadId === c.id}
                      onEnrich={onEnrichLead}
                    />
                  </div>
                </div>
              );
            })}
          </div>
        </div>

        {/* Bảng so sánh từng trường + Radio Winner Picker */}
        <div style={{ fontSize: 12, fontWeight: 700, margin: '10px 0 6px' }}>
          2. Chọn giá trị thắng cho từng trường dữ liệu:
        </div>
        <div className="table-wrap" style={{ maxHeight: 320, overflowY: 'auto', border: '1px solid var(--border)', borderRadius: 10 }}>
          <table>
            <thead>
              <tr>
                <th style={{ width: 145 }}>Trường thông tin</th>
                <th>Chọn giá trị giữ lại cho hồ sơ sau gộp</th>
              </tr>
            </thead>
            <tbody>
              {MERGE_FIELDS.map((f) => (
                <tr key={f.key}>
                  <td style={{ fontWeight: 700, verticalAlign: 'top' }}>{f.label}</td>
                  <td>
                    <SelectWinnerField
                      fieldKey={f.key}
                      candidates={candidates}
                      selectedValue={fieldOverrides[f.key]}
                      onSelect={handleFieldPick}
                    />
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>

        {/* Xem trước liên kết con sẽ chuyển sang Survivor */}
        <div className="b2b-nd13-box" style={{ marginTop: 10 }} data-testid="b2b-merge-relink-preview">
          <strong>3. Xem trước chuyển liên kết nguyên tử (Transaction + Audit Log):</strong>{' '}
          Gộp <strong>{relinkPreview.duplicateCount}</strong> bản ghi trùng vào <strong>#{survivorId}</strong> · Chuyển{' '}
          <strong>{relinkPreview.outreachLogs}</strong> nhật ký gửi mail,{' '}
          <strong>{relinkPreview.dripEnrollments}</strong> chuỗi Drip,{' '}
          <strong>{relinkPreview.contractDeals}</strong> hợp đồng &amp;{' '}
          <strong>{relinkPreview.notesCount}</strong> ghi chú chăm sóc.
        </div>

        <div className="row" style={{ justifyContent: 'flex-end', gap: 8, marginTop: 14 }}>
          <button type="button" className="btn gray sm" disabled={merging} onClick={onClose}>
            Hủy
          </button>
          <button
            type="button"
            className="btn sm"
            disabled={merging || !survivorId || duplicateIds.length === 0}
            onClick={handleConfirm}
            data-testid="b2b-confirm-merge-btn"
          >
            <Icon name="checkCircle" size={14} />
            <span>{merging ? 'Đang gộp nguyên tử...' : `Xác nhận gộp (${duplicateIds.length} → #${survivorId})`}</span>
          </button>
        </div>
      </div>
    </div>
  );
}

export const DuplicateMergeModal = SideBySideMergeModal;
export default SideBySideMergeModal;
