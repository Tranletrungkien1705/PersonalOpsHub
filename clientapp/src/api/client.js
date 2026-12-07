const BASE = '';

async function request(path, options = {}) {
  const res = await fetch(`${BASE}${path}`, {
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
    throw new Error(firstFieldError || data?.message || data?.title || `HTTP ${res.status}`);
  }
  return data;
}

export const api = {
  health: () => request('/api/v1/health'),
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
  updateLeadStatus: (id, body) =>
    request(`/api/v1/leads/${id}/status`, { method: 'PATCH', body: JSON.stringify(body) }),
  deleteLead: (id) => request(`/api/v1/leads/${id}`, { method: 'DELETE' }),

  // Workflows
  getWorkflows: (q = '') => request(`/api/v1/workflows?q=${encodeURIComponent(q)}`),
  getWorkflowLogs: (limit = 30) => request(`/api/v1/workflows/logs?limit=${limit}`),
  createWorkflow: (body) => request('/api/v1/workflows', { method: 'POST', body: JSON.stringify(body) }),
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
  getTemplates: () => request('/api/v1/email-studio/templates'),
  saveTemplate: (body) =>
    request('/api/v1/email-studio/templates', { method: 'POST', body: JSON.stringify(body) }),
  getEmailLogs: (limit = 30) => request(`/api/v1/email-studio/logs?limit=${limit}`),
  runEmailCampaign: (body) =>
    request('/api/v1/email-studio/run-campaign', { method: 'POST', body: JSON.stringify(body) }),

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
    request(`/api/v1/sourcing/suppliers/${id}/promote-sku`, { method: 'POST', body: JSON.stringify(body) })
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
