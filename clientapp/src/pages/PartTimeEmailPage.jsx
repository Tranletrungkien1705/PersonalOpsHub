import React, { useEffect, useMemo, useState } from 'react';
import Icon from '../components/Icons';
import DetailDrawer from '../components/DetailDrawer';
import PaginationBar from '../components/PaginationBar';
import EmailPreviewCard from '../components/EmailPreviewCard';
import { api, fmtDate, fmtMoney } from '../api/client';
import { safeHttpUrl } from '../utils/safety';

const LEAD_STATUSES = ['Mới', 'Quan tâm', 'Đã ứng tuyển', 'Phỏng vấn', 'Bỏ qua'];
const SEGMENTS = ['Tất cả', 'VIP', 'Khách quay lại', 'Giỏ hàng bỏ quên', 'Khách mới'];

function renderTemplatePreview(htmlBody, subject, { customerName = 'Nguyễn Minh Hoàng', offerCode = 'VIPOPS5', productName = 'Bàn phím cơ Keychron K2 Pro' }) {
  const replaceVars = (str) =>
    String(str || '')
      .replaceAll('{{CustomerName}}', customerName)
      .replaceAll('{{OfferCode}}', offerCode)
      .replaceAll('{{ProductName}}', productName);
  return {
    subject: replaceVars(subject),
    html: replaceVars(htmlBody)
  };
}

export default function PartTimeEmailPage({ subView, notify, onAnyChange }) {
  const [leads, setLeads] = useState([]);
  const [leadQuery, setLeadQuery] = useState('');
  const [leadStatus, setLeadStatus] = useState('Tất cả');
  const [keywords, setKeywords] = useState('.NET,C#,React,Fullstack,Remote,Part-time');
  const [scanning, setScanning] = useState(false);

  const [selectedLead, setSelectedLead] = useState(null);
  const [leadNotesDraft, setLeadNotesDraft] = useState('');
  const [leadStatusDraft, setLeadStatusDraft] = useState('Mới');

  const [contacts, setContacts] = useState([]);
  const [templates, setTemplates] = useState([]);
  const [emailLogs, setEmailLogs] = useState([]);
  const [segFilter, setSegFilter] = useState('Tất cả');
  const [previewLog, setPreviewLog] = useState(null);
  const [selectedContact, setSelectedContact] = useState(null);

  const [leadsPage, setLeadsPage] = useState(1);
  const [leadsPageSize, setLeadsPageSize] = useState(15);
  const [emailLogsPage, setEmailLogsPage] = useState(1);
  const [emailLogsPageSize, setEmailLogsPageSize] = useState(15);
  const [contactsPage, setContactsPage] = useState(1);
  const [contactsPageSize, setContactsPageSize] = useState(15);
  const [convertingLeadId, setConvertingLeadId] = useState(null);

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

  const [tplForm, setTplForm] = useState({
    code: 'TPL_CUSTOM_PROMO',
    name: 'Mẫu ưu đãi mới',
    category: 'Khuyến mãi',
    subject: 'Ưu đãi {{OfferCode}} cho {{CustomerName}}',
    htmlBody: "<div style='font-family:sans-serif;max-width:560px;margin:auto;padding:20px;border:1px solid #e2e8f0;border-radius:12px'><h2 style='color:#0f766e'>Xin chào {{CustomerName}},</h2><p>Gửi bạn mã ưu đãi <strong>{{OfferCode}}</strong> cho sản phẩm <strong>{{ProductName}}</strong>.</p></div>"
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
        api.getEmailLogs(30)
      ]);
      setLeads(l || []);
      setContacts(c || []);
      setTemplates(t || []);
      setEmailLogs(logs || []);
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handlePushLeadToPipeline(lead) {
    setConvertingLeadId(lead.id);
    try {
      const deal = await api.convertLeadToDeal(lead.id);
      notify(`Đã đẩy "${lead.title}" vào Pipeline Hợp đồng (${deal.dealCode} · ${deal.pipelineStage}).`, 'ok');
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setConvertingLeadId(null);
    }
  }

  async function handleDeleteContact(contact) {
    try {
      await api.deleteContact(contact.id);
      notify(`Đã xóa khách hàng ${contact.fullName}.`, 'ok');
      if (selectedContact?.id === contact.id) setSelectedContact(null);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleDeleteTemplate(tpl) {
    try {
      await api.deleteTemplate(tpl.id);
      notify(`Đã xóa mẫu Email ${tpl.code}.`, 'ok');
      await loadAll();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  useEffect(() => {
    setLeadsPage(1);
    setContactsPage(1);
    loadAll();
  }, [leadStatus, segFilter]);

  function openLeadDrawer(lead) {
    setSelectedLead(lead);
    setLeadNotesDraft(lead.notes || '');
    setLeadStatusDraft(lead.status || 'Mới');
  }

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

  async function handleStatusChange(lead, nextStatus, nextNotes) {
    try {
      const updated = await api.updateLeadStatus(lead.id, {
        status: nextStatus,
        notes: nextNotes !== undefined ? nextNotes : lead.notes
      });
      notify(`Đã cập nhật "${lead.title}" -> ${nextStatus}`, 'ok');
      if (selectedLead?.id === lead.id && updated) {
        setSelectedLead(updated);
      }
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handlePushLeadToPipeline(lead) {
    setConvertingLeadId(lead.id);
    try {
      const deal = await api.convertLeadToDeal(lead.id);
      notify(`Đã đẩy "${lead.title}" vào Pipeline Hợp đồng (${deal.dealCode} · ${deal.pipelineStage}).`, 'ok');
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setConvertingLeadId(null);
    }
  }

  async function handleDeleteContact(contact) {
    try {
      await api.deleteContact(contact.id);
      notify(`Đã xóa khách hàng ${contact.fullName}.`, 'ok');
      if (selectedContact?.id === contact.id) setSelectedContact(null);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleDeleteTemplate(tpl) {
    try {
      await api.deleteTemplate(tpl.id);
      notify(`Đã xóa mẫu Email ${tpl.code}.`, 'ok');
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

  async function handlePushLeadToPipeline(lead) {
    setConvertingLeadId(lead.id);
    try {
      const deal = await api.convertLeadToDeal(lead.id);
      notify(`Đã đẩy "${lead.title}" vào Pipeline Hợp đồng (${deal.dealCode} · ${deal.pipelineStage}).`, 'ok');
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setConvertingLeadId(null);
    }
  }

  async function handleDeleteContact(contact) {
    try {
      await api.deleteContact(contact.id);
      notify(`Đã xóa khách hàng ${contact.fullName}.`, 'ok');
      if (selectedContact?.id === contact.id) setSelectedContact(null);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleDeleteTemplate(tpl) {
    try {
      await api.deleteTemplate(tpl.id);
      notify(`Đã xóa mẫu Email ${tpl.code}.`, 'ok');
      await loadAll();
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
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handlePushLeadToPipeline(lead) {
    setConvertingLeadId(lead.id);
    try {
      const deal = await api.convertLeadToDeal(lead.id);
      notify(`Đã đẩy "${lead.title}" vào Pipeline Hợp đồng (${deal.dealCode} · ${deal.pipelineStage}).`, 'ok');
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setConvertingLeadId(null);
    }
  }

  async function handleDeleteContact(contact) {
    try {
      await api.deleteContact(contact.id);
      notify(`Đã xóa khách hàng ${contact.fullName}.`, 'ok');
      if (selectedContact?.id === contact.id) setSelectedContact(null);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleDeleteTemplate(tpl) {
    try {
      await api.deleteTemplate(tpl.id);
      notify(`Đã xóa mẫu Email ${tpl.code}.`, 'ok');
      await loadAll();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleSaveTemplate(e) {
    e.preventDefault();
    try {
      await api.saveTemplate(tplForm);
      notify(`Đã lưu mẫu Email ${tplForm.code}.`, 'ok');
      await loadAll();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handlePushLeadToPipeline(lead) {
    setConvertingLeadId(lead.id);
    try {
      const deal = await api.convertLeadToDeal(lead.id);
      notify(`Đã đẩy "${lead.title}" vào Pipeline Hợp đồng (${deal.dealCode} · ${deal.pipelineStage}).`, 'ok');
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setConvertingLeadId(null);
    }
  }

  async function handleDeleteContact(contact) {
    try {
      await api.deleteContact(contact.id);
      notify(`Đã xóa khách hàng ${contact.fullName}.`, 'ok');
      if (selectedContact?.id === contact.id) setSelectedContact(null);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleDeleteTemplate(tpl) {
    try {
      await api.deleteTemplate(tpl.id);
      notify(`Đã xóa mẫu Email ${tpl.code}.`, 'ok');
      await loadAll();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  const activeTemplate = useMemo(
    () => templates.find((t) => t.code === campaignForm.templateCode) || templates[0],
    [templates, campaignForm.templateCode]
  );

  const liveCampaignPreview = useMemo(() => {
    if (!activeTemplate) return { subject: '', html: '<p style="font-family:sans-serif;color:#64748b;padding:16px">Đang tải mẫu email...</p>' };
    return renderTemplatePreview(activeTemplate.htmlBody, activeTemplate.subject, {
      customerName: 'Nguyễn Minh Hoàng',
      offerCode: campaignForm.offerCode || 'VIPOPS5',
      productName: campaignForm.productName || 'Bàn phím cơ Keychron K2 Pro'
    });
  }, [activeTemplate, campaignForm.offerCode, campaignForm.productName]);

  const safeLeadsPage = Math.min(leadsPage, Math.max(1, Math.ceil(leads.length / leadsPageSize)));
  const pagedLeads = useMemo(() => {
    const start = (safeLeadsPage - 1) * leadsPageSize;
    return leads.slice(start, start + leadsPageSize);
  }, [leads, safeLeadsPage, leadsPageSize]);

  const safeEmailLogsPage = Math.min(emailLogsPage, Math.max(1, Math.ceil(emailLogs.length / emailLogsPageSize)));
  const pagedEmailLogs = useMemo(() => {
    const start = (safeEmailLogsPage - 1) * emailLogsPageSize;
    return emailLogs.slice(start, start + emailLogsPageSize);
  }, [emailLogs, safeEmailLogsPage, emailLogsPageSize]);

  const safeContactsPage = Math.min(contactsPage, Math.max(1, Math.ceil(contacts.length / contactsPageSize)));
  const pagedContacts = useMemo(() => {
    const start = (safeContactsPage - 1) * contactsPageSize;
    return contacts.slice(start, start + contactsPageSize);
  }, [contacts, safeContactsPage, contactsPageSize]);

  return (
    <div data-view={subView}>
      {subView === 'job-radar' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="briefcase" size={20} />
                <span>Radar Việc làm Part-time / Freelance / Remote ({leads.length})</span>
              </h1>
              <p className="view-subtitle">
                Tổng hợp cơ hội từ Remotive &amp; Arbeitnow API. Nhấn vào từng dòng để mở Drawer ghi chú &amp; link ứng tuyển an toàn.
              </p>
            </div>
            <div className="row">
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => api.export.cashflowBiXlsx().catch((err) => notify(err.message, 'err'))}
              >
                <Icon name="download" size={14} />
                <span>Xuất Excel (.xlsx)</span>
              </button>
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => api.export.cashflowBiPdf().catch((err) => notify(err.message, 'err'))}
              >
                <Icon name="stickyNote" size={14} />
                <span>In / Tải PDF</span>
              </button>
              <input
                style={{ width: 240 }}
                value={keywords}
                onChange={(e) => setKeywords(e.target.value)}
                placeholder="Từ khóa quét (VD: .NET,C#,React)"
                aria-label="Từ khóa quét việc làm"
              />
              <button type="button" className="btn" disabled={scanning} onClick={handleScanNow}>
                <Icon name="refresh" size={15} />
                <span>{scanning ? 'Đang quét API...' : 'Quét việc mới ngay'}</span>
              </button>
            </div>
          </div>

          <div className="card">
            <div className="pill-tabs" role="tablist" aria-label="Lọc trạng thái việc làm">
              {['Tất cả', ...LEAD_STATUSES].map((st) => (
                <button
                  key={st}
                  type="button"
                  className={`pill-tab ${leadStatus === st ? 'active' : ''}`}
                  onClick={() => setLeadStatus(st)}
                >
                  <span>{st}</span>
                </button>
              ))}
            </div>

            <div className="filter-bar">
              <div className="f-item">
                <label htmlFor="lead-search">Tìm theo tiêu đề / công ty / kỹ năng</label>
                <input
                  id="lead-search"
                  value={leadQuery}
                  onChange={(e) => setLeadQuery(e.target.value)}
                  onKeyDown={(e) => {
                    if (e.key === 'Enter') {
                      setLeadsPage(1);
                      loadAll();
                    }
                  }}
                  placeholder="VD: .NET, React, Remote..."
                />
              </div>
              <button type="button" className="btn ghost" onClick={() => { setLeadsPage(1); loadAll(); }}>
                <Icon name="search" size={14} />
                <span>Tìm kiếm</span>
              </button>
            </div>

            <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table>
                  <thead>
                    <tr>
                      <th>Công việc &amp; Công ty</th>
                      <th>Khu vực / Lương</th>
                      <th>Match Score</th>
                      <th>Nguồn</th>
                      <th>Trạng thái</th>
                      <th className="right">Ứng tuyển</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedLeads.map((l) => {
                    const applyHref = safeHttpUrl(l.applyUrl || l.ApplyUrl);
                    return (
                      <tr
                        key={l.id}
                        className="row-clickable"
                        onClick={() => openLeadDrawer(l)}
                        title="Nhấn để mở Job Lead Detail & Notes Drawer"
                      >
                        <td>
                          <div style={{ fontWeight: 700 }}>{l.title}</div>
                          <div className="muted" style={{ fontSize: 11.8 }}>
                            {l.company} · <span className="mono">{l.tags}</span>
                          </div>
                          {l.notes && <div className="muted" style={{ fontSize: 11.2, marginTop: 2 }}>{l.notes}</div>}
                        </td>
                        <td>
                          <div>{l.location}</div>
                          <div style={{ fontWeight: 600, color: 'var(--brand)' }}>{l.salaryRate}</div>
                        </td>
                        <td>
                          <div className="match-wrap">
                            <div className="match-bar-track">
                              <div className="match-bar-fill" style={{ width: `${Math.min(100, Math.max(0, l.matchScore || 0))}%` }} />
                            </div>
                            <span className="mono" style={{ fontWeight: 700, fontSize: 12 }}>{l.matchScore}%</span>
                          </div>
                        </td>
                        <td><span className="badge info">{l.source}</span></td>
                        <td onClick={(e) => e.stopPropagation()}>
                          <select
                            value={l.status}
                            onChange={(e) => handleStatusChange(l, e.target.value)}
                            aria-label={`Trạng thái ${l.title}`}
                            style={{ minWidth: 132, padding: '4px 7px', fontSize: 12 }}
                          >
                            {LEAD_STATUSES.map((s) => <option key={s} value={s}>{s}</option>)}
                          </select>
                        </td>
                        <td className="right" onClick={(e) => e.stopPropagation()}>
                          <div className="row" style={{ justifyContent: 'flex-end', gap: 5 }}>
                            <button
                              type="button"
                              className="btn xs"
                              disabled={convertingLeadId === l.id}
                              onClick={() => handlePushLeadToPipeline(l)}
                              title="Chuyển thành Hồ sơ Hợp đồng trong Pipeline 6 chặng"
                            >
                              <Icon name="gitBranch" size={12} />
                              <span>{convertingLeadId === l.id ? 'Đang đẩy...' : 'Pipeline'}</span>
                            </button>
                            {applyHref ? (
                              <a
                                className="btn ghost xs"
                                href={applyHref}
                                target="_blank"
                                rel="noopener noreferrer"
                              >
                                <span>Mở link</span>
                                <Icon name="externalLink" size={12} />
                              </a>
                            ) : (
                              <span className="badge danger">Link không hợp lệ</span>
                            )}
                          </div>
                        </td>
                      </tr>
                    );
                  })}
                  </tbody>
                </table>
              </div>
              <PaginationBar
                page={safeLeadsPage}
                pageSize={leadsPageSize}
                totalItems={leads.length}
                onPageChange={setLeadsPage}
                onPageSizeChange={(next) => {
                  setLeadsPageSize(next);
                  setLeadsPage(1);
                }}
                itemLabel="cơ hội"
              />
            </div>
          </div>
        </>
      )}

      {subView === 'email-campaigns' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="mail" size={20} />
                <span>Chiến dịch Email Khách hàng &amp; Live Sandboxed Preview</span>
              </h1>
              <p className="view-subtitle">
                Chọn mẫu HTML, phân khúc khách hàng, xem trước nội dung đã trộn biến trong sandbox an toàn và thực thi gửi.
              </p>
            </div>
          </div>

          <div className="dash-grid-2">
            <form className="card" style={{ marginBottom: 0 }} onSubmit={handleRunCampaign}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="send" size={16} />
                  <span>Cấu hình Chiến dịch Email</span>
                </h2>
                <span className="badge primary">Dry-Run / Brevo / Resend / SMTP</span>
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
                <button type="submit" className="btn">
                  <Icon name="send" size={14} />
                  <span>Thực thi Chiến dịch Email</span>
                </button>
              </div>
            </form>

            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="eye" size={16} />
                  <span>Xem trước Email (Pure React Safe Preview)</span>
                </h2>
                <span className="badge success">Zero iframe · DOMParser</span>
              </div>
              <EmailPreviewCard
                subject={liveCampaignPreview.subject}
                html={liveCampaignPreview.html}
                provider={campaignForm.provider}
                minHeight={260}
              />
            </div>
          </div>

          <div className="card" style={{ marginTop: 16 }}>
            <div className="card-header">
              <h2 className="card-title">
                <Icon name="listChecks" size={16} />
                <span>Nhật ký gửi Email / Dry-Run ({emailLogs.length})</span>
              </h2>
            </div>
            <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table>
                  <thead>
                    <tr>
                      <th>Thời điểm</th>
                      <th>Người nhận</th>
                      <th>Chiến dịch</th>
                      <th>Tiêu đề đã trộn biến</th>
                      <th>Chế độ</th>
                      <th className="right">Xem trước</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedEmailLogs.map((log) => (
                    <tr key={log.id}>
                      <td className="mono">{fmtDate(log.sentAt)}</td>
                      <td>
                        <div style={{ fontWeight: 600 }}>{log.recipientName}</div>
                        <div className="mono muted" style={{ fontSize: 11 }}>{log.recipientEmail}</div>
                      </td>
                      <td>{log.campaignName}</td>
                      <td style={{ fontSize: 12.2 }}>{log.renderedSubject}</td>
                      <td>
                        <span className={`badge ${log.status === 'Failed' ? 'danger' : 'success'}`}>
                          {log.provider} · {log.status}
                        </span>
                      </td>
                      <td className="right">
                        <button type="button" className="btn ghost xs" onClick={() => setPreviewLog(log)}>
                          <Icon name="eye" size={12} />
                          <span>Xem HTML</span>
                        </button>
                      </td>
                    </tr>
                  ))}
                  </tbody>
                </table>
              </div>
              <PaginationBar
                page={safeEmailLogsPage}
                pageSize={emailLogsPageSize}
                totalItems={emailLogs.length}
                onPageChange={setEmailLogsPage}
                onPageSizeChange={(next) => {
                  setEmailLogsPageSize(next);
                  setEmailLogsPage(1);
                }}
                itemLabel="email"
              />
            </div>
          </div>
        </>
      )}

      {subView === 'contacts-templates' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="users" size={20} />
                <span>Danh bạ Khách hàng &amp; Trình biên tập Mẫu Email</span>
              </h1>
              <p className="view-subtitle">
                Quản lý tập khách hàng theo phân khúc TMĐT và thiết kế mẫu Email HTML với biến động {'{{CustomerName}}'}, {'{{OfferCode}}'}, {'{{ProductName}}'}.
              </p>
            </div>
            <div className="row" style={{ gap: 8 }}>
              <button
                type="button"
                className="btn ghost"
                onClick={() => api.export.cashflowBiXlsx().catch((err) => notify(err.message, 'err'))}
              >
                <Icon name="download" size={14} />
                <span>Xuất Excel (.xlsx)</span>
              </button>
              <button
                type="button"
                className="btn ghost"
                onClick={() => api.export.cashflowBiPdf().catch((err) => notify(err.message, 'err'))}
              >
                <Icon name="stickyNote" size={14} />
                <span>In / Tải PDF</span>
              </button>
              <button type="button" className="btn" onClick={() => setContactModal(true)}>
                <Icon name="plus" size={15} />
                <span>Thêm khách hàng</span>
              </button>
            </div>
          </div>

          <div className="dash-grid-equal">
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="users" size={16} />
                  <span>Danh bạ Khách hàng ({contacts.length})</span>
                </h2>
                <select value={segFilter} onChange={(e) => setSegFilter(e.target.value)} style={{ width: 175 }}>
                  {SEGMENTS.map((s) => <option key={s} value={s}>{s}</option>)}
                </select>
              </div>
              <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
                <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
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
                      {pagedContacts.map((c) => (
                      <tr key={c.id} className="row-clickable" onClick={() => setSelectedContact(c)}>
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
                <PaginationBar
                  page={safeContactsPage}
                  pageSize={contactsPageSize}
                  totalItems={contacts.length}
                  onPageChange={setContactsPage}
                  onPageSizeChange={(next) => {
                    setContactsPageSize(next);
                    setContactsPage(1);
                  }}
                  itemLabel="khách hàng"
                />
              </div>
            </div>

            <form className="card" style={{ marginBottom: 0 }} onSubmit={handleSaveTemplate}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="edit" size={16} />
                  <span>Trình biên tập Mẫu Email HTML ({templates.length} mẫu)</span>
                </h2>
              </div>

              <div className="pill-tabs" style={{ marginBottom: 10 }}>
                {templates.map((t) => (
                  <button
                    key={t.code}
                    type="button"
                    className={`pill-tab ${tplForm.code === t.code ? 'active' : ''}`}
                    onClick={() => setTplForm({
                      code: t.code,
                      name: t.name,
                      category: t.category,
                      subject: t.subject,
                      htmlBody: t.htmlBody
                    })}
                  >
                    {t.code}
                  </button>
                ))}
              </div>

              <div className="form-grid">
                <div>
                  <label>Mã mẫu (Code)</label>
                  <input required value={tplForm.code} onChange={(e) => setTplForm({ ...tplForm, code: e.target.value })} />
                </div>
                <div>
                  <label>Tên mẫu</label>
                  <input required value={tplForm.name} onChange={(e) => setTplForm({ ...tplForm, name: e.target.value })} />
                </div>
                <div>
                  <label>Phân loại</label>
                  <input value={tplForm.category} onChange={(e) => setTplForm({ ...tplForm, category: e.target.value })} />
                </div>
                <div>
                  <label>Tiêu đề (Subject)</label>
                  <input required value={tplForm.subject} onChange={(e) => setTplForm({ ...tplForm, subject: e.target.value })} />
                </div>
              </div>

              <div style={{ marginTop: 10 }}>
                <label>Nội dung HTML</label>
                <textarea rows="5" className="mono" required value={tplForm.htmlBody} onChange={(e) => setTplForm({ ...tplForm, htmlBody: e.target.value })} />
              </div>

              <div className="row" style={{ marginTop: 12, justifyContent: 'space-between' }}>
                <span className="muted" style={{ fontSize: 11.5 }}>Biến hỗ trợ: {'{{CustomerName}}'}, {'{{OfferCode}}'}, {'{{ProductName}}'}</span>
                <div className="row">
                  {templates.find((x) => x.code === tplForm.code) && (
                    <button
                      type="button"
                      className="btn danger-ghost sm"
                      onClick={() => handleDeleteTemplate(templates.find((x) => x.code === tplForm.code))}
                    >
                      <Icon name="trash" size={13} />
                      <span>Xóa mẫu</span>
                    </button>
                  )}
                  <button type="submit" className="btn sm">
                    <Icon name="plus" size={14} />
                    <span>Lưu mẫu Email</span>
                  </button>
                </div>
              </div>
            </form>
          </div>
        </>
      )}

      {/* Drawer: Job Lead Detail & Notes */}
      <DetailDrawer
        open={Boolean(selectedLead)}
        onClose={() => setSelectedLead(null)}
        eyebrow={selectedLead?.source}
        title={selectedLead?.title}
        subtitle={`${selectedLead?.company || ''} · ${selectedLead?.location || ''}`}
        badge={selectedLead && <span className="badge success">{selectedLead.matchScore}% Match</span>}
        footer={selectedLead && (
          <>
            <button
              type="button"
              className="btn ghost sm"
              disabled={convertingLeadId === selectedLead.id}
              onClick={() => handlePushLeadToPipeline(selectedLead)}
            >
              <Icon name="gitBranch" size={14} />
              <span>Đẩy vào Pipeline Hợp đồng</span>
            </button>
            {safeHttpUrl(selectedLead.applyUrl || selectedLead.ApplyUrl) && (
              <a
                className="btn ghost sm"
                href={safeHttpUrl(selectedLead.applyUrl || selectedLead.ApplyUrl)}
                target="_blank"
                rel="noopener noreferrer"
              >
                <span>Mở trang ứng tuyển</span>
                <Icon name="externalLink" size={14} />
              </a>
            )}
            <button
              type="button"
              className="btn sm"
              onClick={() => handleStatusChange(selectedLead, leadStatusDraft, leadNotesDraft)}
            >
              <span>Lưu trạng thái &amp; Ghi chú</span>
            </button>
          </>
        )}
      >
        {selectedLead && (
          <>
            <div className="drawer-section">
              <div className="drawer-section-title">Thông tin cơ hội</div>
              <div className="kv-grid">
                <div>
                  <div className="kv-label">Thù lao / Lương</div>
                  <div className="kv-val" style={{ color: 'var(--brand)' }}>{selectedLead.salaryRate}</div>
                </div>
                <div>
                  <div className="kv-label">Phát hiện lúc</div>
                  <div className="kv-val mono">{fmtDate(selectedLead.discoveredAt)}</div>
                </div>
                <div style={{ gridColumn: '1 / -1' }}>
                  <div className="kv-label">Kỹ năng &amp; Tags</div>
                  <div className="kv-val mono">{selectedLead.tags}</div>
                </div>
              </div>
            </div>

            <div className="drawer-section">
              <div className="drawer-section-title">Theo dõi ứng tuyển</div>
              <div style={{ marginBottom: 10 }}>
                <label>Trạng thái hiện tại</label>
                <select value={leadStatusDraft} onChange={(e) => setLeadStatusDraft(e.target.value)}>
                  {LEAD_STATUSES.map((s) => <option key={s} value={s}>{s}</option>)}
                </select>
              </div>
              <div>
                <label>Ghi chú cá nhân</label>
                <textarea rows="4" value={leadNotesDraft} onChange={(e) => setLeadNotesDraft(e.target.value)} placeholder="Ghi lại lịch phỏng vấn, mức deal hoặc câu hỏi..." />
              </div>
            </div>
          </>
        )}
      </DetailDrawer>

      {/* Drawer: Customer Contact Detail */}
      <DetailDrawer
        open={Boolean(selectedContact)}
        onClose={() => setSelectedContact(null)}
        eyebrow={selectedContact?.segment}
        title={selectedContact?.fullName}
        subtitle={selectedContact?.email}
        footer={selectedContact && (
          <button
            type="button"
            className="btn danger-ghost sm"
            onClick={() => handleDeleteContact(selectedContact)}
          >
            <Icon name="trash" size={14} />
            <span>Xóa khách hàng</span>
          </button>
        )}
      >
        {selectedContact && (
          <div className="drawer-section">
            <div className="drawer-section-title">Hồ sơ khách hàng</div>
            <div className="kv-grid">
              <div>
                <div className="kv-label">Kênh nguồn</div>
                <div className="kv-val">{selectedContact.sourceChannel}</div>
              </div>
              <div>
                <div className="kv-label">Đơn hàng gần nhất</div>
                <div className="kv-val mono">{selectedContact.lastOrderCode || '—'}</div>
              </div>
              <div>
                <div className="kv-label">Tổng chi tiêu</div>
                <div className="kv-val mono" style={{ color: 'var(--ok)' }}>{fmtMoney(selectedContact.totalSpent)}</div>
              </div>
              <div>
                <div className="kv-label">Nhận Email</div>
                <div className="kv-val">{selectedContact.isSubscribed ? 'Đang đăng ký' : 'Đã hủy'}</div>
              </div>
              <div style={{ gridColumn: '1 / -1' }}>
                <div className="kv-label">Tags</div>
                <div className="kv-val mono">{selectedContact.tags || '—'}</div>
              </div>
            </div>
          </div>
        )}
      </DetailDrawer>

      {previewLog && (
        <div className="modal-bg" onClick={() => setPreviewLog(null)}>
          <div className="modal" onClick={(e) => e.stopPropagation()}>
            <div className="modal-head">
              <h2>Xem trước Email đã cá nhân hóa</h2>
              <button type="button" className="btn gray xs" onClick={() => setPreviewLog(null)} aria-label="Đóng">
                <Icon name="x" size={14} />
              </button>
            </div>
            <div className="modal-body">
              <EmailPreviewCard
                subject={previewLog.renderedSubject}
                html={previewLog.renderedPreviewHtml || ''}
                recipientName={previewLog.recipientName}
                recipientEmail={previewLog.recipientEmail}
                provider={previewLog.provider}
                sentAtLabel={fmtDate(previewLog.sentAt)}
                minHeight={320}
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
              <button type="button" className="btn gray xs" onClick={() => setContactModal(false)} aria-label="Đóng">
                <Icon name="x" size={14} />
              </button>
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
