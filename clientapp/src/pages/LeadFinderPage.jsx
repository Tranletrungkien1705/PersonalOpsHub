import React, { useCallback, useEffect, useMemo, useState } from 'react';
import Icon from '../components/Icons';
import KpiCard from '../components/KpiCard';
import DetailDrawer from '../components/DetailDrawer';
import PaginationBar from '../components/PaginationBar';
import DuplicateScannerBanner from '../components/DuplicateScannerBanner';
import SideBySideMergeModal, { EnrichCompanyButton } from '../components/SideBySideMergeModal';
import { api, fmtDate, fmtMoney } from '../api/client';
import { VinaFloatingBulkBar, VinaSavedViewsBar, useVinaI18n, useVinaPageExport } from '../vinacore-ui';
import { CrmSyncConfig, crmSyncButton, crmSyncLabel, crmSyncTone, crmSyncToast } from '../crmSync';

const INDUSTRIES = [
  'Ô tô & Đại lý',
  'Nội thất & VLXD',
  'Sản xuất & Kho vận',
  'Bán lẻ & F&B',
  'Logistics & XNK',
  'Thương mại & Dịch vụ B2B'
];

const PROVINCES = [
  'Hà Nội',
  'TP.HCM',
  'Đà Nẵng',
  'Hải Phòng',
  'Bình Dương',
  'Đồng Nai',
  'Cần Thơ',
  'Bắc Ninh'
];

const VINACORE_APPS = [
  'MiniDMS',
  'MiniService',
  'MiniCSKH',
  'QinvoiceLite',
  'MiniWMS',
  'MiniTrace',
  'MiniStamp',
  'MiniContract',
  'MiniSign',
  'MiniHR',
  'MiniAccounting',
  'MiniBooking',
  'MiniLoyalty',
  'MiniPromo',
  'MiniPay',
  'MiniPIM',
  'MiniParts',
  'MiniShowroom',
  'MiniVehicle',
  'DropshipOpsVN'
];

function shortHostLabel(url = '') {
  return String(url || '').replace(/^https?:\/\//i, '').replace(/\/+$/, '');
}

const SOURCES = [
  'Cổng MST Công khai',
  'Google Maps Places',
  'Danh bạ DN B2B',
  'Nhập CSV'
];

const COMPANY_SIZES = ['SME 10-50', 'Mid 50-200', 'Enterprise 200+'];

const KANBAN_STAGES = [
  { id: 'new', label: 'Mới quét', tone: 'secondary', next: 'contacted', nextLabel: 'Đã tiếp cận' },
  { id: 'contacted', label: 'Đã tiếp cận', tone: 'info', next: 'consulting', nextLabel: 'Đang demo' },
  { id: 'consulting', label: 'Đang demo', tone: 'warning', next: 'quoted', nextLabel: 'Gửi báo giá' },
  { id: 'quoted', label: 'Gửi báo giá', tone: 'primary', next: 'won', nextLabel: 'Chốt HĐ' },
  { id: 'won', label: 'Chốt hợp đồng', tone: 'success', next: null, nextLabel: null }
];

const ALL_STAGES = [
  ...KANBAN_STAGES,
  { id: 'lost', label: 'Tạm dừng', tone: 'danger', next: 'new', nextLabel: 'Mở lại' }
];

const STAGE_MAP = Object.fromEntries(ALL_STAGES.map((s) => [s.id, s]));

const TIER_META = {
  Hot: { label: 'Nóng (Hot)', cls: 'danger', ring: 'hot' },
  Warm: { label: 'Ấm (Warm)', cls: 'warning', ring: 'warm' },
  Cold: { label: 'Lạnh (Cold)', cls: 'secondary', ring: 'cold' }
};

const CHANNEL_META = {
  BrevoEmail: { label: 'Email Brevo', cls: 'primary' },
  ZaloZNS: { label: 'Zalo ZNS', cls: 'info' },
  SyncMiniCSKH: { label: 'Đồng bộ MiniCSKH', cls: 'success' },
  SyncMiniDMS: { label: 'Đồng bộ MiniDMS', cls: 'warning' }
};

const STATUS_META = {
  Sent: { label: 'Đã gửi thật', cls: 'success' },
  NotSent: { label: 'Chưa gửi', cls: 'secondary' },
  Simulated: { label: 'Chưa gửi', cls: 'secondary' },
  Synced: { label: 'Đã đồng bộ CRM', cls: 'primary' },
  Pending: { label: 'Đang chờ gửi', cls: 'warning' },
  Failed: { label: 'Gửi lỗi', cls: 'danger' }
};

const SAMPLE_CSV = `CompanyName,TaxCode,Industry,Province,Website,PublicEmail,PublicHotline
Công ty CP Thiết bị Công nghiệp Đông Đô,0109887123,Sản xuất & Kho vận,Hà Nội,https://dongdoindustrial.vn,sales@dongdoindustrial.vn,024 3998 4411
Công ty TNHH Nội thất Cao cấp Nam Sài Gòn,0316991204,Nội thất & VLXD,TP.HCM,https://namsaigoninterior.vn,contact@namsaigoninterior.vn,028 3772 8800
Công ty CP Vận tải Biển Hải Phòng Link,0202119843,Logistics & XNK,Hải Phòng,https://haiphonglink.vn,info@haiphonglink.vn,0225 3889 120`;

const EMPTY_LEAD_FORM = {
  companyName: '',
  taxCode: '',
  industry: 'Ô tô & Đại lý',
  province: 'Hà Nội',
  address: '',
  website: '',
  publicEmail: '',
  publicHotline: '',
  companySize: 'Mid 50-200',
  source: 'Danh bạ DN B2B',
  stage: 'new',
  notes: ''
};

function fmtMillions(vnd) {
  const num = Number(vnd || 0);
  if (num >= 1_000_000_000) return `${(num / 1_000_000_000).toFixed(2).replace(/\.00$/, '')} tỷ đ`;
  if (num >= 1_000_000) return `${Math.round(num / 1_000_000).toLocaleString('vi-VN')} tr đ`;
  return fmtMoney(num);
}

export default function LeadFinderPage({ subView = 'scanner', onSelectSubView, onOpenDrip, onOpenAiFreeRouter, notify, onAnyChange }) {
  const { lang } = useVinaI18n();
  const [crmOff, setCrmOff] = useState('');
  const activeTab = ['scanner', 'leads', 'kanban', 'campaigns'].includes(subView) ? subView : 'scanner';

  const [summary, setSummary] = useState(null);
  const [appCatalog, setAppCatalog] = useState([]);
  const [leads, setLeads] = useState([]);
  const [logs, setLogs] = useState([]);
  const [templatesData, setTemplatesData] = useState(null);
  const [loading, setLoading] = useState(true);

  // Per-customer targeted 1-app override maps & multi-select state
  const [leadAppOverrides, setLeadAppOverrides] = useState({});
  const [prospectAppOverrides, setProspectAppOverrides] = useState({});
  const [selectedLeadIds, setSelectedLeadIds] = useState(() => new Set());

  // Targeted Single-App Pitch Modal state
  const [pitchModal, setPitchModal] = useState(null);
  // { lead, appCode, recipientEmail, subject, body, liveUrl, displayName, oneLineValue, loadingPreview, sending }

  // Batch Outreach Confirmation Modal state
  const [batchModalOpen, setBatchModalOpen] = useState(false);
  const [batchOverrideApp, setBatchOverrideApp] = useState('AUTO');
  const [batchCustomNote, setBatchCustomNote] = useState('');
  const [batchSending, setBatchSending] = useState(false);
  const [batchReport, setBatchReport] = useState(null);

  // Send All Filtered Leads Modal state
  const [sendAllModalOpen, setSendAllModalOpen] = useState(false);
  const [sendAllExcludeContacted, setSendAllExcludeContacted] = useState(true);
  const [sendAllOverrideApp, setSendAllOverrideApp] = useState('AUTO');
  const [sendAllMaxBatch, setSendAllMaxBatch] = useState(200);
  const [sendAllCustomNote, setSendAllCustomNote] = useState('');
  const [sendAllSending, setSendAllSending] = useState(false);
  const [sendAllReport, setSendAllReport] = useState(null);

  // Auto-Schedule Outreach state
  const [autoSchedule, setAutoSchedule] = useState(null);
  const [autoScheduleModalOpen, setAutoScheduleModalOpen] = useState(false);
  const [autoScheduleDraft, setAutoScheduleDraft] = useState({
    isEnabled: false,
    intervalMinutes: 1440,
    maxPerRun: 20,
    onlyUncontacted: true,
    tierFilter: 'Tất cả',
    industryFilter: 'Tất cả',
    overrideAppCode: 'AUTO',
    channel: 'BrevoEmail',
    customNote: ''
  });
  const [autoScheduleSaving, setAutoScheduleSaving] = useState(false);
  const [autoScheduleRunning, setAutoScheduleRunning] = useState(false);
  const [aiRouterStatus, setAiRouterStatus] = useState(null);

  // Scanner state
  const [scanForm, setScanForm] = useState({
    query: '',
    taxCode: '',
    industry: 'Tất cả',
    province: 'Tất cả',
    source: 'Tất cả',
    targetVinaCoreApp: 'Tất cả'
  });
  const [scanBusy, setScanBusy] = useState(false);
  const [scanResult, setScanResult] = useState(null);
  const [savingProspectKey, setSavingProspectKey] = useState('');
  const [emailingProspectKey, setEmailingProspectKey] = useState('');

  // Leads filter & pagination state
  const [filterQ, setFilterQ] = useState('');
  const [filterTier, setFilterTier] = useState('Tất cả');
  const [filterIndustry, setFilterIndustry] = useState('Tất cả');
  const [filterStage, setFilterStage] = useState('Tất cả');
  const [filterApp, setFilterApp] = useState('Tất cả');
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(15);

  // Kanban state
  const [kanbanIndustry, setKanbanIndustry] = useState('Tất cả');
  const [movingLeadId, setMovingLeadId] = useState(null);

  // Campaigns state
  const [selectedTplIndustry, setSelectedTplIndustry] = useState(INDUSTRIES[0]);
  const [logChannelFilter, setLogChannelFilter] = useState('Tất cả');
  const [logPage, setLogPage] = useState(1);

  // Detail Drawer state
  const [selectedLead, setSelectedLead] = useState(null);
  const [drawerOutreach, setDrawerOutreach] = useState({ channel: 'BrevoEmail', appCode: '', liveUrl: '', subject: '', body: '', recipientEmail: '' });
  const [drawerBusy, setDrawerBusy] = useState('');
  const [dripEnrolling, setDripEnrolling] = useState(false);
  const [editNotes, setEditNotes] = useState('');

  // Modals state
  const [csvModalOpen, setCsvModalOpen] = useState(false);
  const [csvText, setCsvText] = useState('');
  const [csvBusy, setCsvBusy] = useState(false);
  const [csvReport, setCsvReport] = useState(null);

  const [leadModalOpen, setLeadModalOpen] = useState(false);
  const [leadForm, setLeadForm] = useState(EMPTY_LEAD_FORM);
  const [leadFormBusy, setLeadFormBusy] = useState(false);

  // Duplicate Scanner, Merge & Enrich state
  const [dupThreshold, setDupThreshold] = useState(0.75);
  const [dupData, setDupData] = useState({ clusterCount: 0, duplicateLeadCount: 0, clusters: [] });
  const [dupLoading, setDupLoading] = useState(false);
  const [mergeModalOpen, setMergeModalOpen] = useState(false);
  const [mergeClusterIdx, setMergeClusterIdx] = useState(0);
  const [mergingBusy, setMergingBusy] = useState(false);
  const [enrichingLeadId, setEnrichingLeadId] = useState(null);

  const switchTab = (nextTab) => {
    onSelectSubView?.(nextTab);
  };

  const loadAll = useCallback(async (silent = false) => {
    if (!silent) setLoading(true);
    try {
      const [sumRes, leadsRes, logsRes, tplRes, catalogRes, schedRes, routerRes, dupRes] = await Promise.all([
        api.leadFinder.summary(),
        api.leadFinder.leads(),
        api.leadFinder.logs({ limit: 100 }),
        api.leadFinder.templates(),
        api.leadFinder.appCatalog().catch(() => []),
        api.leadFinder.getAutoSchedule().catch(() => null),
        api.aiFreeRouter.status().catch(() => null),
        api.leadFinder.duplicates(dupThreshold).catch(() => ({ clusterCount: 0, duplicateLeadCount: 0, clusters: [] }))
      ]);
      setSummary(sumRes);
      const nextLeads = Array.isArray(leadsRes) ? leadsRes : [];
      setLeads(nextLeads);
      setLogs(Array.isArray(logsRes) ? logsRes : []);
      setTemplatesData(tplRes);
      if (dupRes) setDupData(dupRes);
      if (Array.isArray(catalogRes) && catalogRes.length > 0) {
        setAppCatalog(catalogRes);
      }
      if (schedRes) {
        setAutoSchedule(schedRes);
      }
      if (routerRes) {
        setAiRouterStatus(routerRes);
      }
      setSelectedLeadIds((prev) => {
        if (prev.size === 0) return prev;
        const validIds = new Set(nextLeads.map((l) => l.id));
        const next = new Set();
        prev.forEach((id) => {
          if (validIds.has(id)) next.add(id);
        });
        return next;
      });
    } catch (err) {
      notify?.(err?.message || 'Không tải được dữ liệu Săn khách B2B.', 'err');
    } finally {
      if (!silent) setLoading(false);
    }
  }, [notify, dupThreshold]);

  const scanDuplicates = useCallback(async (nextThreshold = dupThreshold) => {
    setDupLoading(true);
    try {
      const res = await api.leadFinder.duplicates(nextThreshold);
      setDupData(res || { clusterCount: 0, duplicateLeadCount: 0, clusters: [] });
    } catch (err) {
      notify?.(err?.message || 'Quét trùng lặp thất bại.', 'err');
    } finally {
      setDupLoading(false);
    }
  }, [dupThreshold, notify]);

  const handleEnrichLead = useCallback(async (leadId) => {
    if (!leadId || enrichingLeadId) return;
    setEnrichingLeadId(leadId);
    try {
      const res = await api.leadFinder.enrich(leadId);
      if (res?.lead) {
        setLeads((prev) => prev.map((x) => (x.id === res.lead.id ? res.lead : x)));
        setSelectedLead((prev) => (prev && prev.id === res.lead.id ? res.lead : prev));
      }
      notify?.(res?.message || 'Đã làm giàu dữ liệu MST/Domain thành công.', 'ok');
      await scanDuplicates(dupThreshold);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Làm giàu dữ liệu thất bại.', 'err');
    } finally {
      setEnrichingLeadId(null);
    }
  }, [enrichingLeadId, dupThreshold, notify, onAnyChange, scanDuplicates]);

  const handleMergeSubmit = useCallback(async (payload) => {
    setMergingBusy(true);
    try {
      const res = await api.leadFinder.merge(payload);
      notify?.(res?.message || 'Đã gộp hồ sơ trùng lặp thành công.', 'ok');
      setMergeModalOpen(false);
      if (selectedLead && (payload.duplicateIds || []).includes(selectedLead.id)) {
        setSelectedLead(res?.survivor || null);
      }
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Gộp hồ sơ trùng lặp thất bại.', 'err');
    } finally {
      setMergingBusy(false);
    }
  }, [loadAll, notify, onAnyChange, selectedLead]);

  const catalogOptions = useMemo(() => {
    if (appCatalog.length > 0) return appCatalog;
    return VINACORE_APPS.map((code) => ({
      appCode: code,
      displayName: code,
      oneLineValue: '',
      liveUrl: `https://vinacore-${code.toLowerCase()}.vercel.app`,
      targetIndustries: []
    }));
  }, [appCatalog]);

  const catalogMap = useMemo(() => {
    const map = {};
    catalogOptions.forEach((item) => {
      map[String(item.appCode || '').toLowerCase()] = item;
    });
    return map;
  }, [catalogOptions]);

  const resolveAppSpec = useCallback((appCode, fallbackUrl = '', fallbackDisplay = '') => {
    const key = String(appCode || '').trim().toLowerCase();
    if (key && catalogMap[key]) return catalogMap[key];
    const cleanCode = appCode || 'MiniCSKH';
    return {
      appCode: cleanCode,
      displayName: fallbackDisplay || cleanCode,
      oneLineValue: '',
      liveUrl: fallbackUrl || `https://vinacore-${String(cleanCode).toLowerCase()}.vercel.app`
    };
  }, [catalogMap]);

  const getLeadAppCode = useCallback((lead) => {
    if (!lead) return 'MiniCSKH';
    return leadAppOverrides[lead.id] || lead.primaryApp || (lead.recommendedApps || [])[0] || 'MiniCSKH';
  }, [leadAppOverrides]);

  const getProspectAppCode = useCallback((prospect) => {
    if (!prospect) return 'MiniCSKH';
    return prospectAppOverrides[prospect.prospectKey] || prospect.primaryApp || (prospect.recommendedApps || [])[0] || 'MiniCSKH';
  }, [prospectAppOverrides]);

  useEffect(() => {
    loadAll();
  }, [loadAll]);

  // Run an initial scan automatically when user lands on Scanner tab if no scan result yet
  useEffect(() => {
    if (activeTab === 'scanner' && !scanResult && !scanBusy) {
      handleRunScan(scanForm, true);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [activeTab]);

  const filteredLeads = useMemo(() => {
    const q = filterQ.trim().toLowerCase();
    return leads.filter((l) => {
      if (filterTier !== 'Tất cả' && l.tier !== filterTier) return false;
      if (filterIndustry !== 'Tất cả' && l.industry !== filterIndustry) return false;
      if (filterStage !== 'Tất cả' && l.stage !== filterStage) return false;
      if (filterApp !== 'Tất cả' && !(l.recommendedApps || []).some((a) => a.toLowerCase() === filterApp.toLowerCase())) {
        return false;
      }
      if (q) {
        const hay = `${l.companyName} ${l.taxCode} ${l.industry} ${l.province} ${l.publicEmail} ${(l.recommendedApps || []).join(' ')}`.toLowerCase();
        if (!hay.includes(q)) return false;
      }
      return true;
    });
  }, [leads, filterQ, filterTier, filterIndustry, filterStage, filterApp]);

  const pagedLeads = useMemo(() => {
    const start = (page - 1) * pageSize;
    return filteredLeads.slice(start, start + pageSize);
  }, [filteredLeads, page, pageSize]);

  useEffect(() => {
    setPage(1);
  }, [filterQ, filterTier, filterIndustry, filterStage, filterApp]);

  const filteredLogs = useMemo(() => {
    if (logChannelFilter === 'Tất cả') return logs;
    return logs.filter((x) => x.channel === logChannelFilter);
  }, [logs, logChannelFilter]);

  const pagedLogs = useMemo(() => {
    const start = (logPage - 1) * 15;
    return filteredLogs.slice(start, start + 15);
  }, [filteredLogs, logPage]);

  const kanbanLeads = useMemo(() => {
    if (kanbanIndustry === 'Tất cả') return leads;
    return leads.filter((l) => l.industry === kanbanIndustry);
  }, [leads, kanbanIndustry]);

  const selectedLeadLogs = useMemo(() => {
    if (!selectedLead) return [];
    return logs.filter((x) => x.leadId === selectedLead.id);
  }, [logs, selectedLead]);

  // Register Excel/PDF Export on top subbar for tabular views
  const exportPayload = useMemo(() => {
    if (activeTab === 'campaigns') {
      return {
        title: 'Nhật ký Tiếp cận & Đồng bộ CRM B2B VinaCore',
        fileName: 'VinaCore_B2B_NhatKyTiepCan',
        columns: ['Thời gian', 'Doanh nghiệp', 'MST', 'Kênh', 'Tiêu đề', 'Trạng thái', 'Mã tham chiếu'],
        rows: filteredLogs.map((x) => [
          fmtDate(x.createdAt),
          x.companyName,
          x.taxCode || '—',
          CHANNEL_META[x.channel]?.label || x.channel,
          x.subject,
          STATUS_META[x.status]?.label || x.status,
          x.externalRef || '—'
        ])
      };
    }
    return {
      title: 'Danh sách Khách hàng Doanh nghiệp B2B VinaCore',
      fileName: 'VinaCore_B2B_KhachHangTiemNang',
      columns: ['Doanh nghiệp', 'MST', 'Ngành nghề', 'Tỉnh/Thành', 'Quy mô', 'Điểm AI', 'Hạng', 'Gói VinaCore', 'Giá trị dự kiến (VNĐ)', 'Giai đoạn', 'Email công khai'],
      rows: filteredLeads.map((l) => [
        l.companyName,
        l.taxCode || '—',
        l.industry,
        l.province,
        l.companySize,
        String(l.aiScore),
        l.tier,
        (l.recommendedApps || []).join(', '),
        String(Math.round(Number(l.estimatedDealVnd || 0))),
        STAGE_MAP[l.stage]?.label || l.stage,
        l.publicEmail || '—'
      ])
    };
  }, [activeTab, filteredLeads, filteredLogs]);

  useVinaPageExport({
    title: exportPayload.title,
    onExportExcel: () => api.export.tableXlsx({ ...exportPayload, fileName: `${exportPayload.fileName}.xlsx` }),
    onExportPdf: () => api.export.tablePdf({ ...exportPayload, fileName: `${exportPayload.fileName}.pdf` })
  });

  function openLeadDrawer(lead) {
    setSelectedLead(lead);
    setEditNotes(lead.notes || '');
    const appCode = getLeadAppCode(lead);
    const spec = resolveAppSpec(appCode, lead.primaryAppLiveUrl, lead.primaryAppDisplayName);
    setDrawerOutreach({
      channel: 'BrevoEmail',
      appCode: spec.appCode,
      liveUrl: spec.liveUrl,
      subject: `[VinaCore] Giới thiệu ${spec.appCode} cho ${lead.companyName}`,
      body: `Kính gửi ${lead.companyName},\n\nĐang tải nội dung đề xuất riêng cho ${spec.appCode}...`,
      recipientEmail: lead.publicEmail || ''
    });
    api.leadFinder.pitchPreview(lead.id, { appCode: spec.appCode })
      .then((preview) => {
        setDrawerOutreach((prev) => ({
          ...prev,
          appCode: preview.appCode,
          liveUrl: preview.liveUrl,
          subject: preview.subject,
          body: preview.bodyText,
          recipientEmail: prev.recipientEmail || preview.recipientEmail || ''
        }));
      })
      .catch(() => {});
  }

  async function handleDrawerAppChange(nextAppCode) {
    if (!selectedLead) return;
    setLeadAppOverrides((prev) => ({ ...prev, [selectedLead.id]: nextAppCode }));
    const spec = resolveAppSpec(nextAppCode);
    setDrawerOutreach((prev) => ({ ...prev, appCode: spec.appCode, liveUrl: spec.liveUrl }));
    try {
      const preview = await api.leadFinder.pitchPreview(selectedLead.id, { appCode: spec.appCode });
      setDrawerOutreach((prev) => ({
        ...prev,
        appCode: preview.appCode,
        liveUrl: preview.liveUrl,
        subject: preview.subject,
        body: preview.bodyText
      }));
    } catch (err) {
      notify?.(err?.message || 'Không tải được bản xem trước email.', 'err');
    }
  }

  async function openTargetedPitchModal(lead, explicitAppCode = null) {
    const chosenApp = explicitAppCode || getLeadAppCode(lead);
    const spec = resolveAppSpec(chosenApp, lead.primaryAppLiveUrl, lead.primaryAppDisplayName);
    setPitchModal({
      lead,
      appCode: spec.appCode,
      displayName: spec.displayName,
      oneLineValue: spec.oneLineValue,
      liveUrl: spec.liveUrl,
      recipientEmail: lead.publicEmail || '',
      subject: `[VinaCore] Giới thiệu ${spec.appCode} cho ${lead.companyName}`,
      body: '',
      loadingPreview: true,
      sending: false
    });
    try {
      const preview = await api.leadFinder.pitchPreview(lead.id, { appCode: spec.appCode });
      setPitchModal((prev) => (prev && prev.lead?.id === lead.id ? {
        ...prev,
        appCode: preview.appCode,
        displayName: preview.displayName,
        oneLineValue: preview.oneLineValue,
        liveUrl: preview.liveUrl,
        recipientEmail: prev.recipientEmail || preview.recipientEmail || '',
        subject: preview.subject,
        body: preview.bodyText,
        loadingPreview: false
      } : prev));
    } catch (err) {
      notify?.(err?.message || 'Không tải được mẫu email chỉ định app.', 'err');
      setPitchModal((prev) => (prev ? { ...prev, loadingPreview: false } : null));
    }
  }

  async function handlePitchModalAppChange(nextAppCode) {
    if (!pitchModal?.lead) return;
    const leadId = pitchModal.lead.id;
    setLeadAppOverrides((prev) => ({ ...prev, [leadId]: nextAppCode }));
    const spec = resolveAppSpec(nextAppCode);
    setPitchModal((prev) => (prev ? {
      ...prev,
      appCode: spec.appCode,
      displayName: spec.displayName,
      oneLineValue: spec.oneLineValue,
      liveUrl: spec.liveUrl,
      loadingPreview: true
    } : null));
    try {
      const preview = await api.leadFinder.pitchPreview(leadId, { appCode: spec.appCode });
      setPitchModal((prev) => (prev && prev.lead?.id === leadId ? {
        ...prev,
        appCode: preview.appCode,
        displayName: preview.displayName,
        oneLineValue: preview.oneLineValue,
        liveUrl: preview.liveUrl,
        subject: preview.subject,
        body: preview.bodyText,
        loadingPreview: false
      } : prev));
    } catch (err) {
      notify?.(err?.message || 'Không cập nhật được bản xem trước email.', 'err');
      setPitchModal((prev) => (prev ? { ...prev, loadingPreview: false } : null));
    }
  }

  async function handleSendTargetedSinglePitch(e) {
    e.preventDefault();
    if (!pitchModal?.lead || pitchModal.sending) return;
    setPitchModal((prev) => (prev ? { ...prev, sending: true } : null));
    try {
      const res = await api.leadFinder.outreach(pitchModal.lead.id, {
        channel: 'BrevoEmail',
        appCode: pitchModal.appCode,
        recipientEmail: pitchModal.recipientEmail,
        subject: pitchModal.subject,
        body: pitchModal.body
      });
      setLeads((prev) => prev.map((x) => (x.id === res.lead.id ? res.lead : x)));
      if (selectedLead?.id === res.lead.id) setSelectedLead(res.lead);
      setLogs((prev) => [res.log, ...prev]);
      notify?.(res.message || `Đã gửi email giới thiệu ${pitchModal.appCode}.`, 'ok');
      setPitchModal(null);
      const sumRes = await api.leadFinder.summary();
      setSummary(sumRes);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Gửi email giới thiệu thất bại.', 'err');
      setPitchModal((prev) => (prev ? { ...prev, sending: false } : null));
    }
  }

  async function handleEmailProspect(prospect) {
    if (emailingProspectKey) return;
    const chosenApp = getProspectAppCode(prospect);
    if (prospect.alreadySaved && prospect.savedLeadId) {
      const existing = leads.find((x) => x.id === prospect.savedLeadId);
      if (existing) {
        setLeadAppOverrides((prev) => ({ ...prev, [existing.id]: chosenApp }));
        openTargetedPitchModal(existing, chosenApp);
        return;
      }
    }

    setEmailingProspectKey(prospect.prospectKey);
    try {
      const created = await api.leadFinder.createLead({
        companyName: prospect.companyName,
        taxCode: prospect.taxCode,
        industry: prospect.industry,
        province: prospect.province,
        address: prospect.address,
        website: prospect.website,
        publicEmail: prospect.publicEmail,
        publicHotline: prospect.publicHotline,
        companySize: prospect.companySize,
        source: prospect.source,
        aiScore: prospect.aiScore,
        digitalGaps: prospect.digitalGaps,
        recommendedApps: [chosenApp, ...(prospect.recommendedApps || []).filter((a) => a.toLowerCase() !== chosenApp.toLowerCase())],
        estimatedDealVnd: prospect.estimatedDealVnd,
        pitchAngle: prospect.pitchAngle,
        stage: 'new',
        notes: `Lưu từ Bộ quét để gửi mail giới thiệu ${chosenApp}.`
      });
      setScanResult((prev) =>
        prev
          ? {
              ...prev,
              prospects: prev.prospects.map((p) =>
                p.prospectKey === prospect.prospectKey ? { ...p, alreadySaved: true, savedLeadId: created.id } : p
              )
            }
          : prev
      );
      setLeads((prev) => [created, ...prev.filter((x) => x.id !== created.id)]);
      setLeadAppOverrides((prev) => ({ ...prev, [created.id]: chosenApp }));
      openTargetedPitchModal(created, chosenApp);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Không thể mở khung gửi mail cho doanh nghiệp này.', 'err');
    } finally {
      setEmailingProspectKey('');
    }
  }

  function toggleSelectLead(leadId) {
    setSelectedLeadIds((prev) => {
      const next = new Set(prev);
      if (next.has(leadId)) next.delete(leadId);
      else next.add(leadId);
      return next;
    });
  }

  const allPagedSelected = useMemo(() => {
    if (pagedLeads.length === 0) return false;
    return pagedLeads.every((l) => selectedLeadIds.has(l.id));
  }, [pagedLeads, selectedLeadIds]);

  function toggleSelectPagedLeads() {
    setSelectedLeadIds((prev) => {
      const next = new Set(prev);
      if (allPagedSelected) {
        pagedLeads.forEach((l) => next.delete(l.id));
      } else {
        pagedLeads.forEach((l) => next.add(l.id));
      }
      return next;
    });
  }

  const selectedLeadsList = useMemo(
    () => leads.filter((l) => selectedLeadIds.has(l.id)),
    [leads, selectedLeadIds]
  );

  const uncontactedFilteredCount = useMemo(
    () => filteredLeads.filter((l) => !l.lastContactedAt && l.stage !== 'won' && l.stage !== 'lost').length,
    [filteredLeads]
  );

  function openSendAllModal() {
    setSendAllExcludeContacted(true);
    setSendAllOverrideApp('AUTO');
    setSendAllMaxBatch(200);
    setSendAllCustomNote('');
    setSendAllReport(null);
    setSendAllModalOpen(true);
  }

  async function handleConfirmSendAll(e) {
    e.preventDefault();
    if (sendAllSending) return;
    setSendAllSending(true);
    try {
      const res = await api.leadFinder.sendAllOutreach({
        filterQ: filterQ.trim() || null,
        filterTier,
        filterIndustry,
        filterStage,
        filterApp,
        excludeAlreadyContacted: Boolean(sendAllExcludeContacted),
        overrideAppCode: sendAllOverrideApp === 'AUTO' ? null : sendAllOverrideApp,
        customNote: sendAllCustomNote.trim() || null,
        channel: 'BrevoEmail',
        maxBatch: Math.max(1, Math.min(200, Number(sendAllMaxBatch || 200)))
      });
      setSendAllReport(res);
      notify?.(res.message || `Đã xử lý gửi email cho ${res.total} khách hàng.`, res.total > 0 ? 'ok' : 'err');
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Gửi tất cả email thất bại.', 'err');
    } finally {
      setSendAllSending(false);
    }
  }

  function openAutoScheduleModal() {
    if (autoSchedule) {
      setAutoScheduleDraft({
        isEnabled: Boolean(autoSchedule.isEnabled),
        intervalMinutes: Number(autoSchedule.intervalMinutes || 1440),
        maxPerRun: Number(autoSchedule.maxPerRun || 20),
        onlyUncontacted: autoSchedule.onlyUncontacted !== false,
        tierFilter: autoSchedule.tierFilter || 'Tất cả',
        industryFilter: autoSchedule.industryFilter || 'Tất cả',
        overrideAppCode: autoSchedule.overrideAppCode || 'AUTO',
        channel: autoSchedule.channel || 'BrevoEmail',
        customNote: autoSchedule.customNote || ''
      });
    }
    setAutoScheduleModalOpen(true);
  }

  async function handleSaveAutoSchedule(e) {
    e?.preventDefault();
    if (autoScheduleSaving) return;
    setAutoScheduleSaving(true);
    try {
      const res = await api.leadFinder.saveAutoSchedule({
        ...autoScheduleDraft,
        intervalMinutes: Number(autoScheduleDraft.intervalMinutes || 60),
        maxPerRun: Math.max(1, Math.min(200, Number(autoScheduleDraft.maxPerRun || 20)))
      });
      if (res?.schedule) setAutoSchedule(res.schedule);
      notify?.(res?.message || 'Đã lưu lịch tự động gửi mail B2B.', 'ok');
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Lưu lịch tự động gửi mail thất bại.', 'err');
    } finally {
      setAutoScheduleSaving(false);
    }
  }

  async function handleRunAutoScheduleNow() {
    if (autoScheduleRunning) return;
    setAutoScheduleRunning(true);
    try {
      const res = await api.leadFinder.runAutoScheduleNow();
      if (res?.schedule) setAutoSchedule(res.schedule);
      notify?.(res?.message || 'Đã chạy thử lịch gửi mail tự động.', 'ok');
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Chạy thử lịch tự động thất bại.', 'err');
    } finally {
      setAutoScheduleRunning(false);
    }
  }

  function openBatchOutreachModal() {
    if (selectedLeadsList.length === 0) return;
    setBatchOverrideApp('AUTO');
    setBatchCustomNote('');
    setBatchReport(null);
    setBatchModalOpen(true);
  }

  async function handleConfirmBatchOutreach(e) {
    e.preventDefault();
    if (selectedLeadsList.length === 0 || batchSending) return;
    setBatchSending(true);
    try {
      const leadIds = selectedLeadsList.map((l) => l.id);
      const perLeadOverrides = {};
      selectedLeadsList.forEach((l) => {
        perLeadOverrides[l.id] = getLeadAppCode(l);
      });
      const res = await api.leadFinder.batchOutreach({
        leadIds,
        overrideAppCode: batchOverrideApp === 'AUTO' ? null : batchOverrideApp,
        leadAppOverrides: batchOverrideApp === 'AUTO' ? perLeadOverrides : null,
        customNote: batchCustomNote.trim() || null,
        channel: 'BrevoEmail'
      });
      setBatchReport(res);
      notify?.(res.message || `Đã gửi email giới thiệu cho ${res.total} khách hàng.`, 'ok');
      setSelectedLeadIds(new Set());
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Gửi email hàng loạt thất bại.', 'err');
    } finally {
      setBatchSending(false);
    }
  }

  async function handleRunScan(overrideForm, silent = false) {
    const form = overrideForm || scanForm;
    setScanBusy(true);
    try {
      const res = await api.leadFinder.scan(form);
      setScanResult(res);
      if (!silent) {
        notify?.(`Quét xong ${res.totalMatched} doanh nghiệp B2B (${res.sourceSummary}).`, 'ok');
      }
    } catch (err) {
      if (!silent) notify?.(err?.message || 'Quét doanh nghiệp B2B thất bại.', 'err');
    } finally {
      setScanBusy(false);
    }
  }

  async function handleSaveProspect(prospect) {
    if (savingProspectKey) return;
    setSavingProspectKey(prospect.prospectKey);
    try {
      const created = await api.leadFinder.createLead({
        companyName: prospect.companyName,
        taxCode: prospect.taxCode,
        industry: prospect.industry,
        province: prospect.province,
        address: prospect.address,
        website: prospect.website,
        publicEmail: prospect.publicEmail,
        publicHotline: prospect.publicHotline,
        companySize: prospect.companySize,
        source: prospect.source,
        aiScore: prospect.aiScore,
        digitalGaps: prospect.digitalGaps,
        recommendedApps: prospect.recommendedApps,
        estimatedDealVnd: prospect.estimatedDealVnd,
        pitchAngle: prospect.pitchAngle,
        stage: 'new',
        notes: prospect.liveVerified ? 'Xác thực trực tiếp từ Cổng MST công khai.' : 'Lưu từ Bộ quét doanh nghiệp B2B.'
      });
      setScanResult((prev) =>
        prev
          ? {
              ...prev,
              prospects: prev.prospects.map((p) =>
                p.prospectKey === prospect.prospectKey ? { ...p, alreadySaved: true, savedLeadId: created.id } : p
              )
            }
          : prev
      );
      notify?.(`Đã lưu "${created.companyName}" vào Phễu B2B (Điểm AI ${created.aiScore}/100).`, 'ok');
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Không thể lưu doanh nghiệp vào Phễu.', 'err');
    } finally {
      setSavingProspectKey('');
    }
  }

  async function handleImportCsv(e) {
    e.preventDefault();
    if (!csvText.trim()) {
      notify?.('Vui lòng dán nội dung CSV hoặc bấm "Dán dữ liệu mẫu".', 'err');
      return;
    }
    setCsvBusy(true);
    try {
      const res = await api.leadFinder.importCsv({ csvText, defaultSource: 'Nhập CSV' });
      setCsvReport(res);
      notify?.(`Nhập thành công ${res.importedCount} doanh nghiệp (bỏ qua ${res.skippedDuplicates} trùng lặp).`, 'ok');
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Nhập CSV thất bại.', 'err');
    } finally {
      setCsvBusy(false);
    }
  }

  async function handleCreateManualLead(e) {
    e.preventDefault();
    if (!leadForm.companyName.trim()) {
      notify?.('Vui lòng nhập Tên doanh nghiệp.', 'err');
      return;
    }
    setLeadFormBusy(true);
    try {
      const created = await api.leadFinder.createLead(leadForm);
      setLeadModalOpen(false);
      setLeadForm(EMPTY_LEAD_FORM);
      notify?.(`Đã thêm "${created.companyName}" — Điểm AI ${created.aiScore}/100 (${created.tier}).`, 'ok');
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Thêm doanh nghiệp thất bại.', 'err');
    } finally {
      setLeadFormBusy(false);
    }
  }

  async function handleMoveStage(lead, targetStage) {
    setMovingLeadId(lead.id);
    try {
      const updated = await api.leadFinder.updateStage(lead.id, { stage: targetStage });
      setLeads((prev) => prev.map((x) => (x.id === lead.id ? updated : x)));
      if (selectedLead?.id === lead.id) {
        setSelectedLead(updated);
      }
      notify?.(`Đã chuyển "${lead.companyName}" sang "${STAGE_MAP[targetStage]?.label || targetStage}".`, 'ok');
      const sumRes = await api.leadFinder.summary();
      setSummary(sumRes);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Cập nhật giai đoạn thất bại.', 'err');
    } finally {
      setMovingLeadId(null);
    }
  }

  async function handleSaveNotes() {
    if (!selectedLead) return;
    setDrawerBusy('notes');
    try {
      const updated = await api.leadFinder.updateStage(selectedLead.id, {
        stage: selectedLead.stage,
        notes: editNotes
      });
      setLeads((prev) => prev.map((x) => (x.id === selectedLead.id ? updated : x)));
      setSelectedLead(updated);
      notify?.('Đã lưu ghi chú chăm sóc doanh nghiệp.', 'ok');
    } catch (err) {
      notify?.(err?.message || 'Lưu ghi chú thất bại.', 'err');
    } finally {
      setDrawerBusy('');
    }
  }

  async function handleSendOutreach(e) {
    e.preventDefault();
    if (!selectedLead) return;
    setDrawerBusy('outreach');
    try {
      const res = await api.leadFinder.outreach(selectedLead.id, drawerOutreach);
      setLeads((prev) => prev.map((x) => (x.id === res.lead.id ? res.lead : x)));
      setSelectedLead(res.lead);
      setLogs((prev) => [res.log, ...prev]);
      notify?.(res.message || 'Đã ghi nhận gửi email tiếp cận.', 'ok');
      const sumRes = await api.leadFinder.summary();
      setSummary(sumRes);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Gửi tiếp cận thất bại.', 'err');
    } finally {
      setDrawerBusy('');
    }
  }

  async function handleEnrollLeadsToDrip(targetLeads) {
    if (!Array.isArray(targetLeads) || targetLeads.length === 0 || dripEnrolling) return;
    setDripEnrolling(true);
    try {
      const seqs = await api.b2bDrip.sequences();
      const list = Array.isArray(seqs) ? seqs : [];
      if (list.length === 0) {
        notify?.('Chưa có kịch bản Chuỗi Email B2B nào. Vui lòng tạo ở mục Chuỗi Email B2B.', 'err');
        return;
      }
      const leadPrimaryApp = getLeadAppCode(targetLeads[0]);
      const matchedSeq =
        list.find((s) => s.isActive && String(s.appCode).toLowerCase() === String(leadPrimaryApp).toLowerCase()) ||
        list.find((s) => String(s.appCode).toLowerCase() === String(leadPrimaryApp).toLowerCase()) ||
        list.find((s) => s.isActive) ||
        list[0];
      const res = await api.b2bDrip.enroll({
        sequenceId: matchedSeq.id,
        leadIds: targetLeads.map((l) => l.id)
      });
      notify?.(res?.message || `Đã đưa ${targetLeads.length} khách vào chuỗi ${matchedSeq.appCode}.`, 'ok');
      setSelectedLeadIds(new Set());
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Không thể đưa khách vào Chuỗi Drip.', 'err');
    } finally {
      setDripEnrolling(false);
    }
  }

  // Trạng thái lần gửi gần nhất của hồ sơ đang mở, lấy từ nhật ký thật (mới nhất trước).
  function lastCrmStatus(targetCrm) {
    return logs.find((x) => x.leadId === selectedLead?.id && x.channel === `Sync${targetCrm}`)?.status;
  }

  async function handleSyncCrm(targetCrm) {
    if (!selectedLead) return;
    setDrawerBusy(`sync-${targetCrm}`);
    try {
      const res = await api.leadFinder.syncCrm(selectedLead.id, { targetCrm });
      setLeads((prev) => prev.map((x) => (x.id === res.lead.id ? res.lead : x)));
      setSelectedLead(res.lead);
      if (res.log) setLogs((prev) => [res.log, ...prev]);
      setCrmOff(res.status === 'Disabled' ? targetCrm : '');
      notify?.(crmSyncToast(res, res.lead.companyName, targetCrm, lang), res.status === 'Synced' ? 'ok' : res.status === 'Failed' ? 'err' : 'info');
      const sumRes = await api.leadFinder.summary();
      setSummary(sumRes);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || `Đồng bộ ${targetCrm} thất bại.`, 'err');
    } finally {
      setDrawerBusy('');
    }
  }

  async function handleDeleteLead(lead) {
    if (!window.confirm(`Xóa doanh nghiệp "${lead.companyName}" khỏi phễu B2B?`)) return;
    try {
      await api.leadFinder.deleteLead(lead.id);
      setLeads((prev) => prev.filter((x) => x.id !== lead.id));
      if (selectedLead?.id === lead.id) setSelectedLead(null);
      notify?.(`Đã xóa "${lead.companyName}".`, 'ok');
      const sumRes = await api.leadFinder.summary();
      setSummary(sumRes);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Xóa doanh nghiệp thất bại.', 'err');
    }
  }

  const activeTemplate = useMemo(() => {
    const list = templatesData?.templates || [];
    return list.find((t) => t.industry === selectedTplIndustry) || list[0] || null;
  }, [templatesData, selectedTplIndustry]);

  const lostLeads = useMemo(() => kanbanLeads.filter((l) => l.stage === 'lost'), [kanbanLeads]);

  return (
    <div className="b2b-wrap">
      <div className="view-header">
        <div>
          <h1 className="view-title">
            <Icon name="target" size={20} />
            <span>Săn khách hàng B2B · Bán phần mềm VinaCore (40 Apps)</span>
          </h1>
          <p className="view-subtitle">
            Quét doanh nghiệp đa ngành từ danh bạ công khai &amp; Cổng MST, tự động chấm điểm AI, gợi ý gói phần mềm VinaCore phù hợp và tiếp cận chuẩn NĐ 13/2023.
          </p>
        </div>
        <div className="row">
          <button type="button" className="btn ghost sm" onClick={() => { setCsvReport(null); setCsvModalOpen(true); }}>
            <Icon name="download" size={14} />
            <span>Nhập CSV hàng loạt</span>
          </button>
          <button type="button" className="btn sm" onClick={() => setLeadModalOpen(true)}>
            <Icon name="plus" size={14} />
            <span>Thêm DN B2B</span>
          </button>
        </div>
      </div>

      {/* 4 Crisp Tabs */}
      <div className="b2b-tabs-bar" role="tablist" aria-label="Chức năng Săn khách B2B">
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'scanner'}
          className={`b2b-tab-btn${activeTab === 'scanner' ? ' active' : ''}`}
          onClick={() => switchTab('scanner')}
        >
          <Icon name="search" size={15} />
          <span>Quét tìm Doanh nghiệp B2B</span>
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'leads'}
          className={`b2b-tab-btn${activeTab === 'leads' ? ' active' : ''}`}
          onClick={() => switchTab('leads')}
        >
          <Icon name="users" size={15} />
          <span>Danh sách Khách hàng Tiềm năng</span>
          <span className="b2b-tab-count">{summary?.totalLeads ?? leads.length}</span>
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'kanban'}
          className={`b2b-tab-btn${activeTab === 'kanban' ? ' active' : ''}`}
          onClick={() => switchTab('kanban')}
        >
          <Icon name="layers" size={15} />
          <span>Phễu Bán phần mềm (Kanban)</span>
        </button>
        <button
          type="button"
          role="tab"
          aria-selected={activeTab === 'campaigns'}
          className={`b2b-tab-btn${activeTab === 'campaigns' ? ' active' : ''}`}
          onClick={() => switchTab('campaigns')}
        >
          <Icon name="mail" size={15} />
          <span>Chiến dịch &amp; Nhật ký Tiếp cận</span>
          <span className="b2b-tab-count">{summary?.totalOutreachCount ?? logs.length}</span>
        </button>
      </div>

      {/* ── TAB 1: QUÉT TÌM DOANH NGHIỆP B2B ───────────────────────────────── */}
      {activeTab === 'scanner' && (
        <>
          <div className="card">
            <div className="card-header">
              <h2 className="card-title">
                <Icon name="zap" size={16} />
                <span>Bộ lọc Quét doanh nghiệp &amp; Tra cứu MST trực tiếp</span>
              </h2>
              <span className="badge primary">
                <Icon name="shieldCheck" size={12} />
                <span>Chỉ dữ liệu công khai DN · Chuẩn NĐ 13/2023</span>
              </span>
            </div>

            <form
              onSubmit={(e) => {
                e.preventDefault();
                handleRunScan();
              }}
            >
              <div className="b2b-scan-grid">
                <div>
                  <label htmlFor="b2b-scan-industry">Ngành nghề mục tiêu</label>
                  <select
                    id="b2b-scan-industry"
                    value={scanForm.industry}
                    onChange={(e) => setScanForm((p) => ({ ...p, industry: e.target.value }))}
                  >
                    <option value="Tất cả">Tất cả 6 ngành B2B</option>
                    {INDUSTRIES.map((ind) => (
                      <option key={ind} value={ind}>{ind}</option>
                    ))}
                  </select>
                </div>

                <div>
                  <label htmlFor="b2b-scan-province">Tỉnh / Thành phố</label>
                  <select
                    id="b2b-scan-province"
                    value={scanForm.province}
                    onChange={(e) => setScanForm((p) => ({ ...p, province: e.target.value }))}
                  >
                    <option value="Tất cả">Toàn quốc (8 trọng điểm)</option>
                    {PROVINCES.map((prov) => (
                      <option key={prov} value={prov}>{prov}</option>
                    ))}
                  </select>
                </div>

                <div>
                  <label htmlFor="b2b-scan-app">Gói VinaCore muốn bán</label>
                  <select
                    id="b2b-scan-app"
                    value={scanForm.targetVinaCoreApp}
                    onChange={(e) => setScanForm((p) => ({ ...p, targetVinaCoreApp: e.target.value }))}
                  >
                    <option value="Tất cả">Tất cả 40 app VinaCore</option>
                    {VINACORE_APPS.map((app) => (
                      <option key={app} value={app}>{app}</option>
                    ))}
                  </select>
                </div>

                <div>
                  <label htmlFor="b2b-scan-source">Nguồn dữ liệu công khai</label>
                  <select
                    id="b2b-scan-source"
                    value={scanForm.source}
                    onChange={(e) => setScanForm((p) => ({ ...p, source: e.target.value }))}
                  >
                    <option value="Tất cả">Tất cả nguồn</option>
                    <option value="Cổng MST Công khai">Cổng MST Công khai</option>
                    <option value="GoogleMaps">Google Maps Places</option>
                    <option value="Danh bạ DN B2B">Danh bạ DN B2B</option>
                  </select>
                </div>

                <div>
                  <label htmlFor="b2b-scan-tax">Tra cứu MST trực tiếp (10–13 số)</label>
                  <input
                    id="b2b-scan-tax"
                    type="text"
                    placeholder="VD: 0108451209"
                    value={scanForm.taxCode}
                    onChange={(e) => setScanForm((p) => ({ ...p, taxCode: e.target.value }))}
                  />
                </div>

                <div>
                  <label htmlFor="b2b-scan-query">Từ khóa doanh nghiệp</label>
                  <input
                    id="b2b-scan-query"
                    type="text"
                    placeholder="VD: ô tô, bao bì, logistics..."
                    value={scanForm.query}
                    onChange={(e) => setScanForm((p) => ({ ...p, query: e.target.value }))}
                  />
                </div>
              </div>

              <div className="row" style={{ marginTop: 12, justifyContent: 'space-between' }}>
                <div className="muted">
                  {scanResult
                    ? `Nguồn: ${scanResult.sourceSummary} · Tìm thấy ${scanResult.totalMatched} doanh nghiệp phù hợp`
                    : 'Chọn ngành, tỉnh hoặc nhập MST doanh nghiệp rồi bấm Quét ngay.'}
                </div>
                <div className="row">
                  <button
                    type="button"
                    className="btn ghost sm"
                    onClick={() => { setCsvReport(null); setCsvModalOpen(true); }}
                  >
                    <Icon name="download" size={14} />
                    <span>Nhập CSV hàng loạt</span>
                  </button>
                  <button type="submit" className="btn" disabled={scanBusy} data-testid="b2b-scan-submit">
                    <Icon name="search" size={15} />
                    <span>{scanBusy ? 'Đang quét doanh nghiệp...' : 'Quét ngay'}</span>
                  </button>
                </div>
              </div>

              {scanResult?.liveLookupStatus && (
                <div className="b2b-nd13-box" style={{ marginTop: 10 }}>
                  <strong>Kết quả tra cứu MST trực tiếp:</strong> {scanResult.liveLookupStatus}
                </div>
              )}
            </form>
          </div>

          {scanBusy && !scanResult ? (
            <div className="card muted">Đang quét danh bạ doanh nghiệp và chấm điểm cơ hội AI...</div>
          ) : (
            <div className="b2b-prospect-grid">
              {(scanResult?.prospects || []).map((p) => {
                const tMeta = TIER_META[p.tier] || TIER_META.Warm;
                const assignedCode = getProspectAppCode(p);
                const assignedSpec = resolveAppSpec(assignedCode, p.primaryAppLiveUrl, p.primaryAppDisplayName);
                return (
                  <article key={p.prospectKey} className="b2b-prospect-card" data-testid="b2b-prospect-card">
                    <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', gap: 10 }}>
                      <div style={{ minWidth: 0, flex: 1 }}>
                        <div className="row" style={{ gap: 6, marginBottom: 4 }}>
                          <span className={`badge ${tMeta.cls}`}>{tMeta.label}</span>
                          <span className="pill">{p.industry}</span>
                          {p.liveVerified && <span className="badge success">Xác thực MST Live</span>}
                        </div>
                        <h3 style={{ margin: 0, fontSize: 14.5, fontWeight: 800, lineHeight: 1.35, wordBreak: 'break-word' }}>
                          {p.companyName}
                        </h3>
                        <div className="muted" style={{ marginTop: 3 }}>
                          MST: <strong className="mono">{p.taxCode || 'Đang cập nhật'}</strong> · {p.province} · {p.companySize}
                        </div>
                      </div>
                      <div className={`b2b-score-ring ${tMeta.ring}`} title={(p.scoreBreakdown || []).join('\n')}>
                        <span className="b2b-score-num">{p.aiScore}</span>
                        <span className="b2b-score-lbl">Điểm AI</span>
                      </div>
                    </div>

                    <div>
                      <div className="muted" style={{ fontSize: 11.2, fontWeight: 700, marginBottom: 4 }}>
                        Đang thiếu hệ thống nào:
                      </div>
                      <div className="b2b-gap-list">
                        {(p.digitalGaps || []).map((gap, idx) => (
                          <span key={idx} className="b2b-gap-chip">{gap}</span>
                        ))}
                      </div>
                    </div>

                    <div className="b2b-single-app-box">
                      <div className="muted" style={{ fontSize: 11.2, fontWeight: 700 }}>
                        Chỉ định 1 app giới thiệu (kèm link demo):
                      </div>
                      <div className="b2b-single-app-row">
                        <select
                          aria-label={`Chọn app giới thiệu cho ${p.companyName}`}
                          className="b2b-inline-app-select"
                          value={assignedSpec.appCode}
                          onChange={(e) => setProspectAppOverrides((prev) => ({ ...prev, [p.prospectKey]: e.target.value }))}
                        >
                          {catalogOptions.map((opt) => (
                            <option key={opt.appCode} value={opt.appCode}>{opt.appCode}</option>
                          ))}
                        </select>
                        <a
                          href={assignedSpec.liveUrl}
                          target="_blank"
                          rel="noopener noreferrer"
                          className="b2b-live-link-pill"
                          title={assignedSpec.liveUrl}
                        >
                          <Icon name="externalLink" size={11} />
                          <span>{shortHostLabel(assignedSpec.liveUrl)}</span>
                        </a>
                      </div>
                    </div>

                    <div className="b2b-pitch-box">
                      <strong>Điểm nhấn {assignedSpec.appCode}:</strong> {assignedSpec.oneLineValue || p.pitchAngle}
                    </div>

                    <div className="row" style={{ justifyContent: 'space-between', marginTop: 'auto', paddingTop: 6, borderTop: '1px solid #f1f5f9', gap: 8 }}>
                      <div>
                        <div className="muted" style={{ fontSize: 11 }}>Giá trị cơ hội ước tính</div>
                        <strong className="tnum" style={{ fontSize: 15, color: 'var(--brand)' }}>{fmtMoney(p.estimatedDealVnd)}</strong>
                      </div>
                      <div className="row" style={{ gap: 6 }}>
                        <button
                          type="button"
                          className="btn ghost sm"
                          disabled={emailingProspectKey === p.prospectKey}
                          onClick={() => handleEmailProspect(p)}
                          data-testid="b2b-prospect-email-btn"
                          title={`Gửi email giới thiệu ${assignedSpec.appCode} tới ${p.companyName}`}
                        >
                          <span>{emailingProspectKey === p.prospectKey ? 'Đang mở...' : '✉ Gửi mail'}</span>
                        </button>
                        {p.alreadySaved ? (
                          <span className="badge success">
                            <Icon name="checkCircle" size={13} />
                            <span>Đã lưu</span>
                          </span>
                        ) : (
                          <button
                            type="button"
                            className="btn sm"
                            disabled={savingProspectKey === p.prospectKey}
                            onClick={() => handleSaveProspect(p)}
                            data-testid="b2b-save-prospect-btn"
                          >
                            <Icon name="plus" size={14} />
                            <span>{savingProspectKey === p.prospectKey ? 'Đang lưu...' : '+ Lưu'}</span>
                          </button>
                        )}
                      </div>
                    </div>
                  </article>
                );
              })}

              {scanResult && scanResult.prospects.length === 0 && (
                <div className="card muted" style={{ gridColumn: '1 / -1' }}>
                  Không tìm thấy doanh nghiệp khớp bộ lọc hiện tại. Hãy nới lỏng Ngành / Tỉnh hoặc nhập trực tiếp Mã số thuế 10 chữ số để tra cứu.
                </div>
              )}
            </div>
          )}
        </>
      )}

      {/* ── TAB 2: DANH SÁCH KHÁCH HÀNG TIỀM NĂNG ──────────────────────────── */}
      {activeTab === 'leads' && (
        <>
          <DuplicateScannerBanner
            clusters={dupData?.clusters || []}
            duplicateLeadCount={dupData?.duplicateLeadCount || 0}
            threshold={dupThreshold}
            loading={dupLoading}
            onThresholdChange={(th) => {
              setDupThreshold(th);
              scanDuplicates(th);
            }}
            onRescan={(th) => scanDuplicates(th)}
            onOpenMerge={(_, idx = 0) => {
              setMergeClusterIdx(idx);
              setMergeModalOpen(true);
            }}
          />

          <div className="kpi-grid">
            <KpiCard
              label="Tổng doanh nghiệp B2B"
              value={`${summary?.totalLeads ?? leads.length} DN`}
              sub={`Nóng: ${summary?.hotCount ?? 0} · Ấm: ${summary?.warmCount ?? 0} · Lạnh: ${summary?.coldCount ?? 0}`}
              iconName="users"
              tone="brand"
            />
            <KpiCard
              label="Giá trị Phễu phần mềm"
              value={fmtMillions(summary?.totalPipelineVnd)}
              sub={`Đã chốt HĐ: ${fmtMillions(summary?.wonRevenueVnd)}`}
              delta={summary?.wonRevenueVnd > 0 ? 'Đang tăng trưởng' : undefined}
              iconName="wallet"
              tone="ok"
            />
            <KpiCard
              label="Điểm AI trung bình"
              value={`${summary?.avgAiScore ?? 0} / 100`}
              sub="Chấm điểm tự động theo quy mô & độ khớp"
              iconName="trendingUp"
              tone="info"
            />
            <KpiCard
              label="Tiếp cận & Đồng bộ CRM"
              value={`${summary?.totalOutreachCount ?? logs.length} lượt`}
              sub={`Đã đồng bộ MiniCSKH/DMS: ${summary?.syncedCount ?? 0} DN`}
              iconName="send"
              tone="warn"
            />
          </div>

          <div className="card">
            <div className="b2b-outreach-toolbar" data-testid="b2b-leads-outreach-toolbar">
              <div className="b2b-outreach-toolbar-info">
                <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
                  <strong style={{ fontSize: 13.2 }}>Tự động hóa Gửi Email Chào bán B2B</strong>
                  <span className={`badge ${autoSchedule?.isEnabled ? 'success' : 'secondary'}`} data-testid="b2b-auto-schedule-status-badge">
                    {autoSchedule?.isEnabled
                      ? `Tự động: BẬT · ${autoSchedule.scheduleCron} (tối đa ${autoSchedule.maxPerRun}/lần)`
                      : 'Tự động: TẮT'}
                  </span>
                </div>
                <div className="muted" style={{ fontSize: 11.8, marginTop: 3 }}>
                  {autoSchedule?.lastRunAt
                    ? `Lần chạy gần nhất (${fmtDate(autoSchedule.lastRunAt)} · ${autoSchedule.lastStatus}): ${autoSchedule.lastSummary}`
                    : (autoSchedule?.lastSummary || 'Chưa chạy tự động. Dùng "Gửi tất cả" hoặc thiết lập lịch chạy định kỳ.')}
                </div>
              </div>
              <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
                <button
                  type="button"
                  className="btn sm"
                  onClick={openSendAllModal}
                  disabled={filteredLeads.length === 0}
                  data-testid="b2b-send-all-btn"
                >
                  <Icon name="send" size={14} />
                  <span>✉ Gửi tất cả ({filteredLeads.length} khách)</span>
                </button>
                <button
                  type="button"
                  className="btn ghost sm"
                  onClick={openAutoScheduleModal}
                  data-testid="b2b-auto-schedule-btn"
                >
                  <Icon name="clock" size={14} />
                  <span>⏰ Lập lịch tự gửi mail</span>
                </button>
                {onOpenAiFreeRouter && (
                  <button
                    type="button"
                    className="btn gray sm"
                    onClick={onOpenAiFreeRouter}
                    data-testid="b2b-open-ai-free-router-btn"
                    title="Mở cấu hình Multi-Provider Free AI Token Router (/free-apis)"
                  >
                    <Icon name="zap" size={14} />
                    <span>⚡ Token AI Free ({aiRouterStatus?.activeProvider || 'auto'})</span>
                  </button>
                )}
              </div>
            </div>

            <div style={{ marginBottom: 10 }}>
              <VinaSavedViewsBar
                appCode="PersonalOpsHub"
                screenKey="b2b-leads"
                defaultViews={[
                  { id: 'lf-hot', name: 'Lead Nóng (Hot)', filters: { tier: 'Hot' }, isPinned: true },
                  { id: 'lf-new', name: 'Mới quét chưa liên hệ', filters: { stage: 'new' }, isPinned: true },
                  { id: 'lf-quoted', name: 'Đang chờ báo giá', filters: { stage: 'quoted' }, isPinned: false }
                ]}
                currentFilters={{
                  tier: filterTier === 'Tất cả' ? '' : filterTier,
                  industry: filterIndustry === 'Tất cả' ? '' : filterIndustry,
                  stage: filterStage === 'Tất cả' ? '' : filterStage,
                  app: filterApp === 'Tất cả' ? '' : filterApp
                }}
                onApplyView={(f) => {
                  setFilterTier(f?.tier || 'Tất cả');
                  setFilterIndustry(f?.industry || 'Tất cả');
                  setFilterStage(f?.stage || 'Tất cả');
                  setFilterApp(f?.app || 'Tất cả');
                }}
                onResetFilters={() => {
                  setFilterQ('');
                  setFilterTier('Tất cả');
                  setFilterIndustry('Tất cả');
                  setFilterStage('Tất cả');
                  setFilterApp('Tất cả');
                }}
              />
            </div>

            <div className="filter-bar">
              <div className="f-item" style={{ flex: 2 }}>
                <label htmlFor="b2b-filter-q">Tìm tên công ty, MST, email, app</label>
                <input
                  id="b2b-filter-q"
                  type="text"
                  placeholder="Gõ tên doanh nghiệp, MST hoặc QinvoiceLite..."
                  value={filterQ}
                  onChange={(e) => setFilterQ(e.target.value)}
                />
              </div>
              <div className="f-item">
                <label htmlFor="b2b-filter-tier">Hạng tiềm năng</label>
                <select id="b2b-filter-tier" value={filterTier} onChange={(e) => setFilterTier(e.target.value)}>
                  <option value="Tất cả">Tất cả hạng</option>
                  <option value="Hot">Nóng (Hot ≥ 78)</option>
                  <option value="Warm">Ấm (Warm 55–77)</option>
                  <option value="Cold">Lạnh (Cold &lt; 55)</option>
                </select>
              </div>
              <div className="f-item">
                <label htmlFor="b2b-filter-ind">Ngành nghề</label>
                <select id="b2b-filter-ind" value={filterIndustry} onChange={(e) => setFilterIndustry(e.target.value)}>
                  <option value="Tất cả">Tất cả ngành</option>
                  {INDUSTRIES.map((ind) => (
                    <option key={ind} value={ind}>{ind}</option>
                  ))}
                </select>
              </div>
              <div className="f-item">
                <label htmlFor="b2b-filter-stage">Giai đoạn phễu</label>
                <select id="b2b-filter-stage" value={filterStage} onChange={(e) => setFilterStage(e.target.value)}>
                  <option value="Tất cả">Tất cả giai đoạn</option>
                  {ALL_STAGES.map((st) => (
                    <option key={st.id} value={st.id}>{st.label}</option>
                  ))}
                </select>
              </div>
              <div className="f-item">
                <label htmlFor="b2b-filter-app">Gói VinaCore</label>
                <select id="b2b-filter-app" value={filterApp} onChange={(e) => setFilterApp(e.target.value)}>
                  <option value="Tất cả">Tất cả app</option>
                  {VINACORE_APPS.map((app) => (
                    <option key={app} value={app}>{app}</option>
                  ))}
                </select>
              </div>
            </div>

            {loading ? (
              <div className="muted">Đang tải danh sách khách hàng B2B...</div>
            ) : (
              <>
                <div className="table-wrap">
                  <table>
                    <thead>
                      <tr>
                        <th className="b2b-check-col">
                          <input
                            type="checkbox"
                            className="b2b-checkbox"
                            aria-label="Chọn tất cả khách hàng trên trang"
                            checked={allPagedSelected}
                            onChange={toggleSelectPagedLeads}
                            data-testid="b2b-select-all-checkbox"
                          />
                        </th>
                        <th>Doanh nghiệp · Website · Mạng lưới</th>
                        <th>Ngành &amp; Tỉnh</th>
                        <th className="center">Điểm AI &amp; Tiêu chí</th>
                        <th>App chỉ định &amp; Link demo</th>
                        <th>Giai đoạn</th>
                        <th className="right">Thao tác</th>
                      </tr>
                    </thead>
                    <tbody>
                      {pagedLeads.map((l) => {
                        const tMeta = TIER_META[l.tier] || TIER_META.Warm;
                        const stMeta = STAGE_MAP[l.stage] || STAGE_MAP.new;
                        const assignedCode = getLeadAppCode(l);
                        const assignedSpec = resolveAppSpec(assignedCode, l.primaryAppLiveUrl, l.primaryAppDisplayName);
                        const isChecked = selectedLeadIds.has(l.id);
                        return (
                          <tr
                            key={l.id}
                            className={`row-clickable${isChecked ? ' b2b-row-selected' : ''}`}
                            onClick={() => openLeadDrawer(l)}
                            data-testid="b2b-lead-row"
                          >
                            <td className="b2b-check-col" onClick={(e) => e.stopPropagation()}>
                              <input
                                type="checkbox"
                                className="b2b-checkbox"
                                aria-label={`Chọn ${l.companyName}`}
                                checked={isChecked}
                                onChange={() => toggleSelectLead(l.id)}
                                data-testid="b2b-row-checkbox"
                              />
                            </td>
                            <td>
                              <div style={{ display: 'flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
                                <span style={{ fontWeight: 700 }}>{l.companyName}</span>
                                {l.networkCode && (
                                  <span
                                    className="badge info"
                                    style={{ fontSize: 10.5, padding: '1px 6px' }}
                                    title={l.networkName || 'Mạng lưới VinaCore'}
                                    data-testid="b2b-lead-network-badge"
                                  >
                                    {l.networkCode}
                                  </span>
                                )}
                              </div>
                              <div className="muted" style={{ fontSize: 11.5 }}>
                                <span className="mono">{l.taxCode || 'Chưa có MST'}</span> · {l.companySize}
                                {l.syncedToCrm && (
                                  <span className="badge primary" style={{ marginLeft: 6, fontSize: 10.5, padding: '1px 6px' }}>
                                    CRM: {l.syncedCrmTarget || 'Synced'}
                                  </span>
                                )}
                              </div>
                              {l.website ? (
                                <div style={{ fontSize: 11.2, marginTop: 2 }} onClick={(e) => e.stopPropagation()}>
                                  <span className="muted">Web: </span>
                                  <a
                                    href={l.website}
                                    target="_blank"
                                    rel="noopener noreferrer"
                                    style={{ color: '#0369a1', fontWeight: 600, textDecoration: 'underline', wordBreak: 'break-all' }}
                                    data-testid="b2b-lead-website-link"
                                  >
                                    {shortHostLabel(l.website)}
                                  </a>
                                </div>
                              ) : null}
                            </td>
                            <td>
                              <div style={{ fontWeight: 600 }}>{l.industry}</div>
                              <div className="muted" style={{ fontSize: 11.5 }}>{l.province}</div>
                            </td>
                            <td className="center" title={(l.scoreBreakdown || []).join('\n')}>
                              <span className={`badge ${tMeta.cls} tnum`}>
                                {l.aiScore}đ · {l.tier === 'Hot' ? 'Nóng' : l.tier === 'Warm' ? 'Ấm' : 'Lạnh'}
                              </span>
                              {(l.scoreBreakdown || []).length > 0 && (
                                <div
                                  className="muted"
                                  style={{ fontSize: 10.5, marginTop: 3, maxWidth: 160, marginInline: 'auto', overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}
                                >
                                  {l.scoreBreakdown[0]}
                                </div>
                              )}
                            </td>
                            <td onClick={(e) => e.stopPropagation()}>
                              <div className="b2b-single-app-stack">
                                <div className="b2b-single-app-row">
                                  <select
                                    aria-label={`App chỉ định cho ${l.companyName}`}
                                    className="b2b-inline-app-select"
                                    value={assignedSpec.appCode}
                                    onChange={(e) => setLeadAppOverrides((prev) => ({ ...prev, [l.id]: e.target.value }))}
                                    data-testid="b2b-inline-app-select"
                                  >
                                    {catalogOptions.map((opt) => (
                                      <option key={opt.appCode} value={opt.appCode}>{opt.appCode}</option>
                                    ))}
                                  </select>
                                  <strong className="tnum" style={{ color: 'var(--brand)', fontSize: 11.8, whiteSpace: 'nowrap' }}>{fmtMillions(l.estimatedDealVnd)}</strong>
                                </div>
                                <a
                                  href={assignedSpec.liveUrl}
                                  target="_blank"
                                  rel="noopener noreferrer"
                                  className="b2b-live-link-pill"
                                  title={assignedSpec.liveUrl}
                                  data-testid="b2b-live-link-pill"
                                >
                                  <Icon name="externalLink" size={11} />
                                  <span>{shortHostLabel(assignedSpec.liveUrl)}</span>
                                </a>
                              </div>
                            </td>
                            <td>
                              <span className={`badge ${stMeta.tone}`}>{stMeta.label}</span>
                            </td>
                            <td className="right" onClick={(e) => e.stopPropagation()}>
                              <div className="row" style={{ justifyContent: 'flex-end', gap: 4, flexWrap: 'wrap' }}>
                                <button
                                  type="button"
                                  className="btn xs"
                                  onClick={() => openTargetedPitchModal(l, assignedSpec.appCode)}
                                  data-testid="b2b-row-email-btn"
                                  title={`Gửi email giới thiệu riêng ${assignedSpec.appCode}`}
                                  style={{ whiteSpace: 'nowrap' }}
                                >
                                  <span>✉ Gửi mail</span>
                                </button>
                                <button
                                  type="button"
                                  className="btn ghost xs"
                                  disabled={dripEnrolling}
                                  onClick={() => handleEnrollLeadsToDrip([l])}
                                  data-testid="b2b-row-drip-btn"
                                  title={`Đưa ${l.companyName} vào Chuỗi Email Drip (${assignedSpec.appCode})`}
                                  style={{ whiteSpace: 'nowrap' }}
                                >
                                  <span>+ Drip</span>
                                </button>
                                <EnrichCompanyButton
                                  leadId={l.id}
                                  busy={enrichingLeadId === l.id}
                                  label="Enrich"
                                  onEnrich={handleEnrichLead}
                                />
                                <button
                                  type="button"
                                  className="btn ghost xs"
                                  onClick={() => openLeadDrawer(l)}
                                  data-testid="b2b-open-drawer-btn"
                                  style={{ whiteSpace: 'nowrap' }}
                                >
                                  <Icon name="eye" size={13} />
                                  <span>Chi tiết</span>
                                </button>
                                <button
                                  type="button"
                                  className="btn danger-ghost xs"
                                  onClick={() => handleDeleteLead(l)}
                                  title="Xóa doanh nghiệp"
                                >
                                  <Icon name="trash" size={13} />
                                </button>
                              </div>
                            </td>
                          </tr>
                        );
                      })}
                      {pagedLeads.length === 0 && (
                        <tr>
                          <td colSpan={7} className="center muted" style={{ padding: 20 }}>
                            Không có doanh nghiệp nào khớp bộ lọc.
                          </td>
                        </tr>
                      )}
                    </tbody>
                  </table>
                </div>

                <PaginationBar
                  page={page}
                  pageSize={pageSize}
                  totalItems={filteredLeads.length}
                  onPageChange={setPage}
                  onPageSizeChange={(sz) => { setPageSize(sz); setPage(1); }}
                  itemLabel="doanh nghiệp"
                />

                <VinaFloatingBulkBar
                  selectedCount={selectedLeadIds.size}
                  totalCount={filteredLeads.length}
                  unitLabel="khách hàng"
                  onSelectAll={() => setSelectedLeadIds(new Set(filteredLeads.map((x) => x.id)))}
                  onClearSelection={() => setSelectedLeadIds(new Set())}
                  actions={[
                    {
                      key: 'batch-email',
                      label: `✉ Gửi mail giới thiệu (${selectedLeadIds.size} khách)`,
                      variant: 'primary',
                      onClick: openBatchOutreachModal
                    },
                    {
                      key: 'batch-drip',
                      label: `Đưa vào Chuỗi Drip (${selectedLeadIds.size})`,
                      variant: 'secondary',
                      loading: dripEnrolling,
                      onClick: () => handleEnrollLeadsToDrip(leads.filter((x) => selectedLeadIds.has(x.id)))
                    }
                  ]}
                />
              </>
            )}
          </div>
        </>
      )}

      {/* ── TAB 3: PHỄU BÁN PHẦN MỀM (KANBAN 5 CỘT) ────────────────────────── */}
      {activeTab === 'kanban' && (
        <>
          <div className="card" style={{ padding: '12px 14px' }}>
            <div className="row" style={{ justifyContent: 'space-between' }}>
              <div className="row">
                <strong style={{ fontSize: 13.5 }}>Phễu 5 chặng bán phần mềm VinaCore</strong>
                <span className="badge primary tnum">
                  Tổng đang chạy: {fmtMillions(kanbanLeads.filter((l) => l.stage !== 'lost').reduce((a, b) => a + Number(b.estimatedDealVnd || 0), 0))}
                </span>
              </div>
              <div className="row">
                <select
                  aria-label="Lọc ngành trên Kanban"
                  style={{ width: 'auto', minWidth: 185 }}
                  value={kanbanIndustry}
                  onChange={(e) => setKanbanIndustry(e.target.value)}
                >
                  <option value="Tất cả">Tất cả 6 ngành nghề</option>
                  {INDUSTRIES.map((ind) => (
                    <option key={ind} value={ind}>{ind}</option>
                  ))}
                </select>
              </div>
            </div>
          </div>

          <div className="b2b-kanban-board" data-testid="b2b-kanban-board">
            {KANBAN_STAGES.map((col, colIdx) => {
              const colLeads = kanbanLeads.filter((l) => l.stage === col.id);
              const colRevenue = colLeads.reduce((sum, x) => sum + Number(x.estimatedDealVnd || 0), 0);
              const prevStage = colIdx > 0 ? KANBAN_STAGES[colIdx - 1] : null;
              return (
                <section key={col.id} className="b2b-kanban-col" data-testid={`b2b-kanban-col-${col.id}`}>
                  <div className="b2b-kanban-col-head">
                    <div className="row" style={{ justifyContent: 'space-between' }}>
                      <span className={`badge ${col.tone}`}>{col.label}</span>
                      <strong className="tnum" style={{ fontSize: 12 }}>{colLeads.length} DN</strong>
                    </div>
                    <div className="tnum" style={{ fontSize: 12.5, fontWeight: 800, color: 'var(--brand)' }}>
                      {fmtMillions(colRevenue)}
                    </div>
                  </div>

                  {colLeads.map((l) => {
                    const tMeta = TIER_META[l.tier] || TIER_META.Warm;
                    return (
                      <div key={l.id} className="b2b-kanban-card" data-testid="b2b-kanban-card">
                        <div className="row" style={{ justifyContent: 'space-between', gap: 4 }}>
                          <span className={`badge ${tMeta.cls}`} style={{ fontSize: 10.5, padding: '1px 6px' }}>
                            {l.aiScore}đ
                          </span>
                          <span className="muted" style={{ fontSize: 11 }}>{l.province}</span>
                        </div>
                        <div className="b2b-kanban-title" onClick={() => openLeadDrawer(l)}>
                          {l.companyName}
                        </div>
                        <div className="muted" style={{ fontSize: 11 }}>{l.industry}</div>
                        <div className="b2b-gap-list">
                          {(l.recommendedApps || []).slice(0, 2).map((app) => (
                            <span key={app} className="b2b-app-chip" style={{ fontSize: 10.2, padding: '1px 6px' }}>
                              {app}
                            </span>
                          ))}
                        </div>
                        <div className="tnum" style={{ fontSize: 12.5, fontWeight: 700, color: 'var(--brand)' }}>
                          {fmtMoney(l.estimatedDealVnd)}
                        </div>
                        <div className="row" style={{ justifyContent: 'space-between', gap: 4, paddingTop: 4, borderTop: '1px solid #f1f5f9' }}>
                          {prevStage ? (
                            <button
                              type="button"
                              className="btn gray xs"
                              disabled={movingLeadId === l.id}
                              onClick={() => handleMoveStage(l, prevStage.id)}
                              title={`Lùi về ${prevStage.label}`}
                            >
                              ‹
                            </button>
                          ) : (
                            <button
                              type="button"
                              className="btn ghost xs"
                              onClick={() => openLeadDrawer(l)}
                            >
                              Xem
                            </button>
                          )}
                          {col.next ? (
                            <button
                              type="button"
                              className="btn xs"
                              disabled={movingLeadId === l.id}
                              onClick={() => handleMoveStage(l, col.next)}
                              data-testid="b2b-kanban-advance-btn"
                            >
                              <span>{col.nextLabel} ›</span>
                            </button>
                          ) : (
                            <span className="badge success" style={{ fontSize: 10.5 }}>Hoàn tất</span>
                          )}
                        </div>
                      </div>
                    );
                  })}

                  {colLeads.length === 0 && (
                    <div className="muted center" style={{ padding: '16px 6px', fontSize: 11.8 }}>
                      Chưa có DN ở chặng này
                    </div>
                  )}
                </section>
              );
            })}
          </div>

          {lostLeads.length > 0 && (
            <div className="card" style={{ marginTop: 14 }}>
              <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
                <strong style={{ fontSize: 13 }}>Đang tạm dừng ({lostLeads.length} DN)</strong>
                <span className="muted">Bấm "Mở lại" để đưa về cột Mới quét</span>
              </div>
              <div className="row">
                {lostLeads.map((l) => (
                  <div key={l.id} className="pill" style={{ gap: 8, padding: '5px 10px' }}>
                    <span>{l.companyName} ({fmtMillions(l.estimatedDealVnd)})</span>
                    <button
                      type="button"
                      className="btn ghost xs"
                      disabled={movingLeadId === l.id}
                      onClick={() => handleMoveStage(l, 'new')}
                    >
                      Mở lại
                    </button>
                  </div>
                ))}
              </div>
            </div>
          )}
        </>
      )}

      {/* ── TAB 4: CHIẾN DỊCH & NHẬT KÝ TIẾP CẬN ───────────────────────────── */}
      {activeTab === 'campaigns' && (
        <>
          <div className="dash-grid-2">
            <div className="card">
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="mail" size={16} />
                  <span>Mẫu Email Chào bán 40 App VinaCore theo Ngành</span>
                </h2>
                <span className={`badge ${templatesData?.brevoConfigured ? 'success' : 'info'}`}>
                  {templatesData?.brevoConfigured ? 'Brevo API Sẵn sàng' : 'Chưa cấu hình Brevo: email sẽ không được gửi'}
                </span>
              </div>
              <CrmSyncConfig config={templatesData?.crmSync} lang={lang} />

              <div className="pill-tabs">
                {INDUSTRIES.map((ind) => (
                  <button
                    key={ind}
                    type="button"
                    className={`pill-tab${selectedTplIndustry === ind ? ' active' : ''}`}
                    onClick={() => setSelectedTplIndustry(ind)}
                  >
                    {ind}
                  </button>
                ))}
              </div>

              {activeTemplate && (
                <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
                  <div>
                    <div className="muted" style={{ fontSize: 11.5, fontWeight: 700 }}>Gói VinaCore nổi bật cho ngành {activeTemplate.industry}:</div>
                    <div className="b2b-gap-list" style={{ marginTop: 4 }}>
                      {(activeTemplate.recommendedApps || []).map((app) => (
                        <span key={app} className="b2b-app-chip">{app}</span>
                      ))}
                    </div>
                  </div>
                  <div>
                    <div className="muted" style={{ fontSize: 11.5, fontWeight: 700 }}>Tiêu đề gợi ý:</div>
                    <div style={{ fontWeight: 700, padding: '6px 10px', background: '#f8fafc', borderRadius: 7, border: '1px solid var(--border)', marginTop: 3 }}>
                      {activeTemplate.subject}
                    </div>
                  </div>
                  <div>
                    <div className="muted" style={{ fontSize: 11.5, fontWeight: 700 }}>Nội dung chuẩn (có sẵn chân trang hủy đăng ký NĐ 13/2023):</div>
                    <pre
                      style={{
                        whiteSpace: 'pre-wrap',
                        wordBreak: 'break-word',
                        fontFamily: 'inherit',
                        fontSize: 12.2,
                        lineHeight: 1.55,
                        background: '#ffffff',
                        border: '1px solid var(--border)',
                        borderRadius: 8,
                        padding: 12,
                        margin: '4px 0 0',
                        maxHeight: 280,
                        overflowY: 'auto'
                      }}
                    >
                      {activeTemplate.body}
                    </pre>
                  </div>
                  <div className="row" style={{ justifyContent: 'flex-end' }}>
                    <button
                      type="button"
                      className="btn ghost sm"
                      onClick={async () => {
                        const text = `${activeTemplate.subject}\n\n${activeTemplate.body}`;
                        try {
                          if (navigator?.clipboard?.writeText) {
                            await navigator.clipboard.writeText(text);
                            notify?.(`Đã sao chép mẫu email ngành ${activeTemplate.industry}.`, 'ok');
                            return;
                          }
                        } catch (clipErr) {
                          console.warn('Clipboard API unavailable:', clipErr);
                        }
                        notify?.('Trình duyệt không cho phép ghi Clipboard tự động; vui lòng chọn và Ctrl+C.', 'warn');
                      }}
                    >
                      <Icon name="copy" size={14} />
                      <span>Sao chép mẫu</span>
                    </button>
                  </div>
                </div>
              )}
            </div>

            <div className="card">
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="barChart" size={16} />
                  <span>Phân bổ Cơ hội theo Gói phần mềm VinaCore</span>
                </h2>
              </div>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 9 }}>
                {(summary?.byRecommendedApp || []).slice(0, 8).map((item) => {
                  const maxCount = Math.max(...(summary?.byRecommendedApp || []).map((x) => x.count), 1);
                  const pct = Math.round((item.count / maxCount) * 100);
                  return (
                    <div key={item.app}>
                      <div className="row" style={{ justifyContent: 'space-between', marginBottom: 3 }}>
                        <span style={{ fontWeight: 700, fontSize: 12.5 }}>{item.app}</span>
                        <span className="muted tnum">{item.count} DN · {fmtMillions(item.pipelineVnd)}</span>
                      </div>
                      <div className="match-bar-track">
                        <div className="match-bar-fill" style={{ width: `${pct}%` }} />
                      </div>
                    </div>
                  );
                })}
              </div>

              <div className="b2b-nd13-box" style={{ marginTop: 14 }}>
                <strong>Cam kết tuân thủ NĐ 13/2023/NĐ-CP:</strong> Mọi email tiếp cận gửi qua Brevo từ hệ thống đều chỉ dùng hộp thư doanh nghiệp công khai (<span className="mono">sales@/contact@/info@</span>) và tự động chèn chân trang hủy đăng ký 1 chạm.
              </div>
            </div>
          </div>

          <div className="card">
            <div className="card-header">
              <h2 className="card-title">
                <Icon name="history" size={16} />
                <span>Lịch sử Gửi Email Brevo &amp; Đồng bộ CRM ({filteredLogs.length})</span>
              </h2>
              <div className="pill-tabs" style={{ marginBottom: 0 }}>
                {['Tất cả', 'BrevoEmail', 'ZaloZNS', 'SyncMiniCSKH', 'SyncMiniDMS'].map((ch) => (
                  <button
                    key={ch}
                    type="button"
                    className={`pill-tab${logChannelFilter === ch ? ' active' : ''}`}
                    onClick={() => { setLogChannelFilter(ch); setLogPage(1); }}
                  >
                    {ch === 'Tất cả' ? 'Tất cả kênh' : (CHANNEL_META[ch]?.label || ch)}
                  </button>
                ))}
              </div>
            </div>

            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Thời gian</th>
                    <th>Doanh nghiệp</th>
                    <th>Kênh</th>
                    <th>Tiêu đề / Nội dung tóm tắt</th>
                    <th>Trạng thái</th>
                    <th>Mã tham chiếu</th>
                  </tr>
                </thead>
                <tbody>
                  {pagedLogs.map((log) => {
                    const cMeta = CHANNEL_META[log.channel] || { label: log.channel, cls: 'secondary' };
                    const sMeta = STATUS_META[log.status] || { label: log.status, cls: 'secondary' };
                    return (
                      <tr key={log.id} data-testid="b2b-log-row">
                        <td className="tnum" style={{ whiteSpace: 'nowrap' }}>{fmtDate(log.createdAt)}</td>
                        <td>
                          <div style={{ fontWeight: 700 }}>{log.companyName}</div>
                          <div className="muted mono" style={{ fontSize: 11 }}>{log.taxCode || '—'}</div>
                        </td>
                        <td><span className={`badge ${cMeta.cls}`}>{cMeta.label}</span></td>
                        <td style={{ maxWidth: 360 }}>
                          <div style={{ fontWeight: 600 }}>{log.subject}</div>
                          <div className="muted" style={{ fontSize: 11.5, overflow: 'hidden', textOverflow: 'ellipsis', whiteSpace: 'nowrap' }}>
                            {log.bodyPreview}
                          </div>
                        </td>
                        <td><span className={`badge ${sMeta.cls}`}>{sMeta.label}</span></td>
                        <td className="mono" style={{ fontSize: 11.5 }}>{log.externalRef || '—'}</td>
                      </tr>
                    );
                  })}
                  {pagedLogs.length === 0 && (
                    <tr>
                      <td colSpan={6} className="center muted" style={{ padding: 18 }}>
                        Chưa có nhật ký tiếp cận nào cho kênh này.
                      </td>
                    </tr>
                  )}
                </tbody>
              </table>
            </div>

            <PaginationBar
              page={logPage}
              pageSize={15}
              totalItems={filteredLogs.length}
              onPageChange={setLogPage}
              itemLabel="nhật ký"
            />
          </div>
        </>
      )}

      {/* ── DETAIL DRAWER: HỒ SƠ DN + GỬI EMAIL BREVO + ĐỒNG BỘ CRM ────────── */}
      <DetailDrawer
        open={Boolean(selectedLead)}
        onClose={() => setSelectedLead(null)}
        size="lg"
        eyebrow={selectedLead ? `MST: ${selectedLead.taxCode || 'Chưa cập nhật'}` : ''}
        title={selectedLead?.companyName || ''}
        subtitle={selectedLead ? `${selectedLead.industry} · ${selectedLead.province} · ${selectedLead.companySize} · Nguồn: ${selectedLead.source}` : ''}
        badge={
          selectedLead ? (
            <span className={`badge ${(TIER_META[selectedLead.tier] || TIER_META.Warm).cls}`}>
              Điểm AI {selectedLead.aiScore}/100 ({selectedLead.tier})
            </span>
          ) : null
        }
      >
        {selectedLead && (
          <>
            <div className="drawer-section">
              <div className="drawer-section-title">1. Thông tin công khai doanh nghiệp &amp; Cơ hội VinaCore</div>
              <div className="angle-grid-2">
                <div>
                  <div className="muted">Email công khai</div>
                  <div style={{ fontWeight: 600, wordBreak: 'break-all' }}>{selectedLead.publicEmail || 'Chưa có'}</div>
                </div>
                <div>
                  <div className="muted">Hotline tổng đài</div>
                  <div className="mono" style={{ fontWeight: 600 }}>{selectedLead.publicHotline || 'Chưa có'}</div>
                </div>
                <div>
                  <div className="muted">Website</div>
                  <div style={{ wordBreak: 'break-all' }}>
                    {selectedLead.website ? (
                      <a href={selectedLead.website} target="_blank" rel="noopener noreferrer" style={{ color: '#0369a1', fontWeight: 600 }}>
                        {selectedLead.website}
                      </a>
                    ) : 'Chưa có'}
                  </div>
                </div>
                <div>
                  <div className="muted">Mạng lưới VinaCore</div>
                  <div>
                    <span className="badge info">{selectedLead.networkCode || 'VC-ALL'}</span>{' '}
                    <span style={{ fontSize: 12 }}>{selectedLead.networkName || ''}</span>
                  </div>
                </div>
                <div>
                  <div className="muted">Giá trị cơ hội dự kiến</div>
                  <strong className="tnum" style={{ fontSize: 15, color: 'var(--brand)' }}>{fmtMoney(selectedLead.estimatedDealVnd)}</strong>
                </div>
              </div>
              {selectedLead.address && (
                <div style={{ marginTop: 8 }}>
                  <span className="muted">Địa chỉ: </span>
                  <span>{selectedLead.address}</span>
                </div>
              )}

              {(selectedLead.scoreBreakdown || []).length > 0 && (
                <div style={{ marginTop: 10 }}>
                  <div className="muted" style={{ fontSize: 11.5, fontWeight: 700, marginBottom: 4 }}>Chi tiết chấm điểm AI ({selectedLead.aiScore}/100):</div>
                  <div className="b2b-gap-list">
                    {selectedLead.scoreBreakdown.map((item, i) => (
                      <span key={i} className="badge secondary" style={{ fontSize: 11 }}>{item}</span>
                    ))}
                  </div>
                </div>
              )}

              <div style={{ marginTop: 10 }}>
                <div className="muted" style={{ fontSize: 11.5, fontWeight: 700, marginBottom: 4 }}>Đang thiếu hệ thống nào:</div>
                <div className="b2b-gap-list">
                  {(selectedLead.digitalGaps || []).map((g, i) => (
                    <span key={i} className="b2b-gap-chip">{g}</span>
                  ))}
                </div>
              </div>

              <div style={{ marginTop: 10 }}>
                <div className="muted" style={{ fontSize: 11.5, fontWeight: 700, marginBottom: 4 }}>Gói VinaCore đề xuất:</div>
                <div className="b2b-gap-list">
                  {(selectedLead.recommendedApps || []).map((app) => (
                    <span key={app} className="b2b-app-chip">{app}</span>
                  ))}
                </div>
              </div>

              <div className="b2b-pitch-box" style={{ marginTop: 10 }}>
                <strong>Góc tiếp cận AI:</strong> {selectedLead.pitchAngle}
              </div>

              <div className="row" style={{ marginTop: 12, justifyContent: 'space-between' }}>
                <div className="row">
                  <span className="muted">Giai đoạn:</span>
                  <select
                    aria-label="Đổi giai đoạn doanh nghiệp"
                    style={{ width: 'auto', minWidth: 155 }}
                    value={selectedLead.stage}
                    disabled={movingLeadId === selectedLead.id}
                    onChange={(e) => handleMoveStage(selectedLead, e.target.value)}
                  >
                    {ALL_STAGES.map((st) => (
                      <option key={st.id} value={st.id}>{st.label}</option>
                    ))}
                  </select>
                </div>

                <div className="row" style={{ flexWrap: 'wrap', gap: 6 }}>
                  <button
                    type="button"
                    className="btn sm"
                    disabled={dripEnrolling}
                    onClick={() => handleEnrollLeadsToDrip([selectedLead])}
                    data-testid="b2b-drawer-enroll-drip-btn"
                  >
                    <Icon name="mail" size={14} />
                    <span>{dripEnrolling ? 'Đang đưa...' : 'Đưa vào Chuỗi Drip'}</span>
                  </button>
                  {onOpenDrip && (
                    <button
                      type="button"
                      className="btn ghost sm"
                      onClick={() => {
                        setSelectedLead(null);
                        onOpenDrip();
                      }}
                    >
                      <span>Mở Chuỗi Drip</span>
                    </button>
                  )}
                  <button
                    type="button"
                    className="btn ghost sm"
                    disabled={drawerBusy === 'sync-MiniCSKH'}
                    onClick={() => handleSyncCrm('MiniCSKH')}
                    data-testid="b2b-sync-minicskh-btn"
                  >
                    <Icon name="externalLink" size={14} />
                    <span data-no-translate="true">{crmSyncButton(drawerBusy === 'sync-MiniCSKH' ? 'busy' : lastCrmStatus('MiniCSKH'), 'MiniCSKH', lang)}</span>
                  </button>
                  <button
                    type="button"
                    className="btn ghost sm"
                    disabled={drawerBusy === 'sync-MiniDMS'}
                    onClick={() => handleSyncCrm('MiniDMS')}
                    data-testid="b2b-sync-minidms-btn"
                  >
                    <Icon name="externalLink" size={14} />
                    <span data-no-translate="true">{crmSyncButton(drawerBusy === 'sync-MiniDMS' ? 'busy' : lastCrmStatus('MiniDMS'), 'MiniDMS', lang)}</span>
                  </button>
                  <EnrichCompanyButton
                    leadId={selectedLead.id}
                    busy={enrichingLeadId === selectedLead.id}
                    size="sm"
                    label="Enrich MST/Domain"
                    onEnrich={handleEnrichLead}
                  />
                </div>
              </div>

              {selectedLead.enrichedAtUtc && (
                <div className="b2b-enrich-meta" style={{ marginTop: 8 }}>
                  <span className="badge info">Đã làm giàu MST/Domain ({fmtDate(selectedLead.enrichedAtUtc)})</span>
                </div>
              )}

              {['MiniCSKH', 'MiniDMS'].map((t) => {
                const st = crmOff === t ? 'Disabled' : lastCrmStatus(t);
                if (!st || st === 'Synced') return null;
                return (
                  <div key={t} style={{ marginTop: 8 }} role="status" data-no-translate="true">
                    <span className={`badge ${crmSyncTone(st)}`}>{t}: {crmSyncLabel(st, lang)}</span>
                  </div>
                );
              })}

              {selectedLead.syncedToCrm && (
                <div style={{ marginTop: 8 }}>
                  <span className="badge success">
                    <Icon name="checkCircle" size={13} />
                    <span>Đã đồng bộ sang CRM: {selectedLead.syncedCrmTarget || 'MiniCSKH'}</span>
                  </span>
                </div>
              )}
            </div>

            <div className="drawer-section">
              <div className="drawer-section-title">2. Gửi Email Chỉ định 1 App VinaCore (Kèm link demo &amp; NĐ 13/2023)</div>
              <form onSubmit={handleSendOutreach} style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
                <div className="angle-grid-2">
                  <div>
                    <label htmlFor="b2b-outreach-app">App giới thiệu chỉ định</label>
                    <select
                      id="b2b-outreach-app"
                      value={drawerOutreach.appCode}
                      onChange={(e) => handleDrawerAppChange(e.target.value)}
                    >
                      {catalogOptions.map((opt) => (
                        <option key={opt.appCode} value={opt.appCode}>{opt.displayName}</option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="b2b-outreach-channel">Kênh tiếp cận</label>
                    <select
                      id="b2b-outreach-channel"
                      value={drawerOutreach.channel}
                      onChange={(e) => setDrawerOutreach((p) => ({ ...p, channel: e.target.value }))}
                    >
                      <option value="BrevoEmail">Email Brevo (Công khai DN)</option>
                      <option value="ZaloZNS">Zalo ZNS Doanh nghiệp</option>
                    </select>
                  </div>
                </div>
                {drawerOutreach.liveUrl && (
                  <div className="b2b-app-summary-strip">
                    <span style={{ fontSize: 12, fontWeight: 700, color: '#166534' }}>
                      Link demo kèm trong email:
                    </span>
                    <a
                      href={drawerOutreach.liveUrl}
                      target="_blank"
                      rel="noopener noreferrer"
                      className="b2b-live-link-pill"
                    >
                      <Icon name="externalLink" size={11} />
                      <span>{drawerOutreach.liveUrl}</span>
                    </a>
                  </div>
                )}
                <div>
                  <label htmlFor="b2b-outreach-to">Hộp thư doanh nghiệp nhận</label>
                  <input
                    id="b2b-outreach-to"
                    type="email"
                    value={drawerOutreach.recipientEmail}
                    onChange={(e) => setDrawerOutreach((p) => ({ ...p, recipientEmail: e.target.value }))}
                    placeholder="sales@doanhnghiep.vn"
                  />
                </div>
                <div>
                  <label htmlFor="b2b-outreach-subject">Tiêu đề email</label>
                  <input
                    id="b2b-outreach-subject"
                    type="text"
                    value={drawerOutreach.subject}
                    onChange={(e) => setDrawerOutreach((p) => ({ ...p, subject: e.target.value }))}
                  />
                </div>
                <div>
                  <label htmlFor="b2b-outreach-body">Nội dung đề xuất phần mềm</label>
                  <textarea
                    id="b2b-outreach-body"
                    rows={6}
                    value={drawerOutreach.body}
                    onChange={(e) => setDrawerOutreach((p) => ({ ...p, body: e.target.value }))}
                  />
                </div>
                <div className="b2b-nd13-box">
                  Hệ thống tự động đảm bảo đính kèm chân trang từ chối nhận tin theo <strong>Nghị định 13/2023/NĐ-CP</strong> và chuyển doanh nghiệp từ <em>Mới quét</em> sang <em>Đã tiếp cận</em>.
                </div>
                <div className="row" style={{ justifyContent: 'flex-end' }}>
                  <button
                    type="submit"
                    className="btn"
                    disabled={drawerBusy === 'outreach'}
                    data-testid="b2b-send-outreach-btn"
                  >
                    <Icon name="send" size={14} />
                    <span>{drawerBusy === 'outreach' ? 'Đang gửi...' : 'Gửi Email Brevo & Lưu nhật ký'}</span>
                  </button>
                </div>
              </form>
            </div>

            <div className="drawer-section">
              <div className="drawer-section-title">3. Ghi chú chăm sóc &amp; Lịch sử tương tác ({selectedLeadLogs.length})</div>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                <textarea
                  rows={2}
                  value={editNotes}
                  onChange={(e) => setEditNotes(e.target.value)}
                  placeholder="Ghi chú nhu cầu demo, lịch hẹn hoặc yêu cầu tùy biến..."
                />
                <div className="row" style={{ justifyContent: 'flex-end' }}>
                  <button type="button" className="btn ghost xs" disabled={drawerBusy === 'notes'} onClick={handleSaveNotes}>
                    <span>{drawerBusy === 'notes' ? 'Đang lưu...' : 'Lưu ghi chú'}</span>
                  </button>
                </div>
              </div>

              {selectedLeadLogs.length > 0 && (
                <div style={{ display: 'flex', flexDirection: 'column', gap: 6, marginTop: 10 }}>
                  {selectedLeadLogs.slice(0, 6).map((lg) => (
                    <div key={lg.id} style={{ background: '#fff', border: '1px solid var(--border)', borderRadius: 8, padding: '8px 10px' }}>
                      <div className="row" style={{ justifyContent: 'space-between' }}>
                        <span className={`badge ${(CHANNEL_META[lg.channel] || { cls: 'secondary' }).cls}`}>
                          {CHANNEL_META[lg.channel]?.label || lg.channel}
                        </span>
                        <span className="muted tnum" style={{ fontSize: 11 }}>{fmtDate(lg.createdAt)}</span>
                      </div>
                      <div style={{ fontWeight: 600, fontSize: 12.2, marginTop: 4 }}>{lg.subject}</div>
                      <div className="muted mono" style={{ fontSize: 11 }}>{lg.status} · {lg.externalRef}</div>
                    </div>
                  ))}
                </div>
              )}
            </div>
          </>
        )}
      </DetailDrawer>

      {/* ── MODAL GỬI EMAIL CHỈ ĐỊNH 1 APP (KHÔNG LAN MAN) ─────────────────── */}
      {pitchModal && (
        <div
          className="vc-modal-backdrop"
          role="presentation"
          onClick={() => { if (!pitchModal.sending) setPitchModal(null); }}
        >
          <div
            className="vc-modal b2b-pitch-modal"
            role="dialog"
            aria-modal="true"
            aria-label="Gửi mail giới thiệu 1 app VinaCore"
            data-testid="b2b-single-pitch-modal"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
              <div style={{ minWidth: 0 }}>
                <h3 style={{ margin: 0, fontSize: 16, fontWeight: 800 }}>
                  ✉ Gửi mail giới thiệu 1 app · {pitchModal.lead.companyName}
                </h3>
                <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
                  {pitchModal.lead.industry} · {pitchModal.lead.province} · Nội dung gọn 4–5 dòng kèm link demo thật
                </div>
              </div>
              <button
                type="button"
                className="btn gray xs"
                disabled={pitchModal.sending}
                onClick={() => setPitchModal(null)}
                aria-label="Đóng cửa sổ gửi mail"
              >
                <Icon name="x" size={14} />
              </button>
            </div>

            <form onSubmit={handleSendTargetedSinglePitch} style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
              <div className="angle-grid-2">
                <div>
                  <label htmlFor="b2b-pitch-app-select">Chọn đúng 1 app giới thiệu</label>
                  <select
                    id="b2b-pitch-app-select"
                    value={pitchModal.appCode}
                    onChange={(e) => handlePitchModalAppChange(e.target.value)}
                    disabled={pitchModal.sending}
                    data-testid="b2b-modal-app-select"
                  >
                    {catalogOptions.map((opt) => (
                      <option key={opt.appCode} value={opt.appCode}>{opt.displayName}</option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="b2b-pitch-recipient">Email doanh nghiệp nhận</label>
                  <input
                    id="b2b-pitch-recipient"
                    type="email"
                    required
                    value={pitchModal.recipientEmail}
                    onChange={(e) => setPitchModal((prev) => (prev ? { ...prev, recipientEmail: e.target.value } : null))}
                    placeholder="contact@doanhnghiep.vn"
                    disabled={pitchModal.sending}
                  />
                </div>
              </div>

              <div className="b2b-app-summary-strip">
                <div style={{ minWidth: 0, flex: '1 1 240px' }}>
                  <div style={{ fontWeight: 800, fontSize: 12.5, color: '#065f46' }}>{pitchModal.displayName}</div>
                  {pitchModal.oneLineValue && (
                    <div style={{ fontSize: 11.8, color: '#166534', marginTop: 2 }}>{pitchModal.oneLineValue}</div>
                  )}
                </div>
                <a
                  href={pitchModal.liveUrl}
                  target="_blank"
                  rel="noopener noreferrer"
                  className="b2b-live-link-pill"
                  data-testid="b2b-modal-live-link"
                >
                  <Icon name="externalLink" size={11} />
                  <span>{pitchModal.liveUrl}</span>
                </a>
              </div>

              <div>
                <label htmlFor="b2b-pitch-subject">Tiêu đề email</label>
                <input
                  id="b2b-pitch-subject"
                  type="text"
                  required
                  value={pitchModal.subject}
                  onChange={(e) => setPitchModal((prev) => (prev ? { ...prev, subject: e.target.value } : null))}
                  disabled={pitchModal.sending || pitchModal.loadingPreview}
                  data-testid="b2b-modal-subject-input"
                />
              </div>

              <div>
                <label htmlFor="b2b-pitch-body">
                  Nội dung email ngắn gọn (chỉ 1 app + link demo) {pitchModal.loadingPreview ? '· Đang cập nhật...' : ''}
                </label>
                <textarea
                  id="b2b-pitch-body"
                  rows={7}
                  required
                  value={pitchModal.body}
                  onChange={(e) => setPitchModal((prev) => (prev ? { ...prev, body: e.target.value } : null))}
                  disabled={pitchModal.sending || pitchModal.loadingPreview}
                  data-testid="b2b-modal-body-input"
                />
              </div>

              <div className="b2b-nd13-box">
                Tự động gửi qua <strong>Brevo API v3</strong> (chưa cấu hình khóa thì ghi Chưa gửi), đính kèm chân trang hủy đăng ký chuẩn <strong>NĐ 13/2023/NĐ-CP</strong> và tự chuyển giai đoạn <em>Mới quét → Đã tiếp cận</em>.
              </div>

              <div className="row" style={{ justifyContent: 'flex-end', gap: 8, marginTop: 2 }}>
                <button
                  type="button"
                  className="btn gray sm"
                  disabled={pitchModal.sending}
                  onClick={() => setPitchModal(null)}
                >
                  Đóng
                </button>
                <button
                  type="submit"
                  className="btn sm"
                  disabled={pitchModal.sending || pitchModal.loadingPreview}
                  data-testid="b2b-single-pitch-send-btn"
                >
                  <Icon name="send" size={14} />
                  <span>{pitchModal.sending ? 'Đang gửi qua Brevo...' : 'Gửi ngay qua Brevo'}</span>
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* ── MODAL XÁC NHẬN GỬI HÀNG LOẠT (MỖI KHÁCH 1 APP RIÊNG + LINK) ────── */}
      {batchModalOpen && (
        <div
          className="vc-modal-backdrop"
          role="presentation"
          onClick={() => { if (!batchSending) setBatchModalOpen(false); }}
        >
          <div
            className="vc-modal b2b-pitch-modal"
            role="dialog"
            aria-modal="true"
            aria-label="Xác nhận gửi email giới thiệu hàng loạt"
            data-testid="b2b-batch-pitch-modal"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
              <div style={{ minWidth: 0 }}>
                <h3 style={{ margin: 0, fontSize: 16, fontWeight: 800 }}>
                  ✉ Gửi mail giới thiệu hàng loạt ({batchReport ? batchReport.total : selectedLeadsList.length} khách)
                </h3>
                <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
                  Mỗi khách hàng nhận đúng 1 email gọn chỉ định 1 app phù hợp nhất kèm link demo Vercel
                </div>
              </div>
              <button
                type="button"
                className="btn gray xs"
                disabled={batchSending}
                onClick={() => setBatchModalOpen(false)}
                aria-label="Đóng cửa sổ gửi hàng loạt"
              >
                <Icon name="x" size={14} />
              </button>
            </div>

            {batchReport ? (
              <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
                <div className="b2b-app-summary-strip" data-testid="b2b-batch-report-summary">
                  <strong>
                    Hoàn tất {batchReport.total} khách · Gửi thật: {batchReport.sent} · Chưa gửi: {batchReport.simulated} · Lỗi: {batchReport.failed}
                  </strong>
                </div>
                <div className="b2b-batch-list">
                  {(batchReport.results || []).map((item) => {
                    const st = STATUS_META[item.status] || { label: item.status, cls: 'secondary' };
                    return (
                      <div key={item.leadId} className="b2b-batch-item" data-testid="b2b-batch-result-item">
                        <div className="b2b-batch-item-info">
                          <div style={{ fontWeight: 700, fontSize: 13 }}>{item.companyName}</div>
                          <div className="muted" style={{ fontSize: 11.5 }}>
                            {item.recipientEmail || 'Chưa có email'} · <span className="mono">{item.externalRef || item.error || '—'}</span>
                          </div>
                        </div>
                        <div className="b2b-batch-item-controls">
                          <span className="b2b-app-chip">{item.appCode}</span>
                          {item.liveUrl && (
                            <a href={item.liveUrl} target="_blank" rel="noopener noreferrer" className="b2b-live-link-pill">
                              <Icon name="externalLink" size={11} />
                              <span>{shortHostLabel(item.liveUrl)}</span>
                            </a>
                          )}
                          <span className={`badge ${st.cls}`}>{st.label}</span>
                        </div>
                      </div>
                    );
                  })}
                </div>
                <div className="row" style={{ justifyContent: 'flex-end', marginTop: 4 }}>
                  <button type="button" className="btn sm" onClick={() => setBatchModalOpen(false)}>
                    Xong
                  </button>
                </div>
              </div>
            ) : (
              <form onSubmit={handleConfirmBatchOutreach} style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
                <div className="angle-grid-2">
                  <div>
                    <label htmlFor="b2b-batch-override-app">Chế độ chỉ định app</label>
                    <select
                      id="b2b-batch-override-app"
                      value={batchOverrideApp}
                      onChange={(e) => setBatchOverrideApp(e.target.value)}
                      disabled={batchSending}
                    >
                      <option value="AUTO">Theo đúng 1 app riêng của từng khách (Khuyên dùng)</option>
                      {catalogOptions.map((opt) => (
                        <option key={opt.appCode} value={opt.appCode}>Ghi đè tất cả: {opt.appCode}</option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="b2b-batch-note">Ghi chú ngắn (tùy chọn · 1 dòng)</label>
                    <input
                      id="b2b-batch-note"
                      type="text"
                      value={batchCustomNote}
                      onChange={(e) => setBatchCustomNote(e.target.value)}
                      placeholder="VD: Tặng gói cấu hình mẫu miễn phí trong tháng này"
                      disabled={batchSending}
                    />
                  </div>
                </div>

                <div className="b2b-batch-list">
                  {selectedLeadsList.map((l) => {
                    const effectiveCode = batchOverrideApp === 'AUTO' ? getLeadAppCode(l) : batchOverrideApp;
                    const spec = resolveAppSpec(effectiveCode, l.primaryAppLiveUrl, l.primaryAppDisplayName);
                    return (
                      <div key={l.id} className="b2b-batch-item" data-testid="b2b-batch-preview-item">
                        <div className="b2b-batch-item-info">
                          <div style={{ fontWeight: 700, fontSize: 13 }}>{l.companyName}</div>
                          <div className="muted" style={{ fontSize: 11.5 }}>
                            {l.industry} · {l.publicEmail || 'Chưa có email'}
                          </div>
                        </div>
                        <div className="b2b-batch-item-controls">
                          {batchOverrideApp === 'AUTO' ? (
                            <select
                              aria-label={`App gửi cho ${l.companyName}`}
                              className="b2b-inline-app-select"
                              value={spec.appCode}
                              onChange={(e) => setLeadAppOverrides((prev) => ({ ...prev, [l.id]: e.target.value }))}
                              disabled={batchSending}
                            >
                              {catalogOptions.map((opt) => (
                                <option key={opt.appCode} value={opt.appCode}>{opt.appCode}</option>
                              ))}
                            </select>
                          ) : (
                            <span className="b2b-app-chip">{spec.appCode}</span>
                          )}
                          <a
                            href={spec.liveUrl}
                            target="_blank"
                            rel="noopener noreferrer"
                            className="b2b-live-link-pill"
                            title={spec.liveUrl}
                          >
                            <Icon name="externalLink" size={11} />
                            <span>{shortHostLabel(spec.liveUrl)}</span>
                          </a>
                        </div>
                      </div>
                    );
                  })}
                </div>

                <div className="b2b-nd13-box">
                  Hệ thống gửi từng email riêng biệt chuẩn <strong>NĐ 13/2023/NĐ-CP</strong>, ghi nhận <code>B2bOutreachLog</code> cho từng doanh nghiệp và cập nhật trạng thái <em>Mới quét → Đã tiếp cận</em>.
                </div>

                <div className="row" style={{ justifyContent: 'flex-end', gap: 8 }}>
                  <button
                    type="button"
                    className="btn gray sm"
                    disabled={batchSending}
                    onClick={() => setBatchModalOpen(false)}
                  >
                    Hủy
                  </button>
                  <button
                    type="submit"
                    className="btn sm"
                    disabled={batchSending || selectedLeadsList.length === 0}
                    data-testid="b2b-batch-send-btn"
                  >
                    <Icon name="send" size={14} />
                    <span>{batchSending ? 'Đang gửi hàng loạt...' : `Gửi ngay (${selectedLeadsList.length} khách)`}</span>
                  </button>
                </div>
              </form>
            )}
          </div>
        </div>
      )}

      {/* ── MODAL NHẬP CSV HÀNG LOẠT ────────────────────────────────────────── */}
      {csvModalOpen && (
        <div className="vc-modal-backdrop" role="presentation" onClick={() => setCsvModalOpen(false)}>
          <div className="vc-modal" role="dialog" aria-modal="true" aria-label="Nhập danh sách doanh nghiệp CSV" onClick={(e) => e.stopPropagation()}>
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
              <h3 style={{ margin: 0, fontSize: 16, fontWeight: 800 }}>Nhập CSV / TSV Doanh nghiệp B2B</h3>
              <button type="button" className="btn gray xs" onClick={() => setCsvModalOpen(false)}>
                <Icon name="x" size={14} />
              </button>
            </div>
            <p className="muted" style={{ marginTop: 0 }}>
              Dán danh sách theo cột: <span className="mono">CompanyName,TaxCode,Industry,Province,Website,PublicEmail,PublicHotline</span>. Hệ thống tự lọc trùng MST/Tên và chấm điểm AI.
            </p>
            <form onSubmit={handleImportCsv} style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
              <textarea
                rows={7}
                value={csvText}
                onChange={(e) => setCsvText(e.target.value)}
                placeholder="Dán nội dung CSV hoặc TSV từ Excel tại đây..."
              />
              {csvReport && (
                <div className="b2b-nd13-box">
                  Đã nhập <strong>{csvReport.importedCount}</strong> DN mới · Bỏ qua <strong>{csvReport.skippedDuplicates}</strong> bản ghi trùng.
                  {csvReport.errors?.length > 0 && ` Lỗi: ${csvReport.errors.join('; ')}`}
                </div>
              )}
              <div className="row" style={{ justifyContent: 'space-between' }}>
                <button type="button" className="btn ghost sm" onClick={() => setCsvText(SAMPLE_CSV)}>
                  Dán dữ liệu mẫu (3 DN)
                </button>
                <div className="row">
                  <button type="button" className="btn gray sm" onClick={() => setCsvModalOpen(false)}>Đóng</button>
                  <button type="submit" className="btn sm" disabled={csvBusy}>
                    {csvBusy ? 'Đang nhập...' : 'Nhập & Chấm điểm AI'}
                  </button>
                </div>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* ── MODAL THÊM DOANH NGHIỆP THỦ CÔNG ───────────────────────────────── */}
      {leadModalOpen && (
        <div className="vc-modal-backdrop" role="presentation" onClick={() => setLeadModalOpen(false)}>
          <div className="vc-modal" role="dialog" aria-modal="true" aria-label="Thêm doanh nghiệp B2B" onClick={(e) => e.stopPropagation()}>
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
              <h3 style={{ margin: 0, fontSize: 16, fontWeight: 800 }}>Thêm Doanh nghiệp B2B vào Phễu</h3>
              <button type="button" className="btn gray xs" onClick={() => setLeadModalOpen(false)}>
                <Icon name="x" size={14} />
              </button>
            </div>
            <form onSubmit={handleCreateManualLead} style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
              <div>
                <label htmlFor="b2b-new-name">Tên doanh nghiệp *</label>
                <input
                  id="b2b-new-name"
                  required
                  value={leadForm.companyName}
                  onChange={(e) => setLeadForm((p) => ({ ...p, companyName: e.target.value }))}
                  placeholder="Công ty CP ..."
                />
              </div>
              <div className="angle-grid-2">
                <div>
                  <label htmlFor="b2b-new-tax">Mã số thuế (MST)</label>
                  <input
                    id="b2b-new-tax"
                    value={leadForm.taxCode}
                    onChange={(e) => setLeadForm((p) => ({ ...p, taxCode: e.target.value }))}
                    placeholder="010xxxxxxx"
                  />
                </div>
                <div>
                  <label htmlFor="b2b-new-size">Quy mô doanh nghiệp</label>
                  <select
                    id="b2b-new-size"
                    value={leadForm.companySize}
                    onChange={(e) => setLeadForm((p) => ({ ...p, companySize: e.target.value }))}
                  >
                    {COMPANY_SIZES.map((sz) => <option key={sz} value={sz}>{sz}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="b2b-new-ind">Ngành nghề</label>
                  <select
                    id="b2b-new-ind"
                    value={leadForm.industry}
                    onChange={(e) => setLeadForm((p) => ({ ...p, industry: e.target.value }))}
                  >
                    {INDUSTRIES.map((ind) => <option key={ind} value={ind}>{ind}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="b2b-new-prov">Tỉnh / Thành phố</label>
                  <select
                    id="b2b-new-prov"
                    value={leadForm.province}
                    onChange={(e) => setLeadForm((p) => ({ ...p, province: e.target.value }))}
                  >
                    {PROVINCES.map((prov) => <option key={prov} value={prov}>{prov}</option>)}
                  </select>
                </div>
                <div>
                  <label htmlFor="b2b-new-email">Email công khai DN</label>
                  <input
                    id="b2b-new-email"
                    type="email"
                    value={leadForm.publicEmail}
                    onChange={(e) => setLeadForm((p) => ({ ...p, publicEmail: e.target.value }))}
                    placeholder="sales@company.vn"
                  />
                </div>
                <div>
                  <label htmlFor="b2b-new-hotline">Hotline công khai</label>
                  <input
                    id="b2b-new-hotline"
                    value={leadForm.publicHotline}
                    onChange={(e) => setLeadForm((p) => ({ ...p, publicHotline: e.target.value }))}
                    placeholder="024 xxxx xxxx"
                  />
                </div>
              </div>
              <div>
                <label htmlFor="b2b-new-web">Website</label>
                <input
                  id="b2b-new-web"
                  value={leadForm.website}
                  onChange={(e) => setLeadForm((p) => ({ ...p, website: e.target.value }))}
                  placeholder="https://..."
                />
              </div>
              <div>
                <label htmlFor="b2b-new-notes">Ghi chú ban đầu</label>
                <textarea
                  id="b2b-new-notes"
                  rows={2}
                  value={leadForm.notes}
                  onChange={(e) => setLeadForm((p) => ({ ...p, notes: e.target.value }))}
                />
              </div>
              <div className="row" style={{ justifyContent: 'flex-end', marginTop: 4 }}>
                <button type="button" className="btn gray sm" onClick={() => setLeadModalOpen(false)}>Hủy</button>
                <button type="submit" className="btn sm" disabled={leadFormBusy}>
                  {leadFormBusy ? 'Đang lưu...' : 'Lưu & Chấm điểm AI'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* ── MODAL GỬI TẤT CẢ KHÁCH HÀNG KHỚP BỘ LỌC ──────────────────────── */}
      {sendAllModalOpen && (
        <div
          className="vc-modal-backdrop"
          role="presentation"
          onClick={() => { if (!sendAllSending) setSendAllModalOpen(false); }}
        >
          <div
            className="vc-modal b2b-pitch-modal"
            role="dialog"
            aria-modal="true"
            aria-label="Xác nhận gửi tất cả email B2B"
            data-testid="b2b-send-all-modal"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
              <div style={{ minWidth: 0 }}>
                <h3 style={{ margin: 0, fontSize: 16, fontWeight: 800 }}>
                  ✉ Gửi tất cả ({filteredLeads.length} khách khớp bộ lọc)
                </h3>
                <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
                  Mỗi doanh nghiệp nhận 1 email cá nhân hóa giới thiệu đúng 1 app VinaCore kèm link demo Vercel &amp; chân trang NĐ 13/2023.
                </div>
              </div>
              <button
                type="button"
                className="btn gray xs"
                disabled={sendAllSending}
                onClick={() => setSendAllModalOpen(false)}
                aria-label="Đóng cửa sổ gửi tất cả"
              >
                <Icon name="x" size={14} />
              </button>
            </div>

            {sendAllReport ? (
              <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
                <div className="b2b-app-summary-strip" data-testid="b2b-send-all-report">
                  <strong>
                    Đã xử lý {sendAllReport.total}/{sendAllReport.matchedTotal} khách · Bỏ qua: {sendAllReport.skippedCount} · Gửi thật: {sendAllReport.sent} · Chưa gửi: {sendAllReport.simulated} · Lỗi: {sendAllReport.failed}
                  </strong>
                </div>
                {sendAllReport.results?.length > 0 && (
                  <div className="b2b-batch-list">
                    {sendAllReport.results.map((item) => {
                      const st = STATUS_META[item.status] || { label: item.status, cls: 'secondary' };
                      return (
                        <div key={item.leadId} className="b2b-batch-item">
                          <div className="b2b-batch-item-info">
                            <div style={{ fontWeight: 700, fontSize: 13 }}>{item.companyName}</div>
                            <div className="muted" style={{ fontSize: 11.5 }}>
                              {item.recipientEmail || 'Chưa có email'} · <span className="mono">{item.externalRef || item.error || '—'}</span>
                            </div>
                          </div>
                          <div className="b2b-batch-item-controls">
                            <span className="b2b-app-chip">{item.appCode}</span>
                            <span className={`badge ${st.cls}`}>{st.label}</span>
                          </div>
                        </div>
                      );
                    })}
                  </div>
                )}
                <div className="row" style={{ justifyContent: 'flex-end' }}>
                  <button type="button" className="btn sm" onClick={() => setSendAllModalOpen(false)}>Xong</button>
                </div>
              </div>
            ) : (
              <form onSubmit={handleConfirmSendAll} style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
                <div className="b2b-app-summary-strip">
                  <div>
                    <div style={{ fontWeight: 700, fontSize: 13 }}>
                      Bộ lọc hiện tại: {filteredLeads.length} khách (trong đó {uncontactedFilteredCount} khách chưa liên hệ)
                    </div>
                    <div className="muted" style={{ fontSize: 11.5, marginTop: 2 }}>
                      Hạng: {filterTier} · Ngành: {filterIndustry} · Giai đoạn: {filterStage} · App: {filterApp}
                      {filterQ.trim() ? ` · Từ khóa: "${filterQ.trim()}"` : ''}
                    </div>
                  </div>
                </div>

                <div className="row" style={{ gap: 8 }}>
                  <input
                    id="b2b-sendall-exclude"
                    type="checkbox"
                    className="b2b-checkbox"
                    checked={sendAllExcludeContacted}
                    onChange={(e) => setSendAllExcludeContacted(e.target.checked)}
                    disabled={sendAllSending}
                  />
                  <label htmlFor="b2b-sendall-exclude" style={{ margin: 0, cursor: 'pointer', fontWeight: 600 }}>
                    Chỉ gửi khách chưa liên hệ ({uncontactedFilteredCount} khách đủ điều kiện)
                  </label>
                </div>

                <div className="angle-grid-2">
                  <div>
                    <label htmlFor="b2b-sendall-app">Chế độ chỉ định App</label>
                    <select
                      id="b2b-sendall-app"
                      value={sendAllOverrideApp}
                      onChange={(e) => setSendAllOverrideApp(e.target.value)}
                      disabled={sendAllSending}
                    >
                      <option value="AUTO">AI tự chọn 1 app khớp nhất cho từng DN (Khuyên dùng)</option>
                      {catalogOptions.map((opt) => (
                        <option key={opt.appCode} value={opt.appCode}>Ghi đè tất cả: {opt.appCode}</option>
                      ))}
                    </select>
                  </div>
                  <div>
                    <label htmlFor="b2b-sendall-max">Giới hạn tối đa mỗi đợt</label>
                    <select
                      id="b2b-sendall-max"
                      value={sendAllMaxBatch}
                      onChange={(e) => setSendAllMaxBatch(Number(e.target.value))}
                      disabled={sendAllSending}
                    >
                      <option value={20}>Tối đa 20 khách / đợt</option>
                      <option value={50}>Tối đa 50 khách / đợt</option>
                      <option value={100}>Tối đa 100 khách / đợt</option>
                      <option value={200}>Tối đa 200 khách / đợt (An toàn tối đa)</option>
                    </select>
                  </div>
                </div>

                <div>
                  <label htmlFor="b2b-sendall-note">Ghi chú ưu đãi đính kèm (tùy chọn · 1 dòng)</label>
                  <input
                    id="b2b-sendall-note"
                    type="text"
                    value={sendAllCustomNote}
                    onChange={(e) => setSendAllCustomNote(e.target.value)}
                    placeholder="VD: Miễn phí thiết lập dữ liệu mẫu 14 ngày trong tháng này"
                    disabled={sendAllSending}
                  />
                </div>

                <div className="b2b-nd13-box">
                  Hệ thống tự động đính kèm chân trang hủy đăng ký chuẩn <strong>NĐ 13/2023/NĐ-CP</strong>, ghi nhận <code>B2bOutreachLog</code> và chuyển trạng thái <em>Mới quét → Đã tiếp cận</em>.
                </div>

                <div className="row" style={{ justifyContent: 'flex-end', gap: 8 }}>
                  <button type="button" className="btn gray sm" disabled={sendAllSending} onClick={() => setSendAllModalOpen(false)}>
                    Hủy
                  </button>
                  <button
                    type="submit"
                    className="btn sm"
                    disabled={sendAllSending || (sendAllExcludeContacted ? uncontactedFilteredCount === 0 : filteredLeads.length === 0)}
                    data-testid="b2b-send-all-confirm-btn"
                  >
                    <Icon name="send" size={14} />
                    <span>
                      {sendAllSending
                        ? 'Đang gửi hàng loạt...'
                        : `Xác nhận gửi (${Math.min(sendAllMaxBatch, sendAllExcludeContacted ? uncontactedFilteredCount : filteredLeads.length)} khách)`}
                    </span>
                  </button>
                </div>
              </form>
            )}
          </div>
        </div>
      )}

      {/* ── MODAL LẬP LỊCH TỰ ĐỘNG GỬI MAIL B2B ───────────────────────────── */}
      {autoScheduleModalOpen && (
        <div
          className="vc-modal-backdrop"
          role="presentation"
          onClick={() => { if (!autoScheduleSaving && !autoScheduleRunning) setAutoScheduleModalOpen(false); }}
        >
          <div
            className="vc-modal b2b-pitch-modal"
            role="dialog"
            aria-modal="true"
            aria-label="Lập lịch tự động gửi email B2B"
            data-testid="b2b-auto-schedule-modal"
            onClick={(e) => e.stopPropagation()}
          >
            <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
              <div style={{ minWidth: 0 }}>
                <h3 style={{ margin: 0, fontSize: 16, fontWeight: 800 }}>
                  ⏰ Lập lịch Tự động Gửi Email B2B
                </h3>
                <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
                  Dịch vụ nền tự động lọc khách hàng đủ điều kiện, cá nhân hóa 1 app phù hợp và gửi định kỳ qua Brevo.
                </div>
              </div>
              <button
                type="button"
                className="btn gray xs"
                disabled={autoScheduleSaving || autoScheduleRunning}
                onClick={() => setAutoScheduleModalOpen(false)}
                aria-label="Đóng cửa sổ lập lịch"
              >
                <Icon name="x" size={14} />
              </button>
            </div>

            <form onSubmit={handleSaveAutoSchedule} style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
              <div className="b2b-app-summary-strip">
                <div className="row" style={{ gap: 8 }}>
                  <input
                    id="b2b-sched-enabled"
                    type="checkbox"
                    className="b2b-checkbox"
                    checked={autoScheduleDraft.isEnabled}
                    onChange={(e) => setAutoScheduleDraft((p) => ({ ...p, isEnabled: e.target.checked }))}
                    data-testid="b2b-auto-schedule-enable-checkbox"
                  />
                  <label htmlFor="b2b-sched-enabled" style={{ margin: 0, fontWeight: 800, cursor: 'pointer' }}>
                    {autoScheduleDraft.isEnabled ? 'Đang BẬT tự động gửi mail theo lịch' : 'Đang TẮT (chỉ chạy khi bấm Chạy thử ngay)'}
                  </label>
                </div>
                <span className="badge info tnum">Tổng số lần đã chạy: {autoSchedule?.totalRuns ?? 0}</span>
              </div>

              <div className="angle-grid-2">
                <div>
                  <label htmlFor="b2b-sched-interval">Chu kỳ gửi tự động</label>
                  <select
                    id="b2b-sched-interval"
                    value={autoScheduleDraft.intervalMinutes}
                    onChange={(e) => setAutoScheduleDraft((p) => ({ ...p, intervalMinutes: Number(e.target.value) }))}
                    data-testid="b2b-auto-schedule-interval-select"
                  >
                    <option value={15}>Mỗi 15 phút</option>
                    <option value={60}>Mỗi 1 giờ</option>
                    <option value={360}>Mỗi 6 giờ</option>
                    <option value={720}>Mỗi 12 giờ</option>
                    <option value={1440}>Hàng ngày (24 giờ)</option>
                  </select>
                </div>
                <div>
                  <label htmlFor="b2b-sched-max">Số khách tối đa / lần chạy</label>
                  <input
                    id="b2b-sched-max"
                    type="number"
                    min={1}
                    max={200}
                    value={autoScheduleDraft.maxPerRun}
                    onChange={(e) => setAutoScheduleDraft((p) => ({ ...p, maxPerRun: Number(e.target.value || 20) }))}
                    data-testid="b2b-auto-schedule-max-input"
                  />
                </div>
                <div>
                  <label htmlFor="b2b-sched-tier">Lọc theo Hạng tiềm năng</label>
                  <select
                    id="b2b-sched-tier"
                    value={autoScheduleDraft.tierFilter}
                    onChange={(e) => setAutoScheduleDraft((p) => ({ ...p, tierFilter: e.target.value }))}
                  >
                    <option value="Tất cả">Tất cả hạng</option>
                    <option value="Hot">Chỉ khách Nóng (Hot)</option>
                    <option value="Warm">Chỉ khách Ấm (Warm)</option>
                    <option value="Cold">Chỉ khách Lạnh (Cold)</option>
                  </select>
                </div>
                <div>
                  <label htmlFor="b2b-sched-industry">Lọc theo Ngành nghề</label>
                  <select
                    id="b2b-sched-industry"
                    value={autoScheduleDraft.industryFilter}
                    onChange={(e) => setAutoScheduleDraft((p) => ({ ...p, industryFilter: e.target.value }))}
                  >
                    <option value="Tất cả">Tất cả 6 ngành B2B</option>
                    {INDUSTRIES.map((ind) => (
                      <option key={ind} value={ind}>{ind}</option>
                    ))}
                  </select>
                </div>
              </div>

              <div className="angle-grid-2">
                <div>
                  <label htmlFor="b2b-sched-app">Chỉ định App trong email</label>
                  <select
                    id="b2b-sched-app"
                    value={autoScheduleDraft.overrideAppCode}
                    onChange={(e) => setAutoScheduleDraft((p) => ({ ...p, overrideAppCode: e.target.value }))}
                  >
                    <option value="AUTO">Theo 1 app AI gợi ý cho từng DN</option>
                    {catalogOptions.map((opt) => (
                      <option key={opt.appCode} value={opt.appCode}>Ghi đè: {opt.appCode}</option>
                    ))}
                  </select>
                </div>
                <div>
                  <label htmlFor="b2b-sched-note">Ghi chú ngắn (tùy chọn)</label>
                  <input
                    id="b2b-sched-note"
                    type="text"
                    value={autoScheduleDraft.customNote}
                    onChange={(e) => setAutoScheduleDraft((p) => ({ ...p, customNote: e.target.value }))}
                    placeholder="VD: Gửi kèm link dùng thử 14 ngày"
                  />
                </div>
              </div>

              <div className="row" style={{ gap: 8 }}>
                <input
                  id="b2b-sched-uncontacted"
                  type="checkbox"
                  className="b2b-checkbox"
                  checked={autoScheduleDraft.onlyUncontacted}
                  onChange={(e) => setAutoScheduleDraft((p) => ({ ...p, onlyUncontacted: e.target.checked }))}
                />
                <label htmlFor="b2b-sched-uncontacted" style={{ margin: 0, cursor: 'pointer', fontWeight: 600 }}>
                  Chỉ gửi khách chưa gửi trước đó (tránh gửi lặp)
                </label>
              </div>

              {autoSchedule && (
                <div className="b2b-nd13-box">
                  <div>
                    <strong>Trạng thái lần chạy gần nhất:</strong>{' '}
                    <span className="badge info">{autoSchedule.lastStatus}</span>{' '}
                    {autoSchedule.lastRunAt ? `lúc ${fmtDate(autoSchedule.lastRunAt)}` : 'Chưa từng chạy'}
                  </div>
                  <div style={{ marginTop: 4 }}>{autoSchedule.lastSummary}</div>
                  {autoSchedule.nextRunAtUtc && autoSchedule.isEnabled && (
                    <div className="muted" style={{ marginTop: 3, fontSize: 11.5 }}>
                      Dự kiến lần chạy tiếp theo: {fmtDate(autoSchedule.nextRunAtUtc)}
                    </div>
                  )}
                </div>
              )}

              <div className="row" style={{ justifyContent: 'space-between', flexWrap: 'wrap', gap: 8, marginTop: 4 }}>
                <div className="row" style={{ gap: 8 }}>
                  <button
                    type="button"
                    className="btn ghost sm"
                    disabled={autoScheduleRunning || autoScheduleSaving}
                    onClick={handleRunAutoScheduleNow}
                    data-testid="b2b-auto-schedule-run-now-btn"
                  >
                    <Icon name="play" size={14} />
                    <span>{autoScheduleRunning ? 'Đang chạy thử...' : 'Chạy thử ngay'}</span>
                  </button>
                  {onOpenAiFreeRouter && (
                    <button
                      type="button"
                      className="btn gray sm"
                      onClick={() => { setAutoScheduleModalOpen(false); onOpenAiFreeRouter(); }}
                    >
                      <Icon name="zap" size={14} />
                      <span>Cấu hình Token AI Free</span>
                    </button>
                  )}
                </div>
                <div className="row" style={{ gap: 8 }}>
                  <button
                    type="button"
                    className="btn gray sm"
                    disabled={autoScheduleSaving || autoScheduleRunning}
                    onClick={() => setAutoScheduleModalOpen(false)}
                  >
                    Đóng
                  </button>
                  <button
                    type="submit"
                    className="btn sm"
                    disabled={autoScheduleSaving || autoScheduleRunning}
                    data-testid="b2b-auto-schedule-save-btn"
                  >
                    <Icon name="checkCircle" size={14} />
                    <span>{autoScheduleSaving ? 'Đang lưu...' : 'Lưu lịch tự động'}</span>
                  </button>
                </div>
              </div>
            </form>
          </div>
        </div>
      )}

      <SideBySideMergeModal
        open={mergeModalOpen}
        clusters={dupData?.clusters || []}
        initialClusterIndex={mergeClusterIdx}
        onClose={() => setMergeModalOpen(false)}
        onMergeSubmit={handleMergeSubmit}
        onEnrichLead={handleEnrichLead}
        enrichingLeadId={enrichingLeadId}
        merging={mergingBusy}
      />
    </div>
  );
}
