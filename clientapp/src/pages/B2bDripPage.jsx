import React, { useCallback, useEffect, useMemo, useState } from 'react';
import Icon from '../components/Icons';
import PaginationBar from '../components/PaginationBar';
import { useVinaI18n } from '../vinacore-ui';
import { crmSyncButton, crmSyncLabel, crmSyncTone, crmSyncToast } from '../crmSync';
import { api, fmtDate } from '../api/client';
import {
  VinaAuditDiffDrawer,
  VinaEmptyState,
  VinaFloatingBulkBar,
  VinaKpiStrip,
  VinaListToolbar,
  VinaSavedViewsBar,
  VinaSkeletonTable,
  useVinaPageExport
} from '../vinacore-ui';

const INDUSTRIES = [
  'Ô tô & Đại lý',
  'Bán lẻ & F&B',
  'Sản xuất & Kho vận',
  'Nội thất & VLXD',
  'Logistics & XNK',
  'Thương mại & Dịch vụ B2B'
];

const STATUS_META = {
  active: { label: 'Đang nuôi dưỡng', cls: 'info' },
  replied_stopped: { label: 'Đã phản hồi · Tự dừng', cls: 'success' },
  completed: { label: 'Hoàn tất 3 bước', cls: 'primary' },
  unsubscribed: { label: 'Hủy nhận (NĐ 13)', cls: 'danger' }
};

const AUDIT_FIELD_LABELS = {
  status: 'Trạng thái chuỗi',
  replied: 'Đã phản hồi (Auto-Stop)',
  unsubscribed: 'Từ chối nhận tin (NĐ 13)',
  currentStep: 'Bước hiện tại',
  nextSendAtUtc: 'Lịch gửi kế tiếp',
  lastDeliveryMode: 'Chế độ gửi',
  lastSubject: 'Tiêu đề email gần nhất',
  replyNote: 'Ghi chú phản hồi / Hủy',
  openCount: 'Số lần mở (Open)',
  clickCount: 'Số lần bấm link (Click)',
  appCode: 'Ứng dụng VinaCore chỉ định',
  liveUrl: 'Link live ứng dụng',
  sequenceName: 'Kịch bản chuỗi',
  recipientEmail: 'Email người nhận',
  customerWebsite: 'Website doanh nghiệp',
  networkCode: 'Mã mạng lưới (Network)',
  networkName: 'Tên mạng lưới VinaCore',
  trackingClickUrl: 'Link tracking riêng từng khách',
  syncedCrmTarget: 'CRM đã đồng bộ',
  leadId: 'Mã hồ sơ Lead B2B'
};

const FALLBACK_NETWORKS = [
  { networkCode: 'VC-HN', networkName: 'Mạng lưới Hà Nội (Miền Bắc)' },
  { networkCode: 'VC-HCM', networkName: 'Mạng lưới TP.HCM (Miền Nam)' },
  { networkCode: 'VC-DN', networkName: 'Mạng lưới Đà Nẵng (Miền Trung)' },
  { networkCode: 'VC-BD', networkName: 'Mạng lưới KCN Bình Dương · Đồng Nai' },
  { networkCode: 'VC-BN', networkName: 'Mạng lưới KCN Bắc Ninh · Hải Phòng' },
  { networkCode: 'VC-CT', networkName: 'Mạng lưới Cần Thơ (ĐBSCL)' },
  { networkCode: 'VC-ALL', networkName: 'Mạng lưới VinaCore Toàn quốc' }
];

const BUILTIN_SAVED_VIEWS = [
  { id: 'v-active', name: 'Đang nuôi dưỡng', filters: { status: 'active' }, isPinned: true },
  { id: 'v-engaged', name: 'Đã mở / Click link', filters: { status: 'engaged' }, isPinned: true },
  { id: 'v-replied', name: 'Đã phản hồi (Tự dừng)', filters: { status: 'replied_stopped' }, isPinned: true },
  { id: 'v-not-started', name: 'Chờ gửi Bước 1', filters: { status: 'not_started' }, isPinned: false }
];

const EMPTY_SEQ_FORM = {
  name: '',
  appCode: 'MiniDMS',
  targetIndustry: 'Ô tô & Đại lý',
  step1DelayDays: 0,
  step1Subject: '',
  step1Body: '',
  step2DelayDays: 3,
  step2Subject: '',
  step2Body: '',
  step3DelayDays: 7,
  step3Subject: '',
  step3Body: ''
};

const EMPTY_MANUAL_ENROLL = {
  sequenceId: '',
  companyName: '',
  taxCode: '',
  contactName: '',
  recipientEmail: '',
  industry: 'Ô tô & Đại lý',
  customerWebsite: '',
  networkCode: 'VC-HN',
  networkName: ''
};

function shortHost(url = '') {
  return String(url || '').replace(/^https?:\/\//i, '').replace(/\/+$/, '');
}

function buildTrackingClickPath(row) {
  if (row?.trackingClickUrl) return row.trackingClickUrl;
  const net = encodeURIComponent(row?.networkCode || 'VC-ALL');
  return `/api/v1/b2b-drip/track/click/${row?.id}?net=${net}`;
}

function buildFullTrackingClickUrl(row) {
  const path = buildTrackingClickPath(row);
  if (/^https?:\/\//i.test(path)) return path;
  if (typeof window !== 'undefined' && window.location?.origin) {
    return `${window.location.origin}${path}`;
  }
  return path;
}

function StepProgressPills({ currentStep = 0, replied = false, unsubscribed = false }) {
  const steps = [
    { num: 1, label: 'B1 · N0' },
    { num: 2, label: 'B2 · +3' },
    { num: 3, label: 'B3 · +7' }
  ];
  return (
    <div style={{ display: 'flex', alignItems: 'center', gap: 4, flexWrap: 'wrap' }}>
      {steps.map((s) => {
        const done = currentStep >= s.num;
        const blocked = (replied || unsubscribed) && currentStep < s.num;
        const bg = done
          ? 'rgba(0,112,60,0.14)'
          : blocked
            ? 'rgba(148,163,184,0.14)'
            : 'rgba(15,23,42,0.05)';
        const color = done ? '#00703c' : blocked ? '#94a3b8' : '#475569';
        const border = done ? '1px solid rgba(0,112,60,0.35)' : '1px solid rgba(148,163,184,0.28)';
        return (
          <span
            key={s.num}
            style={{
              fontSize: 11,
              fontWeight: done ? 700 : 600,
              padding: '2px 6px',
              borderRadius: 999,
              background: bg,
              color,
              border,
              textDecoration: blocked ? 'line-through' : 'none',
              whiteSpace: 'nowrap'
            }}
            title={
              done
                ? `Đã gửi Bước ${s.num}`
                : blocked
                  ? 'Đã tự dừng chuỗi — không gửi bước này'
                  : `Chờ chạy Bước ${s.num}`
            }
          >
            {done ? '✓ ' : ''}
            {s.label}
          </span>
        );
      })}
    </div>
  );
}

export default function B2bDripPage({ subView = 'drip-enrollments', onSelectSubView, onOpenLeadFinder, notify, onAnyChange }) {
  const { lang } = useVinaI18n();
  const [crmState, setCrmState] = useState({});
  const activeTab = subView === 'drip-sequences' ? 'sequences' : 'enrollments';

  const [summary, setSummary] = useState(null);
  const [sequences, setSequences] = useState([]);
  const [enrollments, setEnrollments] = useState([]);
  const [appCatalog, setAppCatalog] = useState([]);
  const [b2bLeads, setB2bLeads] = useState([]);
  const [loading, setLoading] = useState(true);

  // Filters & Pagination (Enrollments tab)
  const [searchQ, setSearchQ] = useState('');
  const [filterSequenceId, setFilterSequenceId] = useState('');
  const [filterNetwork, setFilterNetwork] = useState('');
  const [filterStatus, setFilterStatus] = useState('all');
  const [page, setPage] = useState(1);
  const [pageSize, setPageSize] = useState(15);

  // Multi-select & Bulk Action
  const [selectedIds, setSelectedIds] = useState(() => new Set());
  const [busyId, setBusyId] = useState(null);
  const [copiedId, setCopiedId] = useState(null);
  const [batchBusy, setBatchBusy] = useState(false);

  // Audit Diff Drawer
  const [auditState, setAuditState] = useState({
    open: false,
    title: '',
    subtitle: '',
    entries: []
  });

  // Mark Replied Modal
  const [replyModal, setReplyModal] = useState(null); // { enrollment, replyChannel, replyNote, busy }

  // Enroll Modal
  const [enrollModalOpen, setEnrollModalOpen] = useState(false);
  const [enrollMode, setEnrollMode] = useState('manual'); // manual | from-leads
  const [manualEnroll, setManualEnroll] = useState(EMPTY_MANUAL_ENROLL);
  const [leadsNetworkOverride, setLeadsNetworkOverride] = useState('');
  const [pickLeadIds, setPickLeadIds] = useState(() => new Set());
  const [enrollBusy, setEnrollBusy] = useState(false);

  // Create Sequence Modal
  const [seqModalOpen, setSeqModalOpen] = useState(false);
  const [seqForm, setSeqForm] = useState(EMPTY_SEQ_FORM);
  const [seqBusy, setSeqBusy] = useState(false);

  const loadAll = useCallback(async (silent = false) => {
    if (!silent) setLoading(true);
    try {
      const [sumRes, seqRes, enrRes, catRes] = await Promise.all([
        api.b2bDrip.summary(),
        api.b2bDrip.sequences(),
        api.b2bDrip.enrollments(),
        api.leadFinder.appCatalog().catch(() => [])
      ]);
      setSummary(sumRes);
      const nextSeqs = Array.isArray(seqRes) ? seqRes : [];
      const nextEnrs = Array.isArray(enrRes) ? enrRes : [];
      setSequences(nextSeqs);
      setEnrollments(nextEnrs);
      if (Array.isArray(catRes) && catRes.length > 0) setAppCatalog(catRes);
      setSelectedIds((prev) => {
        if (prev.size === 0) return prev;
        const valid = new Set(nextEnrs.map((e) => e.id));
        const next = new Set();
        prev.forEach((id) => {
          if (valid.has(id)) next.add(id);
        });
        return next;
      });
    } catch (err) {
      notify?.(err?.message || 'Không tải được dữ liệu Chuỗi Email Nhỏ giọt B2B.', 'err');
    } finally {
      if (!silent) setLoading(false);
    }
  }, [notify]);

  useEffect(() => {
    loadAll();
  }, [loadAll]);

  const networkCatalog = useMemo(() => {
    const fromApi = Array.isArray(summary?.networks) && summary.networks.length > 0 ? summary.networks : FALLBACK_NETWORKS;
    const seen = new Set(fromApi.map((n) => n.networkCode));
    const extras = [];
    enrollments.forEach((e) => {
      if (e.networkCode && !seen.has(e.networkCode)) {
        seen.add(e.networkCode);
        extras.push({ networkCode: e.networkCode, networkName: e.networkName || `Mạng lưới ${e.networkCode}` });
      }
    });
    return [...fromApi, ...extras];
  }, [summary?.networks, enrollments]);

  const filteredEnrollments = useMemo(() => {
    const q = searchQ.trim().toLowerCase();
    return enrollments.filter((e) => {
      if (filterSequenceId && String(e.sequenceId) !== String(filterSequenceId)) return false;
      if (filterNetwork && String(e.networkCode || '').toUpperCase() !== String(filterNetwork).toUpperCase()) return false;
      if (filterStatus === 'engaged') {
        if ((e.openCount || 0) <= 0 && (e.clickCount || 0) <= 0) return false;
      } else if (filterStatus === 'not_started') {
        if (e.currentStep !== 0 || e.status !== 'active') return false;
      } else if (filterStatus !== 'all' && e.status !== filterStatus) {
        return false;
      }
      if (!q) return true;
      return (
        String(e.companyName || '').toLowerCase().includes(q) ||
        String(e.recipientEmail || '').toLowerCase().includes(q) ||
        String(e.contactName || '').toLowerCase().includes(q) ||
        String(e.appCode || '').toLowerCase().includes(q) ||
        String(e.sequenceName || '').toLowerCase().includes(q) ||
        String(e.taxCode || '').toLowerCase().includes(q) ||
        String(e.customerWebsite || '').toLowerCase().includes(q) ||
        String(e.networkCode || '').toLowerCase().includes(q) ||
        String(e.networkName || '').toLowerCase().includes(q)
      );
    });
  }, [enrollments, searchQ, filterSequenceId, filterNetwork, filterStatus]);

  useEffect(() => {
    setPage(1);
  }, [searchQ, filterSequenceId, filterNetwork, filterStatus]);

  const pagedEnrollments = useMemo(() => {
    const start = (page - 1) * pageSize;
    return filteredEnrollments.slice(start, start + pageSize);
  }, [filteredEnrollments, page, pageSize]);

  // Real Excel & PDF Export via shared header toolbar
  const exportPayload = useMemo(() => {
    if (activeTab === 'sequences') {
      return {
        title: 'Kịch bản Chuỗi Email Nhỏ giọt B2B theo từng App VinaCore',
        fileName: 'PersonalOps_ChuoiEmail_Drip_KichBan',
        columns: ['Tên chuỗi', 'Ứng dụng chỉ định', 'Link Live', 'Ngành mục tiêu', 'Trạng thái', 'Đang nuôi dưỡng', 'Open %', 'Click %', 'Reply %'],
        rows: sequences.map((s) => [
          s.name,
          s.appCode,
          s.appLiveUrl,
          s.targetIndustry,
          s.isActive ? 'Đang chạy' : 'Tạm dừng',
          String(s.nurturingCount ?? 0),
          `${s.openRatePct ?? 0}%`,
          `${s.clickRatePct ?? 0}%`,
          `${s.replyRatePct ?? 0}%`
        ])
      };
    }
    return {
      title: 'Danh sách Khách hàng Nuôi dưỡng Email Nhỏ giọt B2B',
      fileName: 'PersonalOps_ChuoiEmail_Drip_KhachHang',
      columns: ['Doanh nghiệp', 'Mạng lưới', 'Website KH', 'Email nhận', 'Ứng dụng chỉ định', 'Link Tracking Riêng', 'Bước hiện tại', 'Mở (Open)', 'Bấm link (Click)', 'Trạng thái', 'CRM'],
      rows: filteredEnrollments.map((e) => [
        e.companyName,
        `${e.networkCode || 'VC-ALL'} (${e.networkName || ''})`,
        e.customerWebsite || '',
        e.recipientEmail,
        e.appCode,
        buildTrackingClickPath(e),
        `Bước ${e.currentStep}/3`,
        String(e.openCount ?? 0),
        String(e.clickCount ?? 0),
        STATUS_META[e.status]?.label || e.status,
        e.syncedCrmTarget || ''
      ])
    };
  }, [activeTab, sequences, filteredEnrollments]);

  useVinaPageExport({
    title: exportPayload.title,
    onExportExcel: () => api.export.tableXlsx({ ...exportPayload, fileName: `${exportPayload.fileName}.xlsx` }),
    onExportPdf: () => api.export.tablePdf({ ...exportPayload, fileName: `${exportPayload.fileName}.pdf` })
  });

  // Handlers
  const openAuditDrawer = async (enrollment, instantEntry = null) => {
    setAuditState({
      open: true,
      title: `${enrollment.companyName}`,
      subtitle: `${enrollment.appCode} · ${enrollment.recipientEmail}`,
      entries: instantEntry ? [instantEntry] : []
    });
    try {
      const res = await api.b2bDrip.enrollmentEvents(enrollment.id);
      if (Array.isArray(res?.entries) && res.entries.length > 0) {
        setAuditState((prev) => ({ ...prev, entries: res.entries }));
      }
    } catch (err) {
      if (!instantEntry) {
        notify?.(err?.message || 'Không tải được lịch sử Audit Diff.', 'err');
      }
    }
  };

  const handleAdvanceStep = async (enrollment) => {
    setBusyId(enrollment.id);
    try {
      const res = await api.b2bDrip.advanceStep(enrollment.id);
      notify?.(res?.message || `Đã gửi bước tiếp theo cho ${enrollment.companyName}.`, 'ok');
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Không thể chạy bước tiếp theo.', 'err');
    } finally {
      setBusyId(null);
    }
  };

  const handleConfirmMarkReplied = async (e) => {
    e?.preventDefault();
    if (!replyModal?.enrollment) return;
    setReplyModal((prev) => ({ ...prev, busy: true }));
    try {
      const res = await api.b2bDrip.markReplied(replyModal.enrollment.id, {
        replyChannel: replyModal.replyChannel,
        replyNote: replyModal.replyNote
      });
      const updated = res?.enrollment || replyModal.enrollment;
      notify?.(res?.message || 'Đã kích hoạt Auto-Stop on Reply.', 'ok');
      setReplyModal(null);
      await loadAll(true);
      onAnyChange?.();
      if (res?.auditDiff) {
        openAuditDrawer(updated, res.auditDiff);
      }
    } catch (err) {
      notify?.(err?.message || 'Không thể đánh dấu phản hồi.', 'err');
      setReplyModal((prev) => (prev ? { ...prev, busy: false } : null));
    }
  };

  const handleUnsubscribe = async (enrollment) => {
    setBusyId(enrollment.id);
    try {
      const res = await api.b2bDrip.unsubscribe(enrollment.id, {
        replyNote: 'Người quản trị kích hoạt ngừng nhận tin theo yêu cầu NĐ 13/2023/NĐ-CP.'
      });
      notify?.(res?.message || 'Đã ngừng gửi theo NĐ 13/2023.', 'ok');
      await loadAll(true);
      onAnyChange?.();
      if (res?.auditDiff) {
        openAuditDrawer(res?.enrollment || enrollment, res.auditDiff);
      }
    } catch (err) {
      notify?.(err?.message || 'Không thể hủy đăng ký.', 'err');
    } finally {
      setBusyId(null);
    }
  };

  const handleBatchAdvance = async () => {
    const ids = Array.from(selectedIds);
    if (ids.length === 0) return;
    setBatchBusy(true);
    try {
      const res = await api.b2bDrip.batchAdvance(ids);
      notify?.(res?.message || `Đã chạy bước tiếp theo cho ${ids.length} khách hàng.`, 'ok');
      setSelectedIds(new Set());
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Chạy hàng loạt thất bại.', 'err');
    } finally {
      setBatchBusy(false);
    }
  };

  const handleSimulateTrack = async (enrollment, kind) => {
    setBusyId(enrollment.id);
    const netParam = encodeURIComponent(enrollment.networkCode || 'VC-ALL');
    try {
      if (kind === 'open') {
        await fetch(`/api/v1/b2b-drip/track/open/${enrollment.id}?net=${netParam}`, { cache: 'no-store' });
        notify?.(`Đã ghi nhận tín hiệu Mở Email (Open Pixel · ${enrollment.networkCode || 'VC-ALL'}) cho ${enrollment.companyName}.`, 'ok');
      } else {
        window.open(`/api/v1/b2b-drip/track/click/${enrollment.id}?net=${netParam}`, '_blank', 'noopener,noreferrer');
        notify?.(`Đã mở link tracking riêng ${enrollment.appCode} (${enrollment.networkCode || 'VC-ALL'}) cho ${enrollment.companyName}.`, 'ok');
      }
      setTimeout(() => {
        loadAll(true);
      }, 350);
    } catch (err) {
      notify?.(err?.message || 'Không thể ghi nhận tracking.', 'err');
    } finally {
      setBusyId(null);
    }
  };

  const handleCopyTrackingLink = async (enrollment) => {
    const fullUrl = buildFullTrackingClickUrl(enrollment);
    try {
      if (navigator?.clipboard?.writeText) {
        await navigator.clipboard.writeText(fullUrl);
      } else {
        const ta = document.createElement('textarea');
        ta.value = fullUrl;
        ta.setAttribute('readonly', '');
        ta.style.position = 'fixed';
        ta.style.opacity = '0';
        document.body.appendChild(ta);
        ta.select();
        document.execCommand('copy');
        document.body.removeChild(ta);
      }
      setCopiedId(enrollment.id);
      setTimeout(() => {
        setCopiedId((prev) => (prev === enrollment.id ? null : prev));
      }, 1800);
      notify?.(`Đã copy link tracking riêng của ${enrollment.companyName} (${enrollment.networkCode || 'VC-ALL'}).`, 'ok');
    } catch {
      notify?.(`Link tracking riêng: ${fullUrl}`, 'ok');
    }
  };

  const handleSyncEnrollmentCrm = async (enrollment, targetCrm) => {
    setBusyId(`crm-${enrollment.id}-${targetCrm}`);
    try {
      const res = await api.b2bDrip.syncCrm(enrollment.id, {
        targetCrm,
        note: enrollment.replyNote || `Đồng bộ từ Chuỗi Drip ${enrollment.appCode} (${enrollment.networkCode || 'VC-ALL'})`
      });
      setCrmState((prev) => ({ ...prev, [`${enrollment.id}-${targetCrm}`]: res.status }));
      notify?.(crmSyncToast(res, enrollment.companyName, targetCrm, lang), res.status === 'Synced' ? 'ok' : res.status === 'Failed' ? 'err' : 'info');
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || `Không thể đồng bộ sang ${targetCrm}.`, 'err');
    } finally {
      setBusyId(null);
    }
  };

  const handleToggleSequence = async (seq) => {
    setBusyId(`seq-${seq.id}`);
    try {
      const res = await api.b2bDrip.toggleSequence(seq.id);
      notify?.(res?.message || 'Đã cập nhật trạng thái chuỗi.', 'ok');
      await loadAll(true);
    } catch (err) {
      notify?.(err?.message || 'Không thể đổi trạng thái chuỗi.', 'err');
    } finally {
      setBusyId(null);
    }
  };

  const openEnrollModal = async (defaultSeqId = '') => {
    const firstActive = defaultSeqId || sequences.find((s) => s.isActive)?.id || sequences[0]?.id || '';
    setManualEnroll({ ...EMPTY_MANUAL_ENROLL, sequenceId: String(firstActive) });
    setPickLeadIds(new Set());
    setEnrollModalOpen(true);
    if (b2bLeads.length === 0) {
      try {
        const res = await api.leadFinder.leads();
        if (Array.isArray(res)) setB2bLeads(res);
      } catch (err) {
        console.warn('Không tải trước được danh sách B2B leads:', err);
        notify?.(err?.message || 'Không thể tải danh sách doanh nghiệp B2B để chọn.', 'err');
      }
    }
  };

  const handleSubmitEnroll = async (e) => {
    e.preventDefault();
    const seqId = Number(manualEnroll.sequenceId);
    if (!seqId) {
      notify?.('Vui lòng chọn kịch bản chuỗi 1-App.', 'err');
      return;
    }
    setEnrollBusy(true);
    try {
      let res;
      if (enrollMode === 'from-leads') {
        const ids = Array.from(pickLeadIds);
        if (ids.length === 0) {
          notify?.('Vui lòng chọn ít nhất 1 doanh nghiệp từ Phễu Săn khách B2B.', 'err');
          setEnrollBusy(false);
          return;
        }
        res = await api.b2bDrip.enroll({
          sequenceId: seqId,
          leadIds: ids,
          networkCode: leadsNetworkOverride || undefined
        });
      } else {
        if (!manualEnroll.companyName.trim() || !manualEnroll.recipientEmail.trim()) {
          notify?.('Vui lòng nhập Tên doanh nghiệp và Email nhận.', 'err');
          setEnrollBusy(false);
          return;
        }
        res = await api.b2bDrip.enroll({
          sequenceId: seqId,
          companyName: manualEnroll.companyName.trim(),
          taxCode: manualEnroll.taxCode.trim(),
          contactName: manualEnroll.contactName.trim(),
          recipientEmail: manualEnroll.recipientEmail.trim(),
          industry: manualEnroll.industry,
          customerWebsite: manualEnroll.customerWebsite.trim() || undefined,
          networkCode: manualEnroll.networkCode.trim() || undefined,
          networkName: manualEnroll.networkName.trim() || undefined
        });
      }
      notify?.(res?.message || 'Đã đưa khách vào chuỗi nhỏ giọt.', 'ok');
      setEnrollModalOpen(false);
      await loadAll(true);
      onAnyChange?.();
    } catch (err) {
      notify?.(err?.message || 'Không thể đưa khách vào chuỗi.', 'err');
    } finally {
      setEnrollBusy(false);
    }
  };

  const handleSubmitSequence = async (e) => {
    e.preventDefault();
    if (!seqForm.name.trim() || !seqForm.appCode.trim()) {
      notify?.('Vui lòng nhập tên chuỗi và chọn đúng 1 ứng dụng VinaCore.', 'err');
      return;
    }
    setSeqBusy(true);
    try {
      const res = await api.b2bDrip.createSequence({
        name: seqForm.name.trim(),
        appCode: seqForm.appCode.trim(),
        targetIndustry: seqForm.targetIndustry,
        isActive: true,
        step1DelayDays: Number(seqForm.step1DelayDays) || 0,
        step1Subject: seqForm.step1Subject.trim() || undefined,
        step1Body: seqForm.step1Body.trim() || undefined,
        step2DelayDays: Number(seqForm.step2DelayDays) || 3,
        step2Subject: seqForm.step2Subject.trim() || undefined,
        step2Body: seqForm.step2Body.trim() || undefined,
        step3DelayDays: Number(seqForm.step3DelayDays) || 7,
        step3Subject: seqForm.step3Subject.trim() || undefined,
        step3Body: seqForm.step3Body.trim() || undefined
      });
      notify?.(res?.message || 'Đã tạo chuỗi nhỏ giọt 1-App mới.', 'ok');
      setSeqModalOpen(false);
      setSeqForm(EMPTY_SEQ_FORM);
      await loadAll(true);
    } catch (err) {
      notify?.(err?.message || 'Không thể tạo chuỗi nhỏ giọt.', 'err');
    } finally {
      setSeqBusy(false);
    }
  };

  const toggleSelectRow = (id) => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });
  };

  const allOnPageSelected =
    pagedEnrollments.length > 0 && pagedEnrollments.every((e) => selectedIds.has(e.id));

  const toggleSelectPage = () => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (allOnPageSelected) {
        pagedEnrollments.forEach((e) => next.delete(e.id));
      } else {
        pagedEnrollments.forEach((e) => next.add(e.id));
      }
      return next;
    });
  };

  const kpiItems = useMemo(() => {
    const s = summary || {};
    return [
      {
        key: 'sequences',
        label: 'Chuỗi đang chạy',
        value: `${s.activeSequences ?? 0}/${s.totalSequences ?? sequences.length}`,
        subtext: '1 App chỉ định / chuỗi',
        tone: 'brand',
        onClick: () => onSelectSubView?.('drip-sequences')
      },
      {
        key: 'active',
        label: 'Khách đang nuôi dưỡng',
        value: String(s.nurturingCount ?? 0),
        subtext: `Tổng ${s.totalEnrollments ?? enrollments.length} DN trong phễu`,
        tone: 'info',
        active: activeTab === 'enrollments' && filterStatus === 'active',
        onClick: () => {
          onSelectSubView?.('drip-enrollments');
          setFilterStatus((prev) => (prev === 'active' ? 'all' : 'active'));
        }
      },
      {
        key: 'open',
        label: 'Tỷ lệ Mở (Open %)',
        value: `${s.openRatePct ?? 0}%`,
        delta: `${s.totalOpens ?? 0} lượt mở`,
        deltaType: 'up',
        tone: 'brand',
        active: activeTab === 'enrollments' && filterStatus === 'engaged',
        onClick: () => {
          onSelectSubView?.('drip-enrollments');
          setFilterStatus((prev) => (prev === 'engaged' ? 'all' : 'engaged'));
        }
      },
      {
        key: 'click',
        label: 'Tỷ lệ Click Link (%)',
        value: `${s.clickRatePct ?? 0}%`,
        delta: `${s.totalClicks ?? 0} lượt bấm`,
        deltaType: 'up',
        tone: 'warning',
        onClick: () => {
          onSelectSubView?.('drip-enrollments');
          setFilterStatus('engaged');
        }
      },
      {
        key: 'reply',
        label: 'Tỷ lệ Phản hồi (Reply %)',
        value: `${s.replyRatePct ?? 0}%`,
        delta: `${s.repliedCount ?? 0} tự dừng`,
        deltaType: 'up',
        subtext: 'Auto-Stop on Reply',
        tone: 'success',
        active: activeTab === 'enrollments' && filterStatus === 'replied_stopped',
        onClick: () => {
          onSelectSubView?.('drip-enrollments');
          setFilterStatus((prev) => (prev === 'replied_stopped' ? 'all' : 'replied_stopped'));
        }
      }
    ];
  }, [summary, sequences.length, enrollments.length, activeTab, filterStatus, onSelectSubView]);

  const currentFiltersObj = useMemo(
    () => ({
      q: searchQ,
      sequenceId: filterSequenceId,
      network: filterNetwork,
      status: filterStatus === 'all' ? '' : filterStatus
    }),
    [searchQ, filterSequenceId, filterNetwork, filterStatus]
  );

  const selectedAppPreview = useMemo(() => {
    const found = appCatalog.find((c) => c.appCode === seqForm.appCode);
    if (found) return found;
    const slug = String(seqForm.appCode || 'minidms').toLowerCase().replace(/[^a-z0-9]/g, '');
    return {
      appCode: seqForm.appCode,
      displayName: `${seqForm.appCode} — VinaCore`,
      liveUrl: `https://vinacore-${slug}.vercel.app`
    };
  }, [appCatalog, seqForm.appCode]);

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 16, minWidth: 0, maxWidth: '100%' }}>
      {/* Header Banner */}
      <div
        className="card"
        style={{
          margin: 0,
          display: 'flex',
          flexWrap: 'wrap',
          justifyContent: 'space-between',
          alignItems: 'center',
          gap: 12
        }}
      >
        <div style={{ minWidth: 0, flex: '1 1 320px' }}>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
            <h1 style={{ margin: 0, fontSize: 19, fontWeight: 800 }}>
              Chuỗi Email Nhỏ giọt B2B (Drip Sequence 1-App)
            </h1>
            <span className="badge primary">Tự dừng khi khách phản hồi</span>
            <span className={`badge ${summary?.brevoConfigured ? 'success' : 'info'}`}>
              {summary?.brevoConfigured ? 'Brevo API Trực tiếp' : 'Chưa cấu hình Brevo: email sẽ không được gửi'}
            </span>
          </div>
          <p className="muted" style={{ margin: '6px 0 0', fontSize: 13 }}>
            Mỗi chuỗi chỉ giới thiệu <strong>đúng 1 ứng dụng VinaCore</strong> kèm link live{' '}
            <code>vinacore-*.vercel.app</code> theo nhịp <strong>Ngày 0 → +3 → +7</strong>. Tự động khóa gửi ngay khi{' '}
            <strong>Khách phản hồi (Auto-Stop)</strong> hoặc <strong>Hủy theo NĐ 13/2023/NĐ-CP</strong>.
          </p>
        </div>

        <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
          {onOpenLeadFinder && (
            <button
              type="button"
              className="btn ghost sm"
              onClick={onOpenLeadFinder}
              title="Mở Phễu Săn khách B2B để quét hoặc đồng bộ CRM"
            >
              <Icon name="target" size={14} />
              <span>Phễu Săn khách B2B</span>
            </button>
          )}
          <button
            type="button"
            className="btn ghost sm"
            onClick={() => setSeqModalOpen(true)}
          >
            <Icon name="plus" size={14} />
            <span>Tạo chuỗi 1-App mới</span>
          </button>
          <button
            type="button"
            className="btn sm"
            onClick={() => openEnrollModal()}
          >
            <Icon name="users" size={14} />
            <span>Đưa khách vào chuỗi</span>
          </button>
        </div>
      </div>

      {/* KPI Strip (@vinacore/ui-kit) */}
      <VinaKpiStrip items={kpiItems} loading={loading && !summary} />

      {/* 2 Crisp Tabs */}
      <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', borderBottom: '1px solid var(--border, #e2e8f0)', paddingBottom: 10 }}>
        <button
          type="button"
          className={`btn sm ${activeTab === 'enrollments' ? '' : 'ghost'}`}
          onClick={() => onSelectSubView?.('drip-enrollments')}
        >
          <Icon name="users" size={14} />
          <span>Khách hàng đang nuôi dưỡng (Open/Click/Reply)</span>
          <span className="badge" style={{ marginLeft: 4 }}>{enrollments.length}</span>
        </button>
        <button
          type="button"
          className={`btn sm ${activeTab === 'sequences' ? '' : 'ghost'}`}
          onClick={() => onSelectSubView?.('drip-sequences')}
        >
          <Icon name="mail" size={14} />
          <span>Kịch bản Chuỗi Nhỏ giọt theo từng App</span>
          <span className="badge" style={{ marginLeft: 4 }}>{sequences.length}</span>
        </button>
      </div>

      {/* TAB 1: ENROLLMENTS (OPEN / CLICK / REPLY + AUTO-STOP) */}
      {activeTab === 'enrollments' && (
        <div style={{ display: 'flex', flexDirection: 'column', gap: 12, minWidth: 0 }}>
          <VinaSavedViewsBar
            appCode="personalopshub"
            screenKey="b2b-drip-enrollments"
            currentFilters={currentFiltersObj}
            defaultViews={BUILTIN_SAVED_VIEWS}
            allLabel="Tất cả khách"
            saveButtonLabel="Lưu phân khúc"
            onApplyView={(f) => {
              setSearchQ(f?.q || '');
              setFilterSequenceId(f?.sequenceId || '');
              setFilterNetwork(f?.network || '');
              setFilterStatus(f?.status || 'all');
            }}
            onResetFilters={() => {
              setSearchQ('');
              setFilterSequenceId('');
              setFilterNetwork('');
              setFilterStatus('all');
            }}
          />

          <VinaListToolbar
            searchValue={searchQ}
            onSearchChange={setSearchQ}
            searchPlaceholder="Tìm doanh nghiệp, website, mạng lưới, email, MST hoặc app..."
            filters={[
              { key: 'all', label: 'Tất cả', count: enrollments.length, active: filterStatus === 'all', onClick: () => setFilterStatus('all') },
              { key: 'active', label: 'Đang nuôi dưỡng', count: enrollments.filter((e) => e.status === 'active').length, active: filterStatus === 'active', onClick: () => setFilterStatus('active') },
              { key: 'replied_stopped', label: 'Đã phản hồi (Auto-Stop)', count: enrollments.filter((e) => e.status === 'replied_stopped').length, active: filterStatus === 'replied_stopped', onClick: () => setFilterStatus('replied_stopped') },
              { key: 'completed', label: 'Hoàn tất 3 bước', count: enrollments.filter((e) => e.status === 'completed').length, active: filterStatus === 'completed', onClick: () => setFilterStatus('completed') },
              { key: 'unsubscribed', label: 'Hủy NĐ 13', count: enrollments.filter((e) => e.status === 'unsubscribed').length, active: filterStatus === 'unsubscribed', onClick: () => setFilterStatus('unsubscribed') }
            ]}
            extra={
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', alignItems: 'center' }}>
                <select
                  className="input"
                  value={filterNetwork}
                  onChange={(e) => setFilterNetwork(e.target.value)}
                  aria-label="Lọc theo mạng lưới VinaCore"
                  style={{ minWidth: 165, maxWidth: '100%', height: 36, fontSize: 13 }}
                >
                  <option value="">Tất cả mạng lưới</option>
                  {networkCatalog.map((n) => (
                    <option key={n.networkCode} value={n.networkCode}>
                      {n.networkCode} · {n.networkName}
                    </option>
                  ))}
                </select>
                <select
                  className="input"
                  value={filterSequenceId}
                  onChange={(e) => setFilterSequenceId(e.target.value)}
                  aria-label="Lọc theo chuỗi 1-App"
                  style={{ minWidth: 175, maxWidth: '100%', height: 36, fontSize: 13 }}
                >
                  <option value="">Tất cả chuỗi 1-App</option>
                  {sequences.map((s) => (
                    <option key={s.id} value={String(s.id)}>
                      [{s.appCode}] {s.name}
                    </option>
                  ))}
                </select>
              </div>
            }
            primaryAction={{
              label: 'Đưa khách vào chuỗi',
              onClick: () => openEnrollModal()
            }}
          />

          {loading ? (
            <VinaSkeletonTable rows={6} columns={7} />
          ) : filteredEnrollments.length === 0 ? (
            <VinaEmptyState
              title="Không có khách hàng phù hợp bộ lọc"
              description="Thử xóa bộ lọc hiện tại hoặc đưa thêm doanh nghiệp từ Phễu Săn khách B2B vào chuỗi nhỏ giọt."
              action={{ label: '+ Đưa khách vào chuỗi', onClick: () => openEnrollModal() }}
              secondaryAction={{
                label: 'Đặt lại bộ lọc',
                onClick: () => {
                  setSearchQ('');
                  setFilterSequenceId('');
                  setFilterNetwork('');
                  setFilterStatus('all');
                }
              }}
            />
          ) : (
            <div className="card" style={{ margin: 0, padding: 0, overflow: 'hidden' }}>
              <div className="table-wrap" style={{ overflowX: 'auto', maxWidth: '100%' }}>
                <table className="table" style={{ width: '100%', minWidth: 960 }}>
                  <thead>
                    <tr>
                      <th style={{ width: 38, textAlign: 'center' }}>
                        <input
                          type="checkbox"
                          checked={allOnPageSelected}
                          onChange={toggleSelectPage}
                          aria-label="Chọn tất cả trang này"
                        />
                      </th>
                      <th>Doanh nghiệp · Website · Mạng lưới</th>
                      <th>Chuỗi · Link Tracking Riêng · App Đích</th>
                      <th>Tiến độ 3 bước</th>
                      <th>Theo dõi Open / Click</th>
                      <th>Trạng thái &amp; CRM</th>
                      <th style={{ textAlign: 'right' }}>Thao tác</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedEnrollments.map((row) => {
                      const meta = STATUS_META[row.status] || { label: row.status, cls: 'secondary' };
                      const isBlocked = row.replied || row.unsubscribed || row.currentStep >= 3 || row.status !== 'active';
                      const isRowBusy = busyId === row.id;
                      const trackPath = buildTrackingClickPath(row);

                      return (
                        <tr key={row.id} data-testid="b2b-drip-enrollment-row">
                          <td style={{ textAlign: 'center' }}>
                            <input
                              type="checkbox"
                              checked={selectedIds.has(row.id)}
                              onChange={() => toggleSelectRow(row.id)}
                              aria-label={`Chọn ${row.companyName}`}
                            />
                          </td>
                          <td style={{ minWidth: 230 }}>
                            <div style={{ display: 'flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
                              <span style={{ fontWeight: 700, fontSize: 13.5 }}>{row.companyName}</span>
                              <span
                                className="badge info"
                                style={{ fontSize: 10.5, padding: '1px 6px' }}
                                title={row.networkName || 'Mạng lưới VinaCore'}
                                data-testid="b2b-drip-network-badge"
                              >
                                {row.networkCode || 'VC-ALL'}
                              </span>
                            </div>
                            <div className="muted" style={{ fontSize: 12, wordBreak: 'break-word' }}>
                              {row.recipientEmail}
                              {row.taxCode ? ` · MST ${row.taxCode}` : ''}
                            </div>
                            <div style={{ fontSize: 11.5, marginTop: 2, display: 'flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
                              <span className="muted" style={{ fontWeight: 600 }}>Web KH:</span>
                              {row.customerWebsite ? (
                                <a
                                  href={row.customerWebsite}
                                  target="_blank"
                                  rel="noreferrer"
                                  style={{ color: '#0369a1', fontWeight: 600, textDecoration: 'underline', wordBreak: 'break-all' }}
                                  data-testid="b2b-drip-customer-website"
                                >
                                  {shortHost(row.customerWebsite)}
                                </a>
                              ) : (
                                <span className="muted">Chưa có website</span>
                              )}
                            </div>
                            {row.contactName ? (
                              <div className="muted" style={{ fontSize: 11.5 }}>{row.contactName}</div>
                            ) : null}
                            {row.replyNote ? (
                              <div
                                style={{
                                  marginTop: 4,
                                  fontSize: 11.5,
                                  padding: '4px 8px',
                                  borderRadius: 6,
                                  background: row.replied ? 'rgba(16,185,129,0.1)' : 'rgba(239,68,68,0.08)',
                                  color: row.replied ? '#047857' : '#b91c1c'
                                }}
                              >
                                {row.replyNote}
                              </div>
                            ) : null}
                          </td>
                          <td style={{ minWidth: 250 }}>
                            <div style={{ display: 'flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
                              <span className="badge primary">{row.appCode}</span>
                              {!row.sequenceIsActive && <span className="badge warning">Chuỗi tạm dừng</span>}
                            </div>
                            <div style={{ fontSize: 12.5, fontWeight: 600, marginTop: 3 }}>{row.sequenceName}</div>
                            <div
                              style={{
                                marginTop: 4,
                                display: 'flex',
                                alignItems: 'center',
                                gap: 6,
                                flexWrap: 'wrap',
                                padding: '4px 7px',
                                borderRadius: 6,
                                background: 'rgba(0,112,60,0.06)',
                                border: '1px solid rgba(0,112,60,0.2)'
                              }}
                            >
                              <a
                                href={trackPath}
                                target="_blank"
                                rel="noreferrer"
                                className="mono"
                                style={{ fontSize: 11, color: 'var(--vc-brand)', fontWeight: 700, textDecoration: 'underline', wordBreak: 'break-all' }}
                                title={`Link tracking riêng của ${row.companyName} (${row.networkCode || 'VC-ALL'}) -> chuyển hướng về ${row.appLiveUrl}`}
                                data-testid="b2b-drip-unique-tracking-link"
                              >
                                {trackPath}
                              </a>
                              <button
                                type="button"
                                className="btn ghost xs"
                                style={{ padding: '2px 7px', fontSize: 11 }}
                                onClick={() => handleCopyTrackingLink(row)}
                                data-testid="b2b-drip-copy-tracking-btn"
                                title="Sao chép link tracking riêng để dán vào email/Zalo"
                              >
                                {copiedId === row.id ? '✓ Đã copy' : 'Copy link riêng'}
                              </button>
                            </div>
                            <div className="muted" style={{ fontSize: 11, marginTop: 3, wordBreak: 'break-all' }}>
                              App đích:{' '}
                              <a
                                href={row.appLiveUrl}
                                target="_blank"
                                rel="noreferrer"
                                style={{ color: '#475569', textDecoration: 'underline' }}
                              >
                                {shortHost(row.appLiveUrl)}
                              </a>
                            </div>
                          </td>
                          <td>
                            <StepProgressPills
                              currentStep={row.currentStep}
                              replied={row.replied}
                              unsubscribed={row.unsubscribed}
                            />
                            <div className="muted" style={{ fontSize: 11.5, marginTop: 4 }}>
                              {row.lastSentAtUtc
                                ? `Gửi gần nhất: ${fmtDate(row.lastSentAtUtc)}`
                                : 'Chưa gửi Bước 1'}
                            </div>
                          </td>
                          <td>
                            <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
                              <span className={`badge ${row.openCount > 0 ? 'primary' : 'secondary'}`} title="Số lần mở email">
                                Mở: {row.openCount}
                              </span>
                              <span className={`badge ${row.clickCount > 0 ? 'success' : 'secondary'}`} title="Số lần bấm link ứng dụng">
                                Click: {row.clickCount}
                              </span>
                            </div>
                            <div style={{ display: 'flex', gap: 6, marginTop: 5, flexWrap: 'wrap' }}>
                              <button
                                type="button"
                                className="btn ghost xs"
                                disabled={isRowBusy}
                                onClick={() => handleSimulateTrack(row, 'open')}
                                title="Gọi pixel /api/v1/b2b-drip/track/open/{id}"
                              >
                                + Test Mở
                              </button>
                              <button
                                type="button"
                                className="btn ghost xs"
                                disabled={isRowBusy}
                                onClick={() => handleSimulateTrack(row, 'click')}
                                title="Gọi redirect /api/v1/b2b-drip/track/click/{id}"
                              >
                                + Test Click
                              </button>
                            </div>
                          </td>
                          <td>
                            <span className={`badge ${meta.cls}`}>{meta.label}</span>
                            {row.syncedCrmTarget ? (
                              <div style={{ marginTop: 4 }}>
                                <span className="badge success" style={{ fontSize: 10.5, padding: '1px 6px' }}>
                                  CRM: {row.syncedCrmTarget}
                                </span>
                              </div>
                            ) : null}
                            {['MiniCSKH', 'MiniDMS'].map((t) => {
                              const st = crmState[`${row.id}-${t}`];
                              return st && st !== 'Synced' ? (
                                <div key={t} style={{ marginTop: 4 }} role="status" data-no-translate="true">
                                  <span className={`badge ${crmSyncTone(st)}`} style={{ fontSize: 10.5, padding: '1px 6px' }}>{t}: {crmSyncLabel(st, lang)}</span>
                                </div>
                              ) : null;
                            })}
                            {row.repliedAtUtc ? (
                              <div className="muted" style={{ fontSize: 11, marginTop: 4 }}>
                                Dừng lúc: {fmtDate(row.repliedAtUtc)}
                              </div>
                            ) : row.nextSendAtUtc && row.status === 'active' ? (
                              <div className="muted" style={{ fontSize: 11, marginTop: 4 }}>
                                Kế tiếp: {fmtDate(row.nextSendAtUtc)}
                              </div>
                            ) : null}
                          </td>
                          <td style={{ textAlign: 'right' }}>
                            <div style={{ display: 'inline-flex', gap: 5, flexWrap: 'wrap', justifyContent: 'flex-end', maxWidth: 260 }}>
                              <button
                                type="button"
                                className="btn xs"
                                disabled={isBlocked || isRowBusy || !row.sequenceIsActive}
                                onClick={() => handleAdvanceStep(row)}
                                title={
                                  row.replied
                                    ? 'Đã tự dừng do khách phản hồi (Auto-Stop on Reply)'
                                    : row.unsubscribed
                                      ? 'Khách đã hủy theo NĐ 13/2023'
                                      : row.currentStep >= 3
                                        ? 'Đã gửi đủ 3 bước'
                                        : `Chạy Bước ${row.currentStep + 1}/3 (${row.appCode})`
                                }
                              >
                                {isRowBusy ? '...' : `Chạy B${Math.min(3, row.currentStep + 1)}`}
                              </button>
                              {!row.replied && !row.unsubscribed && (
                                <button
                                  type="button"
                                  className="btn ghost xs"
                                  disabled={isRowBusy}
                                  onClick={() =>
                                    setReplyModal({
                                      enrollment: row,
                                      replyChannel: 'Email',
                                      replyNote: `Khách phản hồi quan tâm ${row.appCode}, hẹn lịch trải nghiệm 10 phút.`,
                                      busy: false
                                    })
                                  }
                                  title="Đánh dấu khách đã phản hồi để kích hoạt Auto-Stop ngay lập tức"
                                >
                                  Đã phản hồi
                                </button>
                              )}
                              {!row.unsubscribed && !row.replied && (
                                <button
                                  type="button"
                                  className="btn ghost xs"
                                  disabled={isRowBusy}
                                  onClick={() => handleUnsubscribe(row)}
                                  title="Ngừng nhận tin theo Nghị định 13/2023/NĐ-CP"
                                >
                                  Hủy NĐ 13
                                </button>
                              )}
                              <button
                                type="button"
                                className="btn ghost xs"
                                disabled={busyId === `crm-${row.id}-MiniCSKH`}
                                onClick={() => handleSyncEnrollmentCrm(row, 'MiniCSKH')}
                                title="Đồng bộ khách hàng từ Chuỗi Drip sang MiniCSKH"
                                data-testid="b2b-drip-sync-cskh-btn"
                              >
                                {busyId === `crm-${row.id}-MiniCSKH` ? '...' : crmState[`${row.id}-MiniCSKH`] === 'Failed' ? crmSyncButton('Failed', 'CSKH', lang) : '→ CSKH'}
                              </button>
                              <button
                                type="button"
                                className="btn ghost xs"
                                disabled={busyId === `crm-${row.id}-MiniDMS`}
                                onClick={() => handleSyncEnrollmentCrm(row, 'MiniDMS')}
                                title="Đồng bộ khách hàng từ Chuỗi Drip sang MiniDMS"
                                data-testid="b2b-drip-sync-dms-btn"
                              >
                                {busyId === `crm-${row.id}-MiniDMS` ? '...' : crmState[`${row.id}-MiniDMS`] === 'Failed' ? crmSyncButton('Failed', 'DMS', lang) : '→ DMS'}
                              </button>
                              <button
                                type="button"
                                className="btn ghost xs"
                                onClick={() => openAuditDrawer(row)}
                                title="Xem lịch sử thay đổi Audit Diff"
                              >
                                Audit
                              </button>
                            </div>
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>

              <PaginationBar
                page={page}
                pageSize={pageSize}
                totalItems={filteredEnrollments.length}
                onPageChange={setPage}
                onPageSizeChange={(sz) => {
                  setPageSize(sz);
                  setPage(1);
                }}
                itemLabel="khách hàng"
              />
            </div>
          )}

          {/* Floating Bulk Bar (@vinacore/ui-kit) */}
          <VinaFloatingBulkBar
            selectedCount={selectedIds.size}
            totalCount={filteredEnrollments.length}
            unitLabel="khách hàng"
            onSelectAll={() => setSelectedIds(new Set(filteredEnrollments.map((e) => e.id)))}
            onClearSelection={() => setSelectedIds(new Set())}
            actions={[
              {
                key: 'batch-advance',
                label: 'Chạy bước tiếp theo hàng loạt',
                variant: 'primary',
                loading: batchBusy,
                loadingLabel: 'Đang chạy chuỗi...',
                onClick: handleBatchAdvance
              }
            ]}
          />
        </div>
      )}

      {/* TAB 2: SEQUENCES (SINGLE-APP 3-STEP PLAYBOOKS) */}
      {activeTab === 'sequences' && (
        <div style={{ display: 'flex', flexDirection: 'column', gap: 14, minWidth: 0 }}>
          <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(310px, 1fr))', gap: 14 }}>
            {sequences.map((seq) => (
              <div
                key={seq.id}
                className="card"
                style={{
                  margin: 0,
                  display: 'flex',
                  flexDirection: 'column',
                  gap: 12,
                  borderTop: `3px solid ${seq.isActive ? '#00703c' : '#94a3b8'}`
                }}
              >
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'flex-start', gap: 10 }}>
                  <div style={{ minWidth: 0 }}>
                    <div style={{ display: 'flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
                      <span className="badge primary">{seq.appCode}</span>
                      <span className="badge secondary">{seq.targetIndustry}</span>
                      <span className={`badge ${seq.isActive ? 'success' : 'warning'}`}>
                        {seq.isActive ? 'Đang chạy' : 'Tạm dừng'}
                      </span>
                    </div>
                    <h3 style={{ margin: '6px 0 4px', fontSize: 15.5, fontWeight: 800 }}>{seq.name}</h3>
                    <a
                      href={seq.appLiveUrl}
                      target="_blank"
                      rel="noreferrer"
                      style={{ fontSize: 12.5, color: 'var(--vc-brand)', fontWeight: 600, wordBreak: 'break-all' }}
                    >
                      {seq.appLiveUrl}
                    </a>
                  </div>

                  <button
                    type="button"
                    className={`btn xs ${seq.isActive ? 'ghost' : ''}`}
                    disabled={busyId === `seq-${seq.id}`}
                    onClick={() => handleToggleSequence(seq)}
                  >
                    {seq.isActive ? 'Tạm dừng' : 'Bật lại'}
                  </button>
                </div>

                {/* Sequence Live Metrics */}
                <div
                  style={{
                    display: 'grid',
                    gridTemplateColumns: 'repeat(4, minmax(0, 1fr))',
                    gap: 6,
                    padding: 10,
                    borderRadius: 10,
                    background: 'rgba(15,23,42,0.03)',
                    border: '1px solid rgba(148,163,184,0.2)'
                  }}
                >
                  <div>
                    <div className="muted" style={{ fontSize: 11 }}>Đang chạy</div>
                    <strong className="tnum" style={{ fontSize: 15 }}>{seq.nurturingCount ?? 0}</strong>
                  </div>
                  <div>
                    <div className="muted" style={{ fontSize: 11 }}>Open %</div>
                    <strong className="tnum" style={{ fontSize: 15, color: '#00703c' }}>{seq.openRatePct ?? 0}%</strong>
                  </div>
                  <div>
                    <div className="muted" style={{ fontSize: 11 }}>Click %</div>
                    <strong className="tnum" style={{ fontSize: 15, color: '#0284c7' }}>{seq.clickRatePct ?? 0}%</strong>
                  </div>
                  <div>
                    <div className="muted" style={{ fontSize: 11 }}>Reply %</div>
                    <strong className="tnum" style={{ fontSize: 15, color: '#059669' }}>{seq.replyRatePct ?? 0}%</strong>
                  </div>
                </div>

                {/* 3 Concise Steps */}
                <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                  {[
                    { step: 1, day: `Ngày ${seq.step1DelayDays}`, title: 'Giới thiệu gọn 1 App + Link live', sub: seq.step1Subject },
                    { step: 2, day: `Ngày +${seq.step2DelayDays}`, title: 'Case study / 1 màn hình giải quyết nỗi đau (nếu chưa reply)', sub: seq.step2Subject },
                    { step: 3, day: `Ngày +${seq.step3DelayDays}`, title: 'Mời demo 10 phút + ưu đãi (tự dừng ngay khi Reply / NĐ 13)', sub: seq.step3Subject }
                  ].map((st) => (
                    <div
                      key={st.step}
                      style={{
                        padding: '8px 10px',
                        borderRadius: 8,
                        border: '1px solid rgba(148,163,184,0.25)',
                        background: '#fff'
                      }}
                    >
                      <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8, fontSize: 11.5 }}>
                        <strong style={{ color: '#00703c' }}>Bước {st.step} · {st.day}</strong>
                        <span className="muted">{st.title}</span>
                      </div>
                      <div style={{ fontSize: 12.5, marginTop: 3, fontWeight: 600 }}>{st.sub}</div>
                    </div>
                  ))}
                </div>

                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 8, marginTop: 'auto', paddingTop: 4 }}>
                  <span className="muted" style={{ fontSize: 11.5 }}>
                    Chuẩn NĐ 13/2023 · Auto-Stop on Reply
                  </span>
                  <div style={{ display: 'flex', gap: 6 }}>
                    <button
                      type="button"
                      className="btn ghost xs"
                      onClick={() => {
                        setFilterSequenceId(String(seq.id));
                        onSelectSubView?.('drip-enrollments');
                      }}
                    >
                      Xem khách ({seq.enrolledCount ?? 0})
                    </button>
                    <button
                      type="button"
                      className="btn xs"
                      onClick={() => openEnrollModal(String(seq.id))}
                    >
                      + Thêm khách
                    </button>
                  </div>
                </div>
              </div>
            ))}
          </div>
        </div>
      )}

      {/* AUDIT DIFF DRAWER (@vinacore/ui-kit) */}
      <VinaAuditDiffDrawer
        open={auditState.open}
        onClose={() => setAuditState((prev) => ({ ...prev, open: false }))}
        title={auditState.title || 'Lịch sử Chuỗi Email B2B'}
        subtitle={auditState.subtitle}
        entries={auditState.entries}
        fieldLabels={AUDIT_FIELD_LABELS}
      />

      {/* MARK REPLIED (AUTO-STOP ON REPLY) MODAL */}
      {replyModal && (
        <div
          className="modal-backdrop"
          style={{
            position: 'fixed',
            inset: 0,
            background: 'rgba(15,23,42,0.55)',
            zIndex: 1100,
            display: 'grid',
            placeItems: 'center',
            padding: 12
          }}
          onClick={() => !replyModal.busy && setReplyModal(null)}
        >
          <div
            className="card"
            style={{ width: '100%', maxWidth: 'min(500px, calc(100vw - 24px))', maxHeight: '90dvh', overflowY: 'auto', margin: 0 }}
            onClick={(e) => e.stopPropagation()}
          >
            <h3 style={{ margin: '0 0 6px', fontSize: 17, fontWeight: 800 }}>
              Xác nhận Khách phản hồi · Tự dừng Chuỗi (Auto-Stop)
            </h3>
            <p className="muted" style={{ margin: '0 0 12px', fontSize: 13 }}>
              Doanh nghiệp: <strong>{replyModal.enrollment.companyName}</strong> ({replyModal.enrollment.appCode}).
              Hệ thống sẽ lập tức khóa tất cả các bước email tiếp theo và lưu nhật ký Audit Diff.
            </p>
            <form onSubmit={handleConfirmMarkReplied} style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
              <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                <span>Kênh khách phản hồi</span>
                <select
                  className="input"
                  value={replyModal.replyChannel}
                  onChange={(e) => setReplyModal((prev) => ({ ...prev, replyChannel: e.target.value }))}
                  style={{ fontSize: 16 }}
                >
                  <option value="Email">Trả lời Email trực tiếp</option>
                  <option value="Zalo">Nhắn Zalo / OA</option>
                  <option value="Điện thoại">Gọi Hotline</option>
                </select>
              </label>
              <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                <span>Nội dung phản hồi / Lịch hẹn demo</span>
                <textarea
                  className="input"
                  rows={3}
                  value={replyModal.replyNote}
                  onChange={(e) => setReplyModal((prev) => ({ ...prev, replyNote: e.target.value }))}
                  style={{ fontSize: 16 }}
                  required
                />
              </label>
              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, marginTop: 6 }}>
                <button type="button" className="btn ghost sm" disabled={replyModal.busy} onClick={() => setReplyModal(null)}>
                  Hủy
                </button>
                <button type="submit" className="btn sm" disabled={replyModal.busy}>
                  {replyModal.busy ? 'Đang khóa chuỗi...' : 'Xác nhận phản hồi & Tự dừng'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* ENROLL LEADS MODAL */}
      {enrollModalOpen && (
        <div
          className="modal-backdrop"
          style={{
            position: 'fixed',
            inset: 0,
            background: 'rgba(15,23,42,0.55)',
            zIndex: 1100,
            display: 'grid',
            placeItems: 'center',
            padding: 12
          }}
          onClick={() => !enrollBusy && setEnrollModalOpen(false)}
        >
          <div
            className="card"
            style={{ width: '100%', maxWidth: 'min(580px, calc(100vw - 24px))', maxHeight: '90dvh', overflowY: 'auto', margin: 0 }}
            onClick={(e) => e.stopPropagation()}
          >
            <h3 style={{ margin: '0 0 8px', fontSize: 17, fontWeight: 800 }}>Đưa Doanh nghiệp B2B vào Chuỗi Nhỏ giọt</h3>

            <div style={{ display: 'flex', gap: 8, marginBottom: 12, flexWrap: 'wrap' }}>
              <button
                type="button"
                className={`btn xs ${enrollMode === 'manual' ? '' : 'ghost'}`}
                onClick={() => setEnrollMode('manual')}
              >
                Nhập nhanh Doanh nghiệp
              </button>
              <button
                type="button"
                className={`btn xs ${enrollMode === 'from-leads' ? '' : 'ghost'}`}
                onClick={() => setEnrollMode('from-leads')}
              >
                Chọn từ Phễu Săn khách B2B ({b2bLeads.length})
              </button>
            </div>

            <form onSubmit={handleSubmitEnroll} style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
              <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                <span>Chọn Chuỗi 1-App mục tiêu *</span>
                <select
                  className="input"
                  value={manualEnroll.sequenceId}
                  onChange={(e) => setManualEnroll((prev) => ({ ...prev, sequenceId: e.target.value }))}
                  style={{ fontSize: 16 }}
                  required
                >
                  <option value="">-- Chọn chuỗi --</option>
                  {sequences.map((s) => (
                    <option key={s.id} value={String(s.id)}>
                      [{s.appCode}] {s.name} {s.isActive ? '' : '(Tạm dừng)'}
                    </option>
                  ))}
                </select>
              </label>

              {enrollMode === 'manual' ? (
                <>
                  <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                    <span>Tên Doanh nghiệp *</span>
                    <input
                      className="input"
                      value={manualEnroll.companyName}
                      onChange={(e) => setManualEnroll((prev) => ({ ...prev, companyName: e.target.value }))}
                      placeholder="VD: Công ty CP Ô tô Hưng Thịnh 3S"
                      style={{ fontSize: 16 }}
                      required
                    />
                  </label>
                  <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 10 }}>
                    <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                      <span>Email liên hệ công khai *</span>
                      <input
                        className="input"
                        type="email"
                        value={manualEnroll.recipientEmail}
                        onChange={(e) => setManualEnroll((prev) => ({ ...prev, recipientEmail: e.target.value }))}
                        placeholder="sales@doanhnghiep.vn"
                        style={{ fontSize: 16 }}
                        required
                      />
                    </label>
                    <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                      <span>Người liên hệ</span>
                      <input
                        className="input"
                        value={manualEnroll.contactName}
                        onChange={(e) => setManualEnroll((prev) => ({ ...prev, contactName: e.target.value }))}
                        placeholder="Anh/Chị Trưởng phòng..."
                        style={{ fontSize: 16 }}
                      />
                    </label>
                  </div>
                  <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 10 }}>
                    <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                      <span>Mã số thuế</span>
                      <input
                        className="input"
                        value={manualEnroll.taxCode}
                        onChange={(e) => setManualEnroll((prev) => ({ ...prev, taxCode: e.target.value }))}
                        placeholder="0109xxxxxx"
                        style={{ fontSize: 16 }}
                      />
                    </label>
                    <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                      <span>Ngành nghề</span>
                      <select
                        className="input"
                        value={manualEnroll.industry}
                        onChange={(e) => setManualEnroll((prev) => ({ ...prev, industry: e.target.value }))}
                        style={{ fontSize: 16 }}
                      >
                        {INDUSTRIES.map((ind) => (
                          <option key={ind} value={ind}>{ind}</option>
                        ))}
                      </select>
                    </label>
                  </div>
                  <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(200px, 1fr))', gap: 10 }}>
                    <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                      <span>Website doanh nghiệp</span>
                      <input
                        className="input"
                        value={manualEnroll.customerWebsite}
                        onChange={(e) => setManualEnroll((prev) => ({ ...prev, customerWebsite: e.target.value }))}
                        placeholder="https://doanhnghiep.vn"
                        style={{ fontSize: 16 }}
                      />
                    </label>
                    <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                      <span>Mạng lưới VinaCore (Multi-Network)</span>
                      <select
                        className="input"
                        value={manualEnroll.networkCode}
                        onChange={(e) => setManualEnroll((prev) => ({ ...prev, networkCode: e.target.value }))}
                        style={{ fontSize: 16 }}
                      >
                        {networkCatalog.map((n) => (
                          <option key={n.networkCode} value={n.networkCode}>
                            {n.networkCode} · {n.networkName}
                          </option>
                        ))}
                      </select>
                    </label>
                  </div>
                </>
              ) : (
                <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                  <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                    <span>Mạng lưới áp dụng (Multi-Network)</span>
                    <select
                      className="input"
                      value={leadsNetworkOverride}
                      onChange={(e) => setLeadsNetworkOverride(e.target.value)}
                      style={{ fontSize: 16 }}
                    >
                      <option value="">Tự động gán theo Tỉnh/MST từng doanh nghiệp</option>
                      {networkCatalog.map((n) => (
                        <option key={n.networkCode} value={n.networkCode}>
                          {n.networkCode} · {n.networkName}
                        </option>
                      ))}
                    </select>
                  </label>
                  <div
                    style={{
                      maxHeight: 220,
                      overflowY: 'auto',
                      border: '1px solid rgba(148,163,184,0.3)',
                      borderRadius: 8,
                      padding: 8,
                      display: 'flex',
                      flexDirection: 'column',
                      gap: 6
                    }}
                  >
                    {b2bLeads.length === 0 ? (
                      <div className="muted" style={{ fontSize: 13, padding: 10 }}>
                        Chưa có doanh nghiệp nào trong Phễu Săn khách B2B.
                      </div>
                    ) : (
                      b2bLeads.slice(0, 30).map((lead) => (
                        <label
                          key={lead.id}
                          style={{
                            display: 'flex',
                            alignItems: 'center',
                            gap: 8,
                            fontSize: 13,
                            padding: '6px 8px',
                            borderRadius: 6,
                            background: pickLeadIds.has(lead.id) ? 'rgba(0,112,60,0.08)' : 'transparent',
                            cursor: 'pointer'
                          }}
                        >
                          <input
                            type="checkbox"
                            checked={pickLeadIds.has(lead.id)}
                            onChange={() =>
                              setPickLeadIds((prev) => {
                                const next = new Set(prev);
                                if (next.has(lead.id)) next.delete(lead.id);
                                else next.add(lead.id);
                                return next;
                              })
                            }
                          />
                          <div style={{ minWidth: 0, flex: 1 }}>
                            <div style={{ fontWeight: 600 }}>
                              {lead.companyName}{' '}
                              {lead.networkCode ? (
                                <span className="badge info" style={{ fontSize: 10, padding: '1px 5px' }}>{lead.networkCode}</span>
                              ) : null}
                            </div>
                            <div className="muted" style={{ fontSize: 11.5 }}>
                              {lead.publicEmail || 'Chưa có email'} · {lead.website ? shortHost(lead.website) : 'Chưa có web'} · Đề xuất: {lead.primaryApp || 'MiniCSKH'}
                            </div>
                          </div>
                        </label>
                      ))
                    )}
                  </div>
                </div>
              )}

              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, marginTop: 6 }}>
                <button type="button" className="btn ghost sm" disabled={enrollBusy} onClick={() => setEnrollModalOpen(false)}>
                  Đóng
                </button>
                <button type="submit" className="btn sm" disabled={enrollBusy}>
                  {enrollBusy ? 'Đang đưa vào chuỗi...' : 'Đưa vào chuỗi'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}

      {/* CREATE SEQUENCE MODAL */}
      {seqModalOpen && (
        <div
          className="modal-backdrop"
          style={{
            position: 'fixed',
            inset: 0,
            background: 'rgba(15,23,42,0.55)',
            zIndex: 1100,
            display: 'grid',
            placeItems: 'center',
            padding: 12
          }}
          onClick={() => !seqBusy && setSeqModalOpen(false)}
        >
          <div
            className="card"
            style={{ width: '100%', maxWidth: 'min(620px, calc(100vw - 24px))', maxHeight: '90dvh', overflowY: 'auto', margin: 0 }}
            onClick={(e) => e.stopPropagation()}
          >
            <h3 style={{ margin: '0 0 6px', fontSize: 17, fontWeight: 800 }}>
              Tạo Kịch bản Chuỗi Nhỏ giọt cho Đúng 1 Ứng dụng
            </h3>
            <p className="muted" style={{ margin: '0 0 12px', fontSize: 12.5 }}>
              Để trống nội dung bước nếu muốn hệ thống tự sinh mẫu ngắn gọn chuẩn 1-App kèm link{' '}
              <code>{selectedAppPreview.liveUrl}</code> và chân trang NĐ 13/2023.
            </p>

            <form onSubmit={handleSubmitSequence} style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
              <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                <span>Tên kịch bản chuỗi *</span>
                <input
                  className="input"
                  value={seqForm.name}
                  onChange={(e) => setSeqForm((prev) => ({ ...prev, name: e.target.value }))}
                  placeholder="VD: Chuỗi bán MiniService cho Gara & Xưởng dịch vụ"
                  style={{ fontSize: 16 }}
                  required
                />
              </label>

              <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(220px, 1fr))', gap: 10 }}>
                <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                  <span>1 Ứng dụng VinaCore chỉ định *</span>
                  <select
                    className="input"
                    value={seqForm.appCode}
                    onChange={(e) => setSeqForm((prev) => ({ ...prev, appCode: e.target.value }))}
                    style={{ fontSize: 16 }}
                  >
                    {(appCatalog.length > 0
                      ? appCatalog
                      : [
                          { appCode: 'MiniDMS', displayName: 'MiniDMS' },
                          { appCode: 'QinvoiceLite', displayName: 'QinvoiceLite' },
                          { appCode: 'MiniWMS', displayName: 'MiniWMS' },
                          { appCode: 'MiniCSKH', displayName: 'MiniCSKH' },
                          { appCode: 'MiniService', displayName: 'MiniService' },
                          { appCode: 'MiniContract', displayName: 'MiniContract' }
                        ]
                    ).map((a) => (
                      <option key={a.appCode} value={a.appCode}>
                        {a.appCode} — {a.displayName}
                      </option>
                    ))}
                  </select>
                </label>

                <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                  <span>Ngành mục tiêu</span>
                  <select
                    className="input"
                    value={seqForm.targetIndustry}
                    onChange={(e) => setSeqForm((prev) => ({ ...prev, targetIndustry: e.target.value }))}
                    style={{ fontSize: 16 }}
                  >
                    {INDUSTRIES.map((ind) => (
                      <option key={ind} value={ind}>{ind}</option>
                    ))}
                  </select>
                </label>
              </div>

              <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                <span>Bước 1 (Ngày 0) — Tiêu đề giới thiệu gọn 1 App</span>
                <input
                  className="input"
                  value={seqForm.step1Subject}
                  onChange={(e) => setSeqForm((prev) => ({ ...prev, step1Subject: e.target.value }))}
                  placeholder={`[${seqForm.appCode}] Giới thiệu nhanh ${seqForm.appCode} cho {{CompanyName}}`}
                  style={{ fontSize: 16 }}
                />
              </label>

              <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                <span>Bước 2 (Ngày +3) — Tiêu đề Case Study / Ảnh màn hình</span>
                <input
                  className="input"
                  value={seqForm.step2Subject}
                  onChange={(e) => setSeqForm((prev) => ({ ...prev, step2Subject: e.target.value }))}
                  placeholder={`[Case Study ${seqForm.appCode}] Màn hình thực tế xử lý điểm nghẽn`}
                  style={{ fontSize: 16 }}
                />
              </label>

              <label style={{ display: 'flex', flexDirection: 'column', gap: 4, fontSize: 13 }}>
                <span>Bước 3 (Ngày +7) — Tiêu đề Mời demo 10 phút + Ưu đãi</span>
                <input
                  className="input"
                  value={seqForm.step3Subject}
                  onChange={(e) => setSeqForm((prev) => ({ ...prev, step3Subject: e.target.value }))}
                  placeholder={`[Demo 10 phút] Trải nghiệm ${seqForm.appCode} cho {{CompanyName}}`}
                  style={{ fontSize: 16 }}
                />
              </label>

              <div style={{ display: 'flex', justifyContent: 'flex-end', gap: 8, marginTop: 6 }}>
                <button type="button" className="btn ghost sm" disabled={seqBusy} onClick={() => setSeqModalOpen(false)}>
                  Hủy
                </button>
                <button type="submit" className="btn sm" disabled={seqBusy}>
                  {seqBusy ? 'Đang tạo chuỗi...' : 'Tạo chuỗi 1-App'}
                </button>
              </div>
            </form>
          </div>
        </div>
      )}
    </div>
  );
}
