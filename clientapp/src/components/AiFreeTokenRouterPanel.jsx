import React, { useCallback, useEffect, useState } from 'react';
import Icon from './Icons';
import { api, fmtDate } from '../api/client';
import { safeHttpUrl } from '../utils/safety';

const ROUTER_MODES = [
  { value: 'auto', label: 'Tự động Free Cascade (Tiết kiệm tối đa)' },
  { value: 'cloudflare', label: 'Chỉ dùng Cloudflare Workers AI Gateway' },
  { value: 'groq', label: 'Chỉ dùng Groq Free (LPU)' },
  { value: 'gemini', label: 'Chỉ dùng Google Gemini Free' },
  { value: 'openrouter', label: 'Chỉ dùng OpenRouter (:free)' },
  { value: 'cerebras', label: 'Chỉ dùng Cerebras Free' },
  { value: 'huggingface', label: 'Chỉ dùng HuggingFace Router Free' }
];

export default function AiFreeTokenRouterPanel({ notify, compact = false }) {
  const [statusData, setStatusData] = useState(null);
  const [mode, setMode] = useState('auto');
  const [drafts, setDrafts] = useState([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [testingId, setTestingId] = useState('');
  const [testPrompt, setTestPrompt] = useState('Trả lời ngắn gọn 1 câu tiếng Việt: Xin chào từ hệ thống định tuyến AI miễn phí.');
  const [testResult, setTestResult] = useState(null);

  const syncDraftsFromStatus = useCallback((data) => {
    if (!data) return;
    setStatusData(data);
    setMode(data.mode || 'auto');
    setDrafts(
      (data.providers || []).map((p) => ({
        providerId: p.providerId,
        displayName: p.displayName,
        kind: p.kind,
        endpointUrl: p.endpointUrl,
        envKeyName: p.envKeyName,
        freeQuotaNote: p.freeQuotaNote,
        signupUrl: p.signupUrl,
        suggestedModels: p.suggestedModels || [p.activeModel],
        enabled: Boolean(p.enabled),
        priority: Number(p.priority || 1),
        model: p.activeModel || '',
        customModelMode: !(p.suggestedModels || []).includes(p.activeModel),
        apiKeyInput: '',
        clearKey: false,
        configured: Boolean(p.configured),
        keyFromEnv: Boolean(p.keyFromEnv),
        keyFromRuntime: Boolean(p.keyFromRuntime),
        hasKey: Boolean(p.hasKey),
        maskedKey: p.maskedKey || '',
        totalCalls: Number(p.totalCalls || 0),
        successCalls: Number(p.successCalls || 0),
        failureCalls: Number(p.failureCalls || 0),
        totalTokens: Number(p.totalTokens || 0),
        isInCooldown: Boolean(p.isInCooldown),
        cooldownUntilUtc: p.cooldownUntilUtc,
        lastStatusCode: p.lastStatusCode,
        lastError: p.lastError,
        lastSuccessUtc: p.lastSuccessUtc,
        lastLatencyMs: Number(p.lastLatencyMs || 0)
      }))
    );
  }, []);

  const loadStatus = useCallback(async (silent = false) => {
    if (!silent) setLoading(true);
    try {
      const data = await api.aiFreeRouter.status();
      syncDraftsFromStatus(data);
    } catch (err) {
      notify?.(err?.message || 'Không tải được trạng thái AI Free Router.', 'err');
    } finally {
      if (!silent) setLoading(false);
    }
  }, [notify, syncDraftsFromStatus]);

  useEffect(() => {
    loadStatus();
  }, [loadStatus]);

  function updateDraft(providerId, patch) {
    setDrafts((prev) =>
      prev.map((item) => (item.providerId === providerId ? { ...item, ...patch } : item))
    );
  }

  async function handleSaveConfig(e) {
    e?.preventDefault();
    if (saving) return;
    setSaving(true);
    try {
      const payload = {
        mode,
        providers: drafts.map((d) => ({
          providerId: d.providerId,
          enabled: Boolean(d.enabled),
          priority: Math.max(1, Math.min(20, Number(d.priority || 1))),
          model: (d.model || '').trim() || null,
          apiKey: d.apiKeyInput.trim() || null,
          clearKey: Boolean(d.clearKey)
        }))
      };
      const res = await api.aiFreeRouter.saveConfig(payload);
      if (res?.status) {
        syncDraftsFromStatus(res.status);
      } else {
        await loadStatus(true);
      }
      notify?.(res?.message || 'Đã lưu cấu hình Router Token AI Miễn phí.', 'ok');
    } catch (err) {
      notify?.(err?.message || 'Lưu cấu hình AI Free Router thất bại.', 'err');
    } finally {
      setSaving(false);
    }
  }

  async function handleTestProvider(providerId = 'auto') {
    if (testingId) return;
    setTestingId(providerId);
    setTestResult(null);
    try {
      const res = await api.aiFreeRouter.test({
        providerId,
        prompt: testPrompt.trim() || undefined
      });
      if (res?.status) {
        syncDraftsFromStatus(res.status);
      }
      if (res?.test) {
        setTestResult(res.test);
        if (res.test.ok) {
          notify?.(`Ping thành công ${res.test.providerUsed} (${res.test.latencyMs}ms).`, 'ok');
        } else {
          notify?.(res.test.error || 'Chưa kết nối được provider.', 'err');
        }
      }
    } catch (err) {
      notify?.(err?.message || 'Kiểm tra kết nối AI thất bại.', 'err');
    } finally {
      setTestingId('');
    }
  }

  return (
    <section className="card ai-router-card" data-testid="ai-free-router-panel">
      <div className="card-header">
        <div>
          <h2 className="card-title">
            <Icon name="zap" size={16} />
            <span>Cấu hình Token AI Miễn phí (Multi-Provider Free Cascade Router)</span>
          </h2>
          <div className="muted" style={{ fontSize: 12, marginTop: 2 }}>
            Tự động xoay vòng qua các hãng LLM miễn phí (Cloudflare Workers AI → Groq → Gemini → OpenRouter :free → Cerebras → HuggingFace), tự failover khi gặp 429/402 và tối ưu 0đ/tháng.
          </div>
        </div>
        <div className="row" style={{ gap: 6, flexWrap: 'wrap' }}>
          <span className={`badge ${statusData?.configuredCount > 0 ? 'success' : 'warning'}`} data-testid="ai-router-active-badge">
            Đang hoạt động: {statusData?.activeProvider || 'fallback'} ({statusData?.configuredCount ?? 0}/6 hãng sẵn sàng)
          </span>
          <span className="badge info tnum">
            Đã gọi: {statusData?.totalCalls ?? 0} · Tokens: {(statusData?.totalTokensUsed ?? 0).toLocaleString('vi-VN')}
          </span>
        </div>
      </div>

      {loading ? (
        <div className="muted" style={{ padding: '10px 0' }}>Đang tải cấu hình Multi-Provider Free AI...</div>
      ) : (
        <form onSubmit={handleSaveConfig} style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
          <div className="ai-router-toolbar">
            <div style={{ flex: '1 1 250px', minWidth: 0 }}>
              <label htmlFor="ai-router-mode-select">Chế độ định tuyến AI</label>
              <select
                id="ai-router-mode-select"
                value={mode}
                onChange={(e) => setMode(e.target.value)}
                data-testid="ai-router-mode-select"
              >
                {ROUTER_MODES.map((m) => (
                  <option key={m.value} value={m.value}>{m.label}</option>
                ))}
              </select>
            </div>
            {!compact && (
              <div style={{ flex: '2 1 300px', minWidth: 0 }}>
                <label htmlFor="ai-router-test-prompt">Prompt kiểm tra kết nối trực tiếp (Live Ping)</label>
                <input
                  id="ai-router-test-prompt"
                  type="text"
                  value={testPrompt}
                  onChange={(e) => setTestPrompt(e.target.value)}
                  placeholder="Nhập câu prompt ngắn để ping thử..."
                />
              </div>
            )}
            <div className="row" style={{ alignItems: 'flex-end', gap: 8 }}>
              <button
                type="button"
                className="btn ghost sm"
                disabled={Boolean(testingId)}
                onClick={() => handleTestProvider('auto')}
                data-testid="ai-router-test-cascade-btn"
              >
                <Icon name="play" size={14} />
                <span>{testingId === 'auto' ? 'Đang ping Cascade...' : 'Test Cascade ngay'}</span>
              </button>
              <button
                type="submit"
                className="btn sm"
                disabled={saving}
                data-testid="ai-router-save-btn"
              >
                <Icon name="checkCircle" size={14} />
                <span>{saving ? 'Đang lưu...' : 'Lưu cấu hình'}</span>
              </button>
            </div>
          </div>

          {testResult && (
            <div
              className={testResult.ok ? 'b2b-app-summary-strip' : 'b2b-nd13-box'}
              data-testid="ai-router-test-result"
              style={{ borderColor: testResult.ok ? '#86efac' : '#fecaca', background: testResult.ok ? '#f0fdf4' : '#fef2f2' }}
            >
              <div style={{ minWidth: 0, flex: 1 }}>
                <strong>
                  {testResult.ok
                    ? `✓ Kết nối thành công: ${testResult.providerUsed} (${testResult.modelUsed || 'default'}) · ${testResult.latencyMs}ms · ${testResult.totalTokens} tokens`
                    : `✕ Kết nối chưa sẵn sàng (${testResult.providerUsed} · ${testResult.latencyMs}ms)`}
                </strong>
                <div className="muted" style={{ fontSize: 12, marginTop: 3, wordBreak: 'break-word' }}>
                  {testResult.ok ? testResult.replyPreview : testResult.error}
                </div>
              </div>
            </div>
          )}

          <div className="ai-provider-grid">
            {drafts.map((p) => {
              const signupHref = safeHttpUrl(p.signupUrl);
              const statusTone = !p.enabled
                ? 'secondary'
                : p.isInCooldown
                  ? 'warning'
                  : p.configured
                    ? 'success'
                    : 'secondary';
              const statusText = !p.enabled
                ? 'Đã tắt'
                : p.isInCooldown
                  ? 'Đang cooldown 429/5xx'
                  : p.configured
                    ? (p.keyFromEnv ? 'Sẵn sàng (ENV)' : 'Sẵn sàng (BYOK/Runtime)')
                    : 'Chưa gắn key';

              return (
                <div key={p.providerId} className="ai-provider-card" data-testid={`ai-provider-card-${p.providerId}`}>
                  <div className="row" style={{ justifyContent: 'space-between', alignItems: 'flex-start', gap: 8 }}>
                    <div style={{ minWidth: 0, flex: 1 }}>
                      <div className="row" style={{ gap: 6, alignItems: 'center' }}>
                        <input
                          type="checkbox"
                          id={`ai-enable-${p.providerId}`}
                          checked={p.enabled}
                          onChange={(e) => updateDraft(p.providerId, { enabled: e.target.checked })}
                          style={{ width: 16, height: 16, accentColor: 'var(--brand)', cursor: 'pointer' }}
                        />
                        <label htmlFor={`ai-enable-${p.providerId}`} style={{ margin: 0, fontWeight: 800, fontSize: 13.5, cursor: 'pointer' }}>
                          {p.displayName}
                        </label>
                      </div>
                      <div className="row" style={{ gap: 6, marginTop: 5 }}>
                        <span className={`badge ${statusTone}`}>{statusText}</span>
                        <span className="pill mono" style={{ fontSize: 10.5 }}>{p.envKeyName}</span>
                      </div>
                    </div>

                    <div style={{ width: 68 }}>
                      <label htmlFor={`ai-prio-${p.providerId}`} style={{ fontSize: 10.5, marginBottom: 2 }}>Ưu tiên</label>
                      <input
                        id={`ai-prio-${p.providerId}`}
                        type="number"
                        min={1}
                        max={20}
                        value={p.priority}
                        onChange={(e) => updateDraft(p.providerId, { priority: Number(e.target.value || 1) })}
                        style={{ height: 30, padding: '2px 6px', fontSize: 12.5, textAlign: 'center' }}
                      />
                    </div>
                  </div>

                  <div style={{ fontSize: 11.8, fontWeight: 600, color: '#047857' }}>
                    Quota miễn phí: {p.freeQuotaNote}
                  </div>

                  <div className="ai-provider-fields">
                    <div>
                      <label htmlFor={`ai-model-${p.providerId}`}>Model</label>
                      <select
                        id={`ai-model-${p.providerId}`}
                        value={p.customModelMode ? '__custom__' : p.model}
                        onChange={(e) => {
                          if (e.target.value === '__custom__') {
                            updateDraft(p.providerId, { customModelMode: true });
                          } else {
                            updateDraft(p.providerId, { customModelMode: false, model: e.target.value });
                          }
                        }}
                      >
                        {(p.suggestedModels || []).map((m) => (
                          <option key={m} value={m}>{m}</option>
                        ))}
                        <option value="__custom__">Nhập tên model khác...</option>
                      </select>
                      {p.customModelMode && (
                        <input
                          type="text"
                          style={{ marginTop: 5 }}
                          value={p.model}
                          onChange={(e) => updateDraft(p.providerId, { model: e.target.value })}
                          placeholder="Nhập model ID..."
                        />
                      )}
                    </div>

                    {p.providerId !== 'cloudflare' ? (
                      <div>
                        <label htmlFor={`ai-key-${p.providerId}`}>
                          BYOK Free API Key {p.maskedKey ? `(Đang có: ${p.maskedKey})` : '(Tùy chọn)'}
                        </label>
                        <div className="row" style={{ gap: 6, flexWrap: 'nowrap' }}>
                          <input
                            id={`ai-key-${p.providerId}`}
                            type="password"
                            autoComplete="new-password"
                            value={p.apiKeyInput}
                            onChange={(e) => updateDraft(p.providerId, { apiKeyInput: e.target.value, clearKey: false })}
                            placeholder={p.maskedKey ? `Giữ nguyên (${p.maskedKey}) hoặc dán key mới` : `Dán ${p.envKeyName} miễn phí...`}
                          />
                          {(p.keyFromRuntime || p.maskedKey) && !p.keyFromEnv && (
                            <button
                              type="button"
                              className="btn danger-ghost xs"
                              title="Xóa key runtime đã lưu"
                              onClick={() => updateDraft(p.providerId, { apiKeyInput: '', clearKey: true, maskedKey: '' })}
                            >
                              <Icon name="trash" size={12} />
                            </button>
                          )}
                        </div>
                      </div>
                    ) : (
                      <div>
                        <label>Edge AI Gateway Endpoint</label>
                        <div className="code-box" style={{ fontSize: 11 }}>{p.endpointUrl}</div>
                      </div>
                    )}
                  </div>

                  <div className="row" style={{ justifyContent: 'space-between', marginTop: 'auto', paddingTop: 6, borderTop: '1px solid #f1f5f9', gap: 6 }}>
                    <div className="muted tnum" style={{ fontSize: 11 }}>
                      Gọi: <strong>{p.totalCalls}</strong> (OK {p.successCalls}) · {p.lastLatencyMs > 0 ? `${p.lastLatencyMs}ms` : '—'}
                      {p.lastSuccessUtc ? ` · ${fmtDate(p.lastSuccessUtc)}` : ''}
                    </div>
                    <div className="row" style={{ gap: 6 }}>
                      {signupHref && (
                        <a href={signupHref} target="_blank" rel="noopener noreferrer" className="btn gray xs">
                          <span>Lấy Key Free</span>
                          <Icon name="externalLink" size={11} />
                        </a>
                      )}
                      <button
                        type="button"
                        className="btn ghost xs"
                        disabled={Boolean(testingId)}
                        onClick={() => handleTestProvider(p.providerId)}
                        data-testid={`ai-test-btn-${p.providerId}`}
                      >
                        <Icon name="play" size={11} />
                        <span>{testingId === p.providerId ? 'Đang ping...' : 'Test'}</span>
                      </button>
                    </div>
                  </div>
                  {p.lastError && (
                    <div style={{ fontSize: 11, color: '#b91c1c', wordBreak: 'break-word' }}>
                      Lỗi gần nhất: {p.lastError}
                    </div>
                  )}
                </div>
              );
            })}
          </div>
        </form>
      )}
    </section>
  );
}
