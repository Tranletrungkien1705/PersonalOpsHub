import React, { useEffect, useRef, useState } from 'react';
import Icon from './Icons';
import ConsentCheckbox from './ConsentCheckbox';
import { api } from '../api/client';

export default function PrivacyModal({ open, onClose, session, notify }) {
  const backdropDown = useRef(false);
  const [email, setEmail] = useState(session?.email || '');
  const [fullName, setFullName] = useState(session?.displayName || '');
  const [consentStatus, setConsentStatus] = useState(null);
  const [tier1, setTier1] = useState(false);
  const [tier2, setTier2] = useState(false);
  const [consentErr, setConsentErr] = useState(false);
  const [saving, setSaving] = useState(false);

  async function refreshStatus(targetEmail = email) {
    try {
      const st = await api.consent.me({ email: targetEmail.trim() || undefined });
      setConsentStatus(st);
      if (st?.latestRecord) {
        setTier1(Boolean(st.hasAcceptedTier1));
        setTier2(Boolean(st.hasAcceptedTier2));
        if (!fullName && st.latestRecord.fullName) setFullName(st.latestRecord.fullName);
      }
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
  }

  useEffect(() => {
    if (!open) return;
    const nextEmail = session?.email || email;
    if (session?.email) setEmail(session.email);
    if (session?.displayName) setFullName(session.displayName);
    refreshStatus(nextEmail);
  }, [open, session?.email]);

  if (!open) return null;

  async function handleSaveConsent(e) {
    e.preventDefault();
    if (!tier1) {
      setConsentErr(true);
      notify?.('Cần tích đồng ý Mức 1 (NĐ 13/2023/NĐ-CP).', 'err');
      return;
    }
    setSaving(true);
    setConsentErr(false);
    try {
      const saved = await api.consent.accept({
        userId: email.trim(),
        email: email.trim(),
        fullName: fullName.trim() || email.trim(),
        role: session?.role || 'Member',
        systemCode: 'PersonalOpsHub',
        consentProfileAndLogin: true,
        consentPreferencesAndAiHistory: tier2
      });
      await refreshStatus(saved.email);
      notify?.('Đã lưu cấu hình đồng thuận NĐ 13/2023/NĐ-CP.', 'ok');
    } catch (err) {
      notify?.(err.message || 'Không thể lưu đồng thuận.', 'err');
    } finally {
      setSaving(false);
    }
  }

  async function handleRevoke(tier2Only) {
    if (!email.trim()) {
      notify?.('Vui lòng nhập Email để tra cứu hoặc thu hồi.', 'err');
      return;
    }
    setSaving(true);
    try {
      await api.consent.revoke({
        userId: email.trim(),
        email: email.trim(),
        revokeTier2Only: tier2Only
      });
      await refreshStatus(email);
      notify?.(tier2Only ? 'Đã tắt Mức 2 (giữ lại hồ sơ đăng nhập Mức 1).' : 'Đã thu hồi toàn bộ đồng thuận dữ liệu cá nhân.', 'ok');
    } catch (err) {
      notify?.(err.message || 'Không thể thu hồi đồng thuận.', 'err');
    } finally {
      setSaving(false);
    }
  }

  return (
    <div
      className="modal-bg"
      onMouseDown={(e) => { backdropDown.current = e.target === e.currentTarget; }}
      onClick={(e) => {
        if (backdropDown.current && e.target === e.currentTarget) onClose?.();
        backdropDown.current = false;
      }}
    >
      <div
        className="modal"
        onClick={(e) => e.stopPropagation()}
        role="dialog"
        aria-modal="true"
        aria-label="Riêng tư & Đồng thuận Nghị định 13/2023/NĐ-CP"
      >
        <div className="modal-head">
          <div className="row" style={{ gap: 8 }}>
            <Icon name="shieldCheck" size={17} />
            <div>
              <h2 style={{ margin: 0, fontSize: 15.5, fontWeight: 800 }}>Riêng tư &amp; Đồng thuận NĐ 13/2023</h2>
              <div className="muted" style={{ fontSize: 11.5 }}>
                Quản lý quyền dữ liệu cá nhân, tải xuống bản sao JSON và rút lại đồng thuận bất kỳ lúc nào
              </div>
            </div>
          </div>
          <button type="button" className="btn gray xs" onClick={onClose} aria-label="Đóng">
            <Icon name="x" size={14} />
          </button>
        </div>

        <form onSubmit={handleSaveConsent}>
          <div className="modal-body" style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
            <div className="form-grid">
              <div>
                <label htmlFor="privacy-email">Email hồ sơ</label>
                <div className="row" style={{ gap: 6, flexWrap: 'nowrap' }}>
                  <input
                    id="privacy-email"
                    type="email"
                    required
                    value={email}
                    onChange={(e) => setEmail(e.target.value)}
                    placeholder="user@personalopshub.vn"
                  />
                  <button
                    type="button"
                    className="btn ghost sm"
                    onClick={() => refreshStatus(email)}
                  >
                    Tra cứu
                  </button>
                </div>
              </div>
              <div>
                <label htmlFor="privacy-name">Họ và tên</label>
                <input
                  id="privacy-name"
                  required
                  value={fullName}
                  onChange={(e) => setFullName(e.target.value)}
                  placeholder="Nguyễn Văn A"
                />
              </div>
            </div>

            {consentStatus && (
              <div className="drawer-section" style={{ padding: '10px 12px' }}>
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 4 }}>
                  <strong style={{ fontSize: 12.5 }}>Trạng thái Đồng thuận Hiện tại</strong>
                  <span className={`badge ${consentStatus.hasAcceptedTier1 && !consentStatus.isRevoked ? 'success' : 'secondary'}`}>
                    {consentStatus.isRevoked
                      ? 'Đã thu hồi'
                      : consentStatus.hasAcceptedTier1
                        ? `Đang hiệu lực (v${consentStatus.policyVersion})`
                        : 'Chưa đồng thuận'}
                  </span>
                </div>
                <div className="muted" style={{ fontSize: 12 }}>
                  Mức 1 (Hồ sơ &amp; Đăng nhập): <strong>{consentStatus.hasAcceptedTier1 ? 'Đã đồng ý' : 'Chưa'}</strong> · Mức 2 (Giao diện &amp; AI):{' '}
                  <strong>{consentStatus.hasAcceptedTier2 ? 'Đang bật' : 'Đã tắt'}</strong>
                </div>
              </div>
            )}

            <ConsentCheckbox
              consentProfileAndLogin={tier1}
              consentPreferencesAndAiHistory={tier2}
              onChange={({ consentProfileAndLogin, consentPreferencesAndAiHistory }) => {
                setTier1(consentProfileAndLogin);
                setTier2(consentPreferencesAndAiHistory);
                if (consentProfileAndLogin) setConsentErr(false);
              }}
              showError={consentErr}
              disabled={saving}
            />

            <div className="row" style={{ justifyContent: 'space-between', gap: 8 }}>
              <div className="row" style={{ gap: 6 }}>
                <a
                  className="btn ghost xs"
                  href={api.consent.exportUrl({ email: email.trim(), download: 1 })}
                >
                  <Icon name="download" size={13} />
                  <span>Tải JSON Dữ liệu Cá nhân</span>
                </a>
                <button
                  type="button"
                  className="btn ghost xs"
                  disabled={saving || !email.trim()}
                  onClick={() => handleRevoke(true)}
                >
                  Tắt Mức 2
                </button>
                <button
                  type="button"
                  className="btn danger-ghost xs"
                  disabled={saving || !email.trim()}
                  onClick={() => handleRevoke(false)}
                >
                  Thu hồi toàn bộ
                </button>
              </div>
            </div>
          </div>

          <div className="modal-foot">
            <button type="button" className="btn ghost sm" onClick={onClose}>Đóng</button>
            <button type="submit" className="btn sm" disabled={saving || !tier1}>
              <Icon name="checkCircle" size={14} />
              <span>{saving ? 'Đang lưu...' : 'Cập nhật Đồng thuận'}</span>
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
