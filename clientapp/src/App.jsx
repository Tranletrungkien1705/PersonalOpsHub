import React, { useEffect, useMemo, useState } from 'react';
import Topbar, { TOP_TABS } from './components/Topbar';
import Sidebar from './components/Sidebar';
import CommandPalette from './components/CommandPalette';
import Toast from './components/Toast';
import Icon from './components/Icons';
import DashboardPage from './pages/DashboardPage';
import JobsPage from './pages/JobsPage';
import PartTimeEmailPage from './pages/PartTimeEmailPage';
import WorkflowsPage from './pages/WorkflowsPage';
import SuppliersSourcingPage from './pages/SuppliersSourcingPage';
import UtilitiesPage from './pages/UtilitiesPage';
import { api } from './api/client';

export default function App() {
  const [activeTab, setActiveTab] = useState('dashboard');
  const [subView, setSubView] = useState('overview');
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false);
  const [cmdOpen, setCmdOpen] = useState(false);
  const [toasts, setToasts] = useState([]);
  const [health, setHealth] = useState({ provider: 'SQLite', dbConnected: true, dbReady: true });
  const [dashData, setDashData] = useState(null);

  function notify(message, type = 'ok') {
    const id = `${Date.now()}-${Math.random()}`;
    setToasts((prev) => [...prev, { id, message, type }]);
    setTimeout(() => {
      setToasts((prev) => prev.filter((t) => t.id !== id));
    }, 4500);
  }

  async function refreshDashboard() {
    try {
      const [h, d] = await Promise.all([api.health(), api.dashboard()]);
      if (h) setHealth(h);
      if (d) setDashData(d);
      return { h, d };
    } catch (err) {
      notify(err.message, 'err');
      return null;
    }
  }

  useEffect(() => {
    let cancelled = false;
    let timerId = null;

    async function pollHealth(attempt) {
      if (cancelled) return;
      try {
        const h = await api.health();
        if (cancelled) return;
        if (h) setHealth(h);
        if (h?.dbReady === true) {
          await refreshDashboard();
          return;
        }
      } catch {
        if (cancelled) return;
      }

      if (attempt < 15) {
        timerId = setTimeout(() => pollHealth(attempt + 1), 2000);
      }
    }

    async function init() {
      const res = await refreshDashboard();
      if (cancelled) return;
      if (res?.h && res.h.dbReady === false) {
        timerId = setTimeout(() => pollHealth(1), 2000);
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
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, []);

  const kpis = dashData?.kpis || {};

  const subMenus = useMemo(() => ({
    dashboard: {
      title: 'Tổng quan Điều hành',
      items: [
        { id: 'overview', label: 'Bảng điều khiển', iconName: 'dashboard' },
        { id: 'launchpad', label: 'Chạy nhanh 1 chạm', iconName: 'zap', count: (kpis.activeJobs || 0) + (kpis.activeWorkflows || 0) }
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
      title: 'Workflow TMĐT',
      items: [
        { id: 'studio', label: 'Studio Workflow TMĐT', iconName: 'gitBranch', count: kpis.activeWorkflows },
        { id: 'sku-profit', label: 'Danh mục SKU & Lãi ròng', iconName: 'package' },
        { id: 'orders', label: 'Đơn hàng Đa kênh', iconName: 'shoppingBag', count: kpis.pendingOrders },
        { id: 'wf-logs', label: 'Nhật ký Workflow', iconName: 'listChecks', count: kpis.totalWorkflowRuns }
      ]
    },
    sourcing: {
      title: 'Nguồn hàng 1688 & TikTok',
      items: [
        { id: 'suppliers', label: 'NCC 1688 & TikTok', iconName: 'store', count: kpis.suppliersCount },
        { id: 'arbitrage', label: 'Phá vỡ Giá vốn & Pivot', iconName: 'trendingUp' },
        { id: 'validation-14d', label: 'Kế hoạch Test 14 Ngày', iconName: 'listChecks' }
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

  function handleSelectTab(tabId, targetSub) {
    setActiveTab(tabId);
    const defaultSub = subMenus[tabId]?.items[0]?.id || 'overview';
    setSubView(targetSub || defaultSub);
  }

  const commands = [
    { id: 'cmd-dash', label: 'Bảng điều khiển Tổng quan', hint: 'Tổng quan', iconName: 'dashboard', action: () => handleSelectTab('dashboard', 'overview') },
    { id: 'cmd-launch', label: 'Chạy nhanh 1 chạm (Launchpad)', hint: 'Tổng quan', iconName: 'zap', action: () => handleSelectTab('dashboard', 'launchpad') },
    { id: 'cmd-jobs', label: 'Lập lịch & Danh sách Job', hint: 'Quản lý Job', iconName: 'clock', action: () => handleSelectTab('jobs', 'scheduler') },
    { id: 'cmd-job-logs', label: 'Lịch sử thực thi Job', hint: 'Quản lý Job', iconName: 'history', action: () => handleSelectTab('jobs', 'logs') },
    { id: 'cmd-macro', label: 'Quét Kinh tế Vĩ mô', hint: 'Quản lý Job', iconName: 'globe', action: () => handleSelectTab('jobs', 'macro') },
    { id: 'cmd-radar', label: 'Radar Việc Part-time / Remote', hint: 'Việc làm & Email', iconName: 'briefcase', action: () => handleSelectTab('parttime-email', 'job-radar') },
    { id: 'cmd-email', label: 'Chiến dịch Email & Sandboxed Preview', hint: 'Việc làm & Email', iconName: 'mail', action: () => handleSelectTab('parttime-email', 'email-campaigns') },
    { id: 'cmd-contacts', label: 'Danh bạ Khách hàng & Mẫu Email', hint: 'Việc làm & Email', iconName: 'users', action: () => handleSelectTab('parttime-email', 'contacts-templates') },
    { id: 'cmd-wf', label: 'Studio Workflow TMĐT', hint: 'Workflow TMĐT', iconName: 'gitBranch', action: () => handleSelectTab('workflows', 'studio') },
    { id: 'cmd-sku', label: 'Danh mục SKU & Mô phỏng Lãi ròng', hint: 'Workflow TMĐT', iconName: 'package', action: () => handleSelectTab('workflows', 'sku-profit') },
    { id: 'cmd-orders', label: 'Đơn hàng Đa kênh', hint: 'Workflow TMĐT', iconName: 'shoppingBag', action: () => handleSelectTab('workflows', 'orders') },
    { id: 'cmd-wf-logs', label: 'Nhật ký Workflow TMĐT', hint: 'Workflow TMĐT', iconName: 'listChecks', action: () => handleSelectTab('workflows', 'wf-logs') },
    { id: 'cmd-src-suppliers', label: 'NCC 1688 & TikTok', hint: 'Nguồn hàng 1688', iconName: 'store', action: () => handleSelectTab('sourcing', 'suppliers') },
    { id: 'cmd-src-arbitrage', label: 'Phá vỡ Giá vốn & Pivot', hint: 'Nguồn hàng 1688', iconName: 'trendingUp', action: () => handleSelectTab('sourcing', 'arbitrage') },
    { id: 'cmd-src-14d', label: 'Kế hoạch Test 14 Ngày', hint: 'Nguồn hàng 1688', iconName: 'listChecks', action: () => handleSelectTab('sourcing', 'validation-14d') },
    { id: 'cmd-api', label: 'Kho API Miễn phí ($0)', hint: 'Tiện ích & API Free', iconName: 'key', action: () => handleSelectTab('utilities', 'free-apis') },
    { id: 'cmd-notes', label: 'Ghi chú & Checklist cá nhân', hint: 'Tiện ích & API Free', iconName: 'stickyNote', action: () => handleSelectTab('utilities', 'notes') }
  ];

  const activeMenu = subMenus[activeTab] || subMenus.dashboard;
  const activeTabLabel = TOP_TABS.find((t) => t.id === activeTab)?.label || 'Tổng quan';
  const activeSubLabel = activeMenu.items.find((i) => i.id === subView)?.label || activeMenu.items[0]?.label;

  return (
    <div className="ops-shell">
      <Topbar
        activeTab={activeTab}
        onSelectTab={(tab) => handleSelectTab(tab)}
        onOpenCmd={() => setCmdOpen(true)}
        dbProvider={health.provider}
      />

      <div className="ops-body">
        <Sidebar
          title={activeMenu.title}
          items={activeMenu.items}
          activeSub={subView}
          onSelectSub={setSubView}
          collapsed={sidebarCollapsed}
          onToggleCollapse={() => setSidebarCollapsed((c) => !c)}
          footerText={health.provider === 'PostgreSQL (Neon)' ? 'Neon Postgres' : 'SQLite Local'}
        />

        <main className="ops-main">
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
              <button type="button" className="btn ghost xs" onClick={refreshDashboard}>
                <Icon name="refresh" size={13} />
                <span>Đồng bộ số liệu</span>
              </button>
            </div>
          </div>

          <div className="content-body">
            {activeTab === 'dashboard' && (
              <DashboardPage
                subView={subView}
                data={dashData}
                onRefresh={refreshDashboard}
                onNavigate={handleSelectTab}
                notify={notify}
              />
            )}
            {activeTab === 'jobs' && (
              <JobsPage
                subView={subView}
                notify={notify}
                onAnyChange={refreshDashboard}
              />
            )}
            {activeTab === 'parttime-email' && (
              <PartTimeEmailPage
                subView={subView}
                notify={notify}
                onAnyChange={refreshDashboard}
              />
            )}
            {activeTab === 'workflows' && (
              <WorkflowsPage
                subView={subView}
                notify={notify}
                onAnyChange={refreshDashboard}
              />
            )}
            {activeTab === 'sourcing' && (
              <SuppliersSourcingPage
                subView={subView}
                onSelectSubView={setSubView}
                notify={notify}
                onAnyChange={refreshDashboard}
              />
            )}
            {activeTab === 'utilities' && (
              <UtilitiesPage
                subView={subView}
                notify={notify}
              />
            )}
          </div>
        </main>
      </div>

      <CommandPalette
        open={cmdOpen}
        onClose={() => setCmdOpen(false)}
        commands={commands}
      />
      <Toast
        toasts={toasts}
        onDismiss={(id) => setToasts((prev) => prev.filter((t) => t.id !== id))}
      />
    </div>
  );
}
