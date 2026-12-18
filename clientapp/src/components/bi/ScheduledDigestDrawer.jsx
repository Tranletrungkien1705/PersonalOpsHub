import React from 'react';
import DetailDrawer from '../DetailDrawer';
import { fmtDate, fmtMoney } from '../../api/client';

export default function ScheduledDigestDrawer({ open, onClose, pulseResult }) {
  const pulse = pulseResult?.pulse || pulseResult;
  const digest = pulseResult?.digest;
  const eventLog = pulseResult?.eventLog;
  const metrics = digest?.metrics || {};

  return (
    <DetailDrawer
      open={open}
      onClose={onClose}
      eyebrow="BI SCHEDULED DIGEST"
      title={pulse?.name || 'Bản tin tổng hợp BI'}
      subtitle={pulse ? `${pulse.pulseCode} · Chu kỳ ${pulse.schedule} · Kênh ${pulse.channel}` : ''}
      badge={
        pulse ? (
          <span className={`badge ${pulse.lastStatus === 'Failed' ? 'danger' : 'success'}`}>
            {pulse.lastStatus || 'Sent'}
          </span>
        ) : null
      }
      size="lg"
    >
      {pulse && (
        <>
          <div className="drawer-section">
            <div className="drawer-section-title">Tóm tắt bản tin gần nhất</div>
            <p style={{ margin: 0, fontWeight: 600, color: 'var(--text)' }}>
              {digest?.summaryText || pulse.lastDigestSummary || 'Chưa có nội dung bản tin.'}
            </p>
            <div className="kv-grid" style={{ marginTop: 12 }}>
              <div>
                <div className="kv-label">Người nhận</div>
                <div className="kv-val">{pulse.recipients || '—'}</div>
              </div>
              <div>
                <div className="kv-label">Gửi gần nhất</div>
                <div className="kv-val">{fmtDate(pulse.lastSentAtUtc)}</div>
              </div>
              <div>
                <div className="kv-label">Lần chạy kế tiếp</div>
                <div className="kv-val">{fmtDate(pulse.nextRunAtUtc)}</div>
              </div>
              <div>
                <div className="kv-label">Trạng thái phát</div>
                <div className="kv-val">{eventLog?.deliveryStatus || pulse.lastStatus || '—'}</div>
              </div>
            </div>
          </div>

          {Object.keys(metrics).length > 0 && (
            <div className="drawer-section">
              <div className="drawer-section-title">Số liệu trực tiếp đính kèm trong bản tin</div>
              <div className="kv-grid">
                <div>
                  <div className="kv-label">Runway Tài chính</div>
                  <div className="kv-val">{Number(metrics.RunwayMonths ?? 0).toFixed(1)} tháng</div>
                </div>
                <div>
                  <div className="kv-label">Doanh thu YTD (NĐ 141/2026)</div>
                  <div className="kv-val">{fmtMoney(metrics.YtdGrossRevenueVnd)} ({Number(metrics.TaxThreshold1BnPct ?? 0).toFixed(1)}%)</div>
                </div>
                <div>
                  <div className="kv-label">Tổng thu đa nguồn</div>
                  <div className="kv-val">{fmtMoney(metrics.TotalIncomeVnd)}</div>
                </div>
                <div>
                  <div className="kv-label">Lãi ròng TMĐT</div>
                  <div className="kv-val">{fmtMoney(metrics.EcomNetProfitVnd)}</div>
                </div>
                <div>
                  <div className="kv-label">Tỷ lệ lỗi Job</div>
                  <div className="kv-val">{Number(metrics.JobFailureRatePct ?? 0).toFixed(1)}%</div>
                </div>
                <div>
                  <div className="kv-label">Kỳ chi trả chờ khóa</div>
                  <div className="kv-val">{Number(metrics.PendingPayoutLocks ?? 0)} kỳ</div>
                </div>
              </div>
            </div>
          )}
        </>
      )}
    </DetailDrawer>
  );
}
