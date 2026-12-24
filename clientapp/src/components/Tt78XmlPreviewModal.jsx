import React, { useEffect, useMemo, useRef, useState } from 'react';
import Icon from './Icons';
import { downloadBinaryFile, fmtMoney } from '../api/client';

export default function Tt78XmlPreviewModal({
  open,
  onClose,
  title,
  subtitle,
  previewKey,
  loadPreview,
  downloadUrl,
  fallbackFilename = 'TT78-Hilo.xml',
  notify
}) {
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [data, setData] = useState(null);
  const [activeTab, setActiveTab] = useState('xml');
  const [downloading, setDownloading] = useState(false);
  const backdropDown = useRef(false);
  const loadPreviewRef = useRef(loadPreview);
  loadPreviewRef.current = loadPreview;

  useEffect(() => {
    if (!open || !loadPreviewRef.current) return undefined;
    let cancelled = false;
    setLoading(true);
    setError('');
    setData(null);
    setActiveTab('xml');

    loadPreviewRef
      .current()
      .then((res) => {
        if (!cancelled) {
          setData(res);
        }
      })
      .catch((err) => {
        if (!cancelled) {
          setError(err?.message || 'Không thể tải dữ liệu XML TT78 / Hilo.');
        }
      })
      .finally(() => {
        if (!cancelled) {
          setLoading(false);
        }
      });

    return () => {
      cancelled = true;
    };
  }, [open, previewKey]);

  const prettyHiloJson = useMemo(() => {
    if (!data?.hiloEnvelope) return '';
    return JSON.stringify(data.hiloEnvelope, null, 2);
  }, [data]);

  if (!open) return null;

  const passedCount = Array.isArray(data?.checks)
    ? data.checks.filter((c) => c.passed).length
    : 0;
  const totalChecks = Array.isArray(data?.checks) ? data.checks.length : 12;

  async function handleCopy(text, label) {
    if (!text) return;
    try {
      await navigator.clipboard.writeText(text);
      notify?.(`Đã sao chép ${label} vào clipboard.`, 'ok');
    } catch {
      notify?.(`Không thể tự động sao chép ${label}, vui lòng chọn và Ctrl+C.`, 'err');
    }
  }

  async function handleDownloadXml() {
    if (!downloadUrl || downloading) return;
    setDownloading(true);
    try {
      const target = typeof downloadUrl === 'function' ? downloadUrl() : downloadUrl;
      const res = await downloadBinaryFile(target, fallbackFilename);
      const name = typeof res === 'string' ? res : res?.filename || fallbackFilename;
      notify?.(`Đã tải xuống ${name}`, 'ok');
    } catch (err) {
      notify?.(err?.message || 'Không thể tải file XML TT78.', 'err');
    } finally {
      setDownloading(false);
    }
  }

  return (
    <div
      className="modal-bg"
      role="dialog"
      aria-modal="true"
      aria-labelledby="tt78-xml-modal-title"
      onMouseDown={(e) => { backdropDown.current = e.target === e.currentTarget; }}
      onClick={(e) => {
        if (backdropDown.current && e.target === e.currentTarget) onClose?.();
        backdropDown.current = false;
      }}
    >
      <div className="modal wide" style={{ width: 'min(1040px, 100%)', maxHeight: '92vh' }}>
        <div className="modal-head">
          <div>
            <div className="row" style={{ gap: 8, flexWrap: 'wrap', marginBottom: 4 }}>
              <span className="badge primary">TT78/2021/TT-BTC · PBan 2.1.0</span>
              <span className="badge info">Cổng Hilo CQT (TCT)</span>
              {data && (
                <span className={`badge ${data.valid ? 'success' : 'danger'}`}>
                  <Icon name={data.valid ? 'checkCircle' : 'xCircle'} size={12} />
                  <span>Đạt chuẩn {passedCount}/{totalChecks} tiêu chí</span>
                </span>
              )}
              {data && (
                <span className={`badge ${data.signatureVerified ? 'success' : 'danger'}`}>
                  <Icon name="shieldCheck" size={12} />
                  <span>
                    {data.signatureVerified
                      ? 'XAdES-BES RSA-SHA256 Verified'
                      : 'Chữ ký số chưa hợp lệ'}
                  </span>
                </span>
              )}
            </div>
            <h2 id="tt78-xml-modal-title">
              {title || 'Kiểm định & Xuất XML HĐĐT TT78 2.1.0 (Hilo CQT)'}
            </h2>
            {subtitle && (
              <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
                {subtitle}
              </div>
            )}
          </div>
          <button type="button" className="icon-btn" onClick={onClose} aria-label="Đóng">
            <Icon name="x" size={16} />
          </button>
        </div>

        <div className="modal-body" style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
          {loading && (
            <div className="center" style={{ padding: '48px 16px' }}>
              <Icon name="refresh" size={24} />
              <div style={{ fontWeight: 700, marginTop: 8 }}>
                Đang khởi tạo XML TT78 2.1.0, ký số XAdES-BES &amp; chạy kiểm định 12 điểm...
              </div>
            </div>
          )}

          {!loading && error && (
            <div
              style={{
                padding: '14px 16px',
                borderRadius: 10,
                border: '1px solid #fecaca',
                background: '#fef2f2',
                color: '#991b1b',
                fontSize: 13
              }}
            >
              <strong>Lỗi tạo XML TT78:</strong> {error}
            </div>
          )}

          {!loading && data && (
            <>
              {/* Invoice Meta Strip */}
              <div
                style={{
                  display: 'grid',
                  gridTemplateColumns: 'repeat(auto-fit, minmax(170px, 1fr))',
                  gap: 10,
                  padding: '10px 12px',
                  borderRadius: 10,
                  border: '1px solid var(--border)',
                  background: '#f8fafc'
                }}
              >
                <div>
                  <div className="muted" style={{ fontSize: 11 }}>Mẫu / Ký hiệu / Số HĐ</div>
                  <div className="mono" style={{ fontWeight: 800, fontSize: 13 }}>
                    1 · {data.invoiceSerial} · {data.invoiceNumber === '00000000' ? 'Chưa phát hành' : data.invoiceNumber}
                  </div>
                </div>
                <div>
                  <div className="muted" style={{ fontSize: 11 }}>MST Người bán</div>
                  <div className="mono" style={{ fontWeight: 700, fontSize: 13 }}>
                    {data.sellerTaxCode}
                  </div>
                </div>
                <div>
                  <div className="muted" style={{ fontSize: 11 }}>Trước thuế / VAT</div>
                  <div className="tnum" style={{ fontWeight: 700, fontSize: 13 }}>
                    {fmtMoney(data.totalPreTaxVnd)} / {fmtMoney(data.totalVatVnd)}
                  </div>
                </div>
                <div>
                  <div className="muted" style={{ fontSize: 11 }}>Tổng thanh toán (TgTTTBSo)</div>
                  <div className="tnum" style={{ fontWeight: 800, fontSize: 14, color: 'var(--ok)' }}>
                    {fmtMoney(data.totalAmountVnd)}
                  </div>
                </div>
              </div>

              <div
                style={{
                  padding: '8px 12px',
                  borderRadius: 8,
                  border: '1px solid #bbf7d0',
                  background: '#f0fdf4',
                  fontSize: 12.5,
                  color: '#166534'
                }}
              >
                <strong>Số tiền bằng chữ (&lt;TgTTTBChu&gt;):</strong> {data.totalAmountWords}
              </div>

              {/* 12-Point Compliance Checklist */}
              <div>
                <div
                  className="row"
                  style={{ justifyContent: 'space-between', marginBottom: 8, flexWrap: 'wrap', gap: 6 }}
                >
                  <div style={{ fontWeight: 800, fontSize: 13 }}>
                    Bảng kiểm định 12 tiêu chí TT78 2.1.0 &amp; Phong bì Hilo CQT
                  </div>
                  <span className="muted mono" style={{ fontSize: 11 }}>
                    Chứng thư: {data.certificateSubject}
                  </span>
                </div>
                <div
                  style={{
                    display: 'grid',
                    gridTemplateColumns: 'repeat(auto-fit, minmax(300px, 1fr))',
                    gap: 8
                  }}
                >
                  {(data.checks || []).map((chk) => (
                    <div
                      key={chk.code}
                      style={{
                        display: 'flex',
                        alignItems: 'flex-start',
                        gap: 8,
                        padding: '8px 10px',
                        borderRadius: 8,
                        border: `1px solid ${chk.passed ? '#bbf7d0' : '#fecaca'}`,
                        background: chk.passed ? '#f0fdf4' : '#fef2f2',
                        fontSize: 12
                      }}
                    >
                      <span
                        style={{
                          color: chk.passed ? '#15803d' : '#b91c1c',
                          marginTop: 1,
                          flexShrink: 0
                        }}
                      >
                        <Icon name={chk.passed ? 'checkCircle' : 'xCircle'} size={15} />
                      </span>
                      <div style={{ minWidth: 0 }}>
                        <div style={{ fontWeight: 700, color: '#0f172a' }}>{chk.title}</div>
                        <div
                          className="muted"
                          style={{
                            fontSize: 11.5,
                            marginTop: 2,
                            wordBreak: 'break-word'
                          }}
                        >
                          {chk.detail}
                        </div>
                      </div>
                    </div>
                  ))}
                </div>
              </div>

              {/* Tabs: Signed XML vs Hilo JSON Envelope */}
              <div>
                <div className="drawer-tabs" role="tablist" style={{ marginBottom: 10 }}>
                  <button
                    type="button"
                    role="tab"
                    aria-selected={activeTab === 'xml'}
                    className={`drawer-tab ${activeTab === 'xml' ? 'active' : ''}`}
                    onClick={() => setActiveTab('xml')}
                  >
                    <Icon name="shieldCheck" size={14} />
                    XML HĐĐT TT78 2.1.0 đã ký XAdES-BES
                  </button>
                  <button
                    type="button"
                    role="tab"
                    aria-selected={activeTab === 'hilo'}
                    className={`drawer-tab ${activeTab === 'hilo' ? 'active' : ''}`}
                    onClick={() => setActiveTab('hilo')}
                  >
                    <Icon name="terminal" size={14} />
                    Payload JSON đẩy Cổng Hilo (POST /api/einvoicesolution/send)
                  </button>
                </div>

                {activeTab === 'xml' && (
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                    <div className="row" style={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 8 }}>
                      <span className="muted" style={{ fontSize: 12 }}>
                        Chữ ký số gắn tại <span className="mono">&lt;DSCKS&gt;&lt;NBan&gt;&lt;Signature&gt;</span> bảo vệ{' '}
                        <span className="mono">#InvoiceData</span> &amp; <span className="mono">#sigprops</span>.
                      </span>
                      <div className="row" style={{ gap: 6 }}>
                        <button
                          type="button"
                          className="btn ghost xs"
                          onClick={() => handleCopy(data.xml, 'XML TT78 2.1.0')}
                        >
                          <Icon name="copy" size={13} />
                          <span>Copy XML</span>
                        </button>
                        <button
                          type="button"
                          className="btn xs"
                          disabled={downloading}
                          onClick={handleDownloadXml}
                        >
                          <Icon name="download" size={13} />
                          <span>{downloading ? 'Đang tải...' : 'Tải file .xml'}</span>
                        </button>
                      </div>
                    </div>
                    <pre
                      className="mono"
                      style={{
                        margin: 0,
                        padding: 12,
                        borderRadius: 10,
                        background: '#0f172a',
                        color: '#e2e8f0',
                        fontSize: 11.5,
                        lineHeight: 1.5,
                        maxHeight: 330,
                        overflow: 'auto',
                        whiteSpace: 'pre',
                        border: '1px solid #1e293b'
                      }}
                    >
                      {data.xml}
                    </pre>
                  </div>
                )}

                {activeTab === 'hilo' && (
                  <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
                    <div
                      style={{
                        padding: '10px 12px',
                        borderRadius: 9,
                        border: '1px solid #bae6fd',
                        background: '#f0f9ff',
                        fontSize: 12.5,
                        color: '#0c4a6e'
                      }}
                    >
                      <div style={{ fontWeight: 700, marginBottom: 4 }}>
                        Hướng dẫn gửi thật lên Tổng cục Thuế qua Hilo UAT ({data.hiloEndpoint})
                      </div>
                      <div>
                        1. Mở ứng dụng <strong>QinvoiceLite</strong> (<span className="mono">https://qinvoicelite.onrender.com</span>) và nhập thông tin tài khoản Hilo UAT (<span className="mono">username / password / taxcode / client_secret</span>) để lấy Bearer Token.<br />
                        2. Gửi yêu cầu <span className="mono">POST {data.hiloEndpoint}</span> với JSON Envelope bên dưới (hoặc nhập trực tiếp file <span className="mono">.xml</span> đã ký trên QinvoiceLite) để nhận <span className="mono">MTDiep</span> phản hồi &amp; mã CQT cấp tự động.
                      </div>
                    </div>

                    <div className="row" style={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 8 }}>
                      <span className="muted mono" style={{ fontSize: 11.5 }}>
                        POST {data.hiloEndpoint}
                      </span>
                      <button
                        type="button"
                        className="btn ghost xs"
                        onClick={() => handleCopy(prettyHiloJson, 'Payload JSON Hilo')}
                      >
                        <Icon name="copy" size={13} />
                        <span>Copy JSON Payload</span>
                      </button>
                    </div>

                    <pre
                      className="mono"
                      style={{
                        margin: 0,
                        padding: 12,
                        borderRadius: 10,
                        background: '#0f172a',
                        color: '#cbd5e1',
                        fontSize: 11.5,
                        lineHeight: 1.5,
                        maxHeight: 300,
                        overflow: 'auto',
                        whiteSpace: 'pre-wrap',
                        wordBreak: 'break-word',
                        border: '1px solid #1e293b'
                      }}
                    >
                      {prettyHiloJson}
                    </pre>
                  </div>
                )}
              </div>
            </>
          )}
        </div>

        <div className="modal-foot" style={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 8 }}>
          <a
            href="https://qinvoicelite.onrender.com"
            target="_blank"
            rel="noopener noreferrer"
            className="btn ghost sm"
          >
            <Icon name="externalLink" size={14} />
            <span>Mở QinvoiceLite (Đẩy Hilo UAT thật)</span>
          </a>
          <div className="row" style={{ gap: 8 }}>
            <button
              type="button"
              className="btn sm"
              disabled={!data || downloading}
              onClick={handleDownloadXml}
            >
              <Icon name="download" size={14} />
              <span>{downloading ? 'Đang tải...' : 'Tải file .xml'}</span>
            </button>
            <button type="button" className="btn gray sm" onClick={onClose}>
              Đóng
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}
