import React, { useEffect, useMemo, useRef, useState } from 'react';
import Icon, { getStepActionIcon } from '../components/Icons';
import DetailDrawer from '../components/DetailDrawer';
import PaginationBar from '../components/PaginationBar';
import { api, fmtDate, fmtMoney } from '../api/client';
import { normalizeStepResult, normalizeWorkflowStep, parseJsonArraySafe } from '../utils/safety';
import { useVinaPageExport } from '../vinacore-ui';

const CHANNELS = ['Tất cả', 'Shopee', 'TikTok Shop', 'Website', 'Zalo'];
const ORDER_STATUSES = ['Mới', 'Đang đóng gói', 'Đang giao', 'Hoàn tất', 'CSKH', 'Hoàn/Hủy'];

const DEFAULT_NEW_WF = {
  code: '',
  name: '',
  channel: 'Đa kênh',
  triggerName: 'Khi có đơn hàng mới',
  conditionExpression: "Order.Status == 'Mới'",
  description: 'Tự động xác thực tồn kho, tạo phiếu đóng gói và thông báo khách hàng.',
  isEnabled: true,
  stepsJson: JSON.stringify([
    { Order: 1, Title: 'Kiểm tra tồn kho SKU', ActionType: 'InventoryCheck', Detail: 'Đối chiếu số lượng đặt với tồn khả dụng' },
    { Order: 2, Title: 'Xuất phiếu đóng gói', ActionType: 'PackingSlip', Detail: 'Tạo mã vận đơn và ghi chú kho' },
    { Order: 3, Title: 'Gửi thông báo xác nhận', ActionType: 'Notify', Detail: 'Cập nhật trạng thái đơn và gửi email' }
  ], null, 2)
};

export default function WorkflowsPage({ subView, notify, onAnyChange, onOpenWorkflow }) {
  const [workflows, setWorkflows] = useState([]);
  const [wfLogs, setWfLogs] = useState([]);
  const [products, setProducts] = useState([]);
  const [allProducts, setAllProducts] = useState([]);
  const [orders, setOrders] = useState([]);
  const [executingId, setExecutingId] = useState(null);
  const [lastRunDetail, setLastRunDetail] = useState(null);

  const [channelFilter, setChannelFilter] = useState('Tất cả');
  const [orderStatusFilter, setOrderStatusFilter] = useState('Tất cả');

  const [simForm, setSimForm] = useState({
    costPrice: 390000,
    salePrice: 699000,
    platformFeePercent: 10,
    shippingFee: 24000,
    adsCostPerUnit: 68000
  });
  const [simResult, setSimResult] = useState(null);
  const [simError, setSimError] = useState('');
  const simReqIdRef = useRef(0);
  const simDebounceRef = useRef(null);
  const simAbortRef = useRef(null);

  const [wfModal, setWfModal] = useState(false);
  const [newWf, setNewWf] = useState(DEFAULT_NEW_WF);

  const [skuModal, setSkuModal] = useState(false);
  const [newSku, setNewSku] = useState({
    sku: '', name: '', channel: 'Shopee', category: 'Phụ kiện Setup',
    costPrice: 200000, salePrice: 399000, platformFeePercent: 9.5, shippingFee: 25000, adsCostPerUnit: 40000,
    stockQty: 30, reorderPoint: 10
  });

  const [orderModal, setOrderModal] = useState(false);
  const [newOrder, setNewOrder] = useState({
    channel: 'Shopee', customerName: '', customerEmail: '', productSku: 'SKU-KB-K2PRO', quantity: 1, notes: ''
  });

  const [selectedWf, setSelectedWf] = useState(null);
  const [selectedSku, setSelectedSku] = useState(null);
  const [selectedOrder, setSelectedOrder] = useState(null);
  const [selectedWfLog, setSelectedWfLog] = useState(null);

  const [skuPage, setSkuPage] = useState(1);
  const [skuPageSize, setSkuPageSize] = useState(15);
  const [orderPage, setOrderPage] = useState(1);
  const [orderPageSize, setOrderPageSize] = useState(15);
  const [wfLogPage, setWfLogPage] = useState(1);
  const [wfLogPageSize, setWfLogPageSize] = useState(15);
  const wfBackdropDown = useRef(false);
  const skuBackdropDown = useRef(false);
  const orderBackdropDown = useRef(false);

  useVinaPageExport(() => {
    const today = new Date().toISOString().slice(0, 10).replace(/-/g, '');
    if (subView === 'sku-profit') {
      const payload = {
        title: 'Danh mục SKU & Tính Lãi ròng TMĐT',
        subtitle: `Kênh: ${channelFilter} · Tổng ${products.length} SKU`,
        columns: ['Mã SKU', 'Tên sản phẩm', 'Kênh', 'Giá vốn', 'Giá bán', 'Phí sàn %', 'Ads/đơn', 'Lãi ròng/đơn', 'Tồn kho'],
        rows: products.map((p) => [p.sku, p.name, p.channel, p.costPrice || 0, p.salePrice || 0, `${p.platformFeePercent ?? 0}%`, p.adsCostPerUnit || 0, p.netProfitPerUnit ?? 0, p.stockQty ?? 0])
      };
      return {
        title: payload.title,
        onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_DanhMucSkuTMDT_${today}.xlsx` }),
        onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_DanhMucSkuTMDT_${today}.pdf` })
      };
    }
    if (subView === 'orders') {
      const payload = {
        title: 'Đơn hàng Đa kênh & Đối soát Lãi ròng',
        subtitle: `Kênh: ${channelFilter} · Trạng thái: ${orderStatusFilter} · Tổng ${orders.length} đơn`,
        columns: ['Mã đơn', 'Kênh', 'Khách hàng', 'SKU', 'SL', 'Doanh thu (VND)', 'Lãi ròng (VND)', 'Trạng thái', 'Ngày tạo'],
        rows: orders.map((o) => [o.orderCode, o.channel, o.customerName, o.productSku, o.quantity, o.totalRevenue || 0, o.netProfit || 0, o.status, fmtDate(o.orderedAt || o.createdAt)])
      };
      return {
        title: payload.title,
        onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_DonHangDaKen_${today}.xlsx` }),
        onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_DonHangDaKen_${today}.pdf` })
      };
    }
    if (subView === 'wf-logs') {
      const payload = {
        title: 'Nhật ký Chạy Workflow TMĐT',
        subtitle: `Tổng ${wfLogs.length} lần thực thi`,
        columns: ['Mã Log', 'Tên Workflow', 'Trạng thái', 'Số bước OK', 'Thời lượng (ms)', 'Thời gian', 'Tóm tắt'],
        rows: wfLogs.map((l) => [l.id, l.workflowName || l.workflowCode, l.status, l.stepsCompleted ?? '—', l.durationMs ?? 0, fmtDate(l.startedAt), l.summary || ''])
      };
      return {
        title: payload.title,
        onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_NhatKyWorkflow_${today}.xlsx` }),
        onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_NhatKyWorkflow_${today}.pdf` })
      };
    }
    const payload = {
      title: 'Studio Workflow Tự động hóa TMĐT',
      subtitle: `Tổng ${workflows.length} Pipeline`,
      columns: ['Mã Workflow', 'Tên Pipeline', 'Kênh áp dụng', 'Trigger', 'Trạng thái', 'Số lần chạy'],
      rows: workflows.map((w) => [w.code, w.name, w.channel, w.triggerName, w.isEnabled ? 'Đang bật' : 'Tạm tắt', w.runCount ?? 0])
    };
    return {
      title: payload.title,
      onExportExcel: () => api.export.tableXlsx({ ...payload, fileName: `PersonalOps_WorkflowsTMDT_${today}.xlsx` }),
      onExportPdf: () => api.export.tablePdf({ ...payload, fileName: `PersonalOps_WorkflowsTMDT_${today}.pdf` })
    };
  }, [subView, workflows, products, orders, wfLogs, channelFilter, orderStatusFilter]);

  async function loadAll() {
    try {
      const [wfs, logs, prods, ords, allProds] = await Promise.all([
        api.getWorkflows(),
        api.getWorkflowLogs(35),
        api.getProducts('', channelFilter),
        api.getOrders('', orderStatusFilter, channelFilter),
        channelFilter === 'Tất cả' ? Promise.resolve(null) : api.getProducts('', 'Tất cả')
      ]);
      setWorkflows(wfs || []);
      setWfLogs(logs || []);
      setProducts(prods || []);
      setAllProducts((allProds ?? prods) || []);
      setOrders(ords || []);
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  useEffect(() => {
    setSkuPage(1);
    setOrderPage(1);
    loadAll();
  }, [channelFilter, orderStatusFilter]);

  useEffect(() => {
    setNewOrder((prev) => {
      if (allProducts.length === 0) {
        return prev.productSku === '' ? prev : { ...prev, productSku: '' };
      }
      if (!allProducts.some((p) => p.sku === prev.productSku)) {
        return { ...prev, productSku: products[0]?.sku || allProducts[0]?.sku || '' };
      }
      return prev;
    });
  }, [allProducts, products]);

  useEffect(() => {
    runSimulate(simForm, true);
    return () => {
      if (simDebounceRef.current) clearTimeout(simDebounceRef.current);
      if (simAbortRef.current) simAbortRef.current.abort();
    };
  }, []);

  function validateSimForm(customForm) {
    const rawValues = [
      customForm.costPrice,
      customForm.salePrice,
      customForm.platformFeePercent,
      customForm.shippingFee,
      customForm.adsCostPerUnit
    ];
    if (rawValues.some((v) => v === '' || v === null || v === undefined || Number.isNaN(Number(v)))) {
      return { valid: false, error: 'Vui lòng nhập đầy đủ giá trị số hợp lệ để mô phỏng.' };
    }

    const payload = {
      costPrice: Number(customForm.costPrice),
      salePrice: Number(customForm.salePrice),
      platformFeePercent: Number(customForm.platformFeePercent),
      shippingFee: Number(customForm.shippingFee),
      adsCostPerUnit: Number(customForm.adsCostPerUnit)
    };

    if (payload.salePrice <= 0) {
      return { valid: false, error: 'Giá bán sau giảm phải lớn hơn 0đ.' };
    }
    if (payload.platformFeePercent < 0 || payload.platformFeePercent > 80) {
      return { valid: false, error: 'Phí sàn + Thanh toán phải nằm trong khoảng 0% đến 80%.' };
    }
    if (payload.costPrice < 0 || payload.shippingFee < 0 || payload.adsCostPerUnit < 0) {
      return { valid: false, error: 'Giá vốn, phí ship và chi phí Ads không được âm.' };
    }

    return { valid: true, payload };
  }

  async function executeSimulate(payload) {
    const reqId = ++simReqIdRef.current;
    if (simAbortRef.current) simAbortRef.current.abort();
    const controller = new AbortController();
    simAbortRef.current = controller;

    try {
      const res = await api.simulateMargin(payload, { signal: controller.signal });
      if (reqId !== simReqIdRef.current) return;
      setSimError('');
      setSimResult(res);
    } catch (err) {
      if (err?.name === 'AbortError' || reqId !== simReqIdRef.current) return;
      setSimResult(null);
      setSimError(err?.message || 'Dữ liệu mô phỏng không hợp lệ.');
    }
  }

  function runSimulate(customForm = simForm, immediate = false) {
    if (simDebounceRef.current) {
      clearTimeout(simDebounceRef.current);
      simDebounceRef.current = null;
    }

    const check = validateSimForm(customForm);
    if (!check.valid) {
      simReqIdRef.current += 1;
      if (simAbortRef.current) simAbortRef.current.abort();
      setSimResult(null);
      setSimError(check.error);
      return;
    }

    setSimError('');
    if (immediate) {
      executeSimulate(check.payload);
    } else {
      simDebounceRef.current = setTimeout(() => {
        executeSimulate(check.payload);
      }, 220);
    }
  }

  async function handleExecuteWorkflow(wf) {
    setExecutingId(wf.id);
    try {
      const res = await api.executeWorkflow(wf.id);
      setLastRunDetail(res.log);
      notify(`Đã thực thi "${wf.name}": ${res.log.summary}`, 'ok');
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    } finally {
      setExecutingId(null);
    }
  }

  async function handleToggleWorkflow(wf) {
    try {
      const updated = await api.toggleWorkflow(wf.id);
      notify(`Đã ${wf.isEnabled ? 'tạm dừng' : 'bật'} workflow "${wf.name}"`, 'ok');
      if (selectedWf?.id === wf.id) setSelectedWf(updated);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleCreateWorkflow(e) {
    e.preventDefault();
    try {
      await api.createWorkflow(newWf);
      notify(`Đã tạo Workflow ${newWf.code}.`, 'ok');
      setWfModal(false);
      setNewWf(DEFAULT_NEW_WF);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleCreateSku(e) {
    e.preventDefault();
    try {
      await api.createProduct({
        ...newSku,
        costPrice: Number(newSku.costPrice),
        salePrice: Number(newSku.salePrice),
        platformFeePercent: Number(newSku.platformFeePercent),
        shippingFee: Number(newSku.shippingFee),
        adsCostPerUnit: Number(newSku.adsCostPerUnit),
        stockQty: Number(newSku.stockQty),
        reorderPoint: Number(newSku.reorderPoint)
      });
      notify(`Đã thêm SKU ${newSku.sku} và tự động tính lãi ròng.`, 'ok');
      setSkuModal(false);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  function openOrderModal() {
    const defaultChannel = channelFilter !== 'Tất cả' ? channelFilter : 'Shopee';
    const preferredSku = (channelFilter !== 'Tất cả' ? products[0]?.sku : null)
      || (allProducts.some((p) => p.sku === newOrder.productSku) ? newOrder.productSku : null)
      || allProducts[0]?.sku
      || '';
    setNewOrder({
      channel: defaultChannel,
      customerName: '',
      customerEmail: '',
      productSku: preferredSku,
      quantity: 1,
      notes: ''
    });
    setOrderModal(true);
  }

  async function handleCreateOrder(e) {
    e.preventDefault();
    try {
      await api.createOrder({ ...newOrder, quantity: Number(newOrder.quantity) });
      notify('Đã tạo đơn hàng mới, trừ tồn kho & tính lãi ròng tự động.', 'ok');
      setOrderModal(false);
      setNewOrder((prev) => ({
        ...prev,
        customerName: '',
        customerEmail: '',
        quantity: 1,
        notes: ''
      }));
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleOrderStatus(order, status) {
    try {
      const updated = await api.updateOrderStatus(order.id, { status });
      notify(`Đơn ${order.orderCode} -> ${status}`, 'ok');
      if (selectedOrder?.id === order.id && updated) setSelectedOrder(updated);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  function loadSkuIntoSimulator(p) {
    const next = {
      costPrice: p.costPrice,
      salePrice: p.salePrice,
      platformFeePercent: p.platformFeePercent,
      shippingFee: p.shippingFee,
      adsCostPerUnit: p.adsCostPerUnit
    };
    setSimForm(next);
    runSimulate(next);
    setSelectedSku(null);
    notify(`Đã nạp thông số ${p.sku} vào Máy tính Lãi ròng.`, 'ok');
  }

  const safeSkuPage = Math.min(skuPage, Math.max(1, Math.ceil(products.length / skuPageSize)));
  const pagedProducts = useMemo(() => {
    const start = (safeSkuPage - 1) * skuPageSize;
    return products.slice(start, start + skuPageSize);
  }, [products, safeSkuPage, skuPageSize]);

  const safeOrderPage = Math.min(orderPage, Math.max(1, Math.ceil(orders.length / orderPageSize)));
  const pagedOrders = useMemo(() => {
    const start = (safeOrderPage - 1) * orderPageSize;
    return orders.slice(start, start + orderPageSize);
  }, [orders, safeOrderPage, orderPageSize]);

  const safeWfLogPage = Math.min(wfLogPage, Math.max(1, Math.ceil(wfLogs.length / wfLogPageSize)));
  const pagedWfLogs = useMemo(() => {
    const start = (safeWfLogPage - 1) * wfLogPageSize;
    return wfLogs.slice(start, start + wfLogPageSize);
  }, [wfLogs, safeWfLogPage, wfLogPageSize]);

  return (
    <div data-view={subView}>
      {subView === 'studio' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="gitBranch" size={20} />
                <span>Studio Workflow TMĐT ({workflows.length} Pipeline)</span>
              </h1>
              <p className="view-subtitle">
                Thiết kế &amp; thực thi tuần tự từng bước luồng tự động hóa TMĐT. Nhấn vào từng thẻ Pipeline để mở Không gian Workflow Builder toàn trang.
              </p>
            </div>
            <div className="row">
              <button type="button" className="btn" onClick={() => setWfModal(true)}>
                <Icon name="plus" size={15} />
                <span>Tạo Workflow mới</span>
              </button>
            </div>
          </div>

          {lastRunDetail && (
            <div
              className="card"
              style={{
                background: 'var(--ok-bg)',
                borderColor: 'var(--ok-border)',
                padding: '12px 16px',
                marginBottom: 14
              }}
            >
              <div className="row" style={{ justifyContent: 'space-between' }}>
                <div className="row" style={{ gap: 8 }}>
                  <Icon name="checkCircle" size={17} />
                  <strong>Kết quả vừa chạy ({lastRunDetail.workflowName}):</strong>
                  <span>{lastRunDetail.summary}</span>
                </div>
                <span className="badge success mono">{lastRunDetail.durationMs} ms · {lastRunDetail.stepsSucceeded}/{lastRunDetail.stepsTotal} bước</span>
              </div>
              {parseJsonArraySafe(lastRunDetail.stepResultsJson).length > 0 && (
                <div className="row" style={{ marginTop: 8, gap: 6 }}>
                  {parseJsonArraySafe(lastRunDetail.stepResultsJson).map(normalizeStepResult).map((sr, i) => (
                    <span key={`${sr.order}-${i}`} className="badge primary">
                      Bước {sr.order}: {sr.title} ({sr.status})
                    </span>
                  ))}
                </div>
              )}
            </div>
          )}

          {workflows.map((wf) => {
            const steps = parseJsonArraySafe(wf.stepsJson).map(normalizeWorkflowStep);
            return (
              <div
                key={wf.id}
                className="wf-card"
                onClick={() => (onOpenWorkflow ? onOpenWorkflow(wf) : setSelectedWf(wf))}
                title="Nhấn để mở Multi-Step Workflow Builder toàn trang"
              >
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
                  <div style={{ minWidth: 0, flex: 1 }}>
                    <div className="row">
                      <strong style={{ fontSize: 14.5 }}>{wf.name}</strong>
                      <span className="badge info">{wf.channel}</span>
                      <span className={`badge ${wf.isEnabled ? 'success' : 'secondary'}`}>
                        {wf.isEnabled ? 'Đang bật' : 'Tạm dừng'}
                      </span>
                    </div>
                    <div className="muted" style={{ marginTop: 3 }}>{wf.description}</div>
                  </div>
                  <div className="row" onClick={(e) => e.stopPropagation()}>
                    <span className="muted mono" style={{ fontSize: 11.5 }}>{wf.totalRuns} lần · {fmtDate(wf.lastRunAt)}</span>
                    <button
                      type="button"
                      className="btn sm"
                      disabled={executingId === wf.id}
                      onClick={() => handleExecuteWorkflow(wf)}
                    >
                      <Icon name="play" size={13} />
                      <span>{executingId === wf.id ? 'Đang chạy...' : 'Chạy thử Workflow'}</span>
                    </button>
                    <button type="button" className="btn ghost sm" onClick={() => (onOpenWorkflow ? onOpenWorkflow(wf) : setSelectedWf(wf))}>
                      Mở Builder ›
                    </button>
                    <button type="button" className="btn ghost sm" onClick={() => handleToggleWorkflow(wf)}>
                      {wf.isEnabled ? 'Tắt' : 'Bật'}
                    </button>
                  </div>
                </div>

                <div className="wf-pipeline">
                  <div className="wf-node trigger">
                    <div className="wf-node-head">
                      <span className="wf-step-num">
                        <Icon name="zap" size={12} />
                        <span>Trigger</span>
                      </span>
                      <span className="wf-action-badge">Event</span>
                    </div>
                    <div className="wf-node-title">{wf.triggerName}</div>
                    <div className="wf-node-desc mono">{wf.conditionExpression}</div>
                  </div>

                  {steps.map((s, idx) => (
                    <React.Fragment key={`${wf.id}-step-${s.order}-${idx}`}>
                      <div className="wf-arrow" aria-hidden="true">
                        <Icon name="arrowRight" size={16} />
                      </div>
                      <div className="wf-step">
                        <div className="wf-node-head">
                          <span className="wf-step-num">
                            <Icon name={getStepActionIcon(s.actionType)} size={12} />
                            <span>Bước {s.order}</span>
                          </span>
                          <span className="wf-action-badge">{s.actionType}</span>
                        </div>
                        <div className="wf-node-title">{s.title}</div>
                        <div className="wf-node-desc">{s.detail}</div>
                      </div>
                    </React.Fragment>
                  ))}
                </div>
              </div>
            );
          })}
        </>
      )}

      {subView === 'sku-profit' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="package" size={20} />
                <span>Danh mục SKU &amp; Tính Lãi ròng TMĐT ({products.length} SKU)</span>
              </h1>
              <p className="view-subtitle">
                Kiểm soát biên lợi nhuận sau phí sàn, đóng gói/ship và Ads. Nhấn vào từng SKU để xem phân rã chi phí và nạp vào Simulator.
              </p>
            </div>
            <div className="row">
              <select value={channelFilter} onChange={(e) => setChannelFilter(e.target.value)} style={{ width: 155 }} aria-label="Lọc kênh SKU">
                {CHANNELS.map((c) => <option key={c} value={c}>{c}</option>)}
              </select>
              <button type="button" className="btn" onClick={() => setSkuModal(true)}>
                <Icon name="plus" size={15} />
                <span>Thêm SKU</span>
              </button>
            </div>
          </div>

          <div className="dash-grid-2">
            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="package" size={16} />
                  <span>Bảng Danh mục SKU ({products.length})</span>
                </h2>
              </div>

              <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
                <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                  <table>
                    <thead>
                      <tr>
                        <th>SKU &amp; Sản phẩm</th>
                        <th className="right">Giá vốn</th>
                        <th className="right">Giá bán</th>
                        <th className="right">Phí + Ship + Ads</th>
                        <th className="right">Lãi ròng</th>
                        <th className="right">Tồn</th>
                      </tr>
                    </thead>
                    <tbody>
                      {pagedProducts.map((p) => {
                      const feeAmt = (p.salePrice * p.platformFeePercent) / 100 + p.shippingFee + p.adsCostPerUnit;
                      const lowStock = p.stockQty <= p.reorderPoint;
                      return (
                        <tr
                          key={p.id}
                          className="row-clickable"
                          onClick={() => setSelectedSku(p)}
                          title="Nhấn để mở SKU Margin Breakdown Drawer"
                        >
                          <td>
                            <div style={{ fontWeight: 600 }}>{p.name}</div>
                            <div className="mono muted" style={{ fontSize: 11 }}>{p.sku} · {p.channel}</div>
                          </td>
                          <td className="right mono">{fmtMoney(p.costPrice)}</td>
                          <td className="right mono">{fmtMoney(p.salePrice)}</td>
                          <td className="right mono muted">{fmtMoney(feeAmt)} ({p.platformFeePercent}%)</td>
                          <td className="right">
                            <div className="mono" style={{ fontWeight: 700, color: p.netProfit > 0 ? 'var(--ok)' : 'var(--err)' }}>
                              {fmtMoney(p.netProfit)}
                            </div>
                            <span className={`badge ${p.marginPercent >= 15 ? 'success' : p.marginPercent >= 5 ? 'warning' : 'danger'}`}>
                              {p.marginPercent}%
                            </span>
                          </td>
                          <td className="right">
                            <span className={`badge ${lowStock ? 'danger' : 'secondary'}`}>
                              {p.stockQty}{lowStock ? ' (Thấp)' : ''}
                            </span>
                          </td>
                        </tr>
                      );
                    })}
                    </tbody>
                  </table>
                </div>
                <PaginationBar
                  page={safeSkuPage}
                  pageSize={skuPageSize}
                  totalItems={products.length}
                  onPageChange={setSkuPage}
                  onPageSizeChange={(next) => {
                    setSkuPageSize(next);
                    setSkuPage(1);
                  }}
                  itemLabel="SKU"
                />
              </div>
            </div>

            <div className="card" style={{ marginBottom: 0 }}>
              <div className="card-header">
                <h2 className="card-title">
                  <Icon name="calculator" size={16} />
                  <span>Máy tính Mô phỏng Lãi ròng SKU</span>
                </h2>
                <span className="badge primary">Realtime Server Calc</span>
              </div>
              <div className="form-grid">
                <div>
                  <label>Giá vốn nhập (VND)</label>
                  <input
                    type="number"
                    value={simForm.costPrice}
                    onChange={(e) => {
                      const next = { ...simForm, costPrice: e.target.value };
                      setSimForm(next);
                      runSimulate(next);
                    }}
                  />
                </div>
                <div>
                  <label>Giá bán sau giảm (VND)</label>
                  <input
                    type="number"
                    value={simForm.salePrice}
                    onChange={(e) => {
                      const next = { ...simForm, salePrice: e.target.value };
                      setSimForm(next);
                      runSimulate(next);
                    }}
                  />
                </div>
                <div>
                  <label>Phí sàn + Thanh toán (%)</label>
                  <input
                    type="number"
                    step="0.5"
                    value={simForm.platformFeePercent}
                    onChange={(e) => {
                      const next = { ...simForm, platformFeePercent: e.target.value };
                      setSimForm(next);
                      runSimulate(next);
                    }}
                  />
                </div>
                <div>
                  <label>Phí đóng gói &amp; Ship (VND)</label>
                  <input
                    type="number"
                    value={simForm.shippingFee}
                    onChange={(e) => {
                      const next = { ...simForm, shippingFee: e.target.value };
                      setSimForm(next);
                      runSimulate(next);
                    }}
                  />
                </div>
                <div>
                  <label>Chi phí Ads / đơn (VND)</label>
                  <input
                    type="number"
                    value={simForm.adsCostPerUnit}
                    onChange={(e) => {
                      const next = { ...simForm, adsCostPerUnit: e.target.value };
                      setSimForm(next);
                      runSimulate(next);
                    }}
                  />
                </div>
              </div>

              {simError && (
                <div
                  role="alert"
                  style={{
                    marginTop: 16,
                    padding: 12,
                    borderRadius: 10,
                    background: 'rgba(220, 38, 38, 0.08)',
                    border: '1px solid rgba(220, 38, 38, 0.28)',
                    color: 'var(--err)',
                    fontSize: 13,
                    fontWeight: 600
                  }}
                >
                  {simError}
                </div>
              )}

              {!simError && simResult && (
                <div style={{ marginTop: 16, padding: 14, borderRadius: 12, background: 'var(--brand-soft)', border: '1px solid var(--brand-border)' }}>
                  <div className="row" style={{ justifyContent: 'space-between', marginBottom: 8 }}>
                    <span style={{ fontWeight: 700, color: 'var(--brand)' }}>KẾT QUẢ LÃI RÒNG MỖI ĐƠN</span>
                    <span className={`badge ${simResult.marginPercent >= 15 ? 'success' : simResult.marginPercent >= 5 ? 'warning' : 'danger'}`}>
                      {simResult.healthBadge} · {simResult.marginPercent}%
                    </span>
                  </div>
                  <div style={{ fontSize: 24, fontWeight: 800, color: simResult.netProfit >= 0 ? 'var(--ok)' : 'var(--err)' }} className="mono">
                    {fmtMoney(simResult.netProfit)}
                  </div>
                  <div className="muted" style={{ marginTop: 6 }}>
                    Phí sàn: {fmtMoney(simResult.platformFeeAmount)} · Tổng chi phí khấu trừ: {fmtMoney(simResult.totalDeductions)}
                  </div>
                </div>
              )}
            </div>
          </div>
        </>
      )}

      {subView === 'orders' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="shoppingBag" size={20} />
                <span>Đơn hàng Đa kênh &amp; Đối soát Lãi ròng ({orders.length})</span>
              </h1>
              <p className="view-subtitle">
                Quản lý đơn hàng Shopee, TikTok Shop, Website, Zalo. Nhấn vào từng đơn để mở Drawer chi tiết &amp; chuyển trạng thái.
              </p>
            </div>
            <div className="row">
              <select value={channelFilter} onChange={(e) => setChannelFilter(e.target.value)} style={{ width: 150 }} aria-label="Lọc kênh đơn hàng">
                {CHANNELS.map((c) => <option key={c} value={c}>{c}</option>)}
              </select>
              <button type="button" className="btn" onClick={openOrderModal}>
                <Icon name="plus" size={15} />
                <span>Tạo đơn hàng mới</span>
              </button>
            </div>
          </div>

          <div className="card">
            <div className="pill-tabs" role="tablist" aria-label="Lọc trạng thái đơn hàng">
              {['Tất cả', ...ORDER_STATUSES].map((st) => (
                <button
                  key={st}
                  type="button"
                  className={`pill-tab ${orderStatusFilter === st ? 'active' : ''}`}
                  onClick={() => setOrderStatusFilter(st)}
                >
                  <span>{st}</span>
                </button>
              ))}
            </div>

            <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table>
                  <thead>
                    <tr>
                      <th>Mã đơn &amp; Kênh</th>
                      <th>Khách hàng</th>
                      <th>Sản phẩm</th>
                      <th className="right">SL</th>
                      <th className="right">Doanh thu</th>
                      <th className="right">Lãi ròng</th>
                      <th>Trạng thái</th>
                      <th>Ghi chú / Đánh giá</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedOrders.map((o) => (
                    <tr
                      key={o.id}
                      className="row-clickable"
                      onClick={() => setSelectedOrder(o)}
                      title="Nhấn để mở Order Detail & Status Transition Drawer"
                    >
                      <td>
                        <div className="mono" style={{ fontWeight: 700 }}>{o.orderCode}</div>
                        <span className="badge info">{o.channel}</span>
                      </td>
                      <td>
                        <div style={{ fontWeight: 600 }}>{o.customerName}</div>
                        <div className="muted" style={{ fontSize: 11 }}>{o.customerEmail}</div>
                      </td>
                      <td>
                        <div>{o.productName}</div>
                        <div className="mono muted" style={{ fontSize: 11 }}>{o.productSku}</div>
                      </td>
                      <td className="right mono">{o.quantity}</td>
                      <td className="right mono">{fmtMoney(o.unitPrice * o.quantity)}</td>
                      <td className="right mono" style={{ fontWeight: 700, color: o.netProfit > 0 ? 'var(--ok)' : 'var(--err)' }}>
                        {fmtMoney(o.netProfit)}
                      </td>
                      <td onClick={(e) => e.stopPropagation()}>
                        <select
                          value={o.status}
                          onChange={(e) => handleOrderStatus(o, e.target.value)}
                          aria-label={`Trạng thái đơn ${o.orderCode}`}
                          style={{ minWidth: 132, padding: '4px 6px', fontSize: 12 }}
                        >
                          {ORDER_STATUSES.map((st) => <option key={st} value={st}>{st}</option>)}
                        </select>
                      </td>
                      <td style={{ maxWidth: 260, fontSize: 12 }}>
                        {o.rating && <span className="badge warning" style={{ marginRight: 6 }}>{o.rating} sao</span>}
                        {o.notes}
                      </td>
                    </tr>
                  ))}
                  </tbody>
                </table>
              </div>
              <PaginationBar
                page={safeOrderPage}
                pageSize={orderPageSize}
                totalItems={orders.length}
                onPageChange={setOrderPage}
                onPageSizeChange={(next) => {
                  setOrderPageSize(next);
                  setOrderPage(1);
                }}
                itemLabel="đơn hàng"
              />
            </div>
          </div>
        </>
      )}

      {subView === 'wf-logs' && (
        <>
          <div className="view-header">
            <div>
              <h1 className="view-title">
                <Icon name="listChecks" size={20} />
                <span>Nhật ký chạy Workflow TMĐT ({wfLogs.length})</span>
              </h1>
              <p className="view-subtitle">
                Nhấn vào từng lần chạy để mở Step-by-Step Trace Drawer kiểm tra kết quả từng bước.
              </p>
            </div>
            <div className="row">
              <button type="button" className="btn ghost" onClick={loadAll}>
                <Icon name="refresh" size={15} />
                <span>Làm mới</span>
              </button>
            </div>
          </div>

          <div className="card">
            <div style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius)', overflow: 'hidden', background: '#fff' }}>
              <div className="table-wrap" style={{ border: 'none', borderRadius: 0 }}>
                <table>
                  <thead>
                    <tr>
                      <th>Thời gian</th>
                      <th>Workflow</th>
                      <th>Kích hoạt</th>
                      <th>Bước</th>
                      <th className="right">Độ trễ</th>
                      <th>Trạng thái</th>
                      <th>Tóm tắt tác động</th>
                    </tr>
                  </thead>
                  <tbody>
                    {pagedWfLogs.map((l) => (
                    <tr
                      key={l.id}
                      className="row-clickable"
                      onClick={() => setSelectedWfLog(l)}
                      title="Nhấn để mở Step-by-Step Trace Drawer"
                    >
                      <td className="mono">{fmtDate(l.startedAt)}</td>
                      <td style={{ fontWeight: 600 }}>{l.workflowName}</td>
                      <td><span className="badge secondary">{l.trigger}</span></td>
                      <td className="mono">{l.stepsSucceeded}/{l.stepsTotal}</td>
                      <td className="right mono">{l.durationMs} ms</td>
                      <td><span className={`badge ${l.status === 'Success' ? 'success' : 'danger'}`}>{l.status}</span></td>
                      <td>{l.summary}</td>
                    </tr>
                  ))}
                  </tbody>
                </table>
              </div>
              <PaginationBar
                page={safeWfLogPage}
                pageSize={wfLogPageSize}
                totalItems={wfLogs.length}
                onPageChange={setWfLogPage}
                onPageSizeChange={(next) => {
                  setWfLogPageSize(next);
                  setWfLogPage(1);
                }}
                itemLabel="nhật ký"
              />
            </div>
          </div>
        </>
      )}

      {/* Drawer 1: Workflow Pipeline Inspector */}
      <DetailDrawer
        open={Boolean(selectedWf)}
        onClose={() => setSelectedWf(null)}
        eyebrow={selectedWf?.code}
        title={selectedWf?.name}
        subtitle={`Kênh: ${selectedWf?.channel || ''} · ${selectedWf?.totalRuns || 0} lần chạy`}
        badge={selectedWf && (
          <span className={`badge ${selectedWf.isEnabled ? 'success' : 'secondary'}`}>
            {selectedWf.isEnabled ? 'Đang bật' : 'Tạm dừng'}
          </span>
        )}
        footer={selectedWf && (
          <>
            <button type="button" className="btn ghost sm" onClick={() => handleToggleWorkflow(selectedWf)}>
              <Icon name="power" size={14} />
              <span>{selectedWf.isEnabled ? 'Tạm dừng' : 'Kích hoạt'}</span>
            </button>
            <button
              type="button"
              className="btn sm"
              disabled={executingId === selectedWf.id}
              onClick={() => handleExecuteWorkflow(selectedWf)}
            >
              <Icon name="play" size={14} />
              <span>{executingId === selectedWf.id ? 'Đang chạy...' : 'Chạy thử Pipeline'}</span>
            </button>
          </>
        )}
      >
        {selectedWf && (
          <>
            <div className="drawer-section">
              <div className="drawer-section-title">Điều kiện kích hoạt (Trigger)</div>
              <div style={{ fontWeight: 700, fontSize: 13.5 }}>{selectedWf.triggerName}</div>
              <div className="code-box" style={{ marginTop: 6 }}>{selectedWf.conditionExpression}</div>
              <div className="muted" style={{ marginTop: 6 }}>{selectedWf.description}</div>
            </div>

            <div className="drawer-section">
              <div className="drawer-section-title">Danh sách bước thực thi</div>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                {parseJsonArraySafe(selectedWf.stepsJson).map(normalizeWorkflowStep).map((s, idx) => (
                  <div key={`${s.order}-${idx}`} className="wf-step" style={{ minWidth: 'unset' }}>
                    <div className="wf-node-head">
                      <span className="wf-step-num">
                        <Icon name={getStepActionIcon(s.actionType)} size={12} />
                        <span>Bước {s.order}</span>
                      </span>
                      <span className="wf-action-badge">{s.actionType}</span>
                    </div>
                    <div className="wf-node-title">{s.title}</div>
                    <div className="wf-node-desc">{s.detail}</div>
                  </div>
                ))}
              </div>
            </div>
          </>
        )}
      </DetailDrawer>

      {/* Drawer 2: SKU Margin Breakdown */}
      <DetailDrawer
        open={Boolean(selectedSku)}
        onClose={() => setSelectedSku(null)}
        eyebrow={selectedSku?.sku}
        title={selectedSku?.name}
        subtitle={`${selectedSku?.channel || ''} · ${selectedSku?.category || ''}`}
        badge={selectedSku && (
          <span className={`badge ${selectedSku.marginPercent >= 15 ? 'success' : selectedSku.marginPercent >= 5 ? 'warning' : 'danger'}`}>
            Biên {selectedSku.marginPercent}%
          </span>
        )}
        footer={selectedSku && (
          <button type="button" className="btn sm" onClick={() => loadSkuIntoSimulator(selectedSku)}>
            <Icon name="calculator" size={14} />
            <span>Nạp vào Máy tính Mô phỏng</span>
          </button>
        )}
      >
        {selectedSku && (
          <>
            <div className="drawer-section">
              <div className="drawer-section-title">Phân rã Chi phí &amp; Lãi ròng / đơn</div>
              <div className="kv-grid">
                <div>
                  <div className="kv-label">Giá bán niêm yết</div>
                  <div className="kv-val mono">{fmtMoney(selectedSku.salePrice)}</div>
                </div>
                <div>
                  <div className="kv-label">Giá vốn nhập</div>
                  <div className="kv-val mono">{fmtMoney(selectedSku.costPrice)}</div>
                </div>
                <div>
                  <div className="kv-label">Phí sàn ({selectedSku.platformFeePercent}%)</div>
                  <div className="kv-val mono">{fmtMoney((selectedSku.salePrice * selectedSku.platformFeePercent) / 100)}</div>
                </div>
                <div>
                  <div className="kv-label">Ship + Đóng gói</div>
                  <div className="kv-val mono">{fmtMoney(selectedSku.shippingFee)}</div>
                </div>
                <div>
                  <div className="kv-label">Chi phí Ads / đơn</div>
                  <div className="kv-val mono">{fmtMoney(selectedSku.adsCostPerUnit)}</div>
                </div>
                <div>
                  <div className="kv-label">Lãi ròng thực nhận</div>
                  <div className="kv-val mono" style={{ color: selectedSku.netProfit >= 0 ? 'var(--ok)' : 'var(--err)' }}>
                    {fmtMoney(selectedSku.netProfit)}
                  </div>
                </div>
              </div>
            </div>

            <div className="drawer-section">
              <div className="drawer-section-title">Tồn kho &amp; Ngưỡng nhập lại</div>
              <div className="kv-grid">
                <div>
                  <div className="kv-label">Tồn khả dụng</div>
                  <div className="kv-val mono">{selectedSku.stockQty} sản phẩm</div>
                </div>
                <div>
                  <div className="kv-label">Reorder Point</div>
                  <div className="kv-val mono">{selectedSku.reorderPoint} sản phẩm</div>
                </div>
              </div>
            </div>
          </>
        )}
      </DetailDrawer>

      {/* Drawer 3: Order Detail & Status Transition */}
      <DetailDrawer
        open={Boolean(selectedOrder)}
        onClose={() => setSelectedOrder(null)}
        eyebrow={selectedOrder?.channel}
        title={selectedOrder?.orderCode}
        subtitle={`${selectedOrder?.customerName || ''} · ${selectedOrder?.customerEmail || ''}`}
        badge={selectedOrder && <span className="badge primary">{selectedOrder.status}</span>}
      >
        {selectedOrder && (
          <>
            <div className="drawer-section">
              <div className="drawer-section-title">Chi tiết sản phẩm &amp; Tài chính</div>
              <div className="kv-grid">
                <div style={{ gridColumn: '1 / -1' }}>
                  <div className="kv-label">Sản phẩm</div>
                  <div className="kv-val">{selectedOrder.productName} (<span className="mono">{selectedOrder.productSku}</span>)</div>
                </div>
                <div>
                  <div className="kv-label">Số lượng × Đơn giá</div>
                  <div className="kv-val mono">{selectedOrder.quantity} × {fmtMoney(selectedOrder.unitPrice)}</div>
                </div>
                <div>
                  <div className="kv-label">Tổng doanh thu</div>
                  <div className="kv-val mono">{fmtMoney(selectedOrder.unitPrice * selectedOrder.quantity)}</div>
                </div>
                <div>
                  <div className="kv-label">Lãi ròng thực nhận</div>
                  <div className="kv-val mono" style={{ color: selectedOrder.netProfit >= 0 ? 'var(--ok)' : 'var(--err)' }}>
                    {fmtMoney(selectedOrder.netProfit)}
                  </div>
                </div>
                <div>
                  <div className="kv-label">Ngày tạo đơn</div>
                  <div className="kv-val mono">{fmtDate(selectedOrder.createdAt)}</div>
                </div>
              </div>
            </div>

            <div className="drawer-section">
              <div className="drawer-section-title">Chuyển trạng thái đơn nhanh</div>
              <div className="pill-tabs" style={{ marginBottom: 0 }}>
                {ORDER_STATUSES.map((st) => (
                  <button
                    key={st}
                    type="button"
                    className={`pill-tab ${selectedOrder.status === st ? 'active' : ''}`}
                    onClick={() => handleOrderStatus(selectedOrder, st)}
                  >
                    {st}
                  </button>
                ))}
              </div>
            </div>

            {(selectedOrder.notes || selectedOrder.rating) && (
              <div className="drawer-section">
                <div className="drawer-section-title">Ghi chú &amp; Đánh giá</div>
                {selectedOrder.rating && <span className="badge warning" style={{ marginBottom: 6 }}>Đánh giá {selectedOrder.rating} sao</span>}
                <div style={{ fontSize: 13 }}>{selectedOrder.notes || 'Không có ghi chú.'}</div>
              </div>
            )}
          </>
        )}
      </DetailDrawer>

      {/* Drawer 4: Step-by-Step Workflow Trace */}
      <DetailDrawer
        open={Boolean(selectedWfLog)}
        onClose={() => setSelectedWfLog(null)}
        eyebrow="Step-by-Step Trace"
        title={selectedWfLog?.workflowName}
        subtitle={`${selectedWfLog?.trigger || ''} · ${fmtDate(selectedWfLog?.startedAt)}`}
        badge={selectedWfLog && (
          <span className={`badge ${selectedWfLog.status === 'Success' ? 'success' : 'danger'}`}>
            {selectedWfLog.stepsSucceeded}/{selectedWfLog.stepsTotal} bước · {selectedWfLog.durationMs} ms
          </span>
        )}
      >
        {selectedWfLog && (
          <>
            <div className="drawer-section">
              <div className="drawer-section-title">Tóm tắt thực thi</div>
              <div style={{ fontSize: 13 }}>{selectedWfLog.summary}</div>
            </div>

            <div className="drawer-section">
              <div className="drawer-section-title">Trace từng bước trong Pipeline</div>
              {parseJsonArraySafe(selectedWfLog.stepResultsJson).length === 0 ? (
                <div className="muted">Bản ghi log mẫu seed không chứa chi tiết step trace. Hãy bấm "Chạy thử Workflow" để sinh trace chi tiết.</div>
              ) : (
                <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
                  {parseJsonArraySafe(selectedWfLog.stepResultsJson).map(normalizeStepResult).map((sr, i) => (
                    <div key={`${sr.order}-${i}`} className="wf-step" style={{ minWidth: 'unset' }}>
                      <div className="wf-node-head">
                        <span className="wf-step-num">
                          <Icon name={getStepActionIcon(sr.actionType)} size={12} />
                          <span>Bước {sr.order}</span>
                        </span>
                        <span className="badge success">{sr.status}</span>
                      </div>
                      <div className="wf-node-title">{sr.title}</div>
                      <div className="wf-node-desc">{sr.output}</div>
                    </div>
                  ))}
                </div>
              )}
            </div>
          </>
        )}
      </DetailDrawer>

      {wfModal && (
        <div
          className="modal-bg"
          onMouseDown={(e) => { wfBackdropDown.current = e.target === e.currentTarget; }}
          onClick={(e) => {
            if (wfBackdropDown.current && e.target === e.currentTarget) setWfModal(false);
            wfBackdropDown.current = false;
          }}
        >
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={handleCreateWorkflow}>
            <div className="modal-head">
              <h2>Tạo Workflow TMĐT mới</h2>
              <button type="button" className="btn gray xs" onClick={() => setWfModal(false)} aria-label="Đóng">
                <Icon name="x" size={14} />
              </button>
            </div>
            <div className="modal-body">
              <div className="form-grid">
                <div>
                  <label>Mã Workflow</label>
                  <input required value={newWf.code} onChange={(e) => setNewWf({ ...newWf, code: e.target.value })} placeholder="WF_VIP_GIFT" />
                </div>
                <div>
                  <label>Kênh áp dụng</label>
                  <select value={newWf.channel} onChange={(e) => setNewWf({ ...newWf, channel: e.target.value })}>
                    <option>Đa kênh</option><option>Shopee</option><option>TikTok Shop</option><option>Website</option><option>Zalo</option>
                  </select>
                </div>
                <div style={{ gridColumn: '1 / -1' }}>
                  <label>Tên Workflow</label>
                  <input required value={newWf.name} onChange={(e) => setNewWf({ ...newWf, name: e.target.value })} placeholder="Tặng voucher khách VIP khi đơn hoàn tất" />
                </div>
                <div>
                  <label>Sự kiện kích hoạt (Trigger)</label>
                  <input required value={newWf.triggerName} onChange={(e) => setNewWf({ ...newWf, triggerName: e.target.value })} />
                </div>
                <div>
                  <label>Biểu thức điều kiện</label>
                  <input value={newWf.conditionExpression} onChange={(e) => setNewWf({ ...newWf, conditionExpression: e.target.value })} />
                </div>
              </div>
              <div style={{ marginTop: 10 }}>
                <label>Mô tả nghiệp vụ</label>
                <input value={newWf.description} onChange={(e) => setNewWf({ ...newWf, description: e.target.value })} />
              </div>
              <div style={{ marginTop: 10 }}>
                <label>Danh sách bước (StepsJson)</label>
                <textarea rows="6" className="mono" required value={newWf.stepsJson} onChange={(e) => setNewWf({ ...newWf, stepsJson: e.target.value })} />
              </div>
            </div>
            <div className="modal-foot">
              <button type="button" className="btn ghost" onClick={() => setWfModal(false)}>Hủy</button>
              <button type="submit" className="btn">Lưu Workflow</button>
            </div>
          </form>
        </div>
      )}

      {skuModal && (
        <div
          className="modal-bg"
          onMouseDown={(e) => { skuBackdropDown.current = e.target === e.currentTarget; }}
          onClick={(e) => {
            if (skuBackdropDown.current && e.target === e.currentTarget) setSkuModal(false);
            skuBackdropDown.current = false;
          }}
        >
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={handleCreateSku}>
            <div className="modal-head">
              <h2>Thêm SKU Sản phẩm TMĐT mới</h2>
              <button type="button" className="btn gray xs" onClick={() => setSkuModal(false)} aria-label="Đóng">
                <Icon name="x" size={14} />
              </button>
            </div>
            <div className="modal-body">
              <div className="form-grid">
                <div><label>Mã SKU</label><input required value={newSku.sku} onChange={(e) => setNewSku({ ...newSku, sku: e.target.value })} placeholder="SKU-NEW-01" /></div>
                <div><label>Tên sản phẩm</label><input required value={newSku.name} onChange={(e) => setNewSku({ ...newSku, name: e.target.value })} /></div>
                <div>
                  <label>Kênh</label>
                  <select value={newSku.channel} onChange={(e) => setNewSku({ ...newSku, channel: e.target.value })}>
                    <option>Shopee</option><option>TikTok Shop</option><option>Website</option><option>Zalo</option>
                  </select>
                </div>
                <div><label>Giá vốn</label><input type="number" value={newSku.costPrice} onChange={(e) => setNewSku({ ...newSku, costPrice: e.target.value })} /></div>
                <div><label>Giá bán</label><input type="number" value={newSku.salePrice} onChange={(e) => setNewSku({ ...newSku, salePrice: e.target.value })} /></div>
                <div><label>Phí sàn %</label><input type="number" step="0.5" value={newSku.platformFeePercent} onChange={(e) => setNewSku({ ...newSku, platformFeePercent: e.target.value })} /></div>
                <div><label>Phí Ship</label><input type="number" value={newSku.shippingFee} onChange={(e) => setNewSku({ ...newSku, shippingFee: e.target.value })} /></div>
                <div><label>Ads / đơn</label><input type="number" value={newSku.adsCostPerUnit} onChange={(e) => setNewSku({ ...newSku, adsCostPerUnit: e.target.value })} /></div>
                <div><label>Tồn kho</label><input type="number" value={newSku.stockQty} onChange={(e) => setNewSku({ ...newSku, stockQty: e.target.value })} /></div>
                <div><label>Ngưỡng báo nhập</label><input type="number" value={newSku.reorderPoint} onChange={(e) => setNewSku({ ...newSku, reorderPoint: e.target.value })} /></div>
              </div>
            </div>
            <div className="modal-foot">
              <button type="button" className="btn ghost" onClick={() => setSkuModal(false)}>Hủy</button>
              <button type="submit" className="btn">Lưu SKU</button>
            </div>
          </form>
        </div>
      )}

      {orderModal && (
        <div
          className="modal-bg"
          onMouseDown={(e) => { orderBackdropDown.current = e.target === e.currentTarget; }}
          onClick={(e) => {
            if (orderBackdropDown.current && e.target === e.currentTarget) setOrderModal(false);
            orderBackdropDown.current = false;
          }}
        >
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={handleCreateOrder}>
            <div className="modal-head">
              <h2>Tạo đơn hàng TMĐT mới</h2>
              <button type="button" className="btn gray xs" onClick={() => setOrderModal(false)} aria-label="Đóng">
                <Icon name="x" size={14} />
              </button>
            </div>
            <div className="modal-body">
              <div className="form-grid">
                <div>
                  <label>Kênh bán</label>
                  <select value={newOrder.channel} onChange={(e) => setNewOrder({ ...newOrder, channel: e.target.value })}>
                    <option>Shopee</option><option>TikTok Shop</option><option>Website</option><option>Zalo</option>
                  </select>
                </div>
                <div>
                  <label>Chọn SKU</label>
                  <select value={newOrder.productSku} onChange={(e) => setNewOrder({ ...newOrder, productSku: e.target.value })}>
                    {allProducts.length === 0 && <option value="">Chưa có SKU nào</option>}
                    {allProducts.map((p) => (
                      <option key={p.sku} value={p.sku}>
                        {p.sku} — {p.name} [{p.channel}] (Tồn: {p.stockQty})
                      </option>
                    ))}
                  </select>
                </div>
                <div><label>Tên khách hàng</label><input required value={newOrder.customerName} onChange={(e) => setNewOrder({ ...newOrder, customerName: e.target.value })} /></div>
                <div><label>Email khách hàng</label><input type="email" value={newOrder.customerEmail} onChange={(e) => setNewOrder({ ...newOrder, customerEmail: e.target.value })} /></div>
                <div><label>Số lượng</label><input type="number" min="1" value={newOrder.quantity} onChange={(e) => setNewOrder({ ...newOrder, quantity: e.target.value })} /></div>
                <div><label>Ghi chú</label><input value={newOrder.notes} onChange={(e) => setNewOrder({ ...newOrder, notes: e.target.value })} /></div>
              </div>
            </div>
            <div className="modal-foot">
              <button type="button" className="btn ghost" onClick={() => setOrderModal(false)}>Hủy</button>
              <button type="submit" className="btn" disabled={allProducts.length === 0 || !newOrder.productSku}>
                Tạo đơn &amp; Tính lãi
              </button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}
