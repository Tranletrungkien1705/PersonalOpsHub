import React, { useEffect, useState } from 'react';
import { api, fmtDate, fmtMoney } from '../api/client';

export default function WorkflowsPage({ subView, notify, onAnyChange }) {
  const [workflows, setWorkflows] = useState([]);
  const [wfLogs, setWfLogs] = useState([]);
  const [products, setProducts] = useState([]);
  const [orders, setOrders] = useState([]);
  const [executingId, setExecutingId] = useState(null);
  const [lastRunDetail, setLastRunDetail] = useState(null);

  const [channelFilter, setChannelFilter] = useState('Tất cả');
  const [simForm, setSimForm] = useState({
    costPrice: 390000,
    salePrice: 699000,
    platformFeePercent: 10,
    shippingFee: 24000,
    adsCostPerUnit: 68000
  });
  const [simResult, setSimResult] = useState(null);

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

  async function loadAll() {
    try {
      const [wfs, logs, prods, ords] = await Promise.all([
        api.getWorkflows(),
        api.getWorkflowLogs(25),
        api.getProducts('', channelFilter),
        api.getOrders('', 'Tất cả', channelFilter)
      ]);
      setWorkflows(wfs || []);
      setWfLogs(logs || []);
      setProducts(prods || []);
      setOrders(ords || []);
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  useEffect(() => {
    loadAll();
  }, [channelFilter]);

  useEffect(() => {
    runSimulate();
  }, []);

  async function runSimulate(customForm = simForm) {
    try {
      const res = await api.simulateMargin({
        costPrice: Number(customForm.costPrice),
        salePrice: Number(customForm.salePrice),
        platformFeePercent: Number(customForm.platformFeePercent),
        shippingFee: Number(customForm.shippingFee),
        adsCostPerUnit: Number(customForm.adsCostPerUnit)
      });
      setSimResult(res);
    } catch {
      // Bỏ qua khi đang gõ số chưa hợp lệ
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
      await api.toggleWorkflow(wf.id);
      notify(`Đã ${wf.isEnabled ? 'tạm dừng' : 'bật'} workflow "${wf.name}"`, 'ok');
      await loadAll();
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
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleCreateOrder(e) {
    e.preventDefault();
    try {
      await api.createOrder({ ...newOrder, quantity: Number(newOrder.quantity) });
      notify('Đã tạo đơn hàng mới, trừ tồn kho & tính lãi ròng tự động.', 'ok');
      setOrderModal(false);
      await loadAll();
      if (onAnyChange) await onAnyChange();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  async function handleOrderStatus(order, status) {
    try {
      await api.updateOrderStatus(order.id, { status });
      notify(`Đơn ${order.orderCode} -> ${status}`, 'ok');
      await loadAll();
    } catch (err) {
      notify(err.message, 'err');
    }
  }

  function parseSteps(stepsJson) {
    try {
      return JSON.parse(stepsJson || '[]');
    } catch {
      return [];
    }
  }

  const showStudio = subView !== 'sku-profit' && subView !== 'orders' && subView !== 'wf-logs';
  const showSku = subView === 'sku-profit' || subView === 'studio' || !subView;
  const showOrders = subView === 'orders' || subView === 'studio' || !subView;

  return (
    <div>
      {showStudio && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">🔄 Studio Workflow Tự động hóa Kinh doanh TMĐT ({workflows.length} mẫu)</h2>
            <span className="badge primary">Pipeline thực thi tuần tự &amp; cập nhật DB thật</span>
          </div>

          {lastRunDetail && (
            <div
              style={{
                padding: '11px 14px', borderRadius: 10, background: 'var(--ok-bg)',
                border: '1px solid var(--ok-border)', marginBottom: 14
              }}
            >
              <strong>Kết quả vừa chạy ({lastRunDetail.workflowName}):</strong> {lastRunDetail.summary} ({lastRunDetail.durationMs} ms)
            </div>
          )}

          {workflows.map((wf) => {
            const steps = parseSteps(wf.stepsJson);
            return (
              <div key={wf.id} className="wf-card">
                <div className="row" style={{ justifyContent: 'space-between', marginBottom: 6 }}>
                  <div>
                    <div className="row">
                      <strong style={{ fontSize: 14.5 }}>{wf.name}</strong>
                      <span className="badge info">{wf.channel}</span>
                      <span className={`badge ${wf.isEnabled ? 'success' : 'secondary'}`}>
                        {wf.isEnabled ? 'Đang bật' : 'Tạm dừng'}
                      </span>
                    </div>
                    <div className="muted" style={{ marginTop: 3 }}>{wf.description}</div>
                  </div>
                  <div className="row">
                    <span className="muted mono" style={{ fontSize: 11.5 }}>{wf.totalRuns} lần · {fmtDate(wf.lastRunAt)}</span>
                    <button
                      type="button"
                      className="btn sm"
                      disabled={executingId === wf.id}
                      onClick={() => handleExecuteWorkflow(wf)}
                    >
                      {executingId === wf.id ? 'Đang chạy...' : 'Chạy thử Workflow'}
                    </button>
                    <button type="button" className="btn ghost sm" onClick={() => handleToggleWorkflow(wf)}>
                      {wf.isEnabled ? 'Tắt' : 'Bật'}
                    </button>
                  </div>
                </div>

                <div className="wf-pipeline">
                  <div className="wf-node trigger">
                    <div className="wf-node-head"><span>Trigger</span><span>⚡</span></div>
                    <div className="wf-node-title">{wf.triggerName}</div>
                    <div className="wf-node-desc mono">{wf.conditionExpression}</div>
                  </div>

                  {steps.map((s) => (
                    <React.Fragment key={s.order}>
                      <div className="wf-arrow">→</div>
                      <div className="wf-node">
                        <div className="wf-node-head">
                          <span>Bước {s.order}</span>
                          <span>{s.actionType}</span>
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
        </div>
      )}

      {showSku && (
        <div className="dash-grid-2">
          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h2 className="card-title">📦 Danh mục SKU &amp; Lãi ròng TMĐT ({products.length})</h2>
              <div className="row">
                <select value={channelFilter} onChange={(e) => setChannelFilter(e.target.value)} style={{ width: 150 }}>
                  <option>Tất cả</option>
                  <option>Shopee</option>
                  <option>TikTok Shop</option>
                  <option>Website</option>
                  <option>Zalo</option>
                </select>
                <button type="button" className="btn sm" onClick={() => setSkuModal(true)}>+ Thêm SKU</button>
              </div>
            </div>

            <div className="table-wrap">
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
                  {products.map((p) => {
                    const feeAmt = (p.salePrice * p.platformFeePercent) / 100 + p.shippingFee + p.adsCostPerUnit;
                    const lowStock = p.stockQty <= p.reorderPoint;
                    return (
                      <tr key={p.id}>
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
                            {p.stockQty} {lowStock ? '⚠' : ''}
                          </span>
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          </div>

          <div className="card" style={{ marginBottom: 0 }}>
            <div className="card-header">
              <h2 className="card-title">🧮 Máy tính Mô phỏng Lãi ròng SKU</h2>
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

            {simResult && (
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
      )}

      {showOrders && (
        <div className="card" style={{ marginTop: 16 }}>
          <div className="card-header">
            <h2 className="card-title">🧾 Đơn hàng Đa kênh &amp; Đối soát Lãi ròng ({orders.length})</h2>
            <button type="button" className="btn sm" onClick={() => setOrderModal(true)}>+ Tạo đơn hàng mới</button>
          </div>
          <div className="table-wrap">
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
                {orders.map((o) => (
                  <tr key={o.id}>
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
                    <td>
                      <select
                        value={o.status}
                        onChange={(e) => handleOrderStatus(o, e.target.value)}
                        style={{ minWidth: 132, padding: '4px 6px', fontSize: 12 }}
                      >
                        <option>Mới</option>
                        <option>Đang đóng gói</option>
                        <option>Đang giao</option>
                        <option>Hoàn tất</option>
                        <option>CSKH</option>
                        <option>Hoàn/Hủy</option>
                      </select>
                    </td>
                    <td style={{ maxWidth: 260, fontSize: 12 }}>
                      {o.rating && <span className="badge warning" style={{ marginRight: 6 }}>{o.rating}★</span>}
                      {o.notes}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {subView === 'wf-logs' && (
        <div className="card">
          <div className="card-header">
            <h2 className="card-title">📋 Lịch sử chạy Workflow TMĐT ({wfLogs.length})</h2>
          </div>
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  <th>Thời gian</th>
                  <th>Workflow</th>
                  <th>Bước</th>
                  <th>Trạng thái</th>
                  <th>Tóm tắt tác động</th>
                </tr>
              </thead>
              <tbody>
                {wfLogs.map((l) => (
                  <tr key={l.id}>
                    <td className="mono">{fmtDate(l.startedAt)}</td>
                    <td style={{ fontWeight: 600 }}>{l.workflowName}</td>
                    <td className="mono">{l.stepsSucceeded}/{l.stepsTotal}</td>
                    <td><span className={`badge ${l.status === 'Success' ? 'success' : 'danger'}`}>{l.status}</span></td>
                    <td>{l.summary}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </div>
      )}

      {skuModal && (
        <div className="modal-bg" onClick={() => setSkuModal(false)}>
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={handleCreateSku}>
            <div className="modal-head">
              <h2>Thêm SKU Sản phẩm TMĐT mới</h2>
              <button type="button" className="btn gray xs" onClick={() => setSkuModal(false)}>✕</button>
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
        <div className="modal-bg" onClick={() => setOrderModal(false)}>
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={handleCreateOrder}>
            <div className="modal-head">
              <h2>Tạo đơn hàng TMĐT mới</h2>
              <button type="button" className="btn gray xs" onClick={() => setOrderModal(false)}>✕</button>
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
                    {products.map((p) => <option key={p.sku} value={p.sku}>{p.sku} — {p.name} (Tồn: {p.stockQty})</option>)}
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
              <button type="submit" className="btn">Tạo đơn &amp; Tính lãi</button>
            </div>
          </form>
        </div>
      )}
    </div>
  );
}
