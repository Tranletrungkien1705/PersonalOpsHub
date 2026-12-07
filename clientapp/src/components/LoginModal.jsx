import React, { useEffect, useRef, useState } from 'react';
import Icon from './Icons';
import { api } from '../api/client';

export default function LoginModal({ open, onClose, onSuccess }) {
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [showPassword, setShowPassword] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const emailRef = useRef(null);

  useEffect(() => {
    if (open) {
      setError('');
      setPassword('');
      setShowPassword(false);
      setTimeout(() => emailRef.current?.focus(), 40);
    }
  }, [open]);

  if (!open) return null;

  async function handleSubmit(e) {
    e.preventDefault();
    if (!email.trim() || !password) {
      setError('Vui lòng nhập đầy đủ email và mật khẩu quản trị.');
      return;
    }

    setLoading(true);
    setError('');
    try {
      const session = await api.login(email.trim(), password);
      if (onSuccess) onSuccess(session);
      onClose();
    } catch (err) {
      setError(err?.message || 'Email hoặc mật khẩu không đúng.');
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="modal-bg" onClick={onClose}>
      <div
        className="modal login-modal"
        onClick={(e) => e.stopPropagation()}
        role="dialog"
        aria-modal="true"
        aria-label="Đăng nhập Quản trị PersonalOps Hub"
      >
        <div className="modal-head">
          <div className="row" style={{ gap: 10 }}>
            <div className="login-badge-icon">
              <Icon name="lock" size={16} />
            </div>
            <div>
              <h2 style={{ margin: 0, fontSize: 15.5, fontWeight: 800 }}>Đăng nhập Quản trị</h2>
              <div className="muted" style={{ fontSize: 11.5 }}>
                Mở khóa Tổng quan, Job, Email, Workflow TMĐT &amp; Chỉnh sửa Nguồn hàng
              </div>
            </div>
          </div>
          <button type="button" className="btn gray xs" onClick={onClose} aria-label="Đóng hộp thoại đăng nhập">
            <Icon name="x" size={14} />
          </button>
        </div>

        <form onSubmit={handleSubmit}>
          <div className="modal-body" style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
            <div className="login-info-banner">
              <Icon name="shieldCheck" size={15} />
              <span>
                Khu vực Nguồn hàng 1688–TikTok mở công khai. Các màn hình điều hành cá nhân (Tổng quan, Job, Email, Workflow, Tiện ích) yêu cầu đăng nhập Quản trị.
              </span>
            </div>

            {error && (
              <div className="login-error-alert" role="alert">
                <Icon name="alertTriangle" size={15} />
                <span>{error}</span>
              </div>
            )}

            <div>
              <label htmlFor="login-email">Email quản trị</label>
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
              <label htmlFor="login-password">Mật khẩu</label>
              <div className="password-input-wrap">
                <input
                  id="login-password"
                  type={showPassword ? 'text' : 'password'}
                  autoComplete="current-password"
                  required
                  placeholder="Nhập mật khẩu quản trị hoặc MiniSSO..."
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
          </div>

          <div className="modal-foot">
            <button type="button" className="btn gray sm" onClick={onClose} disabled={loading}>
              Hủy
            </button>
            <button type="submit" className="btn sm" disabled={loading}>
              <Icon name="logIn" size={14} />
              <span>{loading ? 'Đang xác thực...' : 'Đăng nhập Quản trị'}</span>
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}
