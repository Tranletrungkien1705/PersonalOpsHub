import React, { useEffect, useMemo, useState } from 'react';
import Topbar, { TOP_TABS } from './components/Topbar';
import Sidebar from './components/Sidebar';
import CommandPalette from './components/CommandPalette';
import Toast from './components/Toast';
import DashboardPage from './pages/DashboardPage';
import JobsPage from './pages/JobsPage';
import PartTimeEmailPage from './pages/PartTimeEmailPage';
import WorkflowsPage from './pages/WorkflowsPage';
import UtilitiesPage from './pages/UtilitiesPage';
import { api } from './api/client';

export default function App() {
  const [activeTab, setActiveTab] = useState('dashboard');
  const [subView, setSubView] = useState('overview');
  const [sidebarCollapsed, setSidebarCollapsed] = useState(false);
  const [cmdOpen, setCmdOpen] = useState(false);
  const [toasts, setToasts] = useState([]);
  const [health, setHealth] = useState({ provider: 'SQLite', dbConnected: true });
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
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  useEffect(() => {
    refreshDashboard();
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
        { id: 'overview', label: 'Command Dashboard', icon: '🏠' },
        { id: 'quick-jobs', label: 'Chạy nhanh Job', icon: '⚡', count: kpis.activeJobs },
        { id: 'quick-wf', label: 'Chạy nhanh Workflow', icon: '🔄', count: kpis.activeWorkflows }
      ]
    },
    jobs: {
      title: 'Quản lý Job Cá nhân',
      items: [
        { id: 'scheduler', label: 'Lập lịch & Runner', icon: '⏱️', count: kpis.totalJobs },
        { id: 'logs', label: 'Lịch sử thực thi', icon: '📜', count: kpis.totalJobRuns },
        { id: 'macro', label: 'Job Quét Kinh tế Vĩ mô', icon: '🌐' }
      ]
    },
    'parttime-email': {
      title: 'Việc làm & Email',
      items: [
        { id: 'all', label: 'Toàn bộ Radar & Email', icon: '🎯' },
        { id: 'job-radar', label: 'Radar Part-time / Remote', icon: '💼', count: kpis.totalLeads },
        { id: 'email-campaigns', label: 'Chiến dịch Email & Mẫu', icon: '✉️', count: kpis.contactsCount }
      ]
    },
    workflows: {
      title: 'Workflow TMĐT',
      items: [
        { id: 'studio', label: 'Tất cả Studio & SKU', icon: '⚙️', count: kpis.activeWorkflows },
        { id: 'sku-profit', label: 'Tính Lãi ròng SKU', icon: '🧮' },
        { id: 'orders', label: 'Đơn hàng Đa kênh', icon: '🧾', count: kpis.pendingOrders },
        { id: 'wf-logs', label: 'Nhật ký Workflow', icon: '📋', count: kpis.totalWorkflowRuns }
      ]
    },
    utilities: {
      title: 'Tiện ích & API Free',
      items: [
        { id: 'all-utils', label: 'API Free & Ghi chú', icon: '🧰' },
        { id: 'free-apis', label: 'Kho API Key Free ($0)', icon: '🔑', count: 12 },
        { id: 'notes', label: 'Ghi chú nhanh cá nhân', icon: '📌' }
      ]
    }
  }), [kpis]);

  function handleSelectTab(tabId, targetSub) {
    setActiveTab(tabId);
    const defaultSub = subMenus[tabId]?.items[0]?.id || 'overview';
    setSubView(targetSub || defaultSub);
  }

  const commands = [
    { id: 'cmd-dash', label: 'Về Tổng quan (Command Dashboard)', hint: 'Tổng quan', action: () => handleSelectTab('dashboard', 'overview') },
    { id: 'cmd-jobs', label: 'Mở Quản lý Job & Lịch sử chạy', hint: 'Quản lý Job', action: () => handleSelectTab('jobs', 'scheduler') },
    { id: 'cmd-radar', label: 'Mở Radar Việc làm Part-time / Remote', hint: 'Việc làm', action: () => handleSelectTab('parttime-email', 'job-radar') },
    { id: 'cmd-email', label: 'Mở Chiến dịch Email Khách hàng & Dry-Run', hint: 'Email Studio', action: () => handleSelectTab('parttime-email', 'email-campaigns') },
    { id: 'cmd-wf', label: 'Mở Studio Workflow Kinh doanh TMĐT', hint: 'Workflow TMĐT', action: () => handleSelectTab('workflows', 'studio') },
    { id: 'cmd-sku', label: 'Mở Máy tính Lãi ròng SKU TMĐT', hint: 'Lãi ròng SKU', action: () => handleSelectTab('workflows', 'sku-profit') },
    { id: 'cmd-api', label: 'Mở Kho API Free ($0/tháng): Bản đồ, CloudAMQP, Brevo', hint: 'API Free', action: () => handleSelectTab('utilities', 'free-apis') },
    { id: 'cmd-notes', label: 'Mở Sổ Ghi chú nhanh cá nhân', hint: 'Ghi chú', action: () => handleSelectTab('utilities', 'notes') }
  ];

  const activeMenu = subMenus[activeTab] || subMenus.dashboard;
  const activeTabLabel = TOP_TABS.find((t) => t.id === activeTab)?.label || 'Tổng quan';
  const activeSubLabel = activeMenu.items.find((i) => i.id === subView)?.label || activeMenu.items[0]?.label;

  return (
    <div className="ecore-shell">
      <Topbar
        activeTab={activeTab}
        onSelectTab={(tab) => handleSelectTab(tab)}
        onOpenCmd={() => setCmdOpen(true)}
        dbProvider={health.provider}
      />

      <div className="ecore-body">
        <Sidebar
          title={activeMenu.title}
          items={activeMenu.items}
          activeSub={subView}
          onSelectSub={setSubView}
          collapsed={sidebarCollapsed}
          onToggleCollapse={() => setSidebarCollapsed((c) => !c)}
          footerText={health.provider === 'PostgreSQL (Neon)' ? 'Neon Postgres' : 'SQLite Local'}
        />

        <main className="ecore-main">
          <div className="ecore-subbar">
            <div className="breadcrumb">
              <span>{activeTabLabel}</span>
              <span>/</span>
              <strong>{activeSubLabel}</strong>
            </div>
            <div className="row">
              <span className="badge primary">
                {health.dbConnected ? '● DB Connected' : '○ DB Warmup'} ({health.provider})
              </span>
              <button type="button" className="btn ghost xs" onClick={refreshDashboard}>
                ↻ Đồng bộ số liệu
              </button>
            </div>
          </div>

          <div className="content-body">
            {activeTab === 'dashboard' && (
              <DashboardPage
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
