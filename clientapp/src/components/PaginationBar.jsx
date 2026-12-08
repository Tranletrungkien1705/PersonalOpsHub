import React from 'react';

function buildPageTokens(currentPage, totalPages) {
  if (totalPages <= 7) {
    return Array.from({ length: totalPages }, (_, idx) => idx + 1);
  }
  if (currentPage <= 3) {
    return [1, 2, 3, 4, '...', totalPages];
  }
  if (currentPage >= totalPages - 2) {
    return [1, '...', totalPages - 3, totalPages - 2, totalPages - 1, totalPages];
  }
  return [1, '...', currentPage - 1, currentPage, currentPage + 1, '...', totalPages];
}

/**
 * Reusable table pagination footer with Vietnamese labels, page-size selector, and ellipsis buttons.
 */
export default function PaginationBar({
  page = 1,
  pageSize = 15,
  totalItems = 0,
  onPageChange,
  onPageSizeChange,
  pageSizeOptions = [15, 25, 50],
  itemLabel = 'mục'
}) {
  const safeTotal = Math.max(0, Number(totalItems) || 0);
  if (safeTotal === 0) return null;

  const safeSize = Math.max(1, Number(pageSize) || 15);
  const totalPages = Math.max(1, Math.ceil(safeTotal / safeSize));
  const safePage = Math.min(Math.max(1, Number(page) || 1), totalPages);
  const start = (safePage - 1) * safeSize + 1;
  const end = Math.min(safeTotal, safePage * safeSize);

  const normalizedOptions = pageSizeOptions.includes(safeSize)
    ? pageSizeOptions
    : [...pageSizeOptions, safeSize].sort((a, b) => a - b);

  const tokens = buildPageTokens(safePage, totalPages);

  return (
    <div className="pagination-bar" role="navigation" aria-label={`Phân trang ${itemLabel}`}>
      <div className="pagination-info">
        <span className="tnum">
          Trang <strong>{safePage} / {totalPages}</strong> · Tổng <strong>{safeTotal}</strong> {itemLabel} ({start}–{end})
        </span>
        {onPageSizeChange && (
          <select
            className="pagination-size-select"
            value={safeSize}
            onChange={(e) => {
              const nextSize = Number(e.target.value);
              onPageSizeChange(nextSize);
            }}
            aria-label={`Số ${itemLabel} mỗi trang`}
          >
            {normalizedOptions.map((opt) => (
              <option key={opt} value={opt}>
                {opt} / trang
              </option>
            ))}
          </select>
        )}
      </div>

      <div className="pagination-pages">
        <button
          type="button"
          className="pagination-btn"
          disabled={safePage <= 1}
          onClick={() => onPageChange?.(safePage - 1)}
          aria-label="Trang trước"
        >
          ‹ Trước
        </button>

        {tokens.map((tok, idx) =>
          tok === '...' ? (
            <span key={`ellipsis-${idx}`} className="pagination-ellipsis" aria-hidden="true">
              …
            </span>
          ) : (
            <button
              key={tok}
              type="button"
              className={`pagination-btn${tok === safePage ? ' active' : ''}`}
              onClick={() => onPageChange?.(tok)}
              aria-current={tok === safePage ? 'page' : undefined}
              aria-label={`Trang ${tok}`}
            >
              {tok}
            </button>
          )
        )}

        <button
          type="button"
          className="pagination-btn"
          disabled={safePage >= totalPages}
          onClick={() => onPageChange?.(safePage + 1)}
          aria-label="Trang sau"
        >
          Sau ›
        </button>
      </div>
    </div>
  );
}
