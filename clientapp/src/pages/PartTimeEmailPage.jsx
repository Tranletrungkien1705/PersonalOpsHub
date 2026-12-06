import React, { useEffect, useState } from 'react';
import { api, fmtDate, fmtMoney } from '../api/client';

const LEAD_STATUSES = ['Mới', 'Quan tâm', 'Đã ứng tuyển', 'Phỏng vấn', 'Bỏ qua'];
const SEGMENTS = ['Tất cả', 'VIP', 'Khách quay lại', 'Giỏ hàng bỏ quên', 'Khách mới'];

function safeHttpUrl(rawUrl) {
  if (!rawUrl || typeof rawUrl !== 'string') return null;
  try {
    const parsed = new URL(rawUrl.trim());
    if (parsed.protocol === 'http:' || parsed.protocol === 'https:') {
      return parsed.href;
    }
  } catch {
    // URL không hợp lệ
  }
  return null;
}

export default function PartTimeEmailPage({ subView, notify, onAnyChange }) {
  const [leads, setLeads] = useState([]);
  const [leadQuery, setLeadQuery] = useState('');
  const [leadStatus, setLeadStatus] = useState('Tất cả');
  const [keywords, setKeywords] = useState('.NET,C#,React,Fullstack,Remote,Part-time');
  const [scanning, setScanning] = useState(false);

  const [contacts, setContacts] = useState([]);
  const [templates, setTemplates] = useState([]);
  const [emailLogs, setEmailLogs] = useState([]);
  const [segFilter, setSegFilter] = useState('Tất cả');
  const [previewLog, setPreviewLog] = useState(null);

  const [campaignForm, setCampaignForm] = useState({
    templateCode: 'TPL_VOUCHER_RETURN',
    campaignName: 'Chăm sóc khách hàng cuối tuần',
    segmentFilter: 'Tất cả',
    offerCode: 'VIPOPS5',
    productName: 'Bàn phím cơ Keychron K2 Pro',
    provider: 'DryRun',
    apiKey: '',
    fromEmail: '',
    smtpHost: '',
    smtpPort: 587,
    smtpUser: '',
    smtpPass: ''
  });

  const [contactModal, setContactModal] = useState(false);
  const [newContact, setNewContact] = useState({
    fullName: '', email: '', segment: 'Khách mới', sourceChannel: 'Website', lastOrderCode: '', totalSpent: 0, tags: ''
  });

  async function loadAll() {
    try {
      const [l, c, t, logs] = await Promise.all([
        api.getLeads(leadQuery, leadStatus),
        api.getContacts('', segFilter),
        api.getTemplates(),
        api.getEmailLogs(25)
      ]);
      setLeads(l || []);
      setContacts(c || []);
      setTemplates(t || []);
      setEmailLogs(logs || []);
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  useEffect(() => {
    loadAll();
  }, [leadStatus, segFilter]);

  async function handleScanNow() {
    setScanning(true);
    try {
      const res = await api.scanLeads(keywords);
      notify(`Quét ${res.totalScanned} tin (${res.sourceSummary}), lưu mới ${res.addedCount} cơ hội.`, 'ok');
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setScanning(false);
    }
  }

  async function handleStatusChange(lead, nextStatus) {
    try {
      await api.updateLeadStatus(lead.id, { status: nextStatus, notes: lead.notes });
      notify(`Đã chuyển "${lead.title}" -> ${nextStatus}`, 'ok');
      await loadAll();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleRunCampaign(e) {
    e.preventDefault();
    try {
      const res = await api.runEmailCampaign(campaignForm);
      notify(res.summary, res.status === 'Failed' ? 'err' : 'ok');
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleCreateContact(e) {
    e.preventDefault();
    try {
      await api.createContact({ ...newContact, totalSpent: Number(newContact.totalSpent || 0), isSubscribed: true });
      notify('Đã thêm khách hàng vào danh bạ.', 'ok');
      setContactModal(false);
      setNewContact({ fullName: '', email: '', segment: 'Khách mới', sourceChannel: 'Website', lastOrderCode: '', totalSpent: 0, tags: '' });
      await loadAll();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  const showJobs = subView !== 'email-campaigns' && subView !== 'email-templates';
  const showEmail = subView !== 'job-radar';

  return (
    <div>
      {showJobs && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">🎯 Radar Việc làm Part-time / Freelance / Remote ({leads.length})</h2>
            <div className="row">
              <input
                style={{ width: 290 }}
                value={keywords}
                onChange={(e) => setKeywords(e.target.value)}
                placeholder="Từ khóa quét (VD: .NET,C#,React)"
              />
              <button type="button" className="btn" disabled={scanning} onClick={handleScanNow}>
                {scanning ? 'Đang quét API...' : 'Quét việc mới ngay'}
              </button>
            </div>
          </div>

          <div className="filter-bar">
            <div className="f-item">
              <label>Tìm theo tiêu đề / công ty / kỹ năng</label>
              <input
                value={leadQuery}
                onChange={(e) => setLeadQuery(e.target.value)}
                onKeyDown={(e) => e.key === 'Enter' && loadAll()}
                placeholder="VD: .NET, React, Remote..."
              />
            </div>
            <div className="f-item" style={{ maxWidth: 210 }}>
              <label>Trạng thái theo dõi</label>
              <select value={leadStatus} onChange={(e) => setLeadStatus(e.target.value)}>
                <option value="Tất cả">Tất cả trạng thái</option>
                {LEAD_STATUSES.map((s) => <option key={s} value={s}>{s}</option>)}
              </select>
            </div>
            <button type="button" className="btn ghost" onClick={loadAll}>Tìm kiếm</button>
          </div>

          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Công việc &amp; Công ty</th>
                  <th>Khu vực / Lương</th>
                  <th>Match</th>
                  <th>Nguồn</th>
                  <th>Trạng thái</th>
                  <th className="right">Ứng tuyển</th>
                </tr>
              </thead>
              <tbody>
                {leads.map((l) => (
                  <tr key={l.id}>
                    <td>
                      <div style={{ fontWeight: 700 }}>{l.title}</div>
                      <div className="muted" style={{ fontSize: 11.8 }}>{l.company} · <span className="mono">{l.tags}</span></div>
                      {l.notes && <div className="muted" style={{ fontSize: 11.2, marginTop: 2 }}>{l.notes}</div>}
                    </td>
                    <td>
                      <div>{l.location}</div>
                      <div style={{ fontWeight: 600, color: 'var(--brand)' }}>{l.salaryRate}</div>
                    </td>
                    <td>
                      <span className={`badge ${l.matchScore >= 85 ? 'success' : 'primary'}`}>{l.matchScore}%</span>
                    </td>
                    <td><span className="badge info">{l.source}</span></td>
                    <td>
                      <select
                        value={l.status}
                        onChange={(e) => handleStatusChange(l, e.target.value)}
                        style={{ minWidth: 132, padding: '4px 7px', fontSize: 12 }}
                      >
                        {LEAD_STATUSES.map((s) => <option key={s} value={s}>{s}</option>)}
                      </select>
                    </td>
                    <td className="right">
                      {safeHttpUrl(l.applyUrl || l.ApplyUrl) ? (
                        <a
                          className="btn ghost xs"
                          href={safeHttpUrl(l.applyUrl || l.ApplyUrl)}
                          target="_blank"
                          rel="noopener noreferrer"
                        >
                          Mở link ↗
                        </a>
                      ) : (
                        <span className="badge danger">Link không hợp lệ</span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {showEmail && (
        <>
          <div className="dash-grid-2">
            <form className="card" style={{ marginBottom: 0 }} onSubmit={handleRunCampaign}>
              <div className="card-header">
                <h2 className="card-title">✉️ Chạy Chiến dịch Email Khách hàng</h2>
                <span className="badge primary">Hỗ trợ Dry-Run / Brevo / Resend / SMTP</span>
              </div>
              <div className="form-grid">
                <div>
                  <label>Mẫu Email HTML</label>
                  <select
                    value={campaignForm.templateCode}
                    onChange={(e) => setCampaignForm({ ...campaignForm, templateCode: e.target.value })}
                  >
                    {templates.map((t) => <option key={t.code} value={t.code}>{t.name}</option>)}
                  </select>
                </div>
                <div>
                  <label>Phân khúc khách hàng</label>
                  <select
                    value={campaignForm.segmentFilter}
                    onChange={(e) => setCampaignForm({ ...campaignForm, segmentFilter: e.target.value })}
                  >
                    {SEGMENTS.map((s) => <option key={s} value={s}>{s}</option>)}
                  </select>
                </div>
                <div>
                  <label>Tên chiến dịch</label>
                  <input value={campaignForm.campaignName} onChange={(e) => setCampaignForm({ ...campaignForm, campaignName: e.target.value })} />
                </div>
                <div>
                  <label>Mã Voucher ({'{{OfferCode}}'})</label>
                  <input value={campaignForm.offerCode} onChange={(e) => setCampaignForm({ ...campaignForm, offerCode: e.target.value })} />
                </div>
                <div>
                  <label>Sản phẩm gợi ý ({'{{ProductName}}'})</label>
                  <input value={campaignForm.productName} onChange={(e) => setCampaignForm({ ...campaignForm, productName: e.target.value })} />
                </div>
                <div>
                  <label>Kênh gửi (Provider)</label>
                  <select value={campaignForm.provider} onChange={(e) => setCampaignForm({ ...campaignForm, provider: e.target.value })}>
                    <option value="DryRun">Dry-Run Preview (An toàn không tốn quota)</option>
                    <option value="Brevo">Brevo HTTP API (300/ngày free)</option>
                    <option value="Resend">Resend HTTP API (100/ngày free)</option>
                    <option value="SMTP">SMTP Riêng (Host / Port)</option>
                  </select>
                </div>
              </div>
              {(campaignForm.provider === 'Brevo' || campaignForm.provider === 'Resend') && (
                <div className="form-grid" style={{ marginTop: 10 }}>
                  <div>
                    <label>API Key ({campaignForm.provider})</label>
                    <input type="password" value={campaignForm.apiKey} onChange={(e) => setCampaignForm({ ...campaignForm, apiKey: e.target.value })} placeholder="Nhập API Key nếu gửi thật" />
                  </div>
                  <div>
                    <label>Email gửi đi (From)</label>
                    <input value={campaignForm.fromEmail} onChange={(e) => setCampaignForm({ ...campaignForm, fromEmail: e.target.value })} placeholder="ops@yourdomain.com" />
                  </div>
                </div>
              )}
              {campaignForm.provider === 'SMTP' && (
                <div className="form-grid" style={{ marginTop: 10 }}>
                  <div>
                    <label>SMTP Host</label>
                    <input value={campaignForm.smtpHost} onChange={(e) => setCampaignForm({ ...campaignForm, smtpHost: e.target.value })} placeholder="smtp.gmail.com" />
                  </div>
                  <div>
                    <label>SMTP Port</label>
                    <input type="number" value={campaignForm.smtpPort} onChange={(e) => setCampaignForm({ ...campaignForm, smtpPort: Number(e.target.value || 587) })} />
                  </div>
                  <div>
                    <label>SMTP User</label>
                    <input value={campaignForm.smtpUser} onChange={(e) => setCampaignForm({ ...campaignForm, smtpUser: e.target.value })} placeholder="user@domain.com" />
                  </div>
                  <div>
                    <label>SMTP Password</label>
                    <input type="password" value={campaignForm.smtpPass} onChange={(e) => setCampaignForm({ ...campaignForm, smtpPass: e.target.value })} placeholder="App password" />
                  </div>
                  <div>
                    <label>Email gửi đi (From)</label>
                    <input value={campaignForm.fromEmail} onChange={(e) => setCampaignForm({ ...campaignForm, fromEmail: e.target.value })} placeholder="ops@yourdomain.com" />
                  </div>
                </div>
              )}
              <div className="row" style={{ marginTop: 14, justifyContent: 'flex-end' }}>
                <button type="submit" className="btn">Thực thi Chiến dịch Email</button>
              </div>
            </form>

            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">🧩 Thư viện Mẫu HTML ({templates.length})</h2>
              </div>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 9 }}>
                {templates.map((t) => (
                  <div key={t.id} style={{ padding: '10px 12px', borderRadius: 9, border: '1px solid var(--border)', background: 'var(--surface-subtle)' }}>
                    <div className="row" style={{ justifyContent: 'space-between' }}>
                      <strong style={{ fontSize: 13 }}>{t.name}</strong>
                      <span className="badge primary">{t.category}</span>
                    </div>
                    <div className="muted" style={{ fontSize: 11.8, marginTop: 3 }}>Subject: {t.subject}</div>
                    <div className="mono muted" style={{ fontSize: 11, marginTop: 3 }}>{t.code}</div>
                  </div>
                ))}
              </div>
            </div>
          </div>

          <div className="dash-grid-equal" style={{ marginTop: 16 }}>
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">👥 Danh bạ Khách hàng ({contacts.length})</h2>
                <div className="row">
                  <select value={segFilter} onChange={(e) => setSegFilter(e.target.value)} style={{ width: 170 }}>
                    {SEGMENTS.map((s) => <option key={s} value={s}>{s}</option>)}
                  </select>
                  <button type="button" className="btn sm" onClick={() => setContactModal(true)}>+ Thêm khách</button>
                </div>
              </div>
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Khách hàng</th>
                      <th>Phân khúc</th>
                      <th>Kênh</th>
                      <th className="right">Tổng chi tiêu</th>
                    </tr>
                  </thead>
                  <tbody>
                    {contacts.map((c) => (
                      <tr key={c.id}>
                        <td>
                          <div style={{ fontWeight: 600 }}>{c.fullName}</div>
                          <div className="mono muted" style={{ fontSize: 11.2 }}>{c.email}</div>
                        </td>
                        <td><span className="badge primary">{c.segment}</span></td>
                        <td>{c.sourceChannel}</td>
                        <td className="right mono">{fmtMoney(c.totalSpent)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>

            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">📬 Nhật ký gửi / Dry-Run ({emailLogs.length})</h2>
              </div>
              <div className="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>Người nhận</th>
                      <th>Tiêu đề đã trộn biến</th>
                      <th>Chế độ</th>
                      <th className="right">Xem trước</th>
                    </tr>
                  </thead>
                  <tbody>
                    {emailLogs.map((log) => (
                      <tr key={log.id}>
                        <td>
                          <div style={{ fontWeight: 600 }}>{log.recipientName}</div>
                          <div className="mono muted" style={{ fontSize: 11 }}>{log.recipientEmail}</div>
                        </td>
                        <td style={{ fontSize: 12 }}>{log.renderedSubject}</td>
                        <td><span className={`badge ${log.status === 'Failed' ? 'danger' : 'success'}`}>{log.provider} · {log.status}</span></td>
                        <td className="right">
                          <button type="button" className="btn ghost xs" onClick={() => setPreviewLog(log)}>Xem HTML</button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </div>
          </div>
        </>
      )}

      {previewLog && (
        <div className="modal-bg" onClick={() => setPreviewLog(null)}>
          <div className="modal" onClick={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <h2>Xem trước Email đã cá nhân hóa</h2>
              <button type="button" className="btn gray xs" onClick={() => setPreviewLog(null)}>✕</button>
            </div>
            <div className="modal-body">
              <div style={{ marginBottom: 10 }}>
                <div className="muted">Người nhận: <strong>{previewLog.recipientName}</strong> ({previewLog.recipientEmail})</div>
                <div style={{ fontWeight: 700, marginTop: 4 }}>Tiêu đề: {previewLog.renderedSubject}</div>
                <div className="muted" style={{ fontSize: 11.5 }}>Thời gian: {fmtDate(previewLog.sentAt)}</div>
              </div>
              <iframe
                sandbox=""
                title="Xem trước email"
                srcDoc={previewLog.renderedPreviewHtml || ''}
                style={{ width: '100%', minHeight: 340, border: '1px solid var(--border)', borderRadius: 10, background: '#fff' }}
              />
            </div>
          </div>
        </div>
      )}

      {contactModal && (
        <div className="modal-bg" onClick={() => setContactModal(false)}>
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={handleCreateContact}>
            <div className="modal-head">
              <h2>Thêm khách hàng mới</h2>
              <button type="button" className="btn gray xs" onClick={() => setContactModal(false)}>✕</button>
            </div>
            <div className="modal-body">
              <div className="form-grid">
                <div>
                  <label>Họ tên</label>
                  <input required value={newContact.fullName} onChange={(e) => setNewContact({ ...newContact, fullName: e.target.value })} />
                </div>
                <div>
                  <label>Email</label>
                  <input required type="email" value={newContact.email} onChange={(e) => setNewContact({ ...newContact, email: e.target.value })} />
                </div>
                <div>
                  <label>Phân khúc</label>
                  <select value={newContact.segment} onChange={(e) => setNewContact({ ...newContact, segment: e.target.value })}>
                    {SEGMENTS.filter((s) => s !== 'Tất cả').map((s) => <option key={s} value={s}>{s}</option>)}
                  </select>
                </div>
                <div>
                  <label>Kênh nguồn</label>
                  <select value={newContact.sourceChannel} onChange={(e) => setNewContact({ ...newContact, sourceChannel: e.target.value })}>
                    <option>Shopee</option>
                    <option>TikTok Shop</option>
                    <option>Website</option>
                    <option>Zalo</option>
                  </select>
                </div>
                <div>
                  <label>Tổng chi tiêu (VND)</label>
                  <input type="number" value={newContact.totalSpent} onChange={(e) => setNewContact({ ...newContact, totalSpent: e.target.value })} />
                </div>
                <div>
                  <label>Tags</label>
                  <input value={newContact.tags} onChange={(e) => setNewContact({ ...newContact, tags: e.target.value })} placeholder="VIP,Setup" />
                </div>
              </div>
            </div>
            <div className="modal-foot">
              <button type="button" className="btn ghost" onClick={() => setContactModal(false)}>Hủy</button>
              <button type="submit" className="btn">Lưu khách hàng</button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}
