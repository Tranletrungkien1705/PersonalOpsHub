import React, { useEffect, useRef, useState } from 'react';
import Icon from './Icons';
import ConsentCheckbox from './ConsentCheckbox';
import { api } from '../api/client';

const ROLE_OPTIONS = [
  { value: 'DropshipManager', label: 'DropshipManager (Điều hành Nguồn hàng 1688)' },
  { value: 'Accountant', label: 'Accountant (Kế toán Thuế & HĐĐT)' },
  { value: 'Warehouse', label: 'Warehouse (Thủ kho & Nhập khẩu)' },
  { value: 'Sales', label: 'Sales / CSKH (Kinh doanh & Đơn hàng)' },
  { value: 'Admin', label: 'Admin (Quản trị hệ thống)' }
];

export default function LoginModal({ open, onClose, onSuccess, onRegistered, ssoLoginUrl = '/api/auth/sso/login' }) {
  const [mode, setMode] = useState('login');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [fullName, setFullName] = useState('');
  const [phone, setPhone] = useState('');
  const [role, setRole] = useState('DropshipManager');
  const [tier1, setTier1] = useState(false);
  const [tier2, setTier2] = useState(false);
  const [consentErr, setConsentErr] = useState(false);
  const [showPassword, setShowPassword] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const emailRef = useRef(null);
  const backdropDown = useRef(false);

  useEffect(() => {
    if (open) {
      setError('');
      setPassword('');
      setShowPassword(false);
      setConsentErr(false);
      setTimeout(() => emailRef.current?.focus(), 40);
    }
  }, [open, mode]);

  if (!open) return null;

  async function handleSubmit(e) {
    e.preventDefault();
    if (!email.trim() || !password) {
      setError('Vui lòng nhập đầy đủ email và mật khẩu.');
      return;
    }

    if (mode === 'register' && !tier1) {
      setConsentErr(true);
      setError('Vui lòng tích đồng ý Mức 1 (NĐ 13/2023/NĐ-CP) trước khi đăng ký.');
      return;
    }

    setLoading(true);
    setError('');
    setConsentErr(false);
    try {
      if (mode === 'register') {
        if (!fullName.trim()) {
          setError('Vui lòng nhập họ và tên.');
          setLoading(false);
          return;
        }
        const res = await api.register({
          fullName: fullName.trim(),
          email: email.trim(),
          phone: phone.trim() || null,
          role,
          password,
          consentProfileAndLogin: true,
          consentPreferencesAndAiHistory: tier2
        });
        onRegistered?.(res);
        onClose();
      } else {
        const session = await api.login(email.trim(), password);
        onSuccess?.(session);
        onClose();
      }
    } catch (err) {
      setError(err?.message || 'Thao tác không thành công.');
    } finally {
      setLoading(false);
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
        className="modal login-modal"
        onClick={(e) => e.stopPropagation()}
        role="dialog"
        aria-modal="true"
        aria-label="Đăng nhập Quản trị & Đăng ký PersonalOps Hub"
      >
        <div className="modal-head">
          <div className="row" style={{ gap: 10 }}>
            <div className="login-badge-icon">
              <Icon name="lock" size={16} />
            </div>
            <div>
              <h2 style={{ margin: 0, fontSize: 15.5, fontWeight: 800 }}>
                {mode === 'login' ? 'Đăng nhập Quản trị & MiniSSO' : 'Đăng ký & Đồng thuận NĐ 13/2023'}
              </h2>
              <div className="muted" style={{ fontSize: 11.5 }}>
                Mở khóa Tổng quan, Job, Email &amp; Workflow TMĐT
              </div>
            </div>
          </div>
          <button type="button" className="btn gray xs" onClick={onClose} aria-label="Đóng hộp thoại đăng nhập">
            <Icon name="x" size={14} />
          </button>
        </div>

        <form onSubmit={handleSubmit}>
          <div className="modal-body" style={{ display: 'flex', flexDirection: 'column', gap: 11 }}>
            <div className="pill-tabs" style={{ marginBottom: 2 }}>
              <button
                type="button"
                className={`pill-tab ${mode === 'login' ? 'active' : ''}`}
                onClick={() => setMode('login')}
              >
                Đăng nhập Quản trị
              </button>
              <button
                type="button"
                className={`pill-tab ${mode === 'register' ? 'active' : ''}`}
                onClick={() => setMode('register')}
              >
                Đăng ký &amp; Đồng thuận NĐ 13
              </button>
            </div>

            {mode === 'login' && (
              <a
                href={ssoLoginUrl}
                className="btn"
                style={{ textDecoration: 'none', justifyContent: 'center', width: '100%' }}
              >
                <Icon name="shieldCheck" size={15} />
                <span>Đăng nhập 1 chạm qua MiniSSO (OAuth2 / OIDC)</span>
              </a>
            )}

            <div className="login-info-banner">
              <Icon name="shieldCheck" size={15} />
              <span>
                {mode === 'login'
                  ? 'Khu vực Nguồn hàng 1688–TikTok mở công khai. Dùng MiniSSO hoặc tài khoản Quản trị nội bộ để mở khóa khu vực Điều hành.'
                  : 'Đăng ký tài khoản mới và xác nhận đồng thuận lưu trữ dữ liệu cá nhân theo Nghị định 13/2023/NĐ-CP.'}
              </span>
            </div>

            {error && (
              <div className="login-error-alert" role="alert">
                <Icon name="alertTriangle" size={15} />
                <span>{error}</span>
              </div>
            )}

            {mode === 'register' && (
              <div className="form-grid">
                <div>
                  <label htmlFor="reg-fullname">Họ và tên (*)</label>
                  <input
                    id="reg-fullname"
                    type="text"
                    required
                    placeholder="Nguyễn Minh Hoàng"
                    value={fullName}
                    onChange={(e) => setFullName(e.target.value)}
                  />
                </div>
                <div>
                  <label htmlFor="reg-phone">Số điện thoại</label>
                  <input
                    id="reg-phone"
                    type="tel"
                    placeholder="0901234567"
                    value={phone}
                    onChange={(e) => setPhone(e.target.value)}
                  />
                </div>
              </div>
            )}

            <div>
              <label htmlFor="login-email">Email {mode === 'login' ? 'quản trị' : 'đăng ký (*)'}</label>
              <input
                ref={emailRef}
                id="login-email"
                type="email"
                autoComplete="username"
                required
                placeholder="admin@personalopshub.vn"
                value={email}
                onChange={(e) => setEmail(e.target.value)}
              />
            </div>

            <div>
              <label htmlFor="login-password">Mật khẩu {mode === 'register' ? '(>= 6 ký tự)' : ''}</label>
              <div className="password-input-wrap">
                <input
                  id="login-password"
                  type={showPassword ? 'text' : 'password'}
                  autoComplete={mode === 'login' ? 'current-password' : 'new-password'}
                  required
                  minLength={mode === 'register' ? 6 : undefined}
                  placeholder={mode === 'login' ? 'Nhập mật khẩu quản trị hoặc MiniSSO...' : 'Nhập mật khẩu (>= 6 ký tự)...'}
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                />
                <button
                  type="button"
                  className="password-toggle-btn"
                  onClick={() => setShowPassword((v) => !v)}
                  aria-label={showPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                  title={showPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}
                >
                  <Icon name={showPassword ? 'eyeOff' : 'eye'} size={15} />
                </button>
              </div>
            </div>

            {mode === 'register' && (
              <>
                <div>
                  <label htmlFor="reg-role">Vai trò công việc</label>
                  <select id="reg-role" value={role} onChange={(e) => setRole(e.target.value)}>
                    {ROLE_OPTIONS.map((opt) => (
                      <option key={opt.value} value={opt.value}>{opt.label}</option>
                    ))}
                  </select>
                </div>

                <ConsentCheckbox
                  consentProfileAndLogin={tier1}
                  consentPreferencesAndAiHistory={tier2}
                  onChange={({ consentProfileAndLogin, consentPreferencesAndAiHistory }) => {
                    setTier1(consentProfileAndLogin);
                    setTier2(consentPreferencesAndAiHistory);
                    if (consentProfileAndLogin) setConsentErr(false);
                  }}
                  showError={consentErr}
                  disabled={loading}
                />
              </>
            )}
          </div>

          <div className="modal-foot">
            <button type="button" className="btn gray sm" onClick={onClose} disabled={loading}>
              Hủy
            </button>
            <button type="submit" className="btn sm" disabled={loading || (mode === 'register' && !tier1)}>
              <Icon name={mode === 'login' ? 'logIn' : 'checkCircle'} size={14} />
              <span>
                {loading
                  ? 'Đang xử lý...'
                  : mode === 'login'
                    ? 'Đăng nhập Quản trị'
                    : 'Đăng ký & Lưu đồng thuận'}
              </span>
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
