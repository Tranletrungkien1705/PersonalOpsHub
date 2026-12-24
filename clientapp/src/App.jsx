import React, { useCallback, useEffect, useMemo, useState } from 'react';
import { TOP_TABS } from './components/Topbar';
import CommandPalette from './components/CommandPalette';
import PrivacyModal from './components/PrivacyModal';
import Tt78XmlPreviewModal from './components/Tt78XmlPreviewModal';
import Toast from './components/Toast';
import Icon from './components/Icons';
import DashboardPage from './pages/DashboardPage';
import JobsPage from './pages/JobsPage';
import PartTimeEmailPage from './pages/PartTimeEmailPage';
import WorkflowsPage from './pages/WorkflowsPage';
import SuppliersSourcingPage from './pages/SuppliersSourcingPage';
import UtilitiesPage from './pages/UtilitiesPage';
import FinancePipelinePage from './pages/FinancePipelinePage';
import LeadFinderPage from './pages/LeadFinderPage';
import B2bDripPage from './pages/B2bDripPage';
import AutomationRulesPage from './pages/AutomationRulesPage';
import CloudInfraPage from './pages/CloudInfraPage';
import HotWebAppsPage from './pages/HotWebAppsPage';
import PulseSubscriptionsPage from './pages/PulseSubscriptionsPage';
import EssPortalPage from './pages/EssPortalPage';
import { WorkflowDetailPage, FinanceDealDetailPage } from './pages/OpsDetailPages';
import { api } from './api/client';
import './vinacore-ui/styles/vinacore-responsive.css';
import {
  VinaCopilotDrawer,
  VinaLanguageSwitcher,
  VinaNotifBell,
  VinaPageExportProvider,
  VinaRowDetailHost,
  useVinaPageExportContext
} from './vinacore-ui';
import { VinaSkyTopbar } from './vinacore-ui/components/VinaSkyTopbar.jsx';

const GUEST_SESSION = { authenticated: false, email: null, displayName: null, role: null, authProvider: null };

// Only tabular / report / voucher screens may show page-level export buttons.
const EXPORT_SUBVIEWS = new Set([
  'suppliers', 'arbitrage', 'pnl-ledger',
  'cashflow-bi', 'contract-pipeline', 'alert-rules', 'pulses',
  'scheduler', 'logs',
  'job-radar', 'email-campaigns', 'contacts-templates',
  'orders', 'wf-logs', 'sku-profit', 'studio',
  'leads', 'campaigns', 'automation-rules',
  'drip-enrollments', 'drip-sequences',
  'radar', 'watchlist', 'ess-portal'
]);
const TT78_SUBVIEWS = new Set(['pnl-ledger', 'orders']);
const SSO_REGISTER_URL = 'https://minisso-pw2f.onrender.com/register';

function parseLeadFinderSubView(pathname = '') {
  if (/^\/(automation-rules|sla-policies)(?=$|\/|\?|#)/i.test(pathname)) return 'automation-rules';
  const m = /^\/lead-finder(?:\/([^/?#]+))?(?=$|\/|\?|#)/i.exec(pathname);
  if (!m) return null;
  const sub = (m[1] || 'scanner').toLowerCase();
  return ['scanner', 'leads', 'kanban', 'campaigns', 'automation-rules'].includes(sub) ? sub : 'scanner';
}

function parseB2bDripSubView(pathname = '') {
  const m = /^\/b2b-drip(?:\/([^/?#]+))?(?=$|\/|\?|#)/i.exec(pathname);
  if (!m) return null;
  const sub = (m[1] || 'enrollments').toLowerCase();
  return sub === 'sequences' || sub === 'drip-sequences' ? 'drip-sequences' : 'drip-enrollments';
}

function parseEmailStudioSubView(pathname = '') {
  const m = /^\/email-studio(?:\/([^/?#]+))?(?=$|\/|\?|#)/i.exec(pathname);
  if (!m) return null;
  const sub = (m[1] || 'email-campaigns').toLowerCase();
  return sub === 'contacts' || sub === 'contacts-templates' ? 'contacts-templates' : 'email-campaigns';
}

function parseRadarRoute(pathname = '') {
  if (/^\/ess(?=$|\/|\?|#)/i.test(pathname)) return { tab: 'ess', sub: 'ess-portal' };
  if (/^\/bi\/pulses(?=$|\/|\?|#)/i.test(pathname)) return { tab: 'dashboard', sub: 'pulses' };
  if (/^\/cloud-infra(?=$|\/|\?|#)/i.test(pathname)) return { tab: 'cloud-infra', sub: 'radar' };
  if (/^\/hot-webapps(?=$|\/|\?|#)/i.test(pathname)) return { tab: 'hot-webapps', sub: 'watchlist' };
  if (/^\/free-apis(?=$|\/|\?|#)/i.test(pathname)) return { tab: 'utilities', sub: 'free-apis' };
  return null;
}

function parseSnapshotTokenFromUrl() {
  if (typeof window === 'undefined') return '';
  if (!/^\/bi\/snapshot/i.test(window.location.pathname)) return '';
  try {
    return new URLSearchParams(window.location.search).get('token') || '';
  } catch {
    return '';
  }
}

function parseDetailRoute(pathname = '') {
  const wfMatch = /^\/workflows\/([^/?#]+)/i.exec(pathname);
  if (wfMatch) return { kind: 'workflow', code: decodeURIComponent(wfMatch[1]) };
  const dealMatch = /^\/finance\/deals\/([^/?#]+)/i.exec(pathname);
  if (dealMatch) return { kind: 'deal', id: decodeURIComponent(dealMatch[1]) };
  return null;
}

function AppContent() {
  const { exportConfig } = useVinaPageExportContext();
  const [exportBusy, setExportBusy] = useState('');
  const [detailRoute, setDetailRoute] = useState(() => parseDetailRoute(typeof window !== 'undefined' ? window.location.pathname : ''));
  const [activeTab, setActiveTab] = useState(() => {
    const pathname = typeof window !== 'undefined' ? window.location.pathname : '';
    const radar = parseRadarRoute(pathname);
    if (radar) return radar.tab;
    if (parseB2bDripSubView(pathname)) return 'b2b-drip';
    if (parseLeadFinderSubView(pathname)) return 'lead-finder';
    if (parseEmailStudioSubView(pathname)) return 'parttime-email';
    const r = parseDetailRoute(pathname);
    if (r?.kind === 'workflow') return 'workflows';
    if (r?.kind === 'deal') return 'finance';
    return 'sourcing';
  });
  const [subView, setSubView] = useState(() => {
    const pathname = typeof window !== 'undefined' ? window.location.pathname : '';
    const radar = parseRadarRoute(pathname);
    if (radar) return radar.sub;
    const dripSub = parseB2bDripSubView(pathname);
    if (dripSub) return dripSub;
    const lfSub = parseLeadFinderSubView(pathname);
    if (lfSub) return lfSub;
    const emailSub = parseEmailStudioSubView(pathname);
    if (emailSub) return emailSub;
    const r = parseDetailRoute(pathname);
    if (r?.kind === 'workflow') return 'studio';
    if (r?.kind === 'deal') return 'contract-pipeline';
    return 'suppliers';
  });
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false);
  const [cmdOpen, setCmdOpen] = useState(false);
  const [ssoError, setSsoError] = useState(() => {
    try {
      return new URLSearchParams(window.location.search).get('sso_error') || '';
    } catch {
      return '';
    }
  });
  const [privacyOpen, setPrivacyOpen] = useState(false);
  const [globalTt78Open, setGlobalTt78Open] = useState(false);
  const [mobileNavOpen, setMobileNavOpen] = useState(false);
  const [toasts, setToasts] = useState([]);
  const [health, setHealth] = useState({ provider: 'SQLite', dbConnected: true, dbReady: true });
  const [session, setSession] = useState(GUEST_SESSION);
  const [ssoSession, setSsoSession] = useState(null);
  const [authChecked, setAuthChecked] = useState(false);
  const [dashData, setDashData] = useState(null);
  const [dashFailed, setDashFailed] = useState(false);
  const [pendingAiVideo, setPendingAiVideo] = useState(null);
  const [snapshotToken] = useState(() => parseSnapshotTokenFromUrl());
  const [publicSnapshot, setPublicSnapshot] = useState({ loading: false, data: null, error: '' });

  const isAdmin = Boolean(session?.authenticated);

  const notify = useCallback((message, type = 'ok') => {
    const id = `${Date.now()}-${Math.random()}`;
    setToasts((prev) => [...prev, { id, message, type }]);
    setTimeout(() => {
      setToasts((prev) => prev.filter((t) => t.id !== id));
    }, 4500);
  }, []);

  const handleOpenAiVideo = useCallback((detail) => {
    if (!detail || typeof detail !== 'object') return;
    setMobileNavOpen(false);
    setActiveTab('sourcing');
    setSubView('video-studio');
    setPendingAiVideo({
      ...detail,
      requestId: `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`
    });
    notify('Đang mở AI Video Studio và tự động render video .webm cho bạn...', 'ok');
  }, [notify]);

  async function refreshDashboard(forceAdmin = isAdmin) {
    try {
      const h = await api.health();
      if (h) setHealth(h);
      if (!forceAdmin) {
        return { h, d: null };
      }
      const d = await api.dashboard();
      if (d) setDashData(d);
      setDashFailed(false);
      return { h, d };
    } catch (err) {
      setDashFailed(true);
      notify(err.message, 'err');
      return null;
    }
  }

  useEffect(() => {
    let cancelled = false;
    let timerId = null;

    async function pollHealth(attempt, authenticatedFlag) {
      if (cancelled) return;
      try {
        const h = await api.health();
        if (cancelled) return;
        if (h) setHealth(h);
        if (h?.dbReady === true) {
          if (authenticatedFlag) {
            const d = await api.dashboard();
            if (!cancelled && d) setDashData(d);
          if (!cancelled) setDashFailed(!d);
          }
          return;
        }
      } catch {
        if (cancelled) return;
      }

      if (attempt < 15) {
        timerId = setTimeout(() => pollHealth(attempt + 1, authenticatedFlag), 2000);
      }
    }

    async function init() {
      const sp = new URLSearchParams(window.location.search);
      const ssoErr = sp.get('sso_error');
      if (ssoErr) {
        setSsoError(ssoErr);
        sp.delete('sso_error');
        const qs = sp.toString();
        window.history.replaceState({}, '', `${window.location.pathname}${qs ? `?${qs}` : ''}${window.location.hash}`);
      }
      try {
        const [sess, sso, h] = await Promise.all([
          api.getSession(),
          api.getSsoSession().catch(() => null),
          api.health()
        ]);
        if (cancelled) return;
        const resolvedSession = sess && sess.authenticated
          ? { ...sess, tenant: sess.tenant || sso?.tenant }
          : (sso?.authenticated
            ? { authenticated: true, email: sso.email, displayName: sso.name, role: sso.roles?.[0] || 'Admin', tenant: sso.tenant, authProvider: 'MiniSSO' }
            : GUEST_SESSION);
        setSsoSession(sso);
        setSession(resolvedSession);
        setAuthChecked(true);
        if (h) setHealth(h);

        if (resolvedSession.authenticated) {
          if (window.location.pathname === '/') { setActiveTab('dashboard'); setSubView('overview'); }
          const d = await api.dashboard().catch(() => null);
          if (!cancelled && d) setDashData(d);
          if (!cancelled) setDashFailed(!d);
        } else {
          setDashData(null);
          setActiveTab('sourcing');
          setSubView('suppliers');
        }

        if (h && h.dbReady === false) {
          timerId = setTimeout(() => pollHealth(1, Boolean(resolvedSession.authenticated)), 2000);
        }
      } catch {
        if (cancelled) return;
        setSession(GUEST_SESSION);
        setAuthChecked(true);
      }
    }

    init();

    return () => {
      cancelled = true;
      if (timerId) clearTimeout(timerId);
    };
  }, []);

  useEffect(() => {
    function onKeyDown(e) {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        setCmdOpen((v) => !v);
      }
    }
    function onUnauthorized() {
      setSession((prev) => {
        if (prev?.authenticated) {
          notify('Phiên quản trị đã hết hạn, vui lòng đăng nhập lại.', 'err');
        }
        return GUEST_SESSION;
      });
      setDashData(null);
      setActiveTab((prevTab) => (prevTab === 'sourcing' ? prevTab : 'sourcing'));
      setAuthChecked(true);
    }
    function onOpenAiVideoEvent(e) {
      if (e?.detail) {
        handleOpenAiVideo(e.detail);
      }
    }
    window.addEventListener('keydown', onKeyDown);
    window.addEventListener('ops:unauthorized', onUnauthorized);
    window.addEventListener('personalops:open-ai-video', onOpenAiVideoEvent);
    function onPopState() {
      const radar = parseRadarRoute(window.location.pathname);
      if (radar) {
        setDetailRoute(null);
        setActiveTab(radar.tab);
        setSubView(radar.sub);
        return;
      }
      const lfSub = parseLeadFinderSubView(window.location.pathname);
      if (lfSub) {
        setDetailRoute(null);
        setActiveTab('lead-finder');
        setSubView(lfSub);
        return;
      }
      const dripSub = parseB2bDripSubView(window.location.pathname);
      if (dripSub) {
        setDetailRoute(null);
        setActiveTab('b2b-drip');
        setSubView(dripSub);
        return;
      }
      const emailSub = parseEmailStudioSubView(window.location.pathname);
      if (emailSub) {
        setDetailRoute(null);
        setActiveTab('parttime-email');
        setSubView(emailSub);
        return;
      }
      const next = parseDetailRoute(window.location.pathname);
      setDetailRoute(next);
      if (next?.kind === 'workflow') {
        setActiveTab('workflows');
        setSubView('studio');
      } else if (next?.kind === 'deal') {
        setActiveTab('finance');
        setSubView('contract-pipeline');
      } else if (window.location.pathname === '/' || window.location.pathname === '') {
        setActiveTab('sourcing');
        setSubView('suppliers');
      }
    }
    window.addEventListener('popstate', onPopState);
    return () => {
      window.removeEventListener('keydown', onKeyDown);
      window.removeEventListener('ops:unauthorized', onUnauthorized);
      window.removeEventListener('personalops:open-ai-video', onOpenAiVideoEvent);
      window.removeEventListener('popstate', onPopState);
    };
  }, [handleOpenAiVideo]);

  const kpis = dashData?.kpis || {};

  const subMenus = useMemo(() => ({
    dashboard: {
      title: 'Tổng quan Điều hành',
      items: [
        { id: 'overview', label: 'Bảng điều khiển', iconName: 'dashboard' },
        { id: 'pulses', label: 'BI Pulse & Cảnh báo Ngưỡng', iconName: 'zap' },
        { id: 'launchpad', label: 'Chạy nhanh 1 chạm', iconName: 'zap', count: (kpis.activeJobs || 0) + (kpis.activeWorkflows || 0) }
      ]
    },
    'lead-finder': {
      title: 'Săn khách B2B · VinaCore',
      items: [
        { id: 'scanner', label: 'Quét tìm Doanh nghiệp B2B', iconName: 'search' },
        { id: 'leads', label: 'Danh sách Khách hàng Tiềm năng', iconName: 'users', count: kpis.b2bLeadsCount },
        { id: 'kanban', label: 'Phễu Bán phần mềm (Kanban)', iconName: 'layers' },
        { id: 'campaigns', label: 'Chiến dịch & Nhật ký Tiếp cận', iconName: 'mail', count: kpis.b2bOutreachCount },
        { id: 'automation-rules', label: 'Quy tắc SLA & Tự động hóa', iconName: 'zap' }
      ]
    },
    'b2b-drip': {
      title: 'Chuỗi Email B2B · 1-App Drip',
      items: [
        { id: 'drip-enrollments', label: 'Khách hàng đang nuôi dưỡng (Open/Click/Reply)', iconName: 'users' },
        { id: 'drip-sequences', label: 'Kịch bản Chuỗi Nhỏ giọt theo từng App', iconName: 'mail' }
      ]
    },
    finance: {
      title: 'Tài chính & Pipeline',
      items: [
        { id: 'cashflow-bi', label: 'Thu Chi & Runway BI', iconName: 'wallet', count: kpis.cashflowCount },
        { id: 'contract-pipeline', label: 'Pipeline Hợp đồng 6 Chặng', iconName: 'briefcase', count: kpis.pipelineDealsCount },
        { id: 'alert-rules', label: 'Quy tắc Cảnh báo & SLA', iconName: 'alertTriangle', count: kpis.alertRulesCount }
      ]
    },
    ess: {
      title: 'Nhân sự, Ca trực & ESS',
      items: [
        { id: 'ess-portal', label: 'Cổng ESS, Phép & Khóa Chi trả', iconName: 'users' }
      ]
    },
    jobs: {
      title: 'Quản lý Job Cá nhân',
      items: [
        { id: 'scheduler', label: 'Lập lịch & Danh sách Job', iconName: 'clock', count: kpis.totalJobs },
        { id: 'logs', label: 'Lịch sử thực thi', iconName: 'history', count: kpis.totalJobRuns },
        { id: 'macro', label: 'Quét Kinh tế Vĩ mô', iconName: 'globe' }
      ]
    },
    'parttime-email': {
      title: 'Việc làm & Email',
      items: [
        { id: 'job-radar', label: 'Radar Việc Part-time', iconName: 'briefcase', count: kpis.totalLeads },
        { id: 'email-campaigns', label: 'Chiến dịch Email', iconName: 'mail', count: kpis.emailLogsCount },
        { id: 'contacts-templates', label: 'Danh bạ & Mẫu Email', iconName: 'users', count: kpis.contactsCount }
      ]
    },
    workflows: {
      title: 'Bán hàng TMĐT',
      items: [
        { id: 'studio', label: 'Studio Bán hàng TMĐT', iconName: 'gitBranch', count: kpis.activeWorkflows },
        { id: 'sku-profit', label: 'Danh mục SKU & Lãi ròng', iconName: 'package' },
        { id: 'orders', label: 'Đơn hàng Đa kênh', iconName: 'shoppingBag', count: kpis.pendingOrders },
        { id: 'wf-logs', label: 'Nhật ký chạy tự động', iconName: 'listChecks', count: kpis.totalWorkflowRuns }
      ]
    },
    sourcing: {
      title: 'Nguồn hàng & Vận hành',
      items: [
        { id: 'suppliers', label: 'NCC Uy tín & Mạnh/Yếu', iconName: 'store', count: kpis.suppliersCount || 117 },
        { id: 'arbitrage', label: 'Phá vỡ Giá vốn & 15 Ngành', iconName: 'trendingUp' },
        { id: 'pnl-ledger', label: 'P&L Thuế, Kho & Bản đồ', iconName: 'calculator' },
        { id: 'playbooks', label: 'Nghiệp vụ, Luật & 35 App', iconName: 'shieldCheck', count: 12 },
        { id: 'market-ops', label: 'Quét thị trường & Quy trình SKU', iconName: 'zap' },
        { id: 'video-studio', label: 'Kịch bản & Render Video', iconName: 'play' },
        { id: 'validation-14d', label: 'Kế hoạch Test 14 Ngày', iconName: 'listChecks' }
      ]
    },
    'cloud-infra': {
      title: 'Hạ tầng Cloud Free & Giá rẻ',
      items: [
        { id: 'radar', label: 'So sánh Nền tảng & Combo RAM-First', iconName: 'cloud', count: kpis.cloudInfraCount || 28 }
      ]
    },
    'hot-webapps': {
      title: 'Radar Web/App Hot & UX Mượt',
      items: [
        { id: 'watchlist', label: 'Quét GitHub & Kho Mẫu VinaCore', iconName: 'flame', count: kpis.hotWebAppsCount || 18 }
      ]
    },
    utilities: {
      title: 'Tiện ích & API Free',
      items: [
        { id: 'free-apis', label: 'Kho API Miễn phí ($0)', iconName: 'key', count: 12 },
        { id: 'notes', label: 'Ghi chú cá nhân', iconName: 'stickyNote' }
      ]
    }
  }), [kpis]);

  function navigateDetail(path) {
    const next = parseDetailRoute(path);
    setMobileNavOpen(false);
    setDetailRoute(next);
    if (next?.kind === 'workflow') {
      setActiveTab('workflows');
      setSubView('studio');
    } else if (next?.kind === 'deal') {
      setActiveTab('finance');
      setSubView('contract-pipeline');
    }
    if (typeof window !== 'undefined' && window.location.pathname !== path) {
      window.history.pushState({}, '', path);
    }
  }

  function handleSelectTab(tabId, targetSub) {
    setMobileNavOpen(false);
    if (!isAdmin) return;
    setDetailRoute(null);
    const defaultSub = subMenus[tabId]?.items[0]?.id || 'suppliers';
    const nextSub = targetSub || defaultSub;
    const nextPath = tabId === 'lead-finder'
      ? (nextSub === 'automation-rules' ? '/automation-rules' : nextSub === 'scanner' ? '/lead-finder' : `/lead-finder/${nextSub}`)
      : tabId === 'b2b-drip'
        ? (nextSub === 'drip-sequences' ? '/b2b-drip/sequences' : '/b2b-drip')
        : tabId === 'parttime-email'
          ? (nextSub === 'email-campaigns' ? '/email-studio' : nextSub === 'contacts-templates' ? '/email-studio/contacts' : '/')
          : tabId === 'cloud-infra'
            ? '/cloud-infra'
            : tabId === 'hot-webapps'
              ? '/hot-webapps'
              : tabId === 'ess'
                ? '/ess'
                : tabId === 'dashboard' && nextSub === 'pulses'
                  ? '/bi/pulses'
                  : tabId === 'utilities' && nextSub === 'free-apis'
                    ? '/free-apis'
                    : '/';
    if (typeof window !== 'undefined' && window.location.pathname !== nextPath) {
      window.history.pushState({}, '', nextPath);
    }
    setActiveTab(tabId);
    setSubView(nextSub);
  }

  async function handleLogout() {
    let ssoLogoutUrl = null;
    try {
      await api.logout();
      const ssoOut = await api.ssoLogout().catch(() => null);
      if ((session?.authProvider === 'MiniSSO' || ssoSession?.authenticated) && ssoOut?.ssoLogoutUrl) {
        ssoLogoutUrl = ssoOut.ssoLogoutUrl;
      }
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
    setSession(GUEST_SESSION);
    setSsoSession((prev) => prev ? { ...prev, authenticated: false, name: null, email: null, roles: [] } : null);
    setDashData(null);
    setActiveTab('sourcing');
    setSubView('suppliers');
    if (ssoLogoutUrl) {
      window.location.assign(ssoLogoutUrl);
      return;
    }
    notify('Đã đăng xuất tài khoản quản trị.', 'ok');
  }

  async function handleTriggerExport(kind) {
    if (exportBusy) return;
    const fn = kind === 'xlsx' ? exportConfig?.onExportExcel : exportConfig?.onExportPdf;
    if (!fn) {
      notify(`Màn hình "${activeSubLabel}" đang tải dữ liệu để xuất ${kind.toUpperCase()}.`, 'err');
      return;
    }
    setExportBusy(kind);
    try {
      await fn();
      notify(`Đã xuất ${kind === 'xlsx' ? 'Excel (.xlsx)' : 'PDF (.pdf)'}: ${exportConfig?.title || activeSubLabel}`, 'ok');
    } catch (err) {
      notify(err?.message || 'Xuất tệp thất bại.', 'err');
    } finally {
      setExportBusy('');
    }
  }

  const commands = useMemo(() => {
    const publicCommands = [
      { id: 'cmd-src-suppliers', label: 'NCC Uy tín & Mạnh/Yếu (117 SKU)', hint: 'Nguồn hàng & Vận hành', iconName: 'store', action: () => handleSelectTab('sourcing', 'suppliers') },
      { id: 'cmd-src-arbitrage', label: 'Phá vỡ Giá vốn & 15 Ngành hàng', hint: 'Nguồn hàng & Vận hành', iconName: 'trendingUp', action: () => handleSelectTab('sourcing', 'arbitrage') },
      { id: 'cmd-src-pnl', label: 'P&L Lô hàng, 7 Chế độ Thuế 2026 & Bản đồ GPS', hint: 'Nguồn hàng & Vận hành', iconName: 'calculator', action: () => handleSelectTab('sourcing', 'pnl-ledger') },
      { id: 'cmd-src-playbooks', label: '12 Playbook Nghiệp vụ, Luật & 35 App (MiniHTC/MiniService)', hint: 'Nguồn hàng & Vận hành', iconName: 'shieldCheck', action: () => handleSelectTab('sourcing', 'playbooks') },
      { id: 'cmd-src-scanner', label: 'Quét thị trường & 4 quy trình SKU', hint: 'Nguồn hàng & Vận hành', iconName: 'zap', action: () => handleSelectTab('sourcing', 'market-ops') },
      { id: 'cmd-src-video', label: 'Studio Kịch bản & Render Video 9:16 (.webm)', hint: 'Nguồn hàng & Vận hành', iconName: 'play', action: () => handleSelectTab('sourcing', 'video-studio') },
      { id: 'cmd-src-14d', label: 'Kế hoạch Test 14 Ngày', hint: 'Nguồn hàng & Vận hành', iconName: 'listChecks', action: () => handleSelectTab('sourcing', 'validation-14d') }
    ];

    if (!isAdmin) return publicCommands;

    return [
      { id: 'cmd-dash', label: 'Bảng điều khiển Tổng quan', hint: 'Tổng quan', iconName: 'dashboard', action: () => handleSelectTab('dashboard', 'overview') },
      { id: 'cmd-bi-pulses', label: 'BI Scheduled Pulse & Cảnh báo Ngưỡng (/bi/pulses)', hint: 'Tổng quan', iconName: 'zap', action: () => handleSelectTab('dashboard', 'pulses') },
      { id: 'cmd-ess', label: 'Cổng ESS, Phép, Ca trực & Khóa Chi trả (/ess)', hint: 'Nhân sự & ESS', iconName: 'users', action: () => handleSelectTab('ess', 'ess-portal') },
      { id: 'cmd-b2b-scan', label: 'Quét tìm Doanh nghiệp B2B VinaCore', hint: 'Săn khách B2B', iconName: 'target', action: () => handleSelectTab('lead-finder', 'scanner') },
      { id: 'cmd-b2b-leads', label: 'Danh sách Khách hàng Tiềm năng B2B', hint: 'Săn khách B2B', iconName: 'users', action: () => handleSelectTab('lead-finder', 'leads') },
      { id: 'cmd-b2b-kanban', label: 'Phễu Bán phần mềm VinaCore (Kanban)', hint: 'Săn khách B2B', iconName: 'layers', action: () => handleSelectTab('lead-finder', 'kanban') },
      { id: 'cmd-b2b-camp', label: 'Chiến dịch Email Brevo & Nhật ký CRM', hint: 'Săn khách B2B', iconName: 'mail', action: () => handleSelectTab('lead-finder', 'campaigns') },
      { id: 'cmd-b2b-auto', label: 'Quy tắc Tự động hóa CRM & Leo thang SLA (/automation-rules)', hint: 'Săn khách B2B', iconName: 'zap', action: () => handleSelectTab('lead-finder', 'automation-rules') },
      { id: 'cmd-b2b-drip-enrollments', label: 'Chuỗi Email B2B · Khách hàng đang nuôi dưỡng (/b2b-drip)', hint: 'Chuỗi Email B2B', iconName: 'mail', action: () => handleSelectTab('b2b-drip', 'drip-enrollments') },
      { id: 'cmd-b2b-drip-sequences', label: 'Chuỗi Email B2B · Kịch bản 1-App (Ngày 0/+3/+7)', hint: 'Chuỗi Email B2B', iconName: 'layers', action: () => handleSelectTab('b2b-drip', 'drip-sequences') },
      { id: 'cmd-cashflow', label: 'Thu Chi Đa nguồn & Runway BI', hint: 'Tài chính & Pipeline', iconName: 'wallet', action: () => handleSelectTab('finance', 'cashflow-bi') },
      { id: 'cmd-pipeline', label: 'Pipeline Hợp đồng Freelance (Lead → Paid)', hint: 'Tài chính & Pipeline', iconName: 'briefcase', action: () => handleSelectTab('finance', 'contract-pipeline') },
      { id: 'cmd-alerts', label: 'Quy tắc Cảnh báo Ngưỡng & SLA Job', hint: 'Tài chính & Pipeline', iconName: 'alertTriangle', action: () => handleSelectTab('finance', 'alert-rules') },
      { id: 'cmd-launch', label: 'Chạy nhanh 1 chạm (Launchpad)', hint: 'Tổng quan', iconName: 'zap', action: () => handleSelectTab('dashboard', 'launchpad') },
      { id: 'cmd-jobs', label: 'Lập lịch & Danh sách Job', hint: 'Quản lý Job', iconName: 'clock', action: () => handleSelectTab('jobs', 'scheduler') },
      { id: 'cmd-job-logs', label: 'Lịch sử thực thi Job', hint: 'Quản lý Job', iconName: 'history', action: () => handleSelectTab('jobs', 'logs') },
      { id: 'cmd-macro', label: 'Quét Kinh tế Vĩ mô', hint: 'Quản lý Job', iconName: 'globe', action: () => handleSelectTab('jobs', 'macro') },
      { id: 'cmd-radar', label: 'Radar Việc Part-time / Remote', hint: 'Việc làm & Email', iconName: 'briefcase', action: () => handleSelectTab('parttime-email', 'job-radar') },
      { id: 'cmd-email', label: 'Chiến dịch Email & Sandboxed Preview', hint: 'Việc làm & Email', iconName: 'mail', action: () => handleSelectTab('parttime-email', 'email-campaigns') },
      { id: 'cmd-contacts', label: 'Danh bạ Khách hàng & Mẫu Email', hint: 'Việc làm & Email', iconName: 'users', action: () => handleSelectTab('parttime-email', 'contacts-templates') },
      { id: 'cmd-wf', label: 'Studio Bán hàng TMĐT', hint: 'Bán hàng TMĐT', iconName: 'gitBranch', action: () => handleSelectTab('workflows', 'studio') },
      { id: 'cmd-sku', label: 'Danh mục SKU & Mô phỏng Lãi ròng', hint: 'Bán hàng TMĐT', iconName: 'package', action: () => handleSelectTab('workflows', 'sku-profit') },
      { id: 'cmd-orders', label: 'Đơn hàng Đa kênh', hint: 'Bán hàng TMĐT', iconName: 'shoppingBag', action: () => handleSelectTab('workflows', 'orders') },
      { id: 'cmd-wf-logs', label: 'Nhật ký Bán hàng TMĐT', hint: 'Bán hàng TMĐT', iconName: 'listChecks', action: () => handleSelectTab('workflows', 'wf-logs') },
      ...publicCommands,
      { id: 'cmd-cloud-infra', label: 'Hạ tầng Cloud Free & Giá rẻ + Combo RAM-First (/cloud-infra)', hint: 'Hạ tầng Cloud', iconName: 'cloud', action: () => handleSelectTab('cloud-infra', 'radar') },
      { id: 'cmd-hot-webapps', label: 'Radar Web/App Hot & Sao chép Logic UX (/hot-webapps)', hint: 'Radar Web Hot', iconName: 'flame', action: () => handleSelectTab('hot-webapps', 'watchlist') },
      { id: 'cmd-api', label: 'Kho API Miễn phí ($0)', hint: 'Tiện ích & API Free', iconName: 'key', action: () => handleSelectTab('utilities', 'free-apis') },
      { id: 'cmd-notes', label: 'Ghi chú & Checklist cá nhân', hint: 'Tiện ích & API Free', iconName: 'stickyNote', action: () => handleSelectTab('utilities', 'notes') }
    ];
  }, [isAdmin]);

  const visibleTopTabs = useMemo(
    () => (isAdmin ? TOP_TABS : TOP_TABS.filter((t) => !t.privateOnly)),
    [isAdmin]
  );
  const activeMenu = subMenus[activeTab] || subMenus.sourcing;
  const activeTabLabel = TOP_TABS.find((t) => t.id === activeTab)?.label || 'Nguồn hàng 1688';
  const activeSubLabel = detailRoute?.kind === 'workflow'
    ? `Workflow ${detailRoute.code}`
    : detailRoute?.kind === 'deal'
      ? `Hợp đồng #${detailRoute.id}`
      : (activeMenu.items.find((i) => i.id === subView)?.label || activeMenu.items[0]?.label);

  const tierGroups = useMemo(() => ([
    {
      label: 'Đầu vào & Giá vốn',
      items: [
        { tab: 'sourcing', sub: 'suppliers', label: 'So sánh Giá vốn 1688 / VN', iconName: 'store', count: kpis.suppliersCount || 117 },
        { tab: 'sourcing', sub: 'market-ops', label: 'Quét Thị trường & Quy trình mẫu', iconName: 'zap' },
        { tab: 'jobs', sub: 'macro', label: 'Quét Kinh tế Vĩ mô', iconName: 'globe', locked: !isAdmin },
        { tab: 'utilities', sub: 'free-apis', label: 'Kho API Miễn phí ($0)', iconName: 'key', count: 12, locked: !isAdmin }
      ]
    },
    {
      label: 'Xử lý NCC, Kho & Đơn COD',
      items: [
        { tab: 'sourcing', sub: 'arbitrage', label: 'Lọc Bẫy Đỏ & Chọn NCC', iconName: 'trendingUp' },
        { tab: 'sourcing', sub: 'pnl-ledger', label: 'Đặt hàng, TQ–VN & Nhập kho', iconName: 'calculator' },
        { tab: 'sourcing', sub: 'video-studio', label: 'Kịch bản & Video 9:16', iconName: 'play' },
        { tab: 'workflows', sub: 'studio', label: 'Studio Bán hàng TMĐT', iconName: 'gitBranch', count: kpis.activeWorkflows, locked: !isAdmin },
        { tab: 'workflows', sub: 'orders', label: 'Bán hàng & Đơn COD', iconName: 'shoppingBag', count: kpis.pendingOrders, locked: !isAdmin }
      ]
    },
    {
      label: 'TT78, Thuế 2026 & Cảnh báo',
      items: [
        { tab: 'sourcing', sub: 'playbooks', label: 'TT78, Thuế 2026 & 35 App', iconName: 'shieldCheck', count: 12 },
        { tab: 'finance', sub: 'alert-rules', label: 'Quy tắc Cảnh báo & SLA', iconName: 'alertTriangle', count: kpis.alertRulesCount, locked: !isAdmin },
        { tab: 'jobs', sub: 'scheduler', label: 'Lập lịch Job Tự động', iconName: 'clock', count: kpis.totalJobs, locked: !isAdmin },
        { tab: 'parttime-email', sub: 'email-campaigns', label: 'Email & Radar Việc làm', iconName: 'mail', count: kpis.emailLogsCount, locked: !isAdmin }
      ]
    },
    {
      label: 'Dòng tiền, Lãi lỗ & Báo cáo',
      items: [
        { tab: 'finance', sub: 'cashflow-bi', label: 'Đối soát 6 Hũ & P&L', iconName: 'wallet', count: kpis.cashflowCount, locked: !isAdmin },
        { tab: 'finance', sub: 'contract-pipeline', label: 'Pipeline Hợp đồng 6 Chặng', iconName: 'briefcase', count: kpis.pipelineDealsCount, locked: !isAdmin },
        { tab: 'workflows', sub: 'sku-profit', label: 'Biên ròng SKU & Lãi thật', iconName: 'package', locked: !isAdmin },
        { tab: 'sourcing', sub: 'validation-14d', label: 'Kế hoạch Test 14 Ngày', iconName: 'listChecks' },
        { tab: 'dashboard', sub: 'overview', label: 'Tổng quan & Quản trị Rủi ro', iconName: 'dashboard', locked: !isAdmin }
      ]
    }
  ]), [kpis, isAdmin]);

  const skyGroups = useMemo(() => (
    visibleTopTabs.map((t) => ({
      id: t.id,
      label: t.label,
      items: (subMenus[t.id]?.items || []).map((item) => ({
        id: `${t.id}:${item.id}`,
        tabId: t.id,
        subId: item.id,
        label: item.label,
        badge: item.count
      }))
    }))
  ), [visibleTopTabs, subMenus]);

  const ssoAuthority = ssoSession?.ssoAuthority || 'https://minisso-pw2f.onrender.com';
  const ssoRegisterUrl = ssoSession?.ssoRegisterUrl || `${ssoAuthority}/register` || SSO_REGISTER_URL;
  const displayUser = session?.tenant || ssoSession?.tenant
    ? `[${session?.tenant || ssoSession?.tenant}] ${session?.displayName || ssoSession?.name || session?.email || 'Admin'}`
    : (session?.displayName || session?.email || 'Admin');

  const ssoLoginUrl = `${session?.ssoLoginUrl || ssoSession?.ssoLoginUrl || '/api/auth/sso/login'}?returnTo=${encodeURIComponent(window.location.pathname + window.location.search + window.location.hash)}`;
  const startSsoLogin = () => { window.location.assign(ssoLoginUrl); };

  const showExport = EXPORT_SUBVIEWS.has(subView)
    && Boolean(exportConfig?.onExportExcel || exportConfig?.onExportPdf);
  const showTt78 = TT78_SUBVIEWS.has(subView);

  const ssoRetrying = Boolean(
    ssoError &&
      (() => {
        try {
          return sessionStorage.getItem('vc_sso_retried') !== '1';
        } catch {
          return false;
        }
      })()
  );

  useEffect(() => {
    if (!snapshotToken) return undefined;
    let cancelled = false;
    setPublicSnapshot({ loading: true, data: null, error: '' });
    api.bi.getSnapshot(snapshotToken)
      .then((res) => {
        if (!cancelled) setPublicSnapshot({ loading: false, data: res, error: '' });
      })
      .catch((err) => {
        if (!cancelled) setPublicSnapshot({ loading: false, data: null, error: err.message || 'Snapshot không hợp lệ hoặc đã hết hạn.' });
      });
    return () => { cancelled = true; };
  }, [snapshotToken]);

  useEffect(() => {
    if (snapshotToken) return;
    if (session?.authenticated) {
      try { sessionStorage.removeItem('vc_sso_retried'); } catch (err) { console.warn('[VinaCore]', err?.message || err); }
      return;
    }
    if (!authChecked) return;
    if (!ssoError) {
      window.location.assign(ssoLoginUrl);
      return;
    }
    try {
      if (sessionStorage.getItem('vc_sso_retried') !== '1') {
        const t = setTimeout(() => {
          try { sessionStorage.setItem('vc_sso_retried', '1'); } catch (err) { console.warn('[VinaCore]', err?.message || err); }
          window.location.assign(ssoLoginUrl);
        }, 1200);
        return () => clearTimeout(t);
      }
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [authChecked, session?.authenticated, ssoError, snapshotToken]);

  if (snapshotToken) {
    return (
      <div style={{ minHeight: '100dvh', background: '#f3f6f5', padding: 20 }}>
        <div style={{ maxWidth: 920, margin: '0 auto' }}>
          <div className="card">
            <div className="card-header">
              <h1 className="view-title">
                <Icon name="lock" size={18} />
                <span>{publicSnapshot.data?.title || 'Ảnh chụp Báo cáo BI (Chỉ đọc · Ký HMAC)'}</span>
              </h1>
              <span className="badge primary">Read-Only Snapshot</span>
            </div>
            {publicSnapshot.loading ? (
              <div className="muted">Đang xác thực chữ ký HMAC-SHA256 và tải dữ liệu báo cáo...</div>
            ) : publicSnapshot.error ? (
              <div className="login-error-alert">{publicSnapshot.error}</div>
            ) : publicSnapshot.data ? (
              <>
                <div className="kv-grid" style={{ marginBottom: 14 }}>
                  <div>
                    <div className="kv-label">Mã Snapshot</div>
                    <div className="kv-val mono">{publicSnapshot.data.snapshotCode}</div>
                  </div>
                  <div>
                    <div className="kv-label">Phạm vi</div>
                    <div className="kv-val">{publicSnapshot.data.scope}</div>
                  </div>
                  <div>
                    <div className="kv-label">Người tạo</div>
                    <div className="kv-val">{publicSnapshot.data.createdBy}</div>
                  </div>
                  <div>
                    <div className="kv-label">Hết hạn lúc</div>
                    <div className="kv-val mono">{new Date(publicSnapshot.data.expiresAtUtc).toLocaleString('vi-VN')}</div>
                  </div>
                </div>
                <pre className="console-pre" style={{ maxHeight: 460, overflow: 'auto' }}>
                  {JSON.stringify({ filters: publicSnapshot.data.filters, payload: publicSnapshot.data.payload }, null, 2)}
                </pre>
              </>
            ) : null}
          </div>
        </div>
      </div>
    );
  }

  if (!authChecked || (!session?.authenticated && (!ssoError || ssoRetrying))) {
    return (
      <div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', color: '#e2e8f0', padding: 20, textAlign: 'center' }}>
        <div>Đang đồng bộ phiên đăng nhập tập trung MiniSSO...</div>
      </div>
    );
  }

  if (!session?.authenticated) {
    return (
      <div style={{ minHeight: '100dvh', display: 'grid', placeItems: 'center', background: '#0f172a', padding: 20 }}>
        <div className="card" style={{ maxWidth: 420, width: '100%', textAlign: 'center', margin: 0 }}>
          <h2 style={{ margin: '0 0 6px', fontSize: 18, fontWeight: 800 }}>PersonalOps Hub</h2>
          <p className="muted" style={{ margin: '0 0 16px' }}>
            Đăng nhập MiniSSO chưa hoàn tất ({ssoError}). Vui lòng thử lại.
          </p>
          <div className="row" style={{ justifyContent: 'center' }}>
            <button type="button" className="btn" onClick={startSsoLogin}>Đăng nhập qua MiniSSO</button>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div className="vsky-shell">
      <VinaRowDetailHost />
      <VinaSkyTopbar
        brandName="PersonalOps Hub"
        brandMark="PO"
        showAppSwitcher={true}
        onBrandClick={() => handleSelectTab(isAdmin ? 'dashboard' : 'sourcing')}
        groups={skyGroups}
        activeKey={`${activeTab}:${subView}`}
        onNavigate={(it) => handleSelectTab(it.tabId, it.subId)}
        rightSlot={
          <>
            <VinaNotifBell />
            <VinaLanguageSwitcher />
            <button
              type="button"
              className="vsky-ops-btn"
              onClick={() => setCmdOpen(true)}
              title="Mở bảng lệnh nhanh (Ctrl+K)"
              aria-label="Tìm nhanh"
            >
              <Icon name="search" size={14} />
              <span className="ops-top-btn-label">Tìm nhanh</span>
              <span className="vsky-ops-kbd">Ctrl+K</span>
            </button>
            <button
              type="button"
              className="vsky-ops-btn"
              onClick={() => setPrivacyOpen(true)}
              title="Quản lý Riêng tư & Đồng thuận NĐ 13/2023/NĐ-CP"
              aria-label="Riêng tư NĐ 13"
            >
              <Icon name="shieldCheck" size={14} />
              <span className="ops-top-btn-label">NĐ 13</span>
            </button>
            {isAdmin ? (
              <>
                <span className="vsky-ops-pill" title={`Đang đăng nhập (${session?.authProvider || 'Admin'})`}>
                  <Icon name="shieldCheck" size={13} />
                  <span className="vsky-ops-user">{displayUser}</span>
                </span>
                <button
                  type="button"
                  className="vsky-ops-btn"
                  onClick={handleLogout}
                  title="Đăng xuất tài khoản quản trị"
                  aria-label="Đăng xuất"
                >
                  <Icon name="logOut" size={14} />
                  <span className="ops-top-btn-label">Đăng xuất</span>
                </button>
              </>
            ) : (
              <>
                <button
                  type="button"
                  className="vsky-ops-btn primary"
                  onClick={startSsoLogin}
                  title="Đăng nhập tập trung qua MiniSSO (OAuth2/OIDC)"
                >
                  <Icon name="shieldCheck" size={14} />
                  <span>Đăng nhập MiniSSO</span>
                </button>
                <a
                  className="vsky-ops-btn"
                  href={ssoRegisterUrl}
                  target="_blank"
                  rel="noreferrer"
                >
                  <span>Đăng ký</span>
                </a>
              </>
            )}
          </>
        }
      />

      <main className="vsky-main">
        <div className="ops-subbar">
            <div className="breadcrumb">
              <span>{activeTabLabel}</span>
              <span>/</span>
              <strong>{activeSubLabel}</strong>
            </div>
            <div className="row">
              <span className={`badge ${health.dbConnected && health.dbReady !== false ? 'primary' : 'warning'}`}>
                <span className="dot-live" />
                <span>{health.dbConnected && health.dbReady !== false ? 'DB Connected' : 'DB Warmup'} ({health.provider})</span>
              </span>
              {showExport && (
                <>
                  <button
                    type="button"
                    className="btn ghost xs"
                    disabled={!!exportBusy || !exportConfig?.onExportExcel}
                    onClick={() => handleTriggerExport('xlsx')}
                    title={`Xuất Excel (.xlsx) · ${exportConfig?.title || activeSubLabel}`}
                  >
                    <Icon name="download" size={13} />
                    <span>{exportBusy === 'xlsx' ? 'Đang xuất...' : 'Xuất Excel (.xlsx)'}</span>
                  </button>
                  <button
                    type="button"
                    className="btn ghost xs"
                    disabled={!!exportBusy || !exportConfig?.onExportPdf}
                    onClick={() => handleTriggerExport('pdf')}
                    title={`In / Tải PDF · ${exportConfig?.title || activeSubLabel}`}
                  >
                    <Icon name="stickyNote" size={13} />
                    <span>{exportBusy === 'pdf' ? 'Đang tạo...' : 'In / Tải PDF'}</span>
                  </button>
                </>
              )}
              {showTt78 && (
                <button type="button" className="btn ghost xs" onClick={() => setGlobalTt78Open(true)} title="Xem / Tải XML TT78 2.1.0 & Payload Hilo CQT">
                  <Icon name="shieldCheck" size={13} />
                  <span>XML TT78 / Hilo</span>
                </button>
              )}
              {isAdmin && (
                <button type="button" className="btn ghost xs" onClick={() => refreshDashboard(true)}>
                  <Icon name="refresh" size={13} />
                  <span>Đồng bộ số liệu</span>
                </button>
              )}
            </div>
          </div>

          <div className="content-body">
            {(
              <>
                {isAdmin && detailRoute?.kind === 'workflow' ? (
                  <WorkflowDetailPage
                    workflowCode={detailRoute.code}
                    onBack={() => handleSelectTab('workflows', 'studio')}
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                  />
                ) : isAdmin && detailRoute?.kind === 'deal' ? (
                  <FinanceDealDetailPage
                    dealId={detailRoute.id}
                    onBack={() => handleSelectTab('finance', 'contract-pipeline')}
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                  />
                ) : (
                  <>
                {isAdmin && activeTab === 'dashboard' && subView === 'pulses' && (
                  <PulseSubscriptionsPage
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                  />
                )}
                {isAdmin && activeTab === 'dashboard' && subView !== 'pulses' && (
                  <DashboardPage
                    subView={subView}
                    data={dashData}
                    failed={dashFailed}
                    onRefresh={() => refreshDashboard(true)}
                    onNavigate={handleSelectTab}
                    notify={notify}
                  />
                )}
                {isAdmin && activeTab === 'ess' && (
                  <EssPortalPage
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                  />
                )}
                {isAdmin && activeTab === 'lead-finder' && subView === 'automation-rules' && (
                  <AutomationRulesPage
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                  />
                )}
                {isAdmin && activeTab === 'lead-finder' && subView !== 'automation-rules' && (
                  <LeadFinderPage
                    subView={subView}
                    onSelectSubView={(nextSub) => handleSelectTab('lead-finder', nextSub)}
                    onOpenDrip={() => handleSelectTab('b2b-drip', 'drip-enrollments')}
                    onOpenAiFreeRouter={() => handleSelectTab('utilities', 'free-apis')}
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                  />
                )}
                {isAdmin && activeTab === 'b2b-drip' && (
                  <B2bDripPage
                    subView={subView}
                    onSelectSubView={(nextSub) => handleSelectTab('b2b-drip', nextSub)}
                    onOpenLeadFinder={() => handleSelectTab('lead-finder', 'leads')}
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                  />
                )}
                {isAdmin && activeTab === 'finance' && (
                  <FinancePipelinePage
                    subView={subView}
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                    onOpenDeal={(d) => navigateDetail(`/finance/deals/${encodeURIComponent(d.id)}`)}
                  />
                )}
                {isAdmin && activeTab === 'jobs' && (
                  <JobsPage
                    subView={subView}
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                  />
                )}
                {isAdmin && activeTab === 'parttime-email' && (
                  <PartTimeEmailPage
                    subView={subView}
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                  />
                )}
                {isAdmin && activeTab === 'workflows' && (
                  <WorkflowsPage
                    subView={subView}
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                    onOpenWorkflow={(wf) => navigateDetail(`/workflows/${encodeURIComponent(wf.code || wf.id)}`)}
                  />
                )}
                {activeTab === 'sourcing' && (
                  <SuppliersSourcingPage
                    subView={subView}
                    onSelectSubView={setSubView}
                    onNavigateTab={handleSelectTab}
                    notify={notify}
                    onAnyChange={() => (isAdmin ? refreshDashboard(true) : Promise.resolve())}
                    isAdmin={isAdmin}
                    onRequireLogin={startSsoLogin}
                    incomingAiVideoRequest={pendingAiVideo}
                    onConsumeIncomingAiVideoRequest={() => setPendingAiVideo(null)}
                  />
                )}
                {isAdmin && activeTab === 'cloud-infra' && (
                  <CloudInfraPage
                    subView={subView}
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                  />
                )}
                {isAdmin && activeTab === 'hot-webapps' && (
                  <HotWebAppsPage
                    subView={subView}
                    notify={notify}
                    onAnyChange={() => refreshDashboard(true)}
                  />
                )}
                {isAdmin && activeTab === 'utilities' && (
                  <UtilitiesPage
                    subView={subView}
                    notify={notify}
                  />
                )}
                  </>
                )}
              </>
            )}
          </div>
      </main>

      <CommandPalette
        open={cmdOpen}
        onClose={() => setCmdOpen(false)}
        commands={commands}
      />
      <Tt78XmlPreviewModal
        open={globalTt78Open}
        onClose={() => setGlobalTt78Open(false)}
        title="HĐĐT TT78 2.1.0 & Payload Hilo · Lô #1"
        subtitle="Kiểm định 12 tiêu chí TT78/2021/TT-BTC, chữ ký XAdES-BES & JSON Cổng Hilo CQT"
        previewKey="topbar-batch-1"
        loadPreview={() => api.export.batchTt78Preview(1)}
        downloadUrl={() => api.export.batchTt78XmlUrl(1)}
        fallbackFilename="PersonalOps_TT78_Hilo_Batch1.xml"
        notify={notify}
      />
      <PrivacyModal
        open={privacyOpen}
        onClose={() => setPrivacyOpen(false)}
        session={session}
        notify={notify}
      />
      <Toast
        toasts={toasts}
        onDismiss={(id) => setToasts((prev) => prev.filter((t) => t.id !== id))}
      />

      <VinaCopilotDrawer
        key={isAdmin ? `admin-${session?.email || 'owner'}` : 'guest'}
        botName="PersonalOpsCopilot"
        roleLabel={isAdmin ? 'Chủ sở hữu cá nhân · Admin' : 'Khách (Đăng nhập Quản trị để mở khóa)'}
        ssoLoginUrl={ssoLoginUrl}
        suggestedPrompts={[
          'Tạo & render video AI bán bao tay mùa lễ Giáng sinh có người dẫn live xinh đẹp',
          'Tổng hợp dòng tiền đa nguồn, tiết kiệm ròng và số tháng Runway',
          'Kiểm tra tiến độ doanh thu và ngưỡng thuế HKD 1 tỷ NĐ 141/2026',
          'Danh sách Pipeline hợp đồng Freelance đang theo dõi',
          'Tạo nháp hợp đồng Freelance dự án AI Dashboard khách hàng TechVN giá 1500 USD'
        ]}
        welcomeMessage={
          isAdmin
            ? 'Xin chào! Tôi là PersonalOpsCopilot — trợ lý AI Tài chính, Điều hành & AI Video Studio. Tôi có thể tổng hợp dòng tiền & Runway, kiểm tra ngưỡng thuế HKD 1 tỷ NĐ 141/2026, xem/tạo hợp đồng Freelance, hoặc tạo & tự động render video AI 9:16 (.webm) có Người dẫn Live xinh đẹp theo chủ đề bạn muốn!'
            : 'Xin chào! Tôi là PersonalOpsCopilot. Vui lòng bấm Đăng nhập MiniSSO hoặc Quản trị ở góc trên để mở khóa AI Video Studio, tra cứu Dòng tiền, Runway, Ngưỡng thuế 1 tỷ NĐ 141/2026 và Pipeline hợp đồng Freelance.'
        }
        onActionConfirmed={() => refreshDashboard(isAdmin)}
      />
    </div>
  );
}

export default function App() {
  return (
    <VinaPageExportProvider>
      <AppContent />
    </VinaPageExportProvider>
  );
}
