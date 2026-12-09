import React, { useRef, useState } from 'react';

export const CONSENT_POLICY_VERSION = '2026.1';

export default function ConsentCheckbox({
  consentProfileAndLogin = false,
  consentPreferencesAndAiHistory = false,
  onChangeTier1,
  onChangeTier2,
  onChange,
  showError = false,
  policyVersion = CONSENT_POLICY_VERSION,
  disabled = false
}) {
  const [policyModalOpen, setPolicyModalOpen] = useState(false);
  const backdropRef = useRef(false);

  const handleTier1 = (checked) => {
    onChangeTier1?.(checked);
    onChange?.({
      consentProfileAndLogin: checked,
      consentPreferencesAndAiHistory
    });
  };

  const handleTier2 = (checked) => {
    onChangeTier2?.(checked);
    onChange?.({
      consentProfileAndLogin,
      consentPreferencesAndAiHistory: checked
    });
  };

  return (
    <div className={`vc-consent-box ${showError && !consentProfileAndLogin ? 'vc-consent-error' : ''}`}>
      <label className="vc-consent-row">
        <input
          type="checkbox"
          checked={Boolean(consentProfileAndLogin)}
          onChange={(e) => handleTier1(e.target.checked)}
          disabled={disabled}
          aria-required="true"
        />
        <span>
          <span className="vc-consent-badge vc-consent-badge-req">Bắt buộc · Mức 1</span>
          Tôi đồng ý cho PersonalOpsHub lưu trữ và sử dụng thông tin cá nhân (Họ tên, Email, SĐT, Vai trò vận hành và thông tin phiên) để xác thực tài khoản và phục vụ nghiệp vụ theo{' '}
          <strong>Nghị định 13/2023/NĐ-CP</strong>.
        </span>
      </label>

      <label className="vc-consent-row">
        <input
          type="checkbox"
          checked={Boolean(consentPreferencesAndAiHistory)}
          onChange={(e) => handleTier2(e.target.checked)}
          disabled={disabled}
        />
        <span>
          <span className="vc-consent-badge vc-consent-badge-opt">Tùy chọn · Mức 2</span>
          Cho phép ghi nhớ tùy chỉnh giao diện (bộ lọc 117 SKU, tỷ giá CNY, chế độ hiển thị) và lịch sử hội thoại trợ lý vận hành theo tài khoản của tôi.
        </span>
      </label>

      {showError && !consentProfileAndLogin ? (
        <div role="alert" style={{ color: '#b91c1c', fontSize: 12.2, fontWeight: 600 }}>
          Vui lòng tích đồng ý Mức 1 (NĐ 13/2023/NĐ-CP) trước khi tiếp tục.
        </div>
      ) : null}

      <button
        type="button"
        className="vc-consent-policy-link"
        onClick={() => setPolicyModalOpen(true)}
      >
        Xem chi tiết Chính sách Lưu trữ Dữ liệu (v{policyVersion})
      </button>

      {policyModalOpen && (
        <div
          className="vc-modal-backdrop"
          role="dialog"
          aria-modal="true"
          aria-label="Chính sách Bảo vệ Dữ liệu Cá nhân NĐ 13/2023"
          onMouseDown={(e) => { backdropRef.current = e.target === e.currentTarget; }}
          onClick={(e) => {
            if (backdropRef.current && e.target === e.currentTarget) setPolicyModalOpen(false);
            backdropRef.current = false;
          }}
        >
          <div className="vc-modal" onClick={(e) => e.stopPropagation()}>
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12, gap: 8 }}>
              <h3 style={{ margin: 0, fontSize: 16, color: '#0f172a' }}>
                Chính sách Bảo vệ Dữ liệu Cá nhân (v{policyVersion})
              </h3>
              <button
                type="button"
                className="btn gray xs"
                onClick={() => setPolicyModalOpen(false)}
                aria-label="Đóng chính sách"
              >
                Đóng
              </button>
            </div>
            <div style={{ fontSize: 13, lineHeight: 1.55, color: '#334155', display: 'grid', gap: 10 }}>
              <p style={{ margin: 0 }}>
                <strong>Căn cứ pháp lý:</strong> Nghị định 13/2023/NĐ-CP về Bảo vệ dữ liệu cá nhân.
              </p>
              <div>
                <strong>1. Dữ liệu thu thập &amp; lưu trữ:</strong>
                <ul style={{ margin: '4px 0 0 18px', padding: 0 }}>
                  <li>Họ và tên, Email, Số điện thoại &amp; Vai trò vận hành trong PersonalOpsHub.</li>
                  <li>Nhật ký đồng thuận &amp; thông tin phiên đăng nhập (thời điểm UTC, IP, User-Agent).</li>
                  <li>Tùy chọn giao diện &amp; lịch sử trợ lý (chỉ lưu khi bật Mức 2).</li>
                </ul>
              </div>
              <div>
                <strong>2. Thời hạn lưu trữ:</strong> Trong suốt thời gian tài khoản hoạt động và tối đa 12 tháng sau khi yêu cầu hủy/xóa theo quy định kế toán - thuế Việt Nam.
              </div>
              <div>
                <strong>3. Quyền của chủ thể dữ liệu:</strong> Xem trạng thái, tải xuống bản sao JSON (<code>/api/v1/consent/export</code>), tắt Mức 2 hoặc thu hồi toàn bộ đồng thuận bất cứ lúc nào.
              </div>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
