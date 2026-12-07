/**
 * Validate URL is strictly http: or https: to prevent javascript:/data: XSS.
 */
export function safeHttpUrl(rawUrl) {
  if (!rawUrl || typeof rawUrl !== 'string') return null;
  try {
    const parsed = new URL(rawUrl.trim());
    if (parsed.protocol === 'http:' || parsed.protocol === 'https:') {
      return parsed.href;
    }
  } catch {
    return null;
  }
  return null;
}

/**
 * Parse a JSON array defensively (returns [] on invalid JSON or non-array).
 */
export function parseJsonArraySafe(raw) {
  if (Array.isArray(raw)) return raw;
  if (!raw || typeof raw !== 'string') return [];
  try {
    const parsed = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed : [];
  } catch {
    return [];
  }
}

/**
 * Normalize a workflow step object from either PascalCase (PersonalOpsSeeder C# default)
 * or camelCase JSON so step cards never render blank.
 */
export function normalizeWorkflowStep(raw, idx = 0) {
  const s = raw && typeof raw === 'object' ? raw : {};
  const order = s.order ?? s.Order ?? s.step ?? s.Step ?? idx + 1;
  const title = s.title ?? s.Title ?? s.name ?? s.Name ?? `Bước xử lý ${order}`;
  const actionType = s.actionType ?? s.ActionType ?? s.action ?? s.Action ?? 'Action';
  const detail = s.detail ?? s.Detail ?? s.description ?? s.Description ?? 'Thực thi quy tắc nghiệp vụ tự động';
  return { order, title, actionType, detail };
}

/**
 * Normalize a workflow run step result from StepResultsJson (PascalCase or camelCase).
 */
export function normalizeStepResult(raw, idx = 0) {
  const s = raw && typeof raw === 'object' ? raw : {};
  return {
    order: s.order ?? s.Order ?? idx + 1,
    title: s.title ?? s.Title ?? s.name ?? s.Name ?? `Bước ${idx + 1}`,
    actionType: s.actionType ?? s.ActionType ?? s.action ?? s.Action ?? 'Step',
    status: s.status ?? s.Status ?? 'Success',
    output: s.output ?? s.Output ?? s.detail ?? s.Detail ?? ''
  };
}

/**
 * Pretty-print JSON strings safely for inspector drawers.
 */
export function formatJsonPretty(raw) {
  if (!raw) return '{}';
  if (typeof raw === 'object') return JSON.stringify(raw, null, 2);
  try {
    return JSON.stringify(JSON.parse(raw), null, 2);
  } catch {
    return String(raw);
  }
}
