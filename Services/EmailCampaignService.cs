using System.Net;
using System.Net.Http.Headers;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ thực thi chiến dịch Email: hỗ trợ Brevo API, Resend API, SMTP thật và chế độ Dry-Run cá nhân hóa đầy đủ.
/// </summary>
public class EmailCampaignService : IEmailCampaignService
{
    private readonly AppDbContext _db;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IUrlSafetyValidator _urlSafetyValidator;
    private readonly ILogger<EmailCampaignService> _logger;

    public EmailCampaignService(
        AppDbContext db,
        IHttpClientFactory httpClientFactory,
        ILogger<EmailCampaignService> logger,
        IUrlSafetyValidator? urlSafetyValidator = null)
    {
        _db = db;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
        _urlSafetyValidator = urlSafetyValidator ?? new UrlSafetyValidator(NullLogger<UrlSafetyValidator>.Instance);
    }

    public async Task<(int Processed, string Summary, string Status)> ExecuteCampaignAsync(RunEmailCampaignRequest request, CancellationToken ct = default)
    {
        var template = await _db.EmailTemplates.FirstOrDefaultAsync(t => t.Code == request.TemplateCode, ct)
                       ?? await _db.EmailTemplates.FirstOrDefaultAsync(ct);

        if (template == null)
        {
            return (0, "Không tìm thấy mẫu Email nào trong hệ thống.", "Failed");
        }

        var query = _db.CustomerContacts.Where(c => c.IsSubscribed);
        if (!string.IsNullOrWhiteSpace(request.SegmentFilter) &&
            !string.Equals(request.SegmentFilter, "Tất cả", StringComparison.OrdinalIgnoreCase))
        {
            var segPattern = $"%{request.SegmentFilter.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(c => EF.Functions.ILike(c.Segment, segPattern))
                : query.Where(c => EF.Functions.Like(c.Segment, segPattern));
        }

        var recipients = (await query.AsNoTracking().ToListAsync(ct))
            .OrderByDescending(c => c.TotalSpent)
            .Take(25)
            .ToList();
        if (recipients.Count == 0)
        {
            return (0, "Không có khách hàng phù hợp điều kiện lọc đang đăng ký nhận tin.", "Warning");
        }

        var provider = string.IsNullOrWhiteSpace(request.Provider) ? "DryRun" : request.Provider.Trim();
        var (resolvedBrevoKey, envBrevoFrom, envBrevoSenderName) = ResolveBrevoEnvConfig(request.ApiKey, request.FromEmail);
        var edgeRelayUrl = Environment.GetEnvironmentVariable("EDGE_EMAIL_RELAY_URL")?.Trim();
        var hasBrevoKey = provider.Equals("Brevo", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(resolvedBrevoKey);
        var hasEdgeRelay = (provider.Equals("Brevo", StringComparison.OrdinalIgnoreCase) || provider.Equals("CloudflareEdge", StringComparison.OrdinalIgnoreCase))
            && !hasBrevoKey && !string.IsNullOrWhiteSpace(edgeRelayUrl);
        var hasResendKey = provider.Equals("Resend", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(request.ApiKey);
        var hasSmtp = provider.Equals("SMTP", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(request.SmtpHost);

        var brevoFrom = envBrevoFrom;
        var resendFrom = NormalizeFromEmail(request.FromEmail, "PersonalOps <onboarding@resend.dev>");

        var sentCount = 0;
        var failedCount = 0;

        foreach (var contact in recipients)
        {
            var renderedSubject = StripHeaderControlChars(
                RenderText(template.Subject, contact.FullName, request.OfferCode, request.ProductName, encodeHtml: false));
            var renderedHtml = RenderText(template.HtmlBody, contact.FullName, request.OfferCode, request.ProductName, encodeHtml: true);

            var log = new EmailDeliveryLog
            {
                CampaignName = string.IsNullOrWhiteSpace(request.CampaignName) ? template.Name : request.CampaignName.Trim(),
                TemplateCode = template.Code,
                RecipientEmail = contact.Email,
                RecipientName = contact.FullName,
                Provider = hasEdgeRelay ? "CloudflareEdge-Brevo" : ((hasBrevoKey || hasResendKey || hasSmtp) ? provider : "DryRun"),
                RenderedSubject = renderedSubject,
                RenderedPreviewHtml = renderedHtml,
                SentAt = DateTime.UtcNow
            };

            if (hasBrevoKey)
            {
                var (ok, err) = await SendViaBrevoAsync(resolvedBrevoKey!, brevoFrom, envBrevoSenderName, contact, renderedSubject, renderedHtml, ct);
                log.Status = ok ? "Sent" : "Failed";
                log.ErrorMessage = err ?? string.Empty;
                if (ok) sentCount++; else failedCount++;
            }
            else if (hasEdgeRelay)
            {
                var (ok, err) = await SendViaCloudflareEdgeAsync(edgeRelayUrl!, brevoFrom, envBrevoSenderName, contact, renderedSubject, renderedHtml, ct);
                log.Status = ok ? "Sent" : "Failed";
                log.ErrorMessage = err ?? string.Empty;
                if (ok) sentCount++; else failedCount++;
            }
            else if (hasResendKey)
            {
                var (ok, err) = await SendViaResendAsync(request.ApiKey!, resendFrom, contact, renderedSubject, renderedHtml, ct);
                log.Status = ok ? "Sent" : "Failed";
                log.ErrorMessage = err ?? string.Empty;
                if (ok) sentCount++; else failedCount++;
            }
            else if (hasSmtp)
            {
                var (ok, err) = await SendViaSmtpAsync(request, contact, renderedSubject, renderedHtml, ct);
                log.Status = ok ? "Sent" : "Failed";
                log.ErrorMessage = err ?? string.Empty;
                if (ok) sentCount++; else failedCount++;
            }
            else
            {
                log.Status = "DryRun";
                sentCount++;
            }

            // Lưu ngay từng người: máy chủ dừng giữa chừng thì nhật ký vẫn đủ những ai đã nhận.
            _db.EmailDeliveryLogs.Add(log);
            await _db.SaveChangesAsync(CancellationToken.None);
            if (request.OnProgress != null)
                await request.OnProgress($"Đã xử lý {sentCount + failedCount}/{recipients.Count} email, {sentCount} thành công, {failedCount} lỗi.");
        }

        var modeLabel = (hasBrevoKey || hasResendKey || hasSmtp) ? provider : "Dry-Run Preview";
        var status = failedCount == 0 ? "Success" : (sentCount > 0 ? "Warning" : "Failed");
        var summary = $"Đã xử lý {recipients.Count} email ({modeLabel}) cho mẫu '{template.Name}': {sentCount} thành công, {failedCount} lỗi.";
        return (recipients.Count, summary, status);
    }

    public EmailProviderStatusDto GetProviderStatus()
    {
        var (apiKey, senderEmail, senderName) = ResolveBrevoEnvConfig(null, null);
        return new EmailProviderStatusDto(
            BrevoConfigured: !string.IsNullOrWhiteSpace(apiKey),
            SenderEmail: senderEmail,
            SenderName: senderName,
            Transport: "Brevo HTTPS API v3 (port 443)");
    }

    public static (string? ApiKey, string SenderEmail, string SenderName) ResolveBrevoEnvConfig(string? requestApiKey, string? requestFromEmail)
    {
        string? apiKey = !string.IsNullOrWhiteSpace(requestApiKey) ? requestApiKey.Trim() : null;
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            var envKey = Environment.GetEnvironmentVariable("BREVO_API_KEY")?.Trim();
            if (!string.IsNullOrWhiteSpace(envKey))
            {
                apiKey = envKey;
            }
            else
            {
                var smtpPass = Environment.GetEnvironmentVariable("SMTP_PASS")?.Trim();
                if (!string.IsNullOrWhiteSpace(smtpPass) && smtpPass.StartsWith("xkeysib-", StringComparison.OrdinalIgnoreCase))
                {
                    apiKey = smtpPass;
                }
            }
        }

        var envSenderEmail = Environment.GetEnvironmentVariable("BREVO_SENDER_EMAIL")?.Trim();
        if (string.IsNullOrWhiteSpace(envSenderEmail))
        {
            envSenderEmail = Environment.GetEnvironmentVariable("SMTP_FROM")?.Trim();
        }
        var senderEmail = NormalizeFromEmail(
            !string.IsNullOrWhiteSpace(requestFromEmail) ? requestFromEmail : envSenderEmail,
            "ops@personalopshub.local");

        var envSenderName = Environment.GetEnvironmentVariable("BREVO_SENDER_NAME")?.Trim();
        var senderName = StripHeaderControlChars(string.IsNullOrWhiteSpace(envSenderName) ? "PersonalOps Hub" : envSenderName).Trim();

        return (apiKey, senderEmail, senderName);
    }

    public static string NormalizeFromEmail(string? rawFromEmail, string fallback)
    {
        var chosen = string.IsNullOrWhiteSpace(rawFromEmail) ? fallback : rawFromEmail;
        return StripHeaderControlChars(chosen).Trim();
    }

    private static string StripHeaderControlChars(string input)
        => input.Replace("\r", string.Empty).Replace("\n", string.Empty);

    private static string RenderText(string template, string customerName, string offerCode, string productName, bool encodeHtml)
    {
        var safeName = encodeHtml ? WebUtility.HtmlEncode(customerName) : customerName;
        var safeOffer = encodeHtml ? WebUtility.HtmlEncode(offerCode) : offerCode;
        var safeProduct = encodeHtml ? WebUtility.HtmlEncode(productName) : productName;

        return template
            .Replace("{{CustomerName}}", safeName, StringComparison.OrdinalIgnoreCase)
            .Replace("{{OfferCode}}", safeOffer, StringComparison.OrdinalIgnoreCase)
            .Replace("{{ProductName}}", safeProduct, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<(bool Ok, string? Error)> SendViaCloudflareEdgeAsync(string relayUrl, string fromEmail, string senderName, CustomerContact to, string subject, string html, CancellationToken ct)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("ExternalOps");
            using var msg = new HttpRequestMessage(HttpMethod.Post, relayUrl);
            msg.Headers.Add("X-VinaCore-App", "PersonalOpsHub");
            var relayToken = Environment.GetEnvironmentVariable("EDGE_EMAIL_RELAY_TOKEN")?.Trim();
            if (!string.IsNullOrWhiteSpace(relayToken))
            {
                msg.Headers.Add("X-VinaCore-Email-Token", relayToken);
            }
            var payload = new
            {
                fromEmail,
                fromName = senderName,
                to = new[] { new { email = to.Email, name = to.FullName } },
                subject,
                htmlContent = html
            };
            msg.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await client.SendAsync(msg, HttpCompletionOption.ResponseHeadersRead, ct);
            if (resp.IsSuccessStatusCode) return (true, null);
            var body = await HttpReadHelper.ReadBoundedStringAsync(resp, HttpReadHelper.DefaultMaxBodyBytes, ct);
            return (false, $"Cloudflare Edge Email HTTP {(int)resp.StatusCode}: {body[..Math.Min(body.Length, 200)]}");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lỗi gửi Cloudflare Edge Email tới {Email}", to.Email);
            return (false, ex.Message);
        }
    }

    private async Task<(bool Ok, string? Error)> SendViaBrevoAsync(string apiKey, string fromEmail, string senderName, CustomerContact to, string subject, string html, CancellationToken ct)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("ExternalOps");
            using var msg = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email");
            msg.Headers.Add("api-key", apiKey);
            var payload = new
            {
                sender = new { name = senderName, email = fromEmail },
                to = new[] { new { email = to.Email, name = to.FullName } },
                subject,
                htmlContent = html
            };
            msg.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await client.SendAsync(msg, HttpCompletionOption.ResponseHeadersRead, ct);
            if (resp.IsSuccessStatusCode) return (true, null);
            var body = await HttpReadHelper.ReadBoundedStringAsync(resp, HttpReadHelper.DefaultMaxBodyBytes, ct);
            return (false, $"Brevo HTTP {(int)resp.StatusCode}: {body[..Math.Min(body.Length, 200)]}");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lỗi gửi Brevo tới {Email}", to.Email);
            return (false, ex.Message);
        }
    }

    private async Task<(bool Ok, string? Error)> SendViaResendAsync(string apiKey, string fromEmail, CustomerContact to, string subject, string html, CancellationToken ct)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("ExternalOps");
            using var msg = new HttpRequestMessage(HttpMethod.Post, "https://api.resend.com/emails");
            msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            var payload = new
            {
                from = fromEmail,
                to = new[] { to.Email },
                subject,
                html
            };
            msg.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var resp = await client.SendAsync(msg, HttpCompletionOption.ResponseHeadersRead, ct);
            if (resp.IsSuccessStatusCode) return (true, null);
            var body = await HttpReadHelper.ReadBoundedStringAsync(resp, HttpReadHelper.DefaultMaxBodyBytes, ct);
            return (false, $"Resend HTTP {(int)resp.StatusCode}: {body[..Math.Min(body.Length, 200)]}");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lỗi gửi Resend tới {Email}", to.Email);
            return (false, ex.Message);
        }
    }

    private async Task<(bool Ok, string? Error)> SendViaSmtpAsync(RunEmailCampaignRequest req, CustomerContact to, string subject, string html, CancellationToken ct)
    {
        try
        {
            var (isSafe, reason) = await _urlSafetyValidator.ValidatePublicHostAsync(req.SmtpHost, ct);
            if (!isSafe)
            {
                return (false, $"Bị chặn bởi bộ lọc an toàn SSRF SMTP: {reason}");
            }

            using var smtp = new SmtpClient(req.SmtpHost!.Trim(), req.SmtpPort ?? 587)
            {
                EnableSsl = true,
                Timeout = 10000
            };
            if (!string.IsNullOrWhiteSpace(req.SmtpUser))
            {
                smtp.Credentials = new NetworkCredential(req.SmtpUser, req.SmtpPass ?? string.Empty);
            }

            var fallbackSender = NormalizeFromEmail(req.SmtpUser, "ops@personalopshub.local");
            var smtpFrom = NormalizeFromEmail(req.FromEmail, fallbackSender);

            using var mail = new MailMessage(smtpFrom, to.Email, subject, html)
            {
                IsBodyHtml = true
            };
            await smtp.SendMailAsync(mail, ct);
            return (true, null);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Lỗi gửi SMTP tới {Email}", to.Email);
            return (false, ex.Message);
        }
    }
}
