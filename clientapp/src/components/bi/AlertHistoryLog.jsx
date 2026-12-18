import React, { useMemo, useState } from 'react';
import Icon from '../Icons';
import PaginationBar from '../PaginationBar';
import { fmtDate } from '../../api/client';

export default function AlertHistoryLog({ events = [], onRefresh }) {
  const [eventType, setEventType] = useState('Tất cả');
  const [severity, setSeverity] = useState('Tất cả');
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(15);

  const filtered = useMemo(() => {
    return events.filter((ev) => {
      if (eventType !== 'Tất cả' && ev.eventType !== eventType) return false;
      if (severity !== 'Tất cả' && ev.severity !== severity) return false;
      return true;
    });
  }, [events, eventType, severity]);

  const safePage = Math.min(page, Math.max(1, Math.ceil(filtered.length / pageSize)));
  const paged = useMemo(() => {
    const start = (safePage - 1) * pageSize;
    return filtered.slice(start, start + pageSize);
  }, [filtered, safePage, pageSize]);

  return (
    <div className="card">
      <div className="card-header">
        <h2 className="card-title">
          <Icon name="history" size={16} />
          <span>Nhật ký Sự kiện Cảnh báo &amp; Bản tin Pulse ({filtered.length})</span>
        </h2>
        <div className="row" style={{ gap: 8 }}>
          <select
            aria-label="Lọc loại sự kiện"
            value={eventType}
            onChange={(e) => { setEventType(e.target.value); setPage(1); }}
            style={{ width: 'auto' }}
          >
            <option value="Tất cả">Mọi sự kiện</option>
            <option value="ThresholdTriggered">Cảnh báo ngưỡng</option>
            <option value="PulseDigestSent">Pulse định kỳ</option>
            <option value="PulseTestSent">Pulse chạy thử</option>
          </select>
          <select
            aria-label="Lọc mức độ"
            value={severity}
            onChange={(e) => { setSeverity(e.target.value); setPage(1); }}
            style={{ width: 'auto' }}
          >
            <option value="Tất cả">Mọi mức độ</option>
            <option value="Critical">Critical</option>
            <option value="Warning">Warning</option>
            <option value="Info">Info</option>
          </select>
          {onRefresh && (
            <button type="button" className="btn ghost xs" onClick={onRefresh}>
              <Icon name="refresh" size={13} />
              <span>Làm mới</span>
            </button>
          )}
        </div>
      </div>

      <div className="table-wrap">
        <table>
          <thead>
            <tr>
              <th>Thời điểm</th>
              <th>Loại sự kiện</th>
              <th>Mã</th>
              <th>Tiêu đề &amp; Diễn giải</th>
              <th>Kênh</th>
              <th>Mức độ</th>
              <th>Trạng thái phát</th>
            </tr>
          </thead>
          <tbody>
            {paged.length === 0 ? (
              <tr>
                <td colSpan={7} className="center muted">Chưa có sự kiện cảnh báo hoặc bản tin Pulse nào.</td>
              </tr>
            ) : (
              paged.map((ev) => (
                <tr key={ev.id}>
                  <td className="mono" style={{ whiteSpace: 'nowrap' }}>{fmtDate(ev.createdAtUtc)}</td>
                  <td>
                    <span className={`badge ${ev.eventType === 'ThresholdTriggered' ? 'warning' : 'info'}`}>
                      {ev.eventType}
                    </span>
                  </td>
                  <td className="mono">{ev.ruleOrPulseCode || '—'}</td>
                  <td>
                    <div style={{ fontWeight: 700 }}>{ev.title}</div>
                    <div className="muted" style={{ fontSize: 11.8 }}>{ev.message}</div>
                  </td>
                  <td>{ev.channel}</td>
                  <td>
                    <span className={`badge ${ev.severity === 'Critical' ? 'danger' : ev.severity === 'Warning' ? 'warning' : 'secondary'}`}>
                      {ev.severity}
                    </span>
                  </td>
                  <td>
                    <span className={`badge ${ev.deliveryStatus === 'Failed' ? 'danger' : 'success'}`}>
                      {ev.deliveryStatus}
                    </span>
                  </td>
                </tr>
              ))
            )}
          </tbody>
        </table>
      </div>

      <PaginationBar
        page={safePage}
        pageSize={pageSize}
        totalCount={filtered.length}
        onPageChange={setPage}
        onPageSizeChange={(sz) => { setPageSize(sz); setPage(1); }}
      />
    </div>
  );
}
