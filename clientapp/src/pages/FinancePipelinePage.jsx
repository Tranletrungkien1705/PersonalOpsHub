import React, { useEffect, useMemo, useRef, useState } from 'react';
import Icon from '../components/Icons';
import KpiCard from '../components/KpiCard';
import PaginationBar from '../components/PaginationBar';
import SubscribePulseModal from '../components/bi/SubscribePulseModal';
import DrilldownDrawer from '../components/bi/DrilldownDrawer';
import ShareSnapshotModal from '../components/bi/ShareSnapshotModal';
import CrossFilterBreadcrumb from '../components/bi/CrossFilterBreadcrumb';
import SaveViewPopover from '../components/bi/SaveViewPopover';
import { api, fmtDate, fmtMoney } from '../api/client';
import { useVinaPageExport } from '../vinacore-ui';

const ENTRY_TYPES = ['Tất cả', 'Income', 'Expense', 'TaxReserve'];
const SOURCE_CATEGORIES = [
  'Tất cả',
  'PartTimeFreelance',
  'DropshipNetProfit',
  'TaxReserve2026',
  'LivingExpense',
  'AdsAndTools',
  'OtherIncome'
];

const PIPELINE_STAGES = [
  { code: 'Lead', label: 'Lead / Mục tiêu', tone: 'secondary' },
  { code: 'Applied', label: 'Applied (Đã nộp)', tone: 'info' },
  { code: 'Interview', label: 'Interview (Phỏng vấn)', tone: 'warning' },
  { code: 'ActiveContract', label: 'ActiveContract (Đang chạy)', tone: 'primary' },
  { code: 'Invoiced', label: 'Invoiced (Xuất HĐ)', tone: 'info' },
  { code: 'Paid', label: 'Paid (Đã thu tiền)', tone: 'success' }
];

const EMPTY_CF_FORM = {
  entryCode: '',
  occurredDate: new Date().toISOString().slice(0, 10),
  entryType: 'Income',
  sourceCategory: 'PartTimeFreelance',
  title: '',
  counterparty: '',
  currency: 'VND',
  originalAmount: 10000000,
  fxRateToVnd: 1,
  taxWithheldVnd: 0,
  isTaxDeductible: false,
  linkedReferenceCode: '',
  notes: ''
};

const EMPTY_DEAL_FORM = {
  dealCode: '',
  projectTitle: '',
  clientName: '',
  platformSource: 'Direct',
  pipelineStage: 'Lead',
  billingModel: 'Hourly',
  currency: 'USD',
  hourlyOrFixedRate: 35,
  estimatedHours: 60,
  fxRateToVnd: 25450,
  invoicedAmountVnd: 0,
  paidAmountVnd: 0,
  invoiceNumber: '',
  notes: ''
};

const EMPTY_RULE_FORM = {
  ruleCode: '',
  ruleName: '',
  metricScope: 'CashflowRunway',
  comparator: 'LT',
  thresholdValue: 6,
  severity: 'Warning',
  channel: 'InApp',
  isEnabled: true,
  description: ''
};

function MonthlyCashflowSvgChart({ series = [], activeMonth = '', onSelectMonth }) {
  if (!series || series.length === 0) {
    return <div className="muted">Chưa có chuỗi dữ liệu dòng tiền theo tháng.</div>;
  }

  const w = 620;
  const h = 210;
  const padL = 56;
  const padR = 18;
  const padT = 18;
  const padB = 30;
  const maxVal = Math.max(
    ...series.map((m) => Math.max(Number(m.totalIncomeVnd || 0), Number(m.totalExpenseVnd || 0) + Number(m.taxReserveVnd || 0))),
    10_000_000
  );

  const innerW = w - padL - padR;
  const innerH = h - padT - padB;
  const slotW = innerW / series.length;
  const barW = Math.min(20, Math.max(8, slotW * 0.24));
  const yAt = (v) => padT + innerH - (Math.max(0, Number(v || 0)) / maxVal) * innerH;

  const netPoints = series.map((m, idx) => {
    const cx = padL + idx * slotW + slotW / 2;
    const cy = yAt(Math.max(0, Number(m.netSavingsVnd || 0)));
    return `${idx === 0 ? 'M' : 'L'} ${cx.toFixed(1)} ${cy.toFixed(1)}`;
  }).join(' ');

  return (
    <div>
      <div className="row" style={{ gap: 12, marginBottom: 8, fontSize: 11.5 }}>
        <span className="row" style={{ gap: 5 }}>
          <span style={{ width: 10, height: 10, borderRadius: 2, background: '#0f766e', display: 'inline-block' }} />
          <span>Part-time + Dropship (Thu)</span>
        </span>
        <span className="row" style={{ gap: 5 }}>
          <span style={{ width: 10, height: 10, borderRadius: 2, background: '#f59e0b', display: 'inline-block' }} />
          <span>Chi tiêu &amp; Thuế 2026</span>
        </span>
        <span className="row" style={{ gap: 5 }}>
          <span style={{ width: 14, height: 3, background: '#059669', display: 'inline-block' }} />
          <span>Tiết kiệm ròng</span>
        </span>
      </div>
      <svg viewBox={`0 0 ${w} ${h}`} width="100%" height="210" style={{ display: 'block' }} role="img" aria-label="Biểu đồ thu chi và tiết kiệm ròng theo tháng">
        {[0, 0.5, 1].map((r) => {
          const val = maxVal * r;
          const y = yAt(val);
          return (
            <g key={r}>
              <line x1={padL} y1={y} x2={w - padR} y2={y} stroke="#e2e8f0" strokeDasharray="3 3" />
              <text x={padL - 6} y={y + 4} textAnchor="end" fontSize="10" fill="#64748b">
                {Math.round(val / 1_000_000)}M
              </text>
            </g>
          );
        })}

        {series.map((m, idx) => {
          const cx = padL + idx * slotW + slotW / 2;
          const incY = yAt(m.totalIncomeVnd);
          const incH = Math.max(2, padT + innerH - incY);
          const burnVal = Number(m.totalExpenseVnd || 0) + Number(m.taxReserveVnd || 0);
          const burnY = yAt(burnVal);
          const burnH = Math.max(2, padT + innerH - burnY);
          return (
            <g
              key={m.monthKey}
              style={{ cursor: onSelectMonth ? 'pointer' : 'default' }}
              onClick={() => onSelectMonth?.(m.monthKey)}
            >
              <title>{`${m.monthLabel}: Thu ${fmtMoney(m.totalIncomeVnd)} | Chi+Thuế ${fmtMoney(burnVal)} | Tiết kiệm ròng ${fmtMoney(m.netSavingsVnd)} (Nhấn để Drilldown)`}</title>
              {activeMonth === m.monthKey && (
                <rect x={cx - barW - 6} y={padT} width={barW * 2 + 12} height={innerH} rx={4} fill="#0f766e" opacity="0.12" />
              )}
              <rect x={cx - barW - 2} y={incY} width={barW} height={incH} rx={3} fill="#0f766e" opacity="0.9" />
              <rect x={cx + 2} y={burnY} width={barW} height={burnH} rx={3} fill="#f59e0b" opacity="0.88" />
              <text x={cx} y={h - 8} textAnchor="middle" fontSize="10.5" fill="#475569" fontWeight="600">
                {m.monthLabel}
              </text>
            </g>
          );
        })}

        {netPoints && <path d={netPoints} fill="none" stroke="#059669" strokeWidth="2.4" />}
        {series.map((m, idx) => {
          const cx = padL + idx * slotW + slotW / 2;
          const cy = yAt(Math.max(0, Number(m.netSavingsVnd || 0)));
          return <circle key={`pt-${m.monthKey}`} cx={cx} cy={cy} r={3.6} fill="#059669" stroke="#fff" strokeWidth="1.4" />;
        })}
      </svg>
    </div>
  );
}

export default function FinancePipelinePage({ subView, notify, onAnyChange, onOpenDeal }) {
  const [biReport, setBiReport] = useState(null);
  const [cfData, setCfData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15 });
  const [cfFilters, setCfFilters] = useState({ q: '', entryType: 'Tất cả', sourceCategory: 'Tất cả', page: 1, pageSize: 15 });
  const [cfModalOpen, setCfModalOpen] = useState(false);
  const [cfEditingId, setCfEditingId] = useState(null);
  const [cfForm, setCfForm] = useState(EMPTY_CF_FORM);

  const [dealsData, setDealsData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15, stageSummary: [] });
  const [dealFilters, setDealFilters] = useState({ q: '', stage: 'Tất cả', page: 1, pageSize: 15 });
  const [dealModalOpen, setDealModalOpen] = useState(false);
  const [dealEditingId, setDealEditingId] = useState(null);
  const [dealForm, setDealForm] = useState(EMPTY_DEAL_FORM);

  const [rulesData, setRulesData] = useState({ items: [], totalCount: 0, page: 1, pageSize: 15 });
  const [ruleFilters, setRuleFilters] = useState({ q: '', severity: 'Tất cả', page: 1, pageSize: 15 });
  const [ruleEval, setRuleEval] = useState(null);
  const [ruleModalOpen, setRuleModalOpen] = useState(false);
  const [ruleEditingId, setRuleEditingId] = useState(null);
  const [ruleForm, setRuleForm] = useState(EMPTY_RULE_FORM);

  const [jobLogs, setJobLogs] = useState([]);
  const [jobLogPage, setJobLogPage] = useState(1);
  const [jobLogPageSize, setJobLogPageSize] = useState(15);
  const [jobLogStatus, setJobLogStatus] = useState('Tất cả');
  const [pulseModalOpen, setPulseModalOpen] = useState(false);
  const [snapshotModalOpen, setSnapshotModalOpen] = useState(false);
  const [drilldownState, setDrilldownState] = useState({ open: false, metric: 'cashflow', dimension: 'month', value: '' });
  const [crossFilter, setCrossFilter] = useState(null);
  const cfBackdropDown = useRef(false);
  const dealBackdropDown = useRef(false);
  const ruleBackdropDown = useRef(false);

  useVinaPageExport(() => {
    const today = new Date().toISOString().slice(0, 10).replace(/-/g, '');
    if (subView === 'contract-pipeline') {
      const items = dealsData.items || [];
      const payload = {
        title: 'Pipeline Ứng tuyển & Hợp đồng Freelance 6 Chặng',
        subtitle: `Tổng ${dealsData.totalCount ?? items.length} hồ sơ hợp đồng`,
        columns: ['Mã Deal', 'Dự án', 'Khách hàng', 'Nguồn', 'Giai đoạn', 'Mô hình', 'Đơn giá', 'Đã thu (VND)', 'Số Invoice'],
        rows: items.map((d) => [d.dealCode, d.projectTitle, d.clientName, d.platformSource, d.pipelineStage, d.billingModel, `${d.hourlyOrFixedRate} ${d.currency}`, d.paidAmountVnd || 0, d.invoiceNumber || '—'])
      };
      return {
        title: payload.title,
        onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_PipelineHopDong_${today}.xlsx` }),
        onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_PipelineHopDong_${today}.pdf` })
      };
    }
    if (subView === 'alert-rules') {
      const items = rulesData.items || [];
      const payload = {
        title: 'Quy tắc Cảnh báo Ngưỡng & SLA Vận hành',
        subtitle: `Tổng ${rulesData.totalCount ?? items.length} quy tắc cảnh báo`,
        columns: ['Mã quy tắc', 'Tên quy tắc', 'Phạm vi chỉ số', 'Điều kiện', 'Ngưỡng', 'Mức độ', 'Kênh', 'Trạng thái'],
        rows: items.map((r) => [r.ruleCode, r.ruleName, r.metricScope, r.comparator, r.thresholdValue, r.severity, r.channel, r.isEnabled ? 'Đang bật' : 'Tạm tắt'])
      };
      return {
        title: payload.title,
        onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_QuyTacCanhBao_${today}.xlsx` }),
        onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_QuyTacCanhBao_${today}.pdf` })
      };
    }
    return {
      title: 'Thu Chi Đa nguồn, Tiết kiệm ròng & Runway BI',
      onExportExcel: () => api.export.cashflowBiXlsx(),
      onExportPdf: () => api.export.cashflowBiPdf()
    };
  }, [subView, dealsData.items, dealsData.totalCount, rulesData.items, rulesData.totalCount]);

  async function loadBiAndCashflow() {
    try {
      const [bi, cf] = await Promise.all([
        api.getCashflowBiReport(),
        api.getCashflow(cfFilters)
      ]);
      setBiReport(bi);
      setCfData(cf || { items: [], totalCount: 0, page: 1, pageSize: 15 });
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function loadPipeline() {
    try {
      const res = await api.getPipelineDeals(dealFilters);
      setDealsData(res || { items: [], totalCount: 0, page: 1, pageSize: 15, stageSummary: [] });
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function loadRulesAndHistory() {
    try {
      const [rules, logs] = await Promise.all([
        api.getAlertRules(ruleFilters),
        api.getJobLogs(60)
      ]);
      setRulesData(rules || { items: [], totalCount: 0, page: 1, pageSize: 15 });
      setJobLogs(logs || []);
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  useEffect(() => {
    if (subView === 'cashflow-bi') loadBiAndCashflow();
  }, [subView, cfFilters]);

  useEffect(() => {
    if (subView === 'contract-pipeline') loadPipeline();
  }, [subView, dealFilters]);

  useEffect(() => {
    if (subView === 'alert-rules') loadRulesAndHistory();
  }, [subView, ruleFilters]);

  async function handleExport(key, fn, label) {
    if (exportingKey) return;
    setExportingKey(key);
    try {
      await fn();
      notify(`Đã xuất ${label}.`, 'ok');
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setExportingKey('');
    }
  }

  async function saveCashflow(e) {
    e.preventDefault();
    try {
      const payload = {
        ...cfForm,
        occurredDate: cfForm.occurredDate ? `${cfForm.occurredDate}T08:00:00Z` : new Date().toISOString(),
        originalAmount: Number(cfForm.originalAmount || 0),
        fxRateToVnd: Number(cfForm.fxRateToVnd || 1),
        taxWithheldVnd: Number(cfForm.taxWithheldVnd || 0)
      };
      if (cfEditingId) {
        await api.updateCashflow(cfEditingId, payload);
        notify('Đã cập nhật bút toán thu chi.', 'ok');
      } else {
        await api.createCashflow(payload);
        notify('Đã ghi nhận bút toán dòng tiền mới.', 'ok');
      }
      setCfModalOpen(false);
      await loadBiAndCashflow();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function deleteCashflow(entry) {
    try {
      await api.deleteCashflow(entry.id);
      notify(`Đã xóa giao dịch ${entry.entryCode}.`, 'ok');
      await loadBiAndCashflow();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function saveDeal(e) {
    e.preventDefault();
    try {
      const payload = {
        ...dealForm,
        hourlyOrFixedRate: Number(dealForm.hourlyOrFixedRate || 0),
        estimatedHours: Number(dealForm.estimatedHours || 0),
        fxRateToVnd: Number(dealForm.fxRateToVnd || 1),
        invoicedAmountVnd: Number(dealForm.invoicedAmountVnd || 0),
        paidAmountVnd: Number(dealForm.paidAmountVnd || 0)
      };
      if (dealEditingId) {
        await api.updatePipelineDeal(dealEditingId, payload);
        notify('Đã cập nhật hợp đồng Freelance.', 'ok');
      } else {
        await api.createPipelineDeal(payload);
        notify('Đã thêm hồ sơ mới vào Pipeline.', 'ok');
      }
      setDealModalOpen(false);
      await loadPipeline();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function changeDealStage(deal, nextStage) {
    try {
      const res = await api.advancePipelineStage(deal.id, {
        pipelineStage: nextStage,
        syncToCashflow: true
      });
      notify(
        res?.cashflowSynced
          ? `Hợp đồng ${deal.dealCode} -> ${nextStage} (đã tự động ghi nhận vào Cashflow & Dự phòng thuế 7%!).`
          : `Đã chuyển ${deal.dealCode} sang chặng ${nextStage}.`,
        'ok'
      );
      await loadPipeline();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function deleteDeal(deal) {
    try {
      await api.deletePipelineDeal(deal.id);
      notify(`Đã xóa hợp đồng ${deal.dealCode}.`, 'ok');
      await loadPipeline();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function saveRule(e) {
    e.preventDefault();
    try {
      const payload = { ...ruleForm, thresholdValue: Number(ruleForm.thresholdValue || 0) };
      if (ruleEditingId) {
        await api.updateAlertRule(ruleEditingId, payload);
        notify('Đã cập nhật quy tắc cảnh báo.', 'ok');
      } else {
        await api.createAlertRule(payload);
        notify('Đã tạo quy tắc cảnh báo mới.', 'ok');
      }
      setRuleModalOpen(false);
      await loadRulesAndHistory();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function evaluateRulesNow() {
    try {
      const res = await api.evaluateAlertRules();
      setRuleEval(res);
      notify(`Đã đánh giá ${res.evaluatedCount} quy tắc: ${res.triggeredCount} cảnh báo kích hoạt.`, res.triggeredCount > 0 ? 'err' : 'ok');
      await loadRulesAndHistory();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  const filteredJobLogs = useMemo(
    () => jobLogs.filter((l) => jobLogStatus === 'Tất cả' || l.status === jobLogStatus),
    [jobLogs, jobLogStatus]
  );
  const safeJobLogPage = Math.min(jobLogPage, Math.max(1, Math.ceil(filteredJobLogs.length / jobLogPageSize)));
  const pagedJobLogs = useMemo(() => {
    const start = (safeJobLogPage - 1) * jobLogPageSize;
    return filteredJobLogs.slice(start, start + jobLogPageSize);
  }, [filteredJobLogs, safeJobLogPage, jobLogPageSize]);

  return (
    <div data-view={subView}>
      {subView === 'cashflow-bi' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="wallet" size={20} />
                <span>Thu Chi Đa nguồn, Tiết kiệm ròng &amp; Runway BI (2026)</span>
              </h1>
              <p className="view-subtitle">
                Tổng hợp thu nhập Part-time/Freelance + lãi ròng Dropship + dự phòng thuế 2026 để đo tiết kiệm ròng hàng tháng và Runway cá nhân.
              </p>
            </div>
            <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
              <SaveViewPopover
                screenKey="cashflow-bi"
                currentFilters={cfFilters}
                onApplyView={(f) => setCfFilters({ ...cfFilters, ...(f || {}), page: 1 })}
                notify={notify}
              />
              <button type="button" className="btn ghost" onClick={() => setPulseModalOpen(true)}>
                <Icon name="mail" size={14} />
                <span>Đăng ký Pulse</span>
              </button>
              <button type="button" className="btn ghost" onClick={() => setSnapshotModalOpen(true)}>
                <Icon name="lock" size={14} />
                <span>Chia sẻ Snapshot</span>
              </button>
              <button
                type="button"
                className="btn"
                onClick={() => {
                  setCfEditingId(null);
                  setCfForm(EMPTY_CF_FORM);
                  setCfModalOpen(true);
                }}
              >
                <Icon name="plus" size={14} />
                <span>Thêm Thu / Chi</span>
              </button>
            </div>
          </div>

          <CrossFilterBreadcrumb
            crossFilter={crossFilter}
            onClear={() => {
              setCrossFilter(null);
              setCfFilters((prev) => ({ ...prev, month: undefined, sourceCategory: 'Tất cả', page: 1 }));
            }}
            onOpenDrilldown={(cf) => setDrilldownState({ open: true, metric: cf.metric, dimension: cf.dimension, value: cf.value })}
          />

          {biReport && (
            <>
              <div className="kpi-grid">
                <KpiCard
                  label="Tổng Thu Đa Nguồn"
                  value={fmtMoney(biReport.totalIncomeVnd)}
                  sub={`Part-time ${fmtMoney(biReport.totalPartTimeIncomeVnd)} · Dropship ${fmtMoney(biReport.totalDropshipNetProfitVnd)}`}
                  delta={`TB ${fmtMoney(biReport.avgMonthlyIncomeVnd)}/th`}
                  iconName="wallet"
                  tone="brand"
                />
                <KpiCard
                  label="Tiết kiệm Ròng Lũy kế"
                  value={fmtMoney(biReport.netCumulativeSavingsVnd)}
                  sub={`TB tiết kiệm: ${fmtMoney(biReport.avgMonthlyNetSavingsVnd)}/tháng`}
                  delta="Net Savings"
                  iconName="trendingUp"
                  tone="ok"
                />
                <KpiCard
                  label="Runway Cá nhân"
                  value={`${Number(biReport.runwayMonths || 0).toFixed(1)} tháng`}
                  sub={`Burn TB: ${fmtMoney(biReport.avgMonthlyBurnVnd)}/tháng`}
                  delta={biReport.runwayMonths >= 6 ? 'An toàn >= 6T' : 'Cần tích lũy'}
                  iconName="shieldCheck"
                  tone={biReport.runwayMonths >= 6 ? 'ok' : 'warn'}
                />
                <KpiCard
                  label="Dự phòng Thuế 2026"
                  value={fmtMoney(biReport.totalTaxReservedVnd)}
                  sub={`Ước tính phải nộp: ${fmtMoney(biReport.estimatedTax2026DueVnd)}`}
                  delta={`Phủ ${biReport.taxReserveCoveragePct}%`}
                  iconName="calculator"
                  tone="info"
                />
              </div>

              <div className="dash-grid-2">
                <div className="card" style={{ marginBottom: 0 }}>
                  <div className="card-header">
                    <h2 className="card-title">
                      <Icon name="barChart" size={16} />
                      <span>Thu nhập Đa nguồn vs Chi tiêu &amp; Tiết kiệm ròng Theo Tháng</span>
                    </h2>
                  </div>
                  <MonthlyCashflowSvgChart
                    series={biReport.monthlySeries}
                    activeMonth={crossFilter?.dimension === 'month' ? crossFilter.value : ''}
                    onSelectMonth={(monthKey) => setDrilldownState({ open: true, metric: 'cashflow', dimension: 'month', value: monthKey })}
                  />
                </div>

                <div className="card" style={{ marginBottom: 0 }}>
                  <div className="card-header">
                    <h2 className="card-title">
                      <Icon name="shieldCheck" size={16} />
                      <span>Đối soát Nguồn Live &amp; Ngưỡng Thuế HKD 2026</span>
                    </h2>
                    <span className={`badge ${biReport.taxThreshold1BnPct >= 85 ? 'warning' : 'success'}`}>
                      {biReport.taxThreshold1BnPct}% / 1 tỷ
                    </span>
                  </div>
                  <div style={{ marginBottom: 12 }}>
                    <div className="row" style={{ justifyContent: 'space-between', fontSize: 12.5, marginBottom: 4 }}>
                      <span>Doanh thu gộp tính ngưỡng NĐ 141/2026</span>
                      <strong className="mono">{fmtMoney(biReport.ytdGrossRevenueVnd)} / 1.000.000.000đ</strong>
                    </div>
                    <div style={{ height: 10, background: '#f1f5f9', borderRadius: 99, overflow: 'hidden' }}>
                      <div
                        style={{
                          width: `${Math.min(100, biReport.taxThreshold1BnPct)}%`,
                          height: '100%',
                          background: biReport.taxThreshold1BnPct >= 85 ? '#d97706' : '#0f766e',
                          borderRadius: 99
                        }}
                      />
                    </div>
                    <div className="muted" style={{ fontSize: 11.5, marginTop: 4 }}>{biReport.taxThresholdStatus}</div>
                  </div>
                  <div className="kv-grid">
                    <div>
                      <div className="kv-label">Lãi ròng đơn TMĐT Live</div>
                      <div className="kv-val mono" style={{ color: 'var(--ok)' }}>{fmtMoney(biReport.liveEcommerceNetProfitVnd)}</div>
                    </div>
                    <div>
                      <div className="kv-label">Freelance Pipeline đã thu</div>
                      <div className="kv-val mono" style={{ color: 'var(--brand)' }}>{fmtMoney(biReport.liveFreelancePaidVnd)}</div>
                    </div>
                    <div>
                      <div className="kv-label">Chênh lệch Quỹ Thuế 2026</div>
                      <div className="kv-val mono" style={{ color: biReport.taxReserveGapVnd > 0 ? 'var(--warn)' : 'var(--ok)' }}>
                        {biReport.taxReserveGapVnd > 0 ? `Thiếu ${fmtMoney(biReport.taxReserveGapVnd)}` : `Dư ${fmtMoney(Math.abs(biReport.taxReserveGapVnd))}`}
                      </div>
                    </div>
                    <div>
                      <div className="kv-label">Tổng chi tiêu &amp; Ads/Tools</div>
                      <div className="kv-val mono">{fmtMoney(biReport.totalLivingAndOpsExpenseVnd)}</div>
                    </div>
                  </div>
                </div>
              </div>
            </>
          )}

          <div className="card">
            <div className="filter-bar">
              <div className="f-item">
                <label htmlFor="cf-search">Tìm theo nội dung / mã GD / đối tác</label>
                <input
                  id="cf-search"
                  value={cfFilters.q}
                  onChange={(e) => setCfFilters({ ...cfFilters, q: e.target.value, page: 1 })}
                  placeholder="VD: Nordic, Dropship, Thuế..."
                />
              </div>
              <div className="f-item" style={{ maxWidth: 180 }}>
                <label>Loại giao dịch</label>
                <select value={cfFilters.entryType} onChange={(e) => setCfFilters({ ...cfFilters, entryType: e.target.value, page: 1 })}>
                  {ENTRY_TYPES.map((t) => <option key={t} value={t}>{t}</option>)}
                </select>
              </div>
              <div className="f-item" style={{ maxWidth: 220 }}>
                <label>Nguồn dòng tiền</label>
                <select value={cfFilters.sourceCategory} onChange={(e) => setCfFilters({ ...cfFilters, sourceCategory: e.target.value, page: 1 })}>
                  {SOURCE_CATEGORIES.map((c) => <option key={c} value={c}>{c}</option>)}
                </select>
              </div>
            </div>

            <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table>
                  <thead>
                    <tr>
                      <th>Ngày</th>
                      <th>Mã GD &amp; Nguồn</th>
                      <th>Nội dung &amp; Đối tác</th>
                      <th>Loại</th>
                      <th className="right">Số tiền (VND)</th>
                      <th className="right">Thuế khấu trừ</th>
                      <th className="right">Thao tác</th>
                    </tr>
                  </thead>
                  <tbody>
                    {(cfData.items || []).map((e) => (
                      <tr key={e.id}>
                        <td className="mono">{fmtDate(e.occurredDate)}</td>
                        <td>
                          <div className="mono" style={{ fontWeight: 700 }}>{e.entryCode}</div>
                          <span className="badge info">{e.sourceCategory}</span>
                        </td>
                        <td>
                          <div style={{ fontWeight: 600 }}>{e.title}</div>
                          <div className="muted" style={{ fontSize: 11.5 }}>{e.counterparty}{e.linkedReferenceCode ? ` · Ref: ${e.linkedReferenceCode}` : ''}</div>
                        </td>
                        <td>
                          <span className={`badge ${e.entryType === 'Income' ? 'success' : e.entryType === 'TaxReserve' ? 'warning' : 'danger'}`}>
                            {e.entryType}
                          </span>
                        </td>
                        <td className="right mono" style={{ fontWeight: 700, color: e.entryType === 'Income' ? 'var(--ok)' : 'var(--text)' }}>
                          {e.entryType === 'Income' ? '+' : '-'}{fmtMoney(e.amountVnd)}
                        </td>
                        <td className="right mono muted">{fmtMoney(e.taxWithheldVnd)}</td>
                        <td className="right">
                          <div className="row" style={{ justifyContent: 'flex-end' }}>
                            <button
                              type="button"
                              className="btn gray xs"
                              aria-label="Sửa giao dịch"
                              onClick={() => {
                                setCfEditingId(e.id);
                                setCfForm({
                                  entryCode: e.entryCode,
                                  occurredDate: String(e.occurredDate || '').slice(0, 10),
                                  entryType: e.entryType,
                                  sourceCategory: e.sourceCategory,
                                  title: e.title,
                                  counterparty: e.counterparty,
                                  currency: e.currency,
                                  originalAmount: e.originalAmount,
                                  fxRateToVnd: e.fxRateToVnd,
                                  taxWithheldVnd: e.taxWithheldVnd,
                                  isTaxDeductible: Boolean(e.isTaxDeductible),
                                  linkedReferenceCode: e.linkedReferenceCode || '',
                                  notes: e.notes || ''
                                });
                                setCfModalOpen(true);
                              }}
                            >
                              <Icon name="edit" size={13} />
                            </button>
                            <button type="button" className="btn danger-ghost xs" aria-label="Xóa giao dịch" onClick={() => deleteCashflow(e)}>
                              <Icon name="trash" size={13} />
                            </button>
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <PaginationBar
                page={cfData.page}
                pageSize={cfData.pageSize}
                totalItems={cfData.totalCount}
                onPageChange={(next) => setCfFilters({ ...cfFilters, page: next })}
                onPageSizeChange={(next) => setCfFilters({ ...cfFilters, pageSize: next, page: 1 })}
                itemLabel="giao dịch"
              />
            </div>
          </div>
        </>
      )}

      {subView === 'contract-pipeline' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="briefcase" size={20} />
                <span>Pipeline Ứng tuyển &amp; Hợp đồng Freelance 6 Chặng</span>
              </h1>
              <p className="view-subtitle">
                Lead → Applied → Interview → ActiveContract → Invoiced → Paid (tự động đồng bộ tiền thực thu &amp; quỹ thuế 7% sang Cashflow).
              </p>
            </div>
            <div className="row" style={{ gap: 8, flexWrap: 'wrap' }}>
              <SaveViewPopover
                screenKey="contract-pipeline"
                currentFilters={dealFilters}
                onApplyView={(f) => setDealFilters({ ...dealFilters, ...(f || {}), page: 1 })}
                notify={notify}
              />
              <button type="button" className="btn ghost" onClick={() => setSnapshotModalOpen(true)}>
                <Icon name="lock" size={14} />
                <span>Chia sẻ Snapshot</span>
              </button>
              <button
                type="button"
                className="btn"
                onClick={() => {
                  setDealEditingId(null);
                  setDealForm(EMPTY_DEAL_FORM);
                  setDealModalOpen(true);
                }}
              >
                <Icon name="plus" size={14} />
                <span>Tạo Hợp đồng / Lead</span>
              </button>
            </div>
          </div>

          <div className="kpi-grid" style={{ gridTemplateColumns: 'repeat(auto-fit, minmax(175px, 1fr))' }}>
            {PIPELINE_STAGES.map((st) => {
              const found = (dealsData.stageSummary || []).find((x) => x.stage === st.code) || { count: 0, totalValueVnd: 0 };
              const active = dealFilters.stage === st.code;
              return (
                <button
                  key={st.code}
                  type="button"
                  className="kpi"
                  style={{
                    textAlign: 'left',
                    cursor: 'pointer',
                    borderColor: active ? 'var(--brand)' : undefined,
                    background: active ? 'var(--brand-soft)' : undefined
                  }}
                  onClick={() => setDealFilters({ ...dealFilters, stage: active ? 'Tất cả' : st.code, page: 1 })}
                >
                  <div className="kpi-top">
                    <span className={`badge ${st.tone}`}>{st.code}</span>
                    <strong className="mono">{found.count} HĐ</strong>
                  </div>
                  <div className="kpi-val" style={{ fontSize: 16 }}>{fmtMoney(found.totalValueVnd)}</div>
                  <div className="kpi-sub">{st.label}</div>
                </button>
              );
            })}
          </div>

          <div className="card">
            <div className="filter-bar">
              <div className="f-item">
                <label htmlFor="deal-search">Tìm theo dự án / khách hàng / mã HĐ</label>
                <input
                  id="deal-search"
                  value={dealFilters.q}
                  onChange={(e) => setDealFilters({ ...dealFilters, q: e.target.value, page: 1 })}
                  placeholder="VD: Nordic, .NET, DEAL-2026..."
                />
              </div>
              <div className="f-item" style={{ maxWidth: 220 }}>
                <label>Chặng Pipeline</label>
                <select value={dealFilters.stage} onChange={(e) => setDealFilters({ ...dealFilters, stage: e.target.value, page: 1 })}>
                  <option value="Tất cả">Tất cả 6 chặng</option>
                  {PIPELINE_STAGES.map((s) => <option key={s.code} value={s.code}>{s.label}</option>)}
                </select>
              </div>
            </div>

            <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table data-no-row-detail="true">
                  <thead>
                    <tr>
                      <th>Mã HĐ &amp; Dự án</th>
                      <th>Khách hàng</th>
                      <th>Đơn giá / Mô hình</th>
                      <th className="right">Giá trị HĐ</th>
                      <th className="right">Đã thu / Invoice</th>
                      <th className="right">Thuế 7%</th>
                      <th>Chuyển chặng</th>
                      <th className="right">Thao tác</th>
                    </tr>
                  </thead>
                  <tbody>
                    {(dealsData.items || []).map((d) => (
                      <tr
                        key={d.id}
                        className="row-clickable"
                        data-no-row-detail="true"
                        onClick={() => onOpenDeal && onOpenDeal(d)}
                        title="Nhấn để mở Không gian Hợp đồng & Quỹ Thuế toàn trang"
                      >
                        <td>
                          <div style={{ fontWeight: 700, color: 'var(--brand)' }}>{d.projectTitle}</div>
                          <div className="mono muted" style={{ fontSize: 11 }}>{d.dealCode} · {d.platformSource}</div>
                        </td>
                        <td>{d.clientName}</td>
                        <td className="mono" style={{ fontSize: 12 }}>
                          {d.hourlyOrFixedRate.toLocaleString('en-US')} {d.currency} · {d.billingModel} ({d.estimatedHours}h)
                        </td>
                        <td className="right mono" style={{ fontWeight: 700 }}>{fmtMoney(d.contractValueVnd)}</td>
                        <td className="right">
                          <div className="mono" style={{ fontWeight: 700, color: d.paidAmountVnd > 0 ? 'var(--ok)' : 'var(--text-muted)' }}>
                            {fmtMoney(d.paidAmountVnd)}
                          </div>
                          {d.invoiceNumber && <div className="mono muted" style={{ fontSize: 11 }}>{d.invoiceNumber}</div>}
                        </td>
                        <td className="right mono muted">{fmtMoney(d.taxReserve7PctVnd)}</td>
                        <td onClick={(e) => e.stopPropagation()}>
                          <select
                            aria-label={`Chặng ${d.dealCode}`}
                            value={d.pipelineStage}
                            onChange={(e) => changeDealStage(d, e.target.value)}
                            style={{ minWidth: 145, padding: '4px 6px', fontSize: 12 }}
                          >
                            {PIPELINE_STAGES.map((s) => <option key={s.code} value={s.code}>{s.code}</option>)}
                          </select>
                        </td>
                        <td className="right" onClick={(e) => e.stopPropagation()}>
                          <div className="row" style={{ justifyContent: 'flex-end' }}>
                            <button
                              type="button"
                              className="btn ghost xs"
                              onClick={() => onOpenDeal && onOpenDeal(d)}
                            >
                              Chi tiết ›
                            </button>
                            <button
                              type="button"
                              className="btn gray xs"
                              aria-label="Sửa hợp đồng"
                              onClick={() => {
                                setDealEditingId(d.id);
                                setDealForm({
                                  dealCode: d.dealCode,
                                  projectTitle: d.projectTitle,
                                  clientName: d.clientName,
                                  platformSource: d.platformSource,
                                  pipelineStage: d.pipelineStage,
                                  billingModel: d.billingModel,
                                  currency: d.currency,
                                  hourlyOrFixedRate: d.hourlyOrFixedRate,
                                  estimatedHours: d.estimatedHours,
                                  fxRateToVnd: d.fxRateToVnd,
                                  invoicedAmountVnd: d.invoicedAmountVnd,
                                  paidAmountVnd: d.paidAmountVnd,
                                  invoiceNumber: d.invoiceNumber || '',
                                  notes: d.notes || ''
                                });
                                setDealModalOpen(true);
                              }}
                            >
                              <Icon name="edit" size={13} />
                            </button>
                            <button type="button" className="btn danger-ghost xs" aria-label="Xóa hợp đồng" onClick={() => deleteDeal(d)}>
                              <Icon name="trash" size={13} />
                            </button>
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <PaginationBar
                page={dealsData.page}
                pageSize={dealsData.pageSize}
                totalItems={dealsData.totalCount}
                onPageChange={(next) => setDealFilters({ ...dealFilters, page: next })}
                onPageSizeChange={(next) => setDealFilters({ ...dealFilters, pageSize: next, page: 1 })}
                itemLabel="hợp đồng"
              />
            </div>
          </div>
        </>
      )}

      {subView === 'alert-rules' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="alertTriangle" size={20} />
                <span>Quy tắc Cảnh báo Ngưỡng &amp; Lịch sử Thực thi Jobs</span>
              </h1>
              <p className="view-subtitle">
                Kiểm soát tự động Runway cá nhân, ngưỡng thuế 1 tỷ 2026, trần chi phí tháng và SLA Job tự động.
              </p>
            </div>
            <div className="row">
              <button type="button" className="btn ghost" onClick={evaluateRulesNow}>
                <Icon name="zap" size={14} />
                <span>Đánh giá Quy tắc Ngay</span>
              </button>
              <button
                type="button"
                className="btn"
                onClick={() => {
                  setRuleEditingId(null);
                  setRuleForm(EMPTY_RULE_FORM);
                  setRuleModalOpen(true);
                }}
              >
                <Icon name="plus" size={14} />
                <span>Tạo Quy tắc Mới</span>
              </button>
            </div>
          </div>

          {ruleEval && (
            <div className="card" style={{ borderColor: ruleEval.triggeredCount > 0 ? 'var(--warn-border)' : 'var(--ok-border)', background: ruleEval.triggeredCount > 0 ? 'var(--warn-bg)' : 'var(--ok-bg)' }}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="zap" size={16} />
                  <span>Kết quả Đánh giá Live ({ruleEval.triggeredCount}/{ruleEval.evaluatedCount} quy tắc kích hoạt)</span>
                </h2>
              </div>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                {(ruleEval.items || []).map((ev) => (
                  <div key={ev.ruleId} className="launch-item" style={{ background: '#fff' }}>
                    <div>
                      <strong>{ev.ruleName}</strong>
                      <div className="muted" style={{ fontSize: 11.5 }}>{ev.message}</div>
                    </div>
                    <span className={`badge ${ev.isTriggered ? 'danger' : 'success'}`}>
                      {ev.isTriggered ? `ALERT · ${ev.severity}` : 'OK'}
                    </span>
                  </div>
                ))}
              </div>
            </div>
          )}

          <div className="card">
            <div className="card-header">
              <h2 className="card-title">
                <Icon name="shieldCheck" size={16} />
                <span>Danh sách Quy tắc Cảnh báo ({rulesData.totalCount})</span>
              </h2>
              <div className="row" style={{ gap: 8 }}>
                <input
                  style={{ width: 220 }}
                  value={ruleFilters.q}
                  onChange={(e) => setRuleFilters({ ...ruleFilters, q: e.target.value, page: 1 })}
                  placeholder="Tìm quy tắc..."
                />
                <select style={{ width: 140 }} value={ruleFilters.severity} onChange={(e) => setRuleFilters({ ...ruleFilters, severity: e.target.value, page: 1 })}>
                  <option value="Tất cả">Tất cả mức</option>
                  <option value="Critical">Critical</option>
                  <option value="Warning">Warning</option>
                  <option value="Info">Info</option>
                </select>
              </div>
            </div>

            <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table>
                  <thead>
                    <tr>
                      <th>Mã &amp; Tên quy tắc</th>
                      <th>Chỉ số theo dõi</th>
                      <th className="right">Điều kiện ngưỡng</th>
                      <th className="right">Giá trị đo cuối</th>
                      <th>Mức độ</th>
                      <th>Trạng thái</th>
                      <th className="right">Thao tác</th>
                    </tr>
                  </thead>
                  <tbody>
                    {(rulesData.items || []).map((r) => (
                      <tr key={r.id}>
                        <td>
                          <div style={{ fontWeight: 700 }}>{r.ruleName}</div>
                          <div className="mono muted" style={{ fontSize: 11 }}>{r.ruleCode} · {r.description}</div>
                        </td>
                        <td><span className="badge info">{r.metricScope}</span></td>
                        <td className="right mono">{r.comparator} {Number(r.thresholdValue).toLocaleString('vi-VN')}</td>
                        <td className="right mono">{r.lastEvalValue !== null && r.lastEvalValue !== undefined ? Number(r.lastEvalValue).toLocaleString('vi-VN') : '—'}</td>
                        <td>
                          <span className={`badge ${r.severity === 'Critical' ? 'danger' : r.severity === 'Warning' ? 'warning' : 'info'}`}>
                            {r.severity}
                          </span>
                        </td>
                        <td>
                          <span className={`badge ${r.isEnabled ? 'success' : 'secondary'}`}>
                            {r.isEnabled ? 'Đang bật' : 'Tạm tắt'}
                          </span>
                        </td>
                        <td className="right">
                          <div className="row" style={{ justifyContent: 'flex-end' }}>
                            <button
                              type="button"
                              className="btn ghost xs"
                              onClick={async () => {
                                await api.toggleAlertRule(r.id);
                                await loadRulesAndHistory();
                              }}
                            >
                              {r.isEnabled ? 'Tắt' : 'Bật'}
                            </button>
                            <button
                              type="button"
                              className="btn gray xs"
                              aria-label="Sửa quy tắc"
                              onClick={() => {
                                setRuleEditingId(r.id);
                                setRuleForm({
                                  ruleCode: r.ruleCode,
                                  ruleName: r.ruleName,
                                  metricScope: r.metricScope,
                                  comparator: r.comparator,
                                  thresholdValue: r.thresholdValue,
                                  severity: r.severity,
                                  channel: r.channel,
                                  isEnabled: r.isEnabled,
                                  description: r.description || ''
                                });
                                setRuleModalOpen(true);
                              }}
                            >
                              <Icon name="edit" size={13} />
                            </button>
                            <button
                              type="button"
                              className="btn danger-ghost xs"
                              aria-label="Xóa quy tắc"
                              onClick={async () => {
                                await api.deleteAlertRule(r.id);
                                notify(`Đã xóa quy tắc ${r.ruleCode}.`, 'ok');
                                await loadRulesAndHistory();
                              }}
                            >
                              <Icon name="trash" size={13} />
                            </button>
                          </div>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <PaginationBar
                page={rulesData.page}
                pageSize={rulesData.pageSize}
                totalItems={rulesData.totalCount}
                onPageChange={(next) => setRuleFilters({ ...ruleFilters, page: next })}
                onPageSizeChange={(next) => setRuleFilters({ ...ruleFilters, pageSize: next, page: 1 })}
                itemLabel="quy tắc"
              />
            </div>
          </div>

          <div className="card">
            <div className="card-header">
              <h2 className="card-title">
                <Icon name="history" size={16} />
                <span>Lịch sử Thực thi Scheduled Jobs ({filteredJobLogs.length})</span>
              </h2>
              <div className="pill-tabs" style={{ marginBottom: 0 }}>
                {['Tất cả', 'Success', 'Warning', 'Failed'].map((st) => (
                  <button
                    key={st}
                    type="button"
                    className={`pill-tab ${jobLogStatus === st ? 'active' : ''}`}
                    onClick={() => { setJobLogStatus(st); setJobLogPage(1); }}
                  >
                    {st}
                  </button>
                ))}
              </div>
            </div>
            <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table>
                  <thead>
                    <tr>
                      <th>Thời điểm</th>
                      <th>Tên Job</th>
                      <th>Nguồn</th>
                      <th>Trạng thái</th>
                      <th className="right">Xử lý</th>
                      <th className="right">Độ trễ</th>
                      <th>Tóm tắt</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedJobLogs.map((l) => (
                      <tr key={l.id}>
                        <td className="mono">{fmtDate(l.startedAt)}</td>
                        <td style={{ fontWeight: 600 }}>{l.jobName}</td>
                        <td><span className="badge secondary">{l.trigger}</span></td>
                        <td><span className={`badge ${l.status === 'Success' ? 'success' : l.status === 'Warning' ? 'warning' : 'danger'}`}>{l.status}</span></td>
                        <td className="right mono">{l.itemsProcessed}</td>
                        <td className="right mono">{l.durationMs} ms</td>
                        <td>{l.summary}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <PaginationBar
                page={safeJobLogPage}
                pageSize={jobLogPageSize}
                totalItems={filteredJobLogs.length}
                onPageChange={setJobLogPage}
                onPageSizeChange={(next) => { setJobLogPageSize(next); setJobLogPage(1); }}
                itemLabel="nhật ký Job"
              />
            </div>
          </div>
        </>
      )}

      {cfModalOpen && (
        <div
          className="modal-bg"
          onMouseDown={(e) => { cfBackdropDown.current = e.target === e.currentTarget; }}
          onClick={(e) => {
            if (cfBackdropDown.current && e.target === e.currentTarget) setCfModalOpen(false);
            cfBackdropDown.current = false;
          }}
        >
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={saveCashflow}>
            <div className="modal-head">
              <h2>{cfEditingId ? 'Chỉnh sửa bút toán dòng tiền' : 'Ghi nhận Thu / Chi / Dự phòng Thuế'}</h2>
              <button type="button" className="btn gray xs" onClick={() => setCfModalOpen(false)} aria-label="Đóng">
                <Icon name="x" size={14} />
              </button>
            </div>
            <div className="modal-body">
              <div className="form-grid">
                <div>
                  <label>Loại giao dịch</label>
                  <select value={cfForm.entryType} onChange={(e) => setCfForm({ ...cfForm, entryType: e.target.value })}>
                    <option value="Income">Income (Thu nhập)</option>
                    <option value="Expense">Expense (Chi phí)</option>
                    <option value="TaxReserve">TaxReserve (Dự phòng Thuế 2026)</option>
                  </select>
                </div>
                <div>
                  <label>Nguồn dòng tiền</label>
                  <select value={cfForm.sourceCategory} onChange={(e) => setCfForm({ ...cfForm, sourceCategory: e.target.value })}>
                    {SOURCE_CATEGORIES.filter((c) => c !== 'Tất cả').map((c) => <option key={c} value={c}>{c}</option>)}
                  </select>
                </div>
                <div>
                  <label>Tiêu đề giao dịch</label>
                  <input required value={cfForm.title} onChange={(e) => setCfForm({ ...cfForm, title: e.target.value })} placeholder="VD: Thanh toán sprint .NET 8" />
                </div>
                <div>
                  <label>Đối tác / Kênh</label>
                  <input value={cfForm.counterparty} onChange={(e) => setCfForm({ ...cfForm, counterparty: e.target.value })} placeholder="VD: Nordic SaaS / Shopee" />
                </div>
                <div>
                  <label>Ngày phát sinh</label>
                  <input type="date" value={cfForm.occurredDate} onChange={(e) => setCfForm({ ...cfForm, occurredDate: e.target.value })} />
                </div>
                <div>
                  <label>Tiền tệ &amp; Tỷ giá VND</label>
                  <div className="row" style={{ gap: 6, flexWrap: 'nowrap' }}>
                    <select style={{ width: 90 }} value={cfForm.currency} onChange={(e) => setCfForm({ ...cfForm, currency: e.target.value, fxRateToVnd: e.target.value === 'VND' ? 1 : 25450 })}>
                      <option value="VND">VND</option>
                      <option value="USD">USD</option>
                      <option value="EUR">EUR</option>
                    </select>
                    <input type="number" step="1" value={cfForm.fxRateToVnd} onChange={(e) => setCfForm({ ...cfForm, fxRateToVnd: e.target.value })} />
                  </div>
                </div>
                <div>
                  <label>Số tiền nguyên tệ</label>
                  <input type="number" step="0.01" required value={cfForm.originalAmount} onChange={(e) => setCfForm({ ...cfForm, originalAmount: e.target.value })} />
                </div>
                <div>
                  <label>Thuế khấu trừ (VND)</label>
                  <input type="number" value={cfForm.taxWithheldVnd} onChange={(e) => setCfForm({ ...cfForm, taxWithheldVnd: e.target.value })} />
                </div>
              </div>
              <div style={{ marginTop: 10 }}>
                <label>Ghi chú</label>
                <textarea rows="2" value={cfForm.notes} onChange={(e) => setCfForm({ ...cfForm, notes: e.target.value })} />
              </div>
            </div>
            <div className="modal-foot">
              <button type="button" className="btn ghost" onClick={() => setCfModalOpen(false)}>Hủy</button>
              <button type="submit" className="btn">Lưu bút toán</button>
            </div>
          </form>
        </div>
      )}

      {dealModalOpen && (
        <div
          className="modal-bg"
          onMouseDown={(e) => { dealBackdropDown.current = e.target === e.currentTarget; }}
          onClick={(e) => {
            if (dealBackdropDown.current && e.target === e.currentTarget) setDealModalOpen(false);
            dealBackdropDown.current = false;
          }}
        >
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={saveDeal}>
            <div className="modal-head">
              <h2>{dealEditingId ? 'Cập nhật Hợp đồng Freelance' : 'Thêm Hợp đồng / Cơ hội Pipeline'}</h2>
              <button type="button" className="btn gray xs" onClick={() => setDealModalOpen(false)} aria-label="Đóng">
                <Icon name="x" size={14} />
              </button>
            </div>
            <div className="modal-body">
              <div className="form-grid">
                <div>
                  <label>Tên dự án</label>
                  <input required value={dealForm.projectTitle} onChange={(e) => setDealForm({ ...dealForm, projectTitle: e.target.value })} />
                </div>
                <div>
                  <label>Khách hàng</label>
                  <input required value={dealForm.clientName} onChange={(e) => setDealForm({ ...dealForm, clientName: e.target.value })} />
                </div>
                <div>
                  <label>Giai đoạn Pipeline</label>
                  <select value={dealForm.pipelineStage} onChange={(e) => setDealForm({ ...dealForm, pipelineStage: e.target.value })}>
                    {PIPELINE_STAGES.map((s) => <option key={s.code} value={s.code}>{s.label}</option>)}
                  </select>
                </div>
                <div>
                  <label>Mô hình &amp; Tiền tệ</label>
                  <div className="row" style={{ gap: 6, flexWrap: 'nowrap' }}>
                    <select value={dealForm.billingModel} onChange={(e) => setDealForm({ ...dealForm, billingModel: e.target.value })}>
                      <option value="Hourly">Hourly</option>
                      <option value="Fixed">Fixed</option>
                      <option value="Retainer">Retainer</option>
                    </select>
                    <select style={{ width: 90 }} value={dealForm.currency} onChange={(e) => setDealForm({ ...dealForm, currency: e.target.value, fxRateToVnd: e.target.value === 'VND' ? 1 : 25450 })}>
                      <option value="USD">USD</option>
                      <option value="VND">VND</option>
                      <option value="EUR">EUR</option>
                    </select>
                  </div>
                </div>
                <div>
                  <label>Đơn giá ({dealForm.currency})</label>
                  <input type="number" step="0.01" value={dealForm.hourlyOrFixedRate} onChange={(e) => setDealForm({ ...dealForm, hourlyOrFixedRate: e.target.value })} />
                </div>
                <div>
                  <label>Số giờ dự kiến</label>
                  <input type="number" step="1" value={dealForm.estimatedHours} onChange={(e) => setDealForm({ ...dealForm, estimatedHours: e.target.value })} />
                </div>
                <div>
                  <label>Đã thanh toán (VND)</label>
                  <input type="number" value={dealForm.paidAmountVnd} onChange={(e) => setDealForm({ ...dealForm, paidAmountVnd: e.target.value })} />
                </div>
                <div>
                  <label>Số Invoice</label>
                  <input value={dealForm.invoiceNumber} onChange={(e) => setDealForm({ ...dealForm, invoiceNumber: e.target.value })} />
                </div>
              </div>
              <div style={{ marginTop: 10 }}>
                <label>Ghi chú</label>
                <textarea rows="2" value={dealForm.notes} onChange={(e) => setDealForm({ ...dealForm, notes: e.target.value })} />
              </div>
            </div>
            <div className="modal-foot">
              <button type="button" className="btn ghost" onClick={() => setDealModalOpen(false)}>Hủy</button>
              <button type="submit" className="btn">Lưu hồ sơ</button>
            </div>
          </form>
        </div>
      )}

      {ruleModalOpen && (
        <div
          className="modal-bg"
          onMouseDown={(e) => { ruleBackdropDown.current = e.target === e.currentTarget; }}
          onClick={(e) => {
            if (ruleBackdropDown.current && e.target === e.currentTarget) setRuleModalOpen(false);
            ruleBackdropDown.current = false;
          }}
        >
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={saveRule}>
            <div className="modal-head">
              <h2>{ruleEditingId ? 'Sửa Quy tắc Cảnh báo' : 'Tạo Quy tắc Cảnh báo Ngưỡng'}</h2>
              <button type="button" className="btn gray xs" onClick={() => setRuleModalOpen(false)} aria-label="Đóng">
                <Icon name="x" size={14} />
              </button>
            </div>
            <div className="modal-body">
              <div className="form-grid">
                <div>
                  <label>Tên quy tắc</label>
                  <input required value={ruleForm.ruleName} onChange={(e) => setRuleForm({ ...ruleForm, ruleName: e.target.value })} />
                </div>
                <div>
                  <label>Chỉ số theo dõi</label>
                  <select value={ruleForm.metricScope} onChange={(e) => setRuleForm({ ...ruleForm, metricScope: e.target.value })}>
                    <option value="CashflowRunway">CashflowRunway (Tháng)</option>
                    <option value="TaxThresholdYtd2026">TaxThresholdYtd2026 (VND)</option>
                    <option value="MonthlyExpenseCap">MonthlyExpenseCap (VND)</option>
                    <option value="JobFailureRate">JobFailureRate (%)</option>
                    <option value="PipelineStaleLeads">PipelineStaleLeads (Tin)</option>
                  </select>
                </div>
                <div>
                  <label>Toán tử so sánh</label>
                  <select value={ruleForm.comparator} onChange={(e) => setRuleForm({ ...ruleForm, comparator: e.target.value })}>
                    <option value="LT">Nhỏ hơn (&lt;)</option>
                    <option value="LTE">Nhỏ hơn hoặc bằng (&lt;=)</option>
                    <option value="GT">Lớn hơn (&gt;)</option>
                    <option value="GTE">Lớn hơn hoặc bằng (&gt;=)</option>
                  </select>
                </div>
                <div>
                  <label>Giá trị ngưỡng</label>
                  <input type="number" step="0.1" required value={ruleForm.thresholdValue} onChange={(e) => setRuleForm({ ...ruleForm, thresholdValue: e.target.value })} />
                </div>
                <div>
                  <label>Mức độ</label>
                  <select value={ruleForm.severity} onChange={(e) => setRuleForm({ ...ruleForm, severity: e.target.value })}>
                    <option value="Critical">Critical</option>
                    <option value="Warning">Warning</option>
                    <option value="Info">Info</option>
                  </select>
                </div>
                <div>
                  <label>Kênh thông báo</label>
                  <select value={ruleForm.channel} onChange={(e) => setRuleForm({ ...ruleForm, channel: e.target.value })}>
                    <option value="InApp">InApp</option>
                    <option value="EmailDryRun">EmailDryRun</option>
                    <option value="Webhook">Webhook</option>
                  </select>
                </div>
              </div>
              <div style={{ marginTop: 10 }}>
                <label>Mô tả quy tắc</label>
                <textarea rows="2" value={ruleForm.description} onChange={(e) => setRuleForm({ ...ruleForm, description: e.target.value })} />
              </div>
            </div>
            <div className="modal-foot">
              <button type="button" className="btn ghost" onClick={() => setRuleModalOpen(false)}>Hủy</button>
              <button type="submit" className="btn">Lưu quy tắc</button>
            </div>
          </form>
        </div>
      )}

      <SubscribePulseModal
        open={pulseModalOpen}
        onClose={() => setPulseModalOpen(false)}
        defaultScope="CashflowBi"
        notify={notify}
        onSaved={() => onAnyChange?.()}
      />

      <ShareSnapshotModal
        open={snapshotModalOpen}
        onClose={() => setSnapshotModalOpen(false)}
        defaultTitle="Ảnh chụp BI Dòng tiền & Pipeline 2026"
        scope="finance"
        filters={subView === 'contract-pipeline' ? dealFilters : cfFilters}
        payload={{ biReport, stageSummary: dealsData.stageSummary }}
        notify={notify}
      />

      <DrilldownDrawer
        open={drilldownState.open}
        onClose={() => setDrilldownState((s) => ({ ...s, open: false }))}
        metric={drilldownState.metric}
        dimension={drilldownState.dimension}
        value={drilldownState.value}
        onSelectCrossFilter={(cf) => {
          setCrossFilter(cf);
          if (cf.dimension === 'month') {
            setCfFilters((prev) => ({ ...prev, month: cf.value, page: 1 }));
          } else if (cf.dimension === 'sourceCategory') {
            setCfFilters((prev) => ({ ...prev, sourceCategory: cf.value, page: 1 }));
          }
        }}
        notify={notify}
      />
    </div>
  );
}
