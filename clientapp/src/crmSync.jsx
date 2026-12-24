import React from 'react';

// Chữ của từng trạng thái gửi hồ sơ sang CRM: một nguồn cho trang Khách B2B và Chuỗi Drip.
const META = {
  Synced: { tone: 'success', vi: 'Đã đồng bộ', en: 'Synced' },
  Pending: { tone: 'warning', vi: 'Đang chờ gửi', en: 'Waiting to send' },
  Failed: { tone: 'danger', vi: 'Gửi lỗi', en: 'Sending failed' },
  Disabled: { tone: 'secondary', vi: 'Chưa bật đồng bộ', en: 'Sync is off' }
};
const isVi = (lang) => !lang || lang === 'vi';

export const crmSyncTone = (status) => META[status]?.tone || 'secondary';
export const crmSyncLabel = (status, lang) => META[status]?.[isVi(lang) ? 'vi' : 'en'] || status;

export function crmSyncButton(status, target, lang) {
  if (status === 'busy') return isVi(lang) ? 'Đang gửi...' : 'Sending...';
  if (status === 'Failed' || status === 'Pending') return isVi(lang) ? `Gửi lại ${target}` : `Resend to ${target}`;
  return isVi(lang) ? `Đồng bộ ${target}` : `Sync to ${target}`;
}

export function crmSyncToast(res, company, target, lang) {
  if (isVi(lang)) return res.message;
  switch (res.status) {
    case 'Synced': return `${target} confirmed it received ${company}.`;
    case 'Pending': return `Waiting to send: ${target} has not confirmed ${company} yet.`;
    case 'Disabled': return `Sync to ${target} is off. ${company} was not sent and not changed.`;
    default: return `Sending ${company} to ${target} failed (${res.httpStatus ? `HTTP ${res.httpStatus}` : 'no connection'}). Press resend to try again.`;
  }
}

export function CrmSyncConfig({ config, lang }) {
  if (!config) return null;
  const off = [!config.miniCskh && 'MiniCSKH', !config.miniDms && 'MiniDMS'].filter(Boolean).join(', ');
  if (!off) return null;
  return (
    <p className="muted" role="status" data-no-translate="true" style={{ margin: '0 0 10px', fontSize: 12.5 }}>
      {isVi(lang)
        ? `Đồng bộ sang ${off} đang tắt. Muốn bật cần địa chỉ nhận https hợp lệ của từng app.`
        : `Sync to ${off} is off. To turn it on, each app needs a valid https receiving address.`}
    </p>
  );
}
