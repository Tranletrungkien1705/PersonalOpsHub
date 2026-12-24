const BASE = '';

// Lightweight Browser RAM SWR Cache (30s TTL) to eliminate redundant GET calls across tab switches
const RAM_SWR_CACHE = new Map();
const RAM_SWR_TTL_MS = 30_000;

function readRamCache(key) {
  const entry = RAM_SWR_CACHE.get(key);
  if (!entry) return null;
  if (Date.now() - entry.ts > RAM_SWR_TTL_MS) {
    RAM_SWR_CACHE.delete(key);
    return null;
  }
  return entry.data;
}

function writeRamCache(key, data) {
  if (RAM_SWR_CACHE.size >= 48) {
    const oldestKey = RAM_SWR_CACHE.keys().next().value;
    if (oldestKey) RAM_SWR_CACHE.delete(oldestKey);
  }
  RAM_SWR_CACHE.set(key, { ts: Date.now(), data });
}

function clearRamCachePrefix(prefix) {
  for (const key of RAM_SWR_CACHE.keys()) {
    if (key.startsWith(prefix)) RAM_SWR_CACHE.delete(key);
  }
}

async function cachedGet(path, { force = false } = {}) {
  if (!force) {
    const hit = readRamCache(path);
    if (hit) return hit;
  }
  const data = await request(path);
  writeRamCache(path, data);
  return data;
}

async function request(path, options = {}) {
  const res = await fetch(`${BASE}${path}`, {
    credentials: 'same-origin',
    headers: {
      'Content-Type': 'application/json',
      ...(options.headers || {})
    },
    ...options
  });

  if (res.status === 204) return null;

  const text = await res.text();
  let data = null;
  if (text) {
    try {
      data = JSON.parse(text);
    } catch {
      data = { message: text };
    }
  }

  if (!res.ok) {
    const firstFieldError = data?.errors ? Object.values(data.errors).flat().find(Boolean) : null;
    // máy chủ chặn mọi lệnh POST của vai chỉ xem, kể cả mô phỏng chỉ tính toán
    const viewOnlySimulation = data?.error === 'FORBIDDEN_BY_RBAC' && /Chỉ xem/.test(data.message || '') && /\/(simulate|compare-regimes|dry-run)/.test(path);
    const errMsg = viewOnlySimulation ? 'Vai chỉ xem chưa chạy được mô phỏng' : firstFieldError || data?.message || data?.title || `HTTP ${res.status}`;
    if (res.status === 401 && typeof window !== 'undefined' && !String(path).startsWith('/api/v1/auth/')) {
      window.dispatchEvent(new CustomEvent('ops:unauthorized', { detail: { path, message: errMsg } }));
    }
    throw new Error(errMsg);
  }
  return data;
}

function buildQueryString(params = {}) {
  const qs = new URLSearchParams();
  Object.entries(params).forEach(([k, v]) => {
    if (v !== undefined && v !== null && v !== '') qs.set(k, String(v));
  });
  const str = qs.toString();
  return str ? `?${str}` : '';
}

function parseDownloadFilename(contentDisposition, fallbackName) {
  if (!contentDisposition) return fallbackName;
  const utf8Match = /filename\*=UTF-8''([^;\n]+)/i.exec(contentDisposition);
  if (utf8Match?.[1]) {
    try {
      return decodeURIComponent(utf8Match[1].trim());
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
  }
  const plainMatch = /filename="?([^";\n]+)"?/i.exec(contentDisposition);
  if (plainMatch?.[1]) {
    return plainMatch[1].trim();
  }
  return fallbackName;
}

export async function downloadBinaryFile(url, fallbackName = 'export.bin', options = {}) {
  const res = await fetch(`${BASE}${url}`, {
    credentials: 'include',
    headers: {
      ...(options.headers || {})
    },
    ...options
  });

  if (!res.ok) {
    let errMsg = `HTTP ${res.status}`;
    try {
      const text = await res.text();
      if (text) {
        try {
          const parsed = JSON.parse(text);
          errMsg = parsed?.message || parsed?.title || errMsg;
        } catch {
          errMsg = text;
        }
      }
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
    if (res.status === 401 && typeof window !== 'undefined') {
      window.dispatchEvent(new CustomEvent('ops:unauthorized', { detail: { path: url, message: errMsg } }));
    }
    throw new Error(errMsg);
  }

  const blob = await res.blob();
  const filename = parseDownloadFilename(res.headers.get('content-disposition'), fallbackName);
  const objectUrl = URL.createObjectURL(blob);
  const isPdf = /\.pdf(\?|$)/i.test(filename || '') || /\.pdf(\?|$)/i.test(url || '') || blob.type === 'application/pdf';
  if (isPdf && typeof window !== 'undefined' && typeof window.__VINACORE_OPEN_PDF_PREVIEW__ === 'function') {
    window.__VINACORE_OPEN_PDF_PREVIEW__({ url: objectUrl, title: options?.title || filename, fileName: filename, revokeOnClose: true });
    return filename;
  }
  try {
    const a = document.createElement('a');
    a.href = objectUrl;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
  } finally {
    setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
  }
  return filename;
}

export async function downloadPostBinaryFile(url, body, fallbackName = 'export.bin') {
  const res = await fetch(`${BASE}${url}`, {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body)
  });

  if (!res.ok) {
    let errMsg = `HTTP ${res.status}`;
    try {
      const text = await res.text();
      if (text) {
        try {
          const parsed = JSON.parse(text);
          errMsg = parsed?.message || parsed?.title || errMsg;
        } catch {
          errMsg = text;
        }
      }
    } catch (err) { console.warn('[VinaCore]', err?.message || err); }
    if (res.status === 401 && typeof window !== 'undefined') {
      window.dispatchEvent(new CustomEvent('ops:unauthorized', { detail: { path: url, message: errMsg } }));
    }
    throw new Error(errMsg);
  }

  const blob = await res.blob();
  const filename = parseDownloadFilename(res.headers.get('content-disposition'), fallbackName);
  const objectUrl = URL.createObjectURL(blob);
  const isPdf = /\.pdf(\?|$)/i.test(filename || '') || /\.pdf(\?|$)/i.test(url || '') || blob.type === 'application/pdf';
  if (isPdf && typeof window !== 'undefined' && typeof window.__VINACORE_OPEN_PDF_PREVIEW__ === 'function') {
    window.__VINACORE_OPEN_PDF_PREVIEW__({ url: objectUrl, title: body?.title || filename, fileName: filename, revokeOnClose: true });
    return filename;
  }
  try {
    const a = document.createElement('a');
    a.href = objectUrl;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    document.body.removeChild(a);
  } finally {
    setTimeout(() => URL.revokeObjectURL(objectUrl), 1000);
  }
  return filename;
}

export const api = {
  health: () => request('/api/v1/health'),
  getSession: () => request('/api/v1/auth/session'),
  getSsoSession: () => request('/api/auth/session'),
  login: (email, password, extra = {}) =>
    request('/api/v1/auth/login', { method: 'POST', body: JSON.stringify({ email, password, ...extra }) }),
  register: (body) =>
    request('/api/v1/auth/register', { method: 'POST', body: JSON.stringify(body) }),
  logout: () =>
    request('/api/v1/auth/logout', { method: 'POST' }),
  ssoLogout: () =>
    request('/api/auth/logout', { method: 'POST' }),
  consent: {
    policy: () => request('/api/v1/consent/policy'),
    me: ({ userId, email } = {}) => request(`/api/v1/consent/me${buildQueryString({ userId, email })}`),
    accept: (body) => request('/api/v1/consent/accept', { method: 'POST', body: JSON.stringify(body) }),
    revoke: (body) => request('/api/v1/consent/revoke', { method: 'POST', body: JSON.stringify(body) }),
    exportUrl: ({ userId, email, download = 1 } = {}) =>
      `/api/v1/consent/export${buildQueryString({ userId, email, download })}`
  },
  dashboard: () => request('/api/v1/dashboard/summary'),

  // Jobs
  getJobs: (q = '', jobType = 'Tất cả') =>
    request(`/api/v1/jobs?q=${encodeURIComponent(q)}&jobType=${encodeURIComponent(jobType)}`),
  getJobLogs: (limit = 30) => request(`/api/v1/jobs/logs?limit=${limit}`),
  createJob: (body) => request('/api/v1/jobs', { method: 'POST', body: JSON.stringify(body) }),
  updateJob: (id, body) => request(`/api/v1/jobs/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  toggleJob: (id) => request(`/api/v1/jobs/${id}/toggle`, { method: 'POST' }),
  runJob: (id) => request(`/api/v1/jobs/${id}/run`, { method: 'POST' }),
  deleteJob: (id) => request(`/api/v1/jobs/${id}`, { method: 'DELETE' }),

  // Part-time Leads
  getLeads: (q = '', status = 'Tất cả') =>
    request(`/api/v1/leads?q=${encodeURIComponent(q)}&status=${encodeURIComponent(status)}`),
  scanLeads: (keywords) =>
    request('/api/v1/leads/scan', { method: 'POST', body: JSON.stringify({ keywords }) }),
  createLead: (body) => request('/api/v1/leads', { method: 'POST', body: JSON.stringify(body) }),
  updateLead: (id, body) => request(`/api/v1/leads/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  updateLeadStatus: (id, body) =>
    request(`/api/v1/leads/${id}/status`, { method: 'PATCH', body: JSON.stringify(body) }),
  deleteLead: (id) => request(`/api/v1/leads/${id}`, { method: 'DELETE' }),

  // Workflows
  getWorkflows: (q = '') => request(`/api/v1/workflows?q=${encodeURIComponent(q)}`),
  getWorkflowLogs: (limit = 30) => request(`/api/v1/workflows/logs?limit=${limit}`),
  createWorkflow: (body) => request('/api/v1/workflows', { method: 'POST', body: JSON.stringify(body) }),
  updateWorkflow: (id, body) => request(`/api/v1/workflows/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  toggleWorkflow: (id) => request(`/api/v1/workflows/${id}/toggle`, { method: 'POST' }),
  executeWorkflow: (id) => request(`/api/v1/workflows/${id}/execute`, { method: 'POST' }),

  // Ecommerce SKU & Orders
  getProducts: (q = '', channel = 'Tất cả') =>
    request(`/api/v1/ecommerce/products?q=${encodeURIComponent(q)}&channel=${encodeURIComponent(channel)}`),
  createProduct: (body) =>
    request('/api/v1/ecommerce/products', { method: 'POST', body: JSON.stringify(body) }),
  simulateMargin: (body, options = {}) =>
    request('/api/v1/ecommerce/products/simulate-margin', {
      method: 'POST',
      body: JSON.stringify(body),
      ...options
    }),
  getOrders: (q = '', status = 'Tất cả', channel = 'Tất cả') =>
    request(`/api/v1/ecommerce/orders?q=${encodeURIComponent(q)}&status=${encodeURIComponent(status)}&channel=${encodeURIComponent(channel)}`),
  createOrder: (body) =>
    request('/api/v1/ecommerce/orders', { method: 'POST', body: JSON.stringify(body) }),
  updateOrderStatus: (id, body) =>
    request(`/api/v1/ecommerce/orders/${id}/status`, { method: 'PATCH', body: JSON.stringify(body) }),

  // Email Studio
  getContacts: (q = '', segment = 'Tất cả') =>
    request(`/api/v1/email-studio/contacts?q=${encodeURIComponent(q)}&segment=${encodeURIComponent(segment)}`),
  createContact: (body) =>
    request('/api/v1/email-studio/contacts', { method: 'POST', body: JSON.stringify(body) }),
  updateContact: (id, body) =>
    request(`/api/v1/email-studio/contacts/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  deleteContact: (id) =>
    request(`/api/v1/email-studio/contacts/${id}`, { method: 'DELETE' }),
  getTemplates: () => request('/api/v1/email-studio/templates'),
  saveTemplate: (body) =>
    request('/api/v1/email-studio/templates', { method: 'POST', body: JSON.stringify(body) }),
  deleteTemplate: (id) =>
    request(`/api/v1/email-studio/templates/${id}`, { method: 'DELETE' }),
  getEmailLogs: (limit = 30) => request(`/api/v1/email-studio/logs?limit=${limit}`),
  getEmailProviderStatus: () => request('/api/v1/email-studio/provider-status'),
  runEmailCampaign: (body) =>
    request('/api/v1/email-studio/run-campaign', { method: 'POST', body: JSON.stringify(body) }),

  // Personal Cashflow BI, Freelance Contract Pipeline & Alert Rules
  getCashflow: (params = {}) => request(`/api/v1/finance/cashflow${buildQueryString(params)}`),
  getCashflowBiReport: () => request('/api/v1/finance/cashflow/bi-report'),
  createCashflow: (body) => request('/api/v1/finance/cashflow', { method: 'POST', body: JSON.stringify(body) }),
  updateCashflow: (id, body) => request(`/api/v1/finance/cashflow/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  deleteCashflow: (id) => request(`/api/v1/finance/cashflow/${id}`, { method: 'DELETE' }),

  getPipelineDeals: (params = {}) => request(`/api/v1/finance/pipeline${buildQueryString(params)}`),
  createPipelineDeal: (body) => request('/api/v1/finance/pipeline', { method: 'POST', body: JSON.stringify(body) }),
  convertLeadToDeal: (leadId) => request(`/api/v1/finance/pipeline/from-lead/${leadId}`, { method: 'POST' }),
  updatePipelineDeal: (id, body) => request(`/api/v1/finance/pipeline/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  advancePipelineStage: (id, body) => request(`/api/v1/finance/pipeline/${id}/stage`, { method: 'PATCH', body: JSON.stringify(body) }),
  deletePipelineDeal: (id) => request(`/api/v1/finance/pipeline/${id}`, { method: 'DELETE' }),

  getAlertRules: (params = {}) => request(`/api/v1/finance/alert-rules${buildQueryString(params)}`),
  createAlertRule: (body) => request('/api/v1/finance/alert-rules', { method: 'POST', body: JSON.stringify(body) }),
  updateAlertRule: (id, body) => request(`/api/v1/finance/alert-rules/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
  toggleAlertRule: (id) => request(`/api/v1/finance/alert-rules/${id}/toggle`, { method: 'POST' }),
  deleteAlertRule: (id) => request(`/api/v1/finance/alert-rules/${id}`, { method: 'DELETE' }),
  evaluateAlertRules: () => request('/api/v1/finance/alert-rules/evaluate', { method: 'POST' }),

  // Resources, Notes, Macro
  getFreeApis: (category = 'Tất cả', q = '') =>
    request(`/api/v1/resources/free-apis?category=${encodeURIComponent(category)}&q=${encodeURIComponent(q)}`),
  toggleApiFavorite: (id) => request(`/api/v1/resources/free-apis/${id}/favorite`, { method: 'POST' }),
  getNotes: (q = '') => request(`/api/v1/resources/notes?q=${encodeURIComponent(q)}`),
  createNote: (body) => request('/api/v1/resources/notes', { method: 'POST', body: JSON.stringify(body) }),
  toggleNotePin: (id) => request(`/api/v1/resources/notes/${id}/pin`, { method: 'POST' }),
  deleteNote: (id) => request(`/api/v1/resources/notes/${id}`, { method: 'DELETE' }),
  getMacroSnapshots: () => request('/api/v1/resources/macro-snapshots'),

  // Sourcing 1688 & TikTok Arbitrage
  getSourcingSuppliers: (params = {}, options = {}) => {
    const qs = new URLSearchParams();
    Object.entries(params).forEach(([k, v]) => {
      if (v !== undefined && v !== null && v !== '') qs.set(k, String(v));
    });
    return request(`/api/v1/sourcing/suppliers?${qs.toString()}`, options);
  },
  getSourcingSummary: (params = {}, options = {}) => {
    const qs = new URLSearchParams();
    Object.entries(params).forEach(([k, v]) => {
      if (v !== undefined && v !== null && v !== '') qs.set(k, String(v));
    });
    return request(`/api/v1/sourcing/summary?${qs.toString()}`, options);
  },
  createSupplierOffer: (body, params = {}) => {
    const qs = new URLSearchParams();
    Object.entries(params).forEach(([k, v]) => {
      if (v !== undefined && v !== null && v !== '') qs.set(k, String(v));
    });
    const suffix = qs.toString() ? `?${qs.toString()}` : '';
    return request(`/api/v1/sourcing/suppliers${suffix}`, { method: 'POST', body: JSON.stringify(body) });
  },
  updateSupplierOffer: (id, body, params = {}) => {
    const qs = new URLSearchParams();
    Object.entries(params).forEach(([k, v]) => {
      if (v !== undefined && v !== null && v !== '') qs.set(k, String(v));
    });
    const suffix = qs.toString() ? `?${qs.toString()}` : '';
    return request(`/api/v1/sourcing/suppliers/${id}${suffix}`, { method: 'PUT', body: JSON.stringify(body) });
  },
  deleteSupplierOffer: (id) =>
    request(`/api/v1/sourcing/suppliers/${id}`, { method: 'DELETE' }),
  promoteSupplierToSku: (id, body = {}) =>
    request(`/api/v1/sourcing/suppliers/${id}/promote-sku`, { method: 'POST', body: JSON.stringify(body) }),
  getLiveFx: () => request('/api/v1/sourcing/fx-live'),
  syncSourcingLive: (params = {}) => {
    const qs = new URLSearchParams();
    Object.entries(params).forEach(([k, v]) => {
      if (v !== undefined && v !== null && v !== '') qs.set(k, String(v));
    });
    const suffix = qs.toString() ? `?${qs.toString()}` : '';
    return request(`/api/v1/sourcing/sync-live${suffix}`, { method: 'POST' });
  },

  // Public Market Scanner, SKU Workflows & Video Script Studio
  getSourcingScanner: (options = {}) => request('/api/v1/sourcing/scanner', options),
  runSourcingScanner: () => request('/api/v1/sourcing/scanner/run', { method: 'POST' }),
  probeCompetitors: ({ q = '', category = '' } = {}, options = {}) => {
    const qs = new URLSearchParams();
    if (q !== undefined && q !== null && String(q).trim() !== '') {
      qs.set('q', String(q).trim());
    }
    if (category !== undefined && category !== null && String(category).trim() !== '' && category !== 'Tất cả') {
      qs.set('category', String(category).trim());
    }
    const suffix = qs.toString() ? `?${qs.toString()}` : '';
    return request(`/api/v1/sourcing/competitor-probe${suffix}`, options);
  },
  getSourcingWorkflows: (options = {}) => request('/api/v1/sourcing/workflows', options),
  simulateSourcingWorkflow: (body) =>
    request('/api/v1/sourcing/workflows/simulate', { method: 'POST', body: JSON.stringify(body) }),
  generateVideoScript: (body) =>
    request('/api/v1/sourcing/video/script', { method: 'POST', body: JSON.stringify(body) }),
  generateAiVideoStudio: (body) =>
    request('/api/v1/sourcing/video/ai-studio', { method: 'POST', body: JSON.stringify(body) }),

  // Shipment P&L Ledger, 2026 Vietnam Tax Simulator, 12 Playbooks & 35-App Blueprint
  getLedgerBatches: (params = {}, options = {}) => {
    const qs = new URLSearchParams();
    Object.entries(params).forEach(([k, v]) => {
      if (v !== undefined && v !== null && v !== '') qs.set(k, String(v));
    });
    const suffix = qs.toString() ? `?${qs.toString()}` : '';
    return request(`/api/v1/ledger/batches${suffix}`, options);
  },
  getLedgerBatch: (id, options = {}) => request(`/api/v1/ledger/batches/${id}`, options),
  simulateTaxPnl: (body) =>
    request('/api/v1/ledger/simulate-tax-pnl', { method: 'POST', body: JSON.stringify(body) }),
  compareTaxRegimes: (body) =>
    request('/api/v1/ledger/compare-regimes', { method: 'POST', body: JSON.stringify(body) }),
  getTaxPlaybooks: (options = {}) => request('/api/v1/ledger/tax-playbooks', options),
  getEcosystemBlueprint: (options = {}) => request('/api/v1/ledger/ecosystem-blueprint', options),
  createLedgerBatch: (body) =>
    request('/api/v1/ledger/batches', { method: 'POST', body: JSON.stringify(body) }),
  addLedgerExpense: (batchId, body) =>
    request(`/api/v1/ledger/batches/${batchId}/expenses`, { method: 'POST', body: JSON.stringify(body) }),
  deleteLedgerExpense: (expenseId) =>
    request(`/api/v1/ledger/expenses/${expenseId}`, { method: 'DELETE' }),
  addLedgerMovement: (batchId, body) =>
    request(`/api/v1/ledger/batches/${batchId}/movements`, { method: 'POST', body: JSON.stringify(body) }),
  advanceLedgerStage: (batchId, body = {}) =>
    request(`/api/v1/ledger/batches/${batchId}/advance-stage`, { method: 'POST', body: JSON.stringify(body) }),

  // Cross-App Ecosystem Live Bridge (Targets public, Dispatch/Probe Admin-only)
  getEcosystemTargets: (options = {}) => request('/api/v1/ecosystem/targets', options),
  dispatchEcosystemSync: (body) =>
    request('/api/v1/ecosystem/dispatch', { method: 'POST', body: JSON.stringify(body) }),
  probeEcosystemTargets: (targetKeys = []) =>
    request('/api/v1/ecosystem/probe', { method: 'POST', body: JSON.stringify({ targetKeys }) }),

  // B2B Customer Discovery & VinaCore Software Sales Lead Finder
  leadFinder: {
    summary: () => request('/api/v1/lead-finder/summary'),
    appCatalog: () => request('/api/v1/lead-finder/app-catalog'),
    templates: () => request('/api/v1/lead-finder/templates'),
    leads: (params = {}) => request(`/api/v1/lead-finder/leads${buildQueryString(params)}`),
    createLead: (body) => request('/api/v1/lead-finder/leads', { method: 'POST', body: JSON.stringify(body) }),
    updateLead: (id, body) => request(`/api/v1/lead-finder/leads/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
    updateStage: (id, body) => request(`/api/v1/lead-finder/leads/${id}/stage`, { method: 'PATCH', body: JSON.stringify(body) }),
    deleteLead: (id) => request(`/api/v1/lead-finder/leads/${id}`, { method: 'DELETE' }),
    scan: (body) => request('/api/v1/lead-finder/scan', { method: 'POST', body: JSON.stringify(body) }),
    importCsv: (body) => request('/api/v1/lead-finder/import-csv', { method: 'POST', body: JSON.stringify(body) }),
    pitchPreview: (id, params = {}) => request(`/api/v1/lead-finder/leads/${id}/pitch-preview${buildQueryString(params)}`),
    outreach: (id, body) => request(`/api/v1/lead-finder/leads/${id}/outreach`, { method: 'POST', body: JSON.stringify(body) }),
    batchOutreach: (body) => request('/api/v1/lead-finder/outreach/batch', { method: 'POST', body: JSON.stringify(body) }),
    sendAllOutreach: (body) => request('/api/v1/lead-finder/outreach/send-all', { method: 'POST', body: JSON.stringify(body) }),
    getAutoSchedule: () => request('/api/v1/lead-finder/auto-schedule'),
    saveAutoSchedule: (body) => request('/api/v1/lead-finder/auto-schedule', { method: 'PUT', body: JSON.stringify(body) }),
    runAutoScheduleNow: () => request('/api/v1/lead-finder/auto-schedule/run-now', { method: 'POST', body: '{}' }),
    syncCrm: (id, body) => request(`/api/v1/lead-finder/leads/${id}/sync-crm`, { method: 'POST', body: JSON.stringify(body) }),
    logs: (params = {}) => request(`/api/v1/lead-finder/logs${buildQueryString(params)}`),
    duplicates: (threshold = 0.75) => request(`/api/v1/leads/duplicates${buildQueryString({ threshold })}`),
    merge: (body) => request('/api/v1/leads/merge', { method: 'POST', body: JSON.stringify(body) }),
    enrich: (id) => request(`/api/v1/leads/${id}/enrich`, { method: 'POST', body: '{}' }),
    mergeAudits: (limit = 30) => request(`/api/v1/leads/merge-audits${buildQueryString({ limit })}`)
  },

  // CRM SLA & Automation Rules
  automationRules: {
    list: (params = {}) => request(`/api/v1/automation-rules${buildQueryString(params)}`),
    create: (body) => request('/api/v1/automation-rules', { method: 'POST', body: JSON.stringify(body) }),
    update: (id, body) => request(`/api/v1/automation-rules/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
    toggle: (id) => request(`/api/v1/automation-rules/${id}/toggle`, { method: 'PATCH' }),
    remove: (id) => request(`/api/v1/automation-rules/${id}`, { method: 'DELETE' }),
    dryRun: (id) => request(`/api/v1/automation-rules/${id}/dry-run`, { method: 'POST', body: '{}' }),
    runNow: (id) => request(`/api/v1/automation-rules/${id}/run`, { method: 'POST', body: '{}' }),
    logs: (params = {}) => request(`/api/v1/automation-rules/logs${buildQueryString(params)}`),
    slaPolicies: () => request('/api/v1/sla-policies'),
    slaEscalations: (id = 0) => request(`/api/v1/sla-policies/${id}/escalations`),
    triggerSlaEscalation: (id = 0, body = {}) =>
      request(`/api/v1/sla-policies/${id}/escalations`, { method: 'POST', body: JSON.stringify(body) })
  },

  // Free AI Token Multi-Provider Cascade Router (/free-apis)
  aiFreeRouter: {
    status: () => request('/api/v1/ai-free-router/status'),
    saveConfig: (body) => request('/api/v1/ai-free-router/config', { method: 'POST', body: JSON.stringify(body) }),
    test: (body = {}) => request('/api/v1/ai-free-router/test', { method: 'POST', body: JSON.stringify(body) })
  },

  // B2B Single-App Drip Sequences (Open/Click Tracking + Auto-Stop on Reply)
  b2bDrip: {
    summary: () => request('/api/v1/b2b-drip/summary'),
    sequences: () => request('/api/v1/b2b-drip/sequences'),
    createSequence: (body) => request('/api/v1/b2b-drip/sequences', { method: 'POST', body: JSON.stringify(body) }),
    toggleSequence: (id) => request(`/api/v1/b2b-drip/sequences/${id}/toggle`, { method: 'PATCH' }),
    enrollments: (params = {}) => request(`/api/v1/b2b-drip/enrollments${buildQueryString(params)}`),
    enrollmentEvents: (id) => request(`/api/v1/b2b-drip/enrollments/${id}/events`),
    enroll: (body) => request('/api/v1/b2b-drip/enrollments', { method: 'POST', body: JSON.stringify(body) }),
    advanceStep: (id) => request(`/api/v1/b2b-drip/enrollments/${id}/advance-step`, { method: 'POST' }),
    markReplied: (id, body = {}) => request(`/api/v1/b2b-drip/enrollments/${id}/mark-replied`, { method: 'POST', body: JSON.stringify(body) }),
    unsubscribe: (id, body = {}) => request(`/api/v1/b2b-drip/enrollments/${id}/unsubscribe`, { method: 'POST', body: JSON.stringify(body) }),
    syncCrm: (id, body = {}) => request(`/api/v1/b2b-drip/enrollments/${id}/sync-crm`, { method: 'POST', body: JSON.stringify(body) }),
    batchAdvance: (enrollmentIds) => request('/api/v1/b2b-drip/enrollments/batch-advance', { method: 'POST', body: JSON.stringify({ enrollmentIds }) })
  },

  // Cloud Infrastructure Radar & RAM Cache Optimization (/cloud-infra)
  cloudInfra: {
    list: (params = {}, opts = {}) =>
      cachedGet(`/api/v1/cloud-infra${buildQueryString(params)}`, opts),
    stacks: (opts = {}) =>
      cachedGet('/api/v1/cloud-infra/stacks', opts),
    create: async (body) => {
      const res = await request('/api/v1/cloud-infra', { method: 'POST', body: JSON.stringify(body) });
      clearRamCachePrefix('/api/v1/cloud-infra');
      return res;
    },
    update: async (id, body) => {
      const res = await request(`/api/v1/cloud-infra/${id}`, { method: 'PUT', body: JSON.stringify(body) });
      clearRamCachePrefix('/api/v1/cloud-infra');
      return res;
    },
    togglePin: async (id) => {
      const res = await request(`/api/v1/cloud-infra/${id}/pin`, { method: 'PATCH' });
      clearRamCachePrefix('/api/v1/cloud-infra');
      return res;
    },
    remove: async (id) => {
      const res = await request(`/api/v1/cloud-infra/${id}`, { method: 'DELETE' });
      clearRamCachePrefix('/api/v1/cloud-infra');
      return res;
    },
    discoverNew: (body = {}) =>
      request('/api/v1/cloud-infra/discover-new', { method: 'POST', body: JSON.stringify(body) })
  },

  // Hot WebApp & OSS Benchmark Radar (/hot-webapps)
  hotWebApps: {
    list: (params = {}, opts = {}) =>
      cachedGet(`/api/v1/hot-webapps${buildQueryString(params)}`, opts),
    create: async (body) => {
      const res = await request('/api/v1/hot-webapps', { method: 'POST', body: JSON.stringify(body) });
      clearRamCachePrefix('/api/v1/hot-webapps');
      return res;
    },
    update: async (id, body) => {
      const res = await request(`/api/v1/hot-webapps/${id}`, { method: 'PUT', body: JSON.stringify(body) });
      clearRamCachePrefix('/api/v1/hot-webapps');
      return res;
    },
    toggleBookmark: async (id) => {
      const res = await request(`/api/v1/hot-webapps/${id}/bookmark`, { method: 'PATCH' });
      clearRamCachePrefix('/api/v1/hot-webapps');
      return res;
    },
    remove: async (id) => {
      const res = await request(`/api/v1/hot-webapps/${id}`, { method: 'DELETE' });
      clearRamCachePrefix('/api/v1/hot-webapps');
      return res;
    },
    scanGithub: (body = {}) =>
      request('/api/v1/hot-webapps/scan-github', { method: 'POST', body: JSON.stringify(body) })
  },

  // BI Scheduled Pulse, Threshold Alerts, Drilldown & HMAC Snapshots
  bi: {
    pulses: () => request('/api/v1/bi/pulses'),
    createPulse: (body) => request('/api/v1/bi/pulses', { method: 'POST', body: JSON.stringify(body) }),
    updatePulse: (id, body) => request(`/api/v1/bi/pulses/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
    deletePulse: (id) => request(`/api/v1/bi/pulses/${id}`, { method: 'DELETE' }),
    sendTestPulse: (id) => request(`/api/v1/bi/pulses/${id}/send-test`, { method: 'POST' }),
    alertRules: () => request('/api/v1/bi/alert-rules'),
    createAlertRule: (body) => request('/api/v1/bi/alert-rules', { method: 'POST', body: JSON.stringify(body) }),
    updateAlertRule: (id, body) => request(`/api/v1/bi/alert-rules/${id}`, { method: 'PUT', body: JSON.stringify(body) }),
    toggleAlertRule: (id) => request(`/api/v1/bi/alert-rules/${id}/toggle`, { method: 'POST' }),
    deleteAlertRule: (id) => request(`/api/v1/bi/alert-rules/${id}`, { method: 'DELETE' }),
    evaluateAlertRules: () => request('/api/v1/bi/alert-rules/evaluate', { method: 'POST' }),
    events: (params = {}) => request(`/api/v1/bi/alert-rules/events${buildQueryString(params)}`),
    drilldown: (params = {}) => request(`/api/v1/bi/drilldown${buildQueryString(params)}`),
    createSnapshot: (body) => request('/api/v1/bi/snapshots', { method: 'POST', body: JSON.stringify(body) }),
    getSnapshot: (token) => request(`/api/v1/bi/snapshots/${encodeURIComponent(token)}`)
  },

  // User Saved Views (/api/v1/saved-views)
  savedViews: {
    list: (appCode, screenKey) => request(`/api/v1/saved-views${buildQueryString({ appCode, screenKey })}`),
    save: (body) => request('/api/v1/saved-views', { method: 'POST', body: JSON.stringify(body) }),
    pin: (id, isPinned) => request(`/api/v1/saved-views/${encodeURIComponent(id)}/pin`, { method: 'PATCH', body: JSON.stringify({ isPinned }) }),
    remove: (id) => request(`/api/v1/saved-views/${encodeURIComponent(id)}`, { method: 'DELETE' })
  },

  // HR / Subcontractor Ops: Leave, Shift Conflict Validator, 3-Step Payout Lock & ESS
  hr: {
    members: () => request('/api/v1/hr/members'),
    leaveRequests: (params = {}) => request(`/api/v1/hr/leave-requests${buildQueryString(params)}`),
    createLeaveRequest: (body) => request('/api/v1/hr/leave-requests', { method: 'POST', body: JSON.stringify(body) }),
    advanceLeaveApproval: (id, body) => request(`/api/v1/hr/leave-requests/${id}/advance-approval`, { method: 'POST', body: JSON.stringify(body) }),
    shifts: (params = {}) => request(`/api/v1/hr/shifts${buildQueryString(params)}`),
    validateShiftConflicts: (body) => request('/api/v1/hr/shifts/validate-conflicts', { method: 'POST', body: JSON.stringify(body) }),
    createShift: (body) => request('/api/v1/hr/shifts', { method: 'POST', body: JSON.stringify(body) }),
    payoutLocks: () => request('/api/v1/hr/payout-locks'),
    createPayoutLock: (body) => request('/api/v1/hr/payout-locks', { method: 'POST', body: JSON.stringify(body) }),
    submitPayoutLock: (id, comment = '') => request(`/api/v1/hr/payout-locks/${id}/submit-lock`, { method: 'POST', body: JSON.stringify({ comment }) }),
    approveHrPayoutLock: (id, comment = '') => request(`/api/v1/hr/payout-locks/${id}/approve-hr`, { method: 'POST', body: JSON.stringify({ comment }) }),
    approveCfoPayoutLock: (id, comment = '') => request(`/api/v1/hr/payout-locks/${id}/approve-cfo`, { method: 'POST', body: JSON.stringify({ comment }) }),
    rejectPayoutLock: (id, comment = '') => request(`/api/v1/hr/payout-locks/${id}/reject`, { method: 'POST', body: JSON.stringify({ comment }) }),
    deletePayoutLock: (id) => request(`/api/v1/hr/payout-locks/${id}`, { method: 'DELETE' }),
    essPayslips: (params = {}) => request(`/api/v1/hr/ess/my-payslips${buildQueryString(params)}`),
    essLeaveBalance: (params = {}) => request(`/api/v1/hr/ess/my-leave-balance${buildQueryString(params)}`)
  },

  // Real Excel (.xlsx) & PDF (.pdf) Exports
  export: {
    sourcingXlsx: (params = {}) =>
      downloadBinaryFile(`/api/v1/export/sourcing.xlsx${buildQueryString(params)}`, 'PersonalOps_NguonHang1688.xlsx'),
    skuReportPdf: (id, params = {}) =>
      downloadBinaryFile(`/api/v1/export/sku/${id}/report.pdf${buildQueryString(params)}`, `PersonalOps_SKU_${id}_360.pdf`),
    ledgerXlsx: (params = {}) =>
      downloadBinaryFile(`/api/v1/export/ledger.xlsx${buildQueryString(params)}`, 'PersonalOps_SoCaiLoHang.xlsx'),
    batchPnlPdf: (id) =>
      downloadBinaryFile(`/api/v1/export/batches/${id}/pnl.pdf`, `PersonalOps_QuyetToanLo_${id}.pdf`),
    batchTt78XmlUrl: (id) => `/api/v1/export/batches/${id}/tt78-hilo.xml`,
    batchTt78Preview: (id) => request(`/api/v1/export/batches/${id}/tt78-hilo-preview`),
    playbooksLawPdf: () =>
      downloadBinaryFile('/api/v1/export/playbooks-law.pdf', 'PersonalOps_SoTay_12Playbook_Luat2026.pdf'),
    jobsXlsx: () =>
      downloadBinaryFile('/api/v1/export/jobs.xlsx', 'PersonalOps_ScheduledJobs.xlsx'),
    jobsPdf: () =>
      downloadBinaryFile('/api/v1/export/jobs.pdf', 'PersonalOps_ScheduledJobs.pdf'),
    cashflowBiXlsx: () =>
      downloadBinaryFile('/api/v1/export/cashflow-bi.xlsx', 'PersonalOps_Cashflow_Runway_BI.xlsx'),
    cashflowBiPdf: () =>
      downloadBinaryFile('/api/v1/export/cashflow-bi.pdf', 'PersonalOps_Cashflow_Runway_BI.pdf'),
    tableXlsx: (payload) =>
      downloadPostBinaryFile('/api/v1/export/table.xlsx', payload, payload?.fileName || 'PersonalOps_DuLieu.xlsx'),
    tablePdf: (payload) =>
      downloadPostBinaryFile('/api/v1/export/table.pdf', payload, payload?.fileName || 'PersonalOps_BaoCao.pdf')
  }
};

export function fmtMoney(val) {
  if (val === null || val === undefined || Number.isNaN(Number(val))) return '0đ';
  return `${Math.round(Number(val)).toLocaleString('vi-VN')}đ`;
}

export function fmtDate(iso) {
  if (!iso) return '—';
  let normalized = iso;
  if (typeof iso === 'string') {
    const trimmed = iso.trim();
    if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(trimmed) && !/[zZ]$|[+-]\d{2}:?\d{2}$/.test(trimmed)) {
      normalized = `${trimmed}Z`;
    }
  }
  const d = new Date(normalized);
  if (Number.isNaN(d.getTime())) return '—';
  return d.toLocaleString('vi-VN', {
    day: '2-digit',
    month: '2-digit',
    hour: '2-digit',
    minute: '2-digit'
  });
}
