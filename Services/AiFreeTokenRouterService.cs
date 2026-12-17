using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using VinaCore.Core.Copilot;

namespace PersonalOpsHub.Services;

/// <summary>
/// Quản lý cấu hình &amp; telemetry bộ định tuyến Token AI Miễn phí đa nhà cung cấp (Cloudflare Workers AI, Groq, Gemini, OpenRouter, Cerebras, HuggingFace).
/// </summary>
public sealed class AiFreeTokenRouterService
{
    private static readonly Dictionary<string, (string SignupUrl, string[] SuggestedModels)> ProviderExtras =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["cloudflare"] = ("https://dash.cloudflare.com/", new[] { "gemini-2.0-flash", "@cf/meta/llama-3.3-70b-instruct-fp8-fast", "@cf/qwen/qwen2.5-72b-instruct" }),
            ["groq"] = ("https://console.groq.com/keys", new[] { "llama-3.3-70b-versatile", "llama-3.1-8b-instant", "qwen-qwq-32b", "gemma2-9b-it" }),
            ["gemini"] = ("https://aistudio.google.com/apikey", new[] { "gemini-2.0-flash", "gemini-1.5-flash", "gemini-2.5-flash" }),
            ["openrouter"] = ("https://openrouter.ai/keys", new[] { "meta-llama/llama-3.3-70b-instruct:free", "qwen/qwen-2.5-72b-instruct:free", "google/gemma-3-27b-it:free", "deepseek/deepseek-r1:free" }),
            ["cerebras"] = ("https://cloud.cerebras.ai/", new[] { "llama-3.3-70b", "llama3.1-8b", "qwen-3-32b" }),
            ["huggingface"] = ("https://huggingface.co/settings/tokens", new[] { "Qwen/Qwen2.5-72B-Instruct", "meta-llama/Llama-3.3-70B-Instruct", "mistralai/Mistral-7B-Instruct-v0.3" })
        };

    private static readonly Regex MaskedPattern = new(@"^.{2,6}\.\.\..{2,6}$|^\*{4,}$", RegexOptions.Compiled);

    private readonly IDataProtector _protector;
    private readonly ILogger<AiFreeTokenRouterService> _logger;
    private volatile bool _hydrated;
    private readonly SemaphoreSlim _hydrateLock = new(1, 1);

    public AiFreeTokenRouterService(
        IDataProtectionProvider dataProtectionProvider,
        ILogger<AiFreeTokenRouterService> logger)
    {
        _protector = dataProtectionProvider.CreateProtector("PersonalOpsHub.AiFreeTokenRouter.v1");
        _logger = logger;
    }

    public async Task EnsureHydratedAsync(AppDbContext db, CancellationToken ct = default)
    {
        if (_hydrated) return;
        await _hydrateLock.WaitAsync(ct);
        try
        {
            if (_hydrated) return;
            await HydrateFromDatabaseCoreAsync(db, ct);
            _hydrated = true;
        }
        finally
        {
            _hydrateLock.Release();
        }
    }

    private async Task HydrateFromDatabaseCoreAsync(AppDbContext db, CancellationToken ct)
    {
        try
        {
            var rows = await db.FreeAiProviderConfigs.AsNoTracking().OrderBy(x => x.Priority).ToListAsync(ct);
            if (rows.Count == 0) return;

            var mode = rows.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.RouterMode))?.RouterMode;
            var entries = new Dictionary<string, FreeProviderRuntimeEntry>(StringComparer.OrdinalIgnoreCase);

            foreach (var row in rows)
            {
                if (string.IsNullOrWhiteSpace(row.ProviderId) || row.ProviderId.StartsWith("__", StringComparison.Ordinal))
                {
                    continue;
                }

                string? decryptedKey = null;
                if (!string.IsNullOrWhiteSpace(row.ProtectedApiKey))
                {
                    try
                    {
                        decryptedKey = _protector.Unprotect(row.ProtectedApiKey);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Không giải mã được key runtime cho {ProviderId} (có thể do key ring mới).", row.ProviderId);
                    }
                }

                entries[row.ProviderId] = new FreeProviderRuntimeEntry
                {
                    Enabled = row.Enabled,
                    Priority = row.Priority,
                    Model = string.IsNullOrWhiteSpace(row.SelectedModel) ? null : row.SelectedModel,
                    CustomUrl = string.IsNullOrWhiteSpace(row.CustomEndpointUrl) ? null : row.CustomEndpointUrl,
                    ApiKey = decryptedKey
                };
            }

            VinaGeminiOpenAiClient.ConfigureRuntime(mode, entries);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không nạp được cấu hình FreeAiProviderConfigs khi khởi động.");
        }
    }

    public async Task<object> GetStatusAsync(AppDbContext db, VinaGeminiOpenAiClient llmClient, CancellationToken ct = default)
    {
        await EnsureHydratedAsync(db, ct);
        var snap = llmClient.GetProviderCascadeSnapshot();
        var dbRows = await db.FreeAiProviderConfigs.AsNoTracking().ToListAsync(ct);
        var dbById = dbRows.ToDictionary(x => x.ProviderId, StringComparer.OrdinalIgnoreCase);

        var providers = snap.Providers.Select(p =>
        {
            ProviderExtras.TryGetValue(p.ProviderId, out var extra);
            dbById.TryGetValue(p.ProviderId, out var dbRow);
            var masked = p.MaskedKey ?? (string.IsNullOrWhiteSpace(dbRow?.MaskedKeyPreview) ? null : dbRow.MaskedKeyPreview);

            return new
            {
                providerId = p.ProviderId,
                displayName = p.DisplayName,
                kind = p.Kind,
                endpointUrl = p.EndpointUrl,
                envKeyName = p.EnvKeyName,
                freeQuotaNote = p.FreeQuotaNote,
                signupUrl = extra.SignupUrl ?? "https://openrouter.ai/",
                suggestedModels = extra.SuggestedModels ?? new[] { p.ActiveModel },
                enabled = p.Enabled,
                configured = p.Configured,
                keyFromEnv = p.KeyFromEnv,
                keyFromRuntime = p.KeyFromRuntime,
                hasKey = p.Configured || !string.IsNullOrWhiteSpace(masked),
                maskedKey = masked,
                priority = p.Priority,
                activeModel = p.ActiveModel,
                totalCalls = p.TotalCalls,
                successCalls = p.SuccessCalls,
                failureCalls = p.FailureCalls,
                totalPromptTokens = p.TotalPromptTokens,
                totalCompletionTokens = p.TotalCompletionTokens,
                totalTokens = p.TotalTokens,
                cooldownUntilUtc = p.CooldownUntilUtc,
                isInCooldown = p.IsInCooldown,
                lastStatusCode = p.LastStatusCode,
                lastError = p.LastError,
                lastSuccessUtc = p.LastSuccessUtc,
                lastLatencyMs = p.LastLatencyMs
            };
        }).ToList();

        return new
        {
            mode = snap.Mode,
            activeProvider = snap.ActiveProvider,
            generatedAtUtc = snap.GeneratedAtUtc,
            totalCalls = providers.Sum(x => x.totalCalls),
            totalSuccessCalls = providers.Sum(x => x.successCalls),
            totalTokensUsed = providers.Sum(x => x.totalTokens),
            configuredCount = providers.Count(x => x.configured && x.enabled),
            providers
        };
    }

    public async Task<object> SaveConfigAsync(
        AppDbContext db,
        VinaGeminiOpenAiClient llmClient,
        SaveAiFreeRouterConfigRequest req,
        CancellationToken ct = default)
    {
        await EnsureHydratedAsync(db, ct);

        var mode = string.IsNullOrWhiteSpace(req.Mode) ? "auto" : req.Mode.Trim().ToLowerInvariant();
        var allowedModes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "auto", "free-cascade", "cloudflare", "groq", "gemini", "openrouter", "cerebras", "huggingface", "openai"
        };
        if (!allowedModes.Contains(mode))
        {
            mode = "auto";
        }

        var existing = await db.FreeAiProviderConfigs.ToListAsync(ct);
        var byId = existing.ToDictionary(x => x.ProviderId, StringComparer.OrdinalIgnoreCase);
        var runtimeEntries = new Dictionary<string, FreeProviderRuntimeEntry>(StringComparer.OrdinalIgnoreCase);
        var now = DateTime.UtcNow;

        foreach (var item in req.Providers ?? Enumerable.Empty<SaveAiFreeProviderItemRequest>())
        {
            var pid = item.ProviderId.Trim().ToLowerInvariant();
            if (!VinaGeminiOpenAiClient.FreeCascadeCatalog.Any(c => c.ProviderId.Equals(pid, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (!byId.TryGetValue(pid, out var entity))
            {
                entity = new FreeAiProviderConfig { ProviderId = pid };
                db.FreeAiProviderConfigs.Add(entity);
                byId[pid] = entity;
            }

            entity.Enabled = item.Enabled;
            entity.Priority = Math.Clamp(item.Priority, 1, 20);
            entity.SelectedModel = (item.Model ?? string.Empty).Trim();
            entity.CustomEndpointUrl = (item.CustomUrl ?? string.Empty).Trim();
            entity.RouterMode = mode;
            entity.UpdatedAtUtc = now;

            string? runtimeKey = null;
            if (item.ClearKey)
            {
                entity.ProtectedApiKey = string.Empty;
                entity.MaskedKeyPreview = string.Empty;
                VinaGeminiOpenAiClient.ClearRuntimeProviderKey(pid);
            }
            else if (!string.IsNullOrWhiteSpace(item.ApiKey) && !MaskedPattern.IsMatch(item.ApiKey.Trim()))
            {
                var raw = item.ApiKey.Trim();
                entity.ProtectedApiKey = _protector.Protect(raw);
                entity.MaskedKeyPreview = MaskKey(raw);
                runtimeKey = raw;
            }
            else if (!string.IsNullOrWhiteSpace(entity.ProtectedApiKey))
            {
                try
                {
                    runtimeKey = _protector.Unprotect(entity.ProtectedApiKey);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Không giải mã được API key đã lưu cho provider {ProviderId}; cần nhập lại key nếu chưa cấu hình biến môi trường.", pid);
                }
            }

            runtimeEntries[pid] = new FreeProviderRuntimeEntry
            {
                Enabled = entity.Enabled,
                Priority = entity.Priority,
                Model = string.IsNullOrWhiteSpace(entity.SelectedModel) ? null : entity.SelectedModel,
                CustomUrl = string.IsNullOrWhiteSpace(entity.CustomEndpointUrl) ? null : entity.CustomEndpointUrl,
                ApiKey = runtimeKey
            };
        }

        foreach (var row in byId.Values)
        {
            row.RouterMode = mode;
            row.UpdatedAtUtc = now;
        }

        await db.SaveChangesAsync(ct);
        VinaGeminiOpenAiClient.ConfigureRuntime(mode, runtimeEntries);
        _hydrated = true;

        return await GetStatusAsync(db, llmClient, ct);
    }

    public async Task<object> TestAsync(
        AppDbContext db,
        VinaGeminiOpenAiClient llmClient,
        TestAiFreeRouterRequest? req,
        CancellationToken ct = default)
    {
        await EnsureHydratedAsync(db, ct);
        var ping = await llmClient.TestProviderAsync(req?.ProviderId, req?.Prompt, ct);
        var status = await GetStatusAsync(db, llmClient, ct);
        return new
        {
            test = ping,
            status
        };
    }

    private static string MaskKey(string raw)
    {
        var t = raw.Trim();
        if (t.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            return t.Length > 32 ? $"{t[..20]}...{t[^8..]}" : t;
        }
        if (t.Length <= 8) return "****";
        return $"{t[..4]}...{t[^4..]}";
    }
}
