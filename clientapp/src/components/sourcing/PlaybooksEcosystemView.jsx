import React, { useEffect, useMemo, useState } from 'react';
import Icon from '../Icons';
import KpiCard from '../KpiCard';
import { api } from '../../api/client';
import { safeHttpUrl } from '../../utils/safety';
import { useVinaPageExport } from '../../vinacore-ui';

const STEP_STORAGE_KEY = 'personalopshub.playbooks.checkedSteps.v1';

const VIEW_MODES = [
  { id: 'playbooks', label: '12 Playbook Nghiệp vụ & Luật', icon: 'listChecks' },
  { id: 'cases', label: '14 Case Liên ứng dụng (MiniHTC · MiniService · MiniDMS...)', icon: 'gitBranch' },
  { id: 'apps', label: 'Danh bạ 35 Ứng dụng Hệ sinh thái', icon: 'globe' }
];

const DEFAULT_PILLARS = [
  'Tất cả',
  'TMĐT & Nhập khẩu',
  'Bán hàng & Dịch vụ sau bán',
  'B2B, CSKH & Quản trị'
];

function loadCheckedSteps() {
  try {
    const raw = window.localStorage.getItem(STEP_STORAGE_KEY);
    if (!raw) return {};
    const parsed = JSON.parse(raw);
    return parsed && typeof parsed === 'object' && !Array.isArray(parsed) ? parsed : {};
  } catch {
    return {};
  }
}

function saveCheckedSteps(map) {
  try {
    window.localStorage.setItem(STEP_STORAGE_KEY, JSON.stringify(map));
  } catch (err) { console.warn('[VinaCore]', err?.message || err); }
}

function normalizeText(value) {
  return String(value || '')
    .toLowerCase()
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/đ/g, 'd');
}

function matchesQuery(fields, query) {
  const q = normalizeText(query).trim();
  if (!q) return true;
  const hay = normalizeText(fields.filter(Boolean).join(' '));
  return q.split(/\s+/).every((token) => hay.includes(token));
}

function getDomainBadgeTone(domain = '') {
  const d = normalizeText(domain);
  if (d.includes('thue') || d.includes('ke toan') || d.includes('tai chinh')) return 'success';
  if (d.includes('hai quan') || d.includes('nhap khau') || d.includes('xuat khau') || d.includes('c/o')) return 'warning';
  if (d.includes('tmdt') || d.includes('ban hang') || d.includes('koc') || d.includes('crm')) return 'primary';
  if (d.includes('dich vu') || d.includes('bao hanh') || d.includes('kho') || d.includes('dms')) return 'info';
  return 'secondary';
}

const SCOPED_STYLES = `
.pe-root { display: flex; flex-direction: column; gap: 14px; min-width: 0; }
.pe-hero-card {
  background: linear-gradient(135deg, #ffffff 0%, #f0fdfa 100%);
  border: 1px solid var(--brand-border);
  border-radius: var(--radius-lg);
  padding: 16px 18px;
  box-shadow: var(--shadow-xs);
  display: flex; flex-direction: column; gap: 14px;
}
.pe-hero-head {
  display: flex; align-items: flex-start; justify-content: space-between; gap: 12px; flex-wrap: wrap;
}
.pe-hero-eyebrow {
  display: inline-flex; align-items: center; gap: 6px;
  padding: 3px 10px; border-radius: 999px;
  background: #ffffff; border: 1px solid var(--brand-border);
  color: var(--brand); font-size: 11.5px; font-weight: 700; margin-bottom: 6px;
}
.pe-hero-title {
  margin: 0; font-size: 18px; font-weight: 800; color: var(--text); letter-spacing: -0.02em;
}
.pe-hero-sub {
  margin: 4px 0 0; font-size: 13px; color: var(--text-secondary); max-width: 820px;
}
.pe-seg-bar {
  display: flex; flex-wrap: wrap; gap: 6px;
  padding: 5px; border-radius: 11px;
  background: #f1f5f9; border: 1px solid var(--border);
}
.pe-seg-btn {
  flex: 1 1 auto; min-width: 200px;
  border: 1px solid transparent; background: transparent;
  color: var(--text-secondary); padding: 8.5px 13px; border-radius: 8px;
  font-family: inherit; font-size: 12.6px; font-weight: 600;
  display: inline-flex; align-items: center; justify-content: center; gap: 7px;
  cursor: pointer; transition: all .14s;
}
.pe-seg-btn:hover { color: var(--brand); background: rgba(255, 255, 255, 0.7); }
.pe-seg-btn.active {
  background: #ffffff; color: var(--brand); border-color: var(--brand-border);
  box-shadow: var(--shadow-xs); font-weight: 700;
}

.pe-toolbar {
  background: #ffffff; border: 1px solid var(--border); border-radius: var(--radius-lg);
  padding: 13px 15px; display: flex; flex-direction: column; gap: 10px;
  box-shadow: var(--shadow-xs);
}
.pe-toolbar-row {
  display: flex; align-items: center; justify-content: space-between; gap: 10px; flex-wrap: wrap;
}
.pe-search-wrap { position: relative; flex: 1 1 320px; max-width: 520px; min-width: 220px; }
.pe-search-wrap input { padding-left: 34px; padding-right: 32px; }
.pe-search-ico { position: absolute; left: 11px; top: 50%; transform: translateY(-50%); color: var(--text-muted); pointer-events: none; }
.pe-search-clear {
  position: absolute; right: 7px; top: 50%; transform: translateY(-50%);
  border: none; background: transparent; color: var(--text-muted);
  width: 24px; height: 24px; border-radius: 6px; display: grid; place-items: center; cursor: pointer;
}
.pe-search-clear:hover { background: #f1f5f9; color: var(--text); }

/* ── View 1: Master-Detail ── */
.pe-master-detail {
  display: grid;
  grid-template-columns: minmax(300px, 360px) minmax(0, 1fr);
  gap: 16px;
  align-items: start;
}
@media (max-width: 1040px) {
  .pe-master-detail { grid-template-columns: 1fr; }
}
.pe-master-list {
  display: flex; flex-direction: column; gap: 8px;
  max-height: calc(100vh - 210px); overflow-y: auto; padding-right: 2px;
}
@media (max-width: 1040px) {
  .pe-master-list { max-height: 360px; }
}
.pe-pb-item {
  width: 100%; text-align: left; font-family: inherit;
  border: 1px solid var(--border); background: #ffffff;
  border-radius: 11px; padding: 11px 13px; cursor: pointer;
  display: flex; flex-direction: column; gap: 6px;
  transition: border-color .13s, background .13s, box-shadow .13s;
}
.pe-pb-item:hover { border-color: var(--brand-border); background: #fafefe; }
.pe-pb-item.active {
  border-color: var(--brand); background: var(--brand-soft);
  box-shadow: 0 0 0 1px var(--brand), var(--shadow-xs);
}
.pe-pb-item-top { display: flex; align-items: center; justify-content: space-between; gap: 6px; flex-wrap: wrap; }
.pe-pb-code {
  font-family: 'JetBrains Mono', monospace; font-size: 11px; font-weight: 700;
  padding: 2px 7px; border-radius: 6px;
  background: #0f172a; color: #ffffff;
}
.pe-pb-item.active .pe-pb-code { background: var(--brand); }
.pe-pb-title { font-size: 13.3px; font-weight: 700; color: var(--text); line-height: 1.35; }
.pe-pb-foot { display: flex; align-items: center; justify-content: space-between; gap: 6px; flex-wrap: wrap; }

.pe-detail-sheet {
  background: #ffffff; border: 1px solid var(--border); border-radius: var(--radius-lg);
  padding: 18px 20px; box-shadow: var(--shadow-xs);
  display: flex; flex-direction: column; gap: 16px; min-width: 0;
}
.pe-detail-head {
  display: flex; flex-direction: column; gap: 10px;
  padding-bottom: 14px; border-bottom: 1px solid #f1f5f9;
}
.pe-citations { display: flex; flex-wrap: wrap; gap: 6px; }
.pe-cite-pill {
  display: inline-flex; align-items: center; gap: 5px;
  padding: 3.5px 9px; border-radius: 7px;
  background: var(--info-bg); border: 1px solid var(--info-border);
  color: var(--info); font-size: 11.5px; font-weight: 600;
}
.pe-rule-callout {
  background: linear-gradient(135deg, #ecfdf5 0%, #f0fdfa 100%);
  border: 1px solid #6ee7b7; border-left: 4px solid #059669;
  border-radius: 10px; padding: 12px 14px;
  display: flex; flex-direction: column; gap: 5px;
}
.pe-rule-label {
  display: inline-flex; align-items: center; gap: 6px;
  font-size: 11.5px; font-weight: 800; text-transform: uppercase; letter-spacing: 0.04em;
  color: #065f46;
}
.pe-rule-text {
  font-size: 13.3px; font-weight: 600; color: #064e3b; line-height: 1.5; white-space: pre-line;
}

.pe-steps-list { display: flex; flex-direction: column; gap: 10px; }
.pe-step-card {
  border: 1px solid var(--border); border-radius: 11px; padding: 13px 14px;
  background: var(--surface-subtle); display: flex; flex-direction: column; gap: 8px;
  transition: border-color .14s, background .14s;
}
.pe-step-card.done { background: #f3fcf7; border-color: #a7f3d0; }
.pe-step-head { display: flex; align-items: flex-start; justify-content: space-between; gap: 10px; flex-wrap: wrap; }
.pe-step-num {
  width: 26px; height: 26px; border-radius: 8px; flex-shrink: 0;
  background: var(--brand); color: #ffffff;
  font-size: 12px; font-weight: 800; display: grid; place-items: center;
}
.pe-step-card.done .pe-step-num { background: var(--ok); }
.pe-step-title { font-size: 13.8px; font-weight: 700; color: var(--text); line-height: 1.35; }
.pe-step-explain { font-size: 13px; color: var(--text-secondary); line-height: 1.55; margin: 0; }
.pe-step-example {
  background: #ffffff; border: 1px dashed #cbd5e1; border-radius: 8px;
  padding: 9px 11px; font-size: 12.4px; color: #1e293b; line-height: 1.48;
}
.pe-step-check {
  display: inline-flex; align-items: center; gap: 7px;
  font-size: 12px; font-weight: 600; color: var(--text-secondary);
  cursor: pointer; user-select: none; margin: 0;
  padding: 4px 9px; border-radius: 7px; background: #ffffff; border: 1px solid var(--border);
}
.pe-step-card.done .pe-step-check { color: #065f46; border-color: #a7f3d0; background: #ecfdf5; }

.pe-pitfall-box {
  background: #fffbeb; border: 1px solid #fcd34d; border-left: 4px solid #d97706;
  border-radius: 10px; padding: 13px 15px; display: flex; flex-direction: column; gap: 8px;
}
.pe-pitfall-title {
  display: flex; align-items: center; gap: 7px; font-size: 13px; font-weight: 800; color: #92400e;
}
.pe-pitfall-list { margin: 0; padding-left: 18px; display: flex; flex-direction: column; gap: 5px; color: #78350f; font-size: 12.8px; }

.pe-action-bar {
  display: flex; flex-wrap: wrap; align-items: center; justify-content: space-between; gap: 10px;
  padding-top: 12px; border-top: 1px solid #f1f5f9;
}

/* ── View 2: Cross-App Business Cases ── */
.pe-cases-list { display: flex; flex-direction: column; gap: 14px; }
.pe-case-card {
  background: #ffffff; border: 1px solid var(--border); border-radius: var(--radius-lg);
  padding: 16px 18px; box-shadow: var(--shadow-xs);
  display: flex; flex-direction: column; gap: 13px;
}
.pe-case-head { display: flex; align-items: flex-start; justify-content: space-between; gap: 12px; flex-wrap: wrap; }
.pe-trigger-box {
  background: var(--surface-subtle); border: 1px solid var(--border); border-radius: 9px;
  padding: 9px 12px; font-size: 12.6px; color: var(--text-secondary);
}
.pe-chain-wrap {
  display: flex; align-items: stretch; gap: 8px; overflow-x: auto; padding: 6px 2px 8px;
}
.pe-chain-node {
  min-width: 210px; max-width: 265px; flex: 1 0 210px;
  background: #f8fafc; border: 1px solid var(--border); border-radius: 10px;
  padding: 10px 12px; display: flex; flex-direction: column; gap: 6px;
}
.pe-chain-node:first-child { background: var(--brand-soft); border-color: var(--brand-border); }
.pe-chain-node-top { display: flex; align-items: center; justify-content: space-between; gap: 6px; }
.pe-chain-step-pill {
  font-size: 11px; font-weight: 800; color: var(--brand); background: #ffffff;
  border: 1px solid var(--brand-border); border-radius: 999px; padding: 1.5px 7px;
}
.pe-chain-app { font-size: 13.5px; font-weight: 800; color: var(--text); }
.pe-chain-role { font-size: 12.2px; font-weight: 600; color: #334155; line-height: 1.38; }
.pe-chain-hint { font-size: 11.8px; color: var(--text-muted); line-height: 1.4; }
.pe-chain-arrow { display: flex; align-items: center; color: var(--accent); flex-shrink: 0; }

.pe-case-notes-grid {
  display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px;
}
@media (max-width: 860px) {
  .pe-case-notes-grid { grid-template-columns: 1fr; }
}
.pe-note-box {
  border-radius: 10px; padding: 11px 13px; border: 1px solid var(--border);
  display: flex; flex-direction: column; gap: 4px; font-size: 12.6px; line-height: 1.48;
}
.pe-note-box.law { background: #f0f9ff; border-color: #bae6fd; color: #0c4a6e; }
.pe-note-box.acc { background: #ecfdf5; border-color: #a7f3d0; color: #064e3b; }

/* ── View 3: 35 Apps Grid ── */
.pe-apps-grid {
  display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 13px;
}
@media (max-width: 1160px) {
  .pe-apps-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); }
}
@media (max-width: 720px) {
  .pe-apps-grid { grid-template-columns: 1fr; }
}
.pe-app-card {
  background: #ffffff; border: 1px solid var(--border); border-radius: var(--radius-lg);
  padding: 14px 15px; display: flex; flex-direction: column; justify-content: space-between; gap: 11px;
  box-shadow: var(--shadow-xs); transition: border-color .14s, transform .14s, box-shadow .14s;
}
.pe-app-card:hover { border-color: var(--brand-border); transform: translateY(-1px); box-shadow: var(--shadow-sm); }
`;

export default function PlaybooksEcosystemView({ notify, onNavigateSubView }) {
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [retryTick, setRetryTick] = useState(0);

  const [playbooksData, setPlaybooksData] = useState(null);
  const [blueprintData, setBlueprintData] = useState(null);

  const [activeView, setActiveView] = useState('playbooks');

  // View 1 state
  const [pbSearch, setPbSearch] = useState('');
  const [pbDomain, setPbDomain] = useState('Tất cả');
  const [selectedPbCode, setSelectedPbCode] = useState('');
  const [checkedSteps, setCheckedSteps] = useState(() => loadCheckedSteps());

  // View 2 state
  const [caseSearch, setCaseSearch] = useState('');
  const [casePillar, setCasePillar] = useState('Tất cả');
  const [casePlaybookFilter, setCasePlaybookFilter] = useState('');

  // View 3 state
  const [appSearch, setAppSearch] = useState('');
  const [appDomain, setAppDomain] = useState('Tất cả');
  const [syncOnly, setSyncOnly] = useState(false);
  const [exportingLawPdf, setExportingLawPdf] = useState(false);

  useEffect(() => {
    let cancelled = false;
    async function load() {
      setLoading(true);
      setError('');
      try {
        const [pbRes, bpRes] = await Promise.all([
          api.getTaxPlaybooks(),
          api.getEcosystemBlueprint()
        ]);
        if (cancelled) return;
        setPlaybooksData(pbRes || { total: 0, playbooks: [] });
        setBlueprintData(bpRes || { totalApps: 0, totalCases: 0, domains: [], apps: [], businessCases: [] });
        const firstCode = pbRes?.playbooks?.[0]?.code || '';
        setSelectedPbCode((prev) => prev || firstCode);
      } catch (err) {
        if (cancelled) return;
        const msg = err?.message || 'Không thể tải dữ liệu Playbook & Hệ sinh thái.';
        setError(msg);
        notify?.(msg, 'err');
      } finally {
        if (!cancelled) setLoading(false);
      }
    }
    load();
    return () => {
      cancelled = true;
    };
  }, [retryTick]);

  const playbooks = useMemo(() => playbooksData?.playbooks || [], [playbooksData]);
  const apps = useMemo(() => blueprintData?.apps || [], [blueprintData]);
  const domains = useMemo(() => blueprintData?.domains || [], [blueprintData]);
  const businessCases = useMemo(() => blueprintData?.businessCases || [], [blueprintData]);

  // View 1 derived data
  const pbDomains = useMemo(() => {
    const counts = new Map();
    playbooks.forEach((pb) => {
      if (!pb?.domain) return;
      counts.set(pb.domain, (counts.get(pb.domain) || 0) + 1);
    });
    return [
      { label: 'Tất cả', count: playbooks.length },
      ...Array.from(counts.entries()).map(([label, count]) => ({ label, count }))
    ];
  }, [playbooks]);

  const filteredPlaybooks = useMemo(() => {
    return playbooks.filter((pb) => {
      if (pbDomain !== 'Tất cả' && pb.domain !== pbDomain) return false;
      const stepTexts = (pb.steps || []).flatMap((s) => [s.title, s.explanation, s.lawReference, s.practicalExample]);
      return matchesQuery(
        [
          pb.code,
          pb.domain,
          pb.title,
          pb.summary,
          pb.quickFormulaOrRule,
          pb.ecosystemAppName,
          ...(pb.legalCitations || []),
          ...(pb.commonPitfalls || []),
          ...stepTexts
        ],
        pbSearch
      );
    });
  }, [playbooks, pbDomain, pbSearch]);

  useEffect(() => {
    if (filteredPlaybooks.length === 0) return;
    if (!filteredPlaybooks.some((p) => p.code === selectedPbCode)) {
      setSelectedPbCode(filteredPlaybooks[0].code);
    }
  }, [filteredPlaybooks, selectedPbCode]);

  const activePlaybook = useMemo(() => {
    return (
      filteredPlaybooks.find((p) => p.code === selectedPbCode) ||
      playbooks.find((p) => p.code === selectedPbCode) ||
      filteredPlaybooks[0] ||
      null
    );
  }, [filteredPlaybooks, playbooks, selectedPbCode]);

  const relatedCasesForActivePb = useMemo(() => {
    if (!activePlaybook?.code) return [];
    return businessCases.filter((c) => (c.relatedPlaybookCodes || []).includes(activePlaybook.code));
  }, [businessCases, activePlaybook]);

  // View 2 derived data
  const casePillars = useMemo(() => {
    const seen = new Set(DEFAULT_PILLARS.slice(1));
    businessCases.forEach((c) => {
      if (c?.pillar) seen.add(c.pillar);
    });
    return ['Tất cả', ...Array.from(seen)];
  }, [businessCases]);

  const filteredCases = useMemo(() => {
    return businessCases.filter((c) => {
      if (casePillar !== 'Tất cả' && c.pillar !== casePillar) return false;
      if (casePlaybookFilter && !(c.relatedPlaybookCodes || []).includes(casePlaybookFilter)) return false;
      const chainTexts = (c.appChain || []).flatMap((n) => [n.appName, n.appKey, n.roleInCase, n.actionHint]);
      return matchesQuery(
        [
          c.caseCode,
          c.pillar,
          c.title,
          c.trigger,
          c.summary,
          c.legalAndTaxRule,
          c.accountingNote,
          ...(c.relatedPlaybookCodes || []),
          ...chainTexts
        ],
        caseSearch
      );
    });
  }, [businessCases, casePillar, casePlaybookFilter, caseSearch]);

  // View 3 derived data
  const filteredApps = useMemo(() => {
    return apps.filter((a) => {
      if (appDomain !== 'Tất cả' && a.domain !== appDomain && a.domainLabel !== appDomain) return false;
      if (syncOnly && !a.supportsDirectSync) return false;
      return matchesQuery([a.key, a.name, a.domain, a.domainLabel, a.roleSummary, a.healthPath], appSearch);
    });
  }, [apps, appDomain, syncOnly, appSearch]);

  function getPlaybookProgress(pb) {
    const steps = pb?.steps || [];
    const total = steps.length;
    if (total === 0) return { done: 0, total: 0 };
    const done = steps.filter((s, idx) => Boolean(checkedSteps[`${pb.code}::${s.stepOrder ?? idx + 1}`])).length;
    return { done, total };
  }

  function handleToggleStep(pbCode, stepKey) {
    const fullKey = `${pbCode}::${stepKey}`;
    setCheckedSteps((prev) => {
      const next = { ...prev, [fullKey]: !prev[fullKey] };
      if (!next[fullKey]) delete next[fullKey];
      saveCheckedSteps(next);
      return next;
    });
  }

  function handleResetPlaybookSteps(pb) {
    if (!pb?.steps?.length) return;
    setCheckedSteps((prev) => {
      const next = { ...prev };
      pb.steps.forEach((s, idx) => {
        delete next[`${pb.code}::${s.stepOrder ?? idx + 1}`];
      });
      saveCheckedSteps(next);
      return next;
    });
    notify?.(`Đã đặt lại tiến độ kiểm tra của ${pb.code}.`, 'info');
  }

  function handleJumpToCasesForPlaybook(pbCode) {
    setCasePlaybookFilter(pbCode);
    setCasePillar('Tất cả');
    setCaseSearch('');
    setActiveView('cases');
  }

  function handleJumpToPlaybookFromCase(pbCode) {
    const exists = playbooks.some((p) => p.code === pbCode);
    if (!exists) {
      notify?.(`Không tìm thấy playbook ${pbCode} trong danh sách hiện tại.`, 'err');
      return;
    }
    setPbDomain('Tất cả');
    setPbSearch('');
    setSelectedPbCode(pbCode);
    setActiveView('playbooks');
  }

  const totalPlaybooks = playbooksData?.total || playbooks.length || 12;
  const totalCases = blueprintData?.totalCases || businessCases.length || 14;
  const totalApps = blueprintData?.totalApps || apps.length || 35;

  const totalCheckedOverall = useMemo(() => {
    let done = 0;
    let total = 0;
    playbooks.forEach((pb) => {
      const p = getPlaybookProgress(pb);
      done += p.done;
      total += p.total;
    });
    return { done, total };
  }, [playbooks, checkedSteps]);

  useVinaPageExport({
    title: activeView === 'cases' ? '14 Case Liên ứng dụng' : activeView === 'apps' ? 'Danh bạ 35 Ứng dụng' : '12 Playbook Nghiệp vụ & Luật 2026',
    onExportExcel: () => {
      if (activeView === 'cases') {
        return api.export.tableXlsx({
          title: '14 Case Nghiệp vụ Liên ứng dụng Đầu-Cuối',
          subtitle: `Tổng ${filteredCases.length} case khớp bộ lọc (${casePillar})`,
          fileName: '14-case-lien-ung-dung.xlsx',
          columns: ['Mã Case', 'Nhóm', 'Tiêu đề', 'Kích hoạt', 'Chuỗi ứng dụng', 'Quy định Luật & Thuế'],
          rows: filteredCases.map((c) => [
            c.caseCode,
            c.pillar,
            c.title,
            c.trigger,
            (c.appChain || []).map((n) => n.appName).join(' -> '),
            c.legalAndTaxRule
          ])
        });
      }
      if (activeView === 'apps') {
        return api.export.tableXlsx({
          title: 'Danh bạ 35 Ứng dụng Hệ sinh thái Vận hành',
          subtitle: `Tổng ${filteredApps.length} ứng dụng (${appDomain})`,
          fileName: 'danh-ba-35-ung-dung.xlsx',
          columns: ['Key', 'Tên ứng dụng', 'Nhóm', 'Vai trò', 'Đồng bộ trực tiếp', 'URL'],
          rows: filteredApps.map((a) => [
            a.key,
            a.name,
            a.domainLabel || a.domain,
            a.roleSummary,
            a.supportsDirectSync ? 'Có' : 'Tham chiếu',
            a.liveUrl || ''
          ])
        });
      }
      return api.export.tableXlsx({
        title: '12 Playbook Nghiệp vụ & Pháp lý Thuế VN 2026',
        subtitle: `Tổng ${filteredPlaybooks.length} playbook (${pbDomain})`,
        fileName: '12-playbook-luat-2026.xlsx',
        columns: ['Mã', 'Lĩnh vực', 'Tiêu đề', 'Quy tắc nhanh', 'Số bước', 'Ứng dụng liên kết'],
        rows: filteredPlaybooks.map((p) => [
          p.code,
          p.domain,
          p.title,
          p.quickFormulaOrRule,
          (p.steps || []).length,
          p.ecosystemAppName
        ])
      });
    },
    onExportPdf: () => {
      if (activeView === 'cases') {
        return api.export.tablePdf({
          title: '14 Case Nghiệp vụ Liên ứng dụng Đầu-Cuối',
          subtitle: `Trụ cột: ${casePillar} · ${filteredCases.length} case`,
          fileName: '14-case-lien-ung-dung.pdf',
          columns: ['Mã Case', 'Trụ cột', 'Tiêu đề', 'Chuỗi ứng dụng', 'Luật & Thuế'],
          rows: filteredCases.map((c) => [
            c.caseCode,
            c.pillar,
            c.title,
            (c.appChain || []).map((n) => n.appName).join(' -> '),
            c.legalAndTaxRule
          ])
        });
      }
      if (activeView === 'apps') {
        return api.export.tablePdf({
          title: 'Danh bạ 35 Ứng dụng Hệ sinh thái Vận hành',
          subtitle: `Nhóm: ${appDomain} · ${filteredApps.length} ứng dụng`,
          fileName: 'danh-ba-35-ung-dung.pdf',
          columns: ['Mã', 'Ứng dụng', 'Nhóm', 'Vai trò chính', 'Đồng bộ'],
          rows: filteredApps.map((a) => [
            a.key,
            a.name,
            a.domainLabel || a.domain,
            a.roleSummary,
            a.supportsDirectSync ? 'Đồng bộ' : 'Mở link'
          ])
        });
      }
      return api.export.playbooksLawPdf();
    }
  }, [activeView, filteredPlaybooks, filteredCases, filteredApps, pbDomain, casePillar, appDomain]);

  return (
    <div className="pe-root">
      <style>{SCOPED_STYLES}</style>

      {/* Top Hero Summary Strip */}
      <section className="pe-hero-card">
        <div className="pe-hero-head">
          <div>
            <div className="pe-hero-eyebrow">
              <Icon name="shieldCheck" size={14} />
              <span>Trung tâm Nghiệp vụ · Pháp lý &amp; 35 Ứng dụng Live</span>
            </div>
            <h2 className="pe-hero-title">
              Vừa làm việc dễ dàng vừa học, đối chiếu trực tiếp quy định Luật &amp; Thuế VN 2026
            </h2>
            <p className="pe-hero-sub">
              Tra cứu 12 Playbook chuẩn hóa theo Nghị định &amp; Thông tư hiện hành, bóc tách 14 luồng nghiệp vụ đầu-cuối (MiniHTC · MiniService · MiniDMS...) và mở nhanh toàn bộ 35 ứng dụng hệ sinh thái.
            </p>
          </div>
          <div className="row" style={{ flexWrap: 'wrap', gap: 8 }}>
            {totalCheckedOverall.total > 0 && (
              <span className="badge success" title="Tiến độ học & kiểm tra bước lưu trên trình duyệt">
                <Icon name="checkCircle" size={13} />
                Đã nắm {totalCheckedOverall.done}/{totalCheckedOverall.total} bước
              </span>
            )}
            <button
              type="button"
              className="btn ghost sm"
              onClick={() => onNavigateSubView?.('pnl-ledger')}
            >
              <Icon name="calculator" size={14} />
              Mô phỏng P&amp;L &amp; Thuế
            </button>
          </div>
        </div>

        <div className="kpi-grid" style={{ marginBottom: 0 }}>
          <KpiCard
            label="Playbook Nghiệp vụ & Luật 2026"
            value={totalPlaybooks}
            sub="Kèm công thức & bẫy dễ phạt"
            delta={`${totalCheckedOverall.done}/${totalCheckedOverall.total || 0} bước`}
            iconName="listChecks"
            tone="brand"
          />
          <KpiCard
            label="Case Đầu-Cuối"
            value={totalCases}
            sub="Chuỗi phối hợp đa ứng dụng"
            iconName="gitBranch"
            tone="info"
          />
          <KpiCard
            label="Ứng dụng Live"
            value={totalApps}
            sub={`${domains.length || 6} nhóm nghiệp vụ`}
            iconName="globe"
            tone="ok"
          />
          <KpiCard
            label="Chế độ Thuế VN 2026"
            value={7}
            sub="HKD · Kê khai · DN VAT khấu trừ"
            iconName="shieldCheck"
            tone="warn"
          />
        </div>

        {/* Segmented Switcher */}
        <div className="pe-seg-bar" role="tablist" aria-label="Chế độ xem Nghiệp vụ và Hệ sinh thái">
          {VIEW_MODES.map((m) => {
            const active = activeView === m.id;
            return (
              <button
                key={m.id}
                type="button"
                role="tab"
                aria-selected={active}
                className={`pe-seg-btn ${active ? 'active' : ''}`}
                onClick={() => setActiveView(m.id)}
              >
                <Icon name={m.icon} size={15} />
                <span>{m.label}</span>
              </button>
            );
          })}
        </div>
      </section>

      {/* Loading & Error States */}
      {loading && (
        <div className="card" style={{ padding: '28px 20px', textAlign: 'center' }}>
          <div className="row" style={{ justifyContent: 'center', gap: 10 }}>
            <Icon name="refresh" size={18} />
            <strong>Đang tải bộ Playbook Luật 2026 &amp; Bản đồ 35 ứng dụng...</strong>
          </div>
          <p className="muted" style={{ marginTop: 6 }}>
            Đồng bộ dữ liệu quy trình, trích dẫn pháp lý và chuỗi liên ứng dụng từ máy chủ.
          </p>
        </div>
      )}

      {!loading && error && (
        <div className="card" style={{ borderColor: 'var(--err-border)', background: 'var(--err-bg)' }}>
          <div className="row" style={{ justifyContent: 'space-between' }}>
            <div className="row" style={{ color: 'var(--err)' }}>
              <Icon name="alertTriangle" size={18} />
              <div>
                <strong>Không tải được dữ liệu Nghiệp vụ &amp; Hệ sinh thái</strong>
                <div style={{ fontSize: 12.5 }}>{error}</div>
              </div>
            </div>
            <button
              type="button"
              className="btn sm"
              onClick={() => setRetryTick((t) => t + 1)}
            >
              <Icon name="refresh" size={14} />
              Thử tải lại
            </button>
          </div>
        </div>
      )}

      {/* VIEW 1: 12 Playbook Nghiệp vụ & Luật */}
      {!loading && !error && activeView === 'playbooks' && (
        <>
          <div className="pe-toolbar">
            <div className="pe-toolbar-row">
              <div className="pe-search-wrap">
                <span className="pe-search-ico"><Icon name="search" size={15} /></span>
                <input
                  type="text"
                  value={pbSearch}
                  onChange={(e) => setPbSearch(e.target.value)}
                  placeholder="Tìm mã PB-TAX-01, nghị định, thông tư, MiniService, VAT, HKD..."
                  aria-label="Tìm kiếm Playbook nghiệp vụ và luật"
                />
                {pbSearch && (
                  <button
                    type="button"
                    className="pe-search-clear"
                    onClick={() => setPbSearch('')}
                    aria-label="Xóa từ khóa tìm kiếm"
                  >
                    <Icon name="x" size={14} />
                  </button>
                )}
              </div>
              <span className="muted">
                Hiển thị <strong>{filteredPlaybooks.length}</strong> / {playbooks.length} Playbook
              </span>
            </div>

            <div className="pill-tabs sourcing-cats" style={{ marginBottom: 0 }}>
              {pbDomains.map((d) => (
                <button
                  key={d.label}
                  type="button"
                  className={`pill-tab ${pbDomain === d.label ? 'active' : ''}`}
                  onClick={() => setPbDomain(d.label)}
                >
                  <span>{d.label}</span>
                  <span style={{ opacity: 0.78 }}>({d.count})</span>
                </button>
              ))}
            </div>
          </div>

          {filteredPlaybooks.length === 0 ? (
            <div className="card" style={{ textAlign: 'center', padding: '28px 18px' }}>
              <Icon name="search" size={22} />
              <div style={{ fontWeight: 700, marginTop: 8 }}>Không có Playbook nào khớp bộ lọc</div>
              <p className="muted">Thử xóa từ khóa hoặc chuyển về nhóm "Tất cả".</p>
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => {
                  setPbDomain('Tất cả');
                  setPbSearch('');
                }}
              >
                Đặt lại bộ lọc
              </button>
            </div>
          ) : (
            <div className="pe-master-detail">
              {/* Left Master List */}
              <div className="pe-master-list" role="listbox" aria-label="Danh sách Playbook">
                {filteredPlaybooks.map((pb) => {
                  const isActive = activePlaybook?.code === pb.code;
                  const prog = getPlaybookProgress(pb);
                  return (
                    <button
                      key={pb.code}
                      type="button"
                      role="option"
                      aria-selected={isActive}
                      className={`pe-pb-item ${isActive ? 'active' : ''}`}
                      onClick={() => setSelectedPbCode(pb.code)}
                    >
                      <div className="pe-pb-item-top">
                        <span className="pe-pb-code">{pb.code}</span>
                        <span className={`badge ${getDomainBadgeTone(pb.domain)}`}>{pb.domain}</span>
                      </div>
                      <div className="pe-pb-title">{pb.title}</div>
                      <div className="pe-pb-foot">
                        {pb.ecosystemAppName && (
                          <span className="pill" style={{ fontSize: 11 }}>
                            <Icon name="globe" size={11} />
                            {pb.ecosystemAppName}
                          </span>
                        )}
                        {prog.total > 0 && (
                          <span
                            className={`badge ${prog.done === prog.total ? 'success' : 'secondary'}`}
                            style={{ fontSize: 11 }}
                          >
                            {prog.done}/{prog.total} bước
                          </span>
                        )}
                      </div>
                    </button>
                  );
                })}
              </div>

              {/* Right Interactive Study & Action Sheet */}
              {activePlaybook && (() => {
                const pbUrl = safeHttpUrl(activePlaybook.ecosystemAppUrl);
                const prog = getPlaybookProgress(activePlaybook);
                return (
                  <article className="pe-detail-sheet">
                    <header className="pe-detail-head">
                      <div className="row" style={{ justifyContent: 'space-between' }}>
                        <div className="row">
                          <span className="pe-pb-code" style={{ fontSize: 12 }}>{activePlaybook.code}</span>
                          <span className={`badge ${getDomainBadgeTone(activePlaybook.domain)}`}>
                            {activePlaybook.domain}
                          </span>
                          {activePlaybook.ecosystemAppName && (
                            <span className="badge primary">
                              <Icon name="layers" size={12} />
                              {activePlaybook.ecosystemAppName}
                            </span>
                          )}
                        </div>
                        {prog.total > 0 && (
                          <div className="row">
                            <span className={`badge ${prog.done === prog.total ? 'success' : 'info'}`}>
                              <Icon name="checkCircle" size={12} />
                              Hoàn thành {prog.done}/{prog.total} bước
                            </span>
                            {prog.done > 0 && (
                              <button
                                type="button"
                                className="btn gray xs"
                                onClick={() => handleResetPlaybookSteps(activePlaybook)}
                              >
                                Đặt lại
                              </button>
                            )}
                          </div>
                        )}
                      </div>

                      <h3 style={{ margin: 0, fontSize: 17.5, fontWeight: 800, color: 'var(--text)', lineHeight: 1.3 }}>
                        {activePlaybook.title}
                      </h3>
                      <p style={{ margin: 0, fontSize: 13.2, color: 'var(--text-secondary)', lineHeight: 1.55 }}>
                        {activePlaybook.summary}
                      </p>

                      {Array.isArray(activePlaybook.legalCitations) && activePlaybook.legalCitations.length > 0 && (
                        <div className="pe-citations" aria-label="Căn cứ pháp lý">
                          {activePlaybook.legalCitations.map((cite, idx) => (
                            <span key={`${cite}-${idx}`} className="pe-cite-pill">
                              <Icon name="shieldCheck" size={12} />
                              {cite}
                            </span>
                          ))}
                        </div>
                      )}
                    </header>

                    {/* Công thức / Quy tắc vàng */}
                    {activePlaybook.quickFormulaOrRule && (
                      <div className="pe-rule-callout">
                        <div className="pe-rule-label">
                          <Icon name="award" size={14} />
                          <span>Công thức / Quy tắc vàng cần nhớ</span>
                        </div>
                        <div className="pe-rule-text">{activePlaybook.quickFormulaOrRule}</div>
                      </div>
                    )}

                    {/* Quy trình từng bước */}
                    <section>
                      <div className="row" style={{ justifyContent: 'space-between', marginBottom: 10 }}>
                        <h4 style={{ margin: 0, fontSize: 14.5, fontWeight: 800, display: 'flex', alignItems: 'center', gap: 7 }}>
                          <Icon name="listChecks" size={16} />
                          <span>Quy trình từng bước (Vừa làm vừa học)</span>
                        </h4>
                        <span className="muted">Tự động lưu tiến độ trên trình duyệt</span>
                      </div>

                      <div className="pe-steps-list">
                        {(activePlaybook.steps || []).map((step, idx) => {
                          const stepId = step.stepOrder ?? idx + 1;
                          const checked = Boolean(checkedSteps[`${activePlaybook.code}::${stepId}`]);
                          return (
                            <div key={stepId} className={`pe-step-card ${checked ? 'done' : ''}`}>
                              <div className="pe-step-head">
                                <div className="row" style={{ alignItems: 'center', flex: '1 1 280px', flexWrap: 'nowrap' }}>
                                  <span className="pe-step-num">{stepId}</span>
                                  <span className="pe-step-title">{step.title}</span>
                                </div>
                                <div className="row" style={{ gap: 6 }}>
                                  {step.lawReference && (
                                    <span className="badge info" style={{ whiteSpace: 'normal', lineHeight: 1.3 }}>
                                      <Icon name="shieldCheck" size={11} />
                                      {step.lawReference}
                                    </span>
                                  )}
                                  <label className="pe-step-check">
                                    <input
                                      type="checkbox"
                                      checked={checked}
                                      onChange={() => handleToggleStep(activePlaybook.code, stepId)}
                                    />
                                    <span>{checked ? 'Đã nắm & kiểm tra' : 'Đã hiểu / Đã kiểm tra bước này'}</span>
                                  </label>
                                </div>
                              </div>

                              <p className="pe-step-explain">{step.explanation}</p>

                              {step.practicalExample && (
                                <div className="pe-step-example">
                                  <strong style={{ color: 'var(--brand)', marginRight: 6 }}>
                                    Ví dụ thực tế:
                                  </strong>
                                  <span>{step.practicalExample}</span>
                                </div>
                              )}
                            </div>
                          );
                        })}
                      </div>
                    </section>

                    {/* Bẫy thường gặp & Lỗi dễ bị phạt */}
                    {Array.isArray(activePlaybook.commonPitfalls) && activePlaybook.commonPitfalls.length > 0 && (
                      <section className="pe-pitfall-box">
                        <div className="pe-pitfall-title">
                          <Icon name="alertTriangle" size={16} />
                          <span>Bẫy thường gặp &amp; Lỗi dễ bị truy thu / phạt</span>
                        </div>
                        <ul className="pe-pitfall-list">
                          {activePlaybook.commonPitfalls.map((pitfall, idx) => (
                            <li key={idx}>{pitfall}</li>
                          ))}
                        </ul>
                      </section>
                    )}

                    {/* Quick Action Bar */}
                    <footer className="pe-action-bar">
                      <div className="row">
                        {pbUrl ? (
                          <a
                            href={pbUrl}
                            target="_blank"
                            rel="noopener noreferrer"
                            className="btn sm"
                          >
                            <Icon name="externalLink" size={14} />
                            Mở {activePlaybook.ecosystemAppName || 'Ứng dụng liên quan'}
                          </a>
                        ) : (
                          activePlaybook.ecosystemAppName && (
                            <span className="pill">
                              <Icon name="globe" size={12} />
                              {activePlaybook.ecosystemAppName}
                            </span>
                          )
                        )}

                        <button
                          type="button"
                          className="btn ghost sm"
                          onClick={() => onNavigateSubView?.('pnl-ledger')}
                        >
                          <Icon name="calculator" size={14} />
                          Mô phỏng P&amp;L &amp; Thuế ngay
                        </button>
                      </div>

                      <button
                        type="button"
                        className="btn gray sm"
                        onClick={() => handleJumpToCasesForPlaybook(activePlaybook.code)}
                      >
                        <Icon name="gitBranch" size={14} />
                        Xem Case liên quan ({relatedCasesForActivePb.length})
                      </button>
                    </footer>
                  </article>
                );
              })()}
            </div>
          )}
        </>
      )}

      {/* VIEW 2: 14 Case Liên ứng dụng */}
      {!loading && !error && activeView === 'cases' && (
        <>
          <div className="pe-toolbar">
            <div className="pe-toolbar-row">
              <div className="pe-search-wrap">
                <span className="pe-search-ico"><Icon name="search" size={15} /></span>
                <input
                  type="text"
                  value={caseSearch}
                  onChange={(e) => setCaseSearch(e.target.value)}
                  placeholder='Tìm case theo app hoặc nghiệp vụ: "MiniService", "MiniHTC", "C/O", "KOC", "RO", "Bảo hành", "COD"...'
                  aria-label="Tìm kiếm Case liên ứng dụng"
                />
                {caseSearch && (
                  <button
                    type="button"
                    className="pe-search-clear"
                    onClick={() => setCaseSearch('')}
                    aria-label="Xóa từ khóa tìm case"
                  >
                    <Icon name="x" size={14} />
                  </button>
                )}
              </div>

              <div className="row">
                {casePlaybookFilter && (
                  <span className="badge primary" style={{ gap: 6 }}>
                    <span>Đang lọc theo Playbook: {casePlaybookFilter}</span>
                    <button
                      type="button"
                      onClick={() => setCasePlaybookFilter('')}
                      style={{
                        border: 'none',
                        background: 'transparent',
                        color: 'inherit',
                        cursor: 'pointer',
                        padding: 0,
                        display: 'inline-flex'
                      }}
                      aria-label="Bỏ lọc theo Playbook"
                    >
                      <Icon name="x" size={12} />
                    </button>
                  </span>
                )}
                <span className="muted">
                  Hiển thị <strong>{filteredCases.length}</strong> / {businessCases.length} Case
                </span>
              </div>
            </div>

            <div className="pill-tabs sourcing-cats" style={{ marginBottom: 0 }}>
              {casePillars.map((pillar) => (
                <button
                  key={pillar}
                  type="button"
                  className={`pill-tab ${casePillar === pillar ? 'active' : ''}`}
                  onClick={() => setCasePillar(pillar)}
                >
                  {pillar}
                </button>
              ))}
            </div>
          </div>

          {filteredCases.length === 0 ? (
            <div className="card" style={{ textAlign: 'center', padding: '28px 18px' }}>
              <Icon name="gitBranch" size={22} />
              <div style={{ fontWeight: 700, marginTop: 8 }}>Không tìm thấy Case phù hợp</div>
              <p className="muted">Thử thay đổi từ khóa tìm kiếm hoặc bỏ bộ lọc trụ cột / playbook.</p>
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => {
                  setCasePillar('Tất cả');
                  setCasePlaybookFilter('');
                  setCaseSearch('');
                }}
              >
                Xem toàn bộ {businessCases.length} Case
              </button>
            </div>
          ) : (
            <div className="pe-cases-list">
              {filteredCases.map((c) => (
                <article key={c.caseCode} className="pe-case-card">
                  <div className="pe-case-head">
                    <div style={{ display: 'flex', flexDirection: 'column', gap: 6, flex: '1 1 520px' }}>
                      <div className="row">
                        <span className="pe-pb-code">{c.caseCode}</span>
                        <span className={`badge ${getDomainBadgeTone(c.pillar)}`}>{c.pillar}</span>
                        <span className="pill" style={{ fontSize: 11 }}>
                          {(c.appChain || []).length} chặng ứng dụng
                        </span>
                      </div>
                      <h3 style={{ margin: 0, fontSize: 16, fontWeight: 800, color: 'var(--text)', lineHeight: 1.35 }}>
                        {c.title}
                      </h3>
                      <p style={{ margin: 0, fontSize: 13, color: 'var(--text-secondary)', lineHeight: 1.5 }}>
                        {c.summary}
                      </p>
                    </div>
                  </div>

                  {c.trigger && (
                    <div className="pe-trigger-box">
                      <strong style={{ color: 'var(--brand)', marginRight: 6 }}>
                        Điểm kích hoạt (Trigger):
                      </strong>
                      <span>{c.trigger}</span>
                    </div>
                  )}

                  {/* Visual Connected App Chain Flow */}
                  <div>
                    <div style={{ fontSize: 11.5, fontWeight: 700, textTransform: 'uppercase', letterSpacing: '0.04em', color: 'var(--text-muted)', marginBottom: 4 }}>
                      Chuỗi phối hợp liên ứng dụng
                    </div>
                    <div className="pe-chain-wrap">
                      {(c.appChain || []).map((node, idx) => {
                        const nodeUrl = safeHttpUrl(node.liveUrl);
                        const isLast = idx === (c.appChain || []).length - 1;
                        return (
                          <React.Fragment key={`${c.caseCode}-${node.stepOrder ?? idx}-${node.appKey}`}>
                            <div className="pe-chain-node">
                              <div className="pe-chain-node-top">
                                <span className="pe-chain-step-pill">Bước {node.stepOrder ?? idx + 1}</span>
                                {nodeUrl && (
                                  <a
                                    href={nodeUrl}
                                    target="_blank"
                                    rel="noopener noreferrer"
                                    className="btn ghost xs"
                                    title={`Mở ${node.appName}`}
                                  >
                                    <Icon name="externalLink" size={12} />
                                    Mở
                                  </a>
                                )}
                              </div>
                              <div className="pe-chain-app">{node.appName}</div>
                              <div className="pe-chain-role">{node.roleInCase}</div>
                              {node.actionHint && (
                                <div className="pe-chain-hint">{node.actionHint}</div>
                              )}
                            </div>
                            {!isLast && (
                              <div className="pe-chain-arrow" aria-hidden="true">
                                <Icon name="arrowRight" size={17} />
                              </div>
                            )}
                          </React.Fragment>
                        );
                      })}
                    </div>
                  </div>

                  {/* Law + Accounting Grid */}
                  <div className="pe-case-notes-grid">
                    <div className="pe-note-box law">
                      <div className="row" style={{ gap: 6, fontWeight: 800, fontSize: 12 }}>
                        <Icon name="shieldCheck" size={14} />
                        <span>Khung Pháp lý &amp; Thuế áp dụng</span>
                      </div>
                      <div>{c.legalAndTaxRule}</div>
                    </div>

                    <div className="pe-note-box acc">
                      <div className="row" style={{ gap: 6, fontWeight: 800, fontSize: 12 }}>
                        <Icon name="calculator" size={14} />
                        <span>Định khoản / Dữ liệu Kế toán</span>
                      </div>
                      <div>{c.accountingNote}</div>
                    </div>
                  </div>

                  {/* Related Playbooks */}
                  {Array.isArray(c.relatedPlaybookCodes) && c.relatedPlaybookCodes.length > 0 && (
                    <div className="row" style={{ justifyContent: 'space-between', paddingTop: 4, borderTop: '1px solid #f1f5f9' }}>
                      <div className="row" style={{ gap: 6 }}>
                        <span className="muted" style={{ fontWeight: 600 }}>Playbook đối chiếu nhanh:</span>
                        {c.relatedPlaybookCodes.map((pbCode) => (
                          <button
                            key={pbCode}
                            type="button"
                            className="btn ghost xs"
                            onClick={() => handleJumpToPlaybookFromCase(pbCode)}
                          >
                            <Icon name="listChecks" size={12} />
                            <span>{pbCode}</span>
                          </button>
                        ))}
                      </div>
                      <button
                        type="button"
                        className="btn gray xs"
                        onClick={() => onNavigateSubView?.('pnl-ledger')}
                      >
                        <Icon name="calculator" size={12} />
                        Mở mô phỏng P&amp;L
                      </button>
                    </div>
                  )}
                </article>
              ))}
            </div>
          )}
        </>
      )}

      {/* VIEW 3: Danh bạ 35 Ứng dụng Hệ sinh thái */}
      {!loading && !error && activeView === 'apps' && (
        <>
          <div className="pe-toolbar">
            <div className="pe-toolbar-row">
              <div className="pe-search-wrap">
                <span className="pe-search-ico"><Icon name="search" size={15} /></span>
                <input
                  type="text"
                  value={appSearch}
                  onChange={(e) => setAppSearch(e.target.value)}
                  placeholder="Tìm tên ứng dụng (MiniHTC, MiniService, MiniDMS, MiniHRM...), chức năng..."
                  aria-label="Tìm kiếm 35 ứng dụng hệ sinh thái"
                />
                {appSearch && (
                  <button
                    type="button"
                    className="pe-search-clear"
                    onClick={() => setAppSearch('')}
                    aria-label="Xóa từ khóa tìm ứng dụng"
                  >
                    <Icon name="x" size={14} />
                  </button>
                )}
              </div>

              <div className="row">
                <label className="pe-step-check" style={{ padding: '6px 10px' }}>
                  <input
                    type="checkbox"
                    checked={syncOnly}
                    onChange={(e) => setSyncOnly(e.target.checked)}
                  />
                  <span>Chỉ ứng dụng hỗ trợ đồng bộ trực tiếp</span>
                </label>
                <span className="muted">
                  Hiển thị <strong>{filteredApps.length}</strong> / {apps.length} Ứng dụng
                </span>
              </div>
            </div>

            <div className="pill-tabs sourcing-cats" style={{ marginBottom: 0 }}>
              <button
                type="button"
                className={`pill-tab ${appDomain === 'Tất cả' ? 'active' : ''}`}
                onClick={() => setAppDomain('Tất cả')}
              >
                Tất cả ({apps.length})
              </button>
              {domains.map((d) => (
                <button
                  key={d.id}
                  type="button"
                  className={`pill-tab ${appDomain === d.id ? 'active' : ''}`}
                  onClick={() => setAppDomain(d.id)}
                >
                  {d.label} ({d.count})
                </button>
              ))}
            </div>
          </div>

          {filteredApps.length === 0 ? (
            <div className="card" style={{ textAlign: 'center', padding: '28px 18px' }}>
              <Icon name="globe" size={22} />
              <div style={{ fontWeight: 700, marginTop: 8 }}>Không tìm thấy ứng dụng phù hợp</div>
              <p className="muted">Thử bỏ bộ lọc đồng bộ trực tiếp hoặc chọn phân hệ "Tất cả".</p>
              <button
                type="button"
                className="btn ghost sm"
                onClick={() => {
                  setAppDomain('Tất cả');
                  setSyncOnly(false);
                  setAppSearch('');
                }}
              >
                Đặt lại bộ lọc
              </button>
            </div>
          ) : (
            <div className="pe-apps-grid">
              {filteredApps.map((app) => {
                const appUrl = safeHttpUrl(app.liveUrl);
                return (
                  <article key={app.key} className="pe-app-card">
                    <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                      <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-start' }}>
                        <span className={`badge ${getDomainBadgeTone(app.domainLabel || app.domain)}`}>
                          {app.domainLabel || app.domain}
                        </span>
                        {app.supportsDirectSync ? (
                          <span className="badge success">
                            <span className="dot-live" />
                            Hỗ trợ đồng bộ trực tiếp
                          </span>
                        ) : (
                          <span className="badge secondary">Mở qua Launchpad</span>
                        )}
                      </div>

                      <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8 }}>
                        <h3 style={{ margin: 0, fontSize: 15.5, fontWeight: 800, color: 'var(--text)' }}>
                          {app.name}
                        </h3>
                        <span className="mono muted" style={{ fontSize: 11 }}>{app.key}</span>
                      </div>

                      <p style={{ margin: 0, fontSize: 12.8, color: 'var(--text-secondary)', lineHeight: 1.5 }}>
                        {app.roleSummary}
                      </p>
                    </div>

                    <div className="row" style={{ justifyContent: 'space-between', paddingTop: 10, borderTop: '1px solid #f1f5f9' }}>
                      <span className="mono muted" style={{ fontSize: 11 }}>
                        {app.healthPath || '/health'}
                      </span>

                      {appUrl ? (
                        <a
                          href={appUrl}
                          target="_blank"
                          rel="noopener noreferrer"
                          className="btn sm"
                        >
                          <Icon name="externalLink" size={13} />
                          Mở ứng dụng
                        </a>
                      ) : (
                        <button type="button" className="btn gray sm" disabled>
                          URL không hợp lệ
                        </button>
                      )}
                    </div>
                  </article>
                );
              })}
            </div>
          )}
        </>
      )}
    </div>
  );
}
