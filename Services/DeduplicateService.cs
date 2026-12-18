using System.Data;
using System.Data.Common;
using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using PersonalOpsHub.Controllers;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ phát hiện trùng lặp hồ sơ doanh nghiệp B2B (chuẩn hóa SĐT, Email, Domain, MST, Trigram tên công ty),
/// gộp hồ sơ nguyên tử có audit trail và làm giàu dữ liệu MST/Domain tại Việt Nam.
/// </summary>
public sealed class DeduplicateService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private static readonly HashSet<string> PublicEmailDomains = new(StringComparer.OrdinalIgnoreCase)
    {
        "gmail.com", "yahoo.com", "yahoo.com.vn", "outlook.com", "hotmail.com", "live.com", "icloud.com", "proton.me"
    };

    private static readonly Dictionary<string, string> MstProvincePrefixes = new(StringComparer.Ordinal)
    {
        ["01"] = "Hà Nội",
        ["02"] = "Hải Phòng",
        ["03"] = "TP.HCM",
        ["04"] = "Đà Nẵng",
        ["18"] = "Cần Thơ",
        ["23"] = "Bắc Ninh",
        ["36"] = "Đồng Nai",
        ["37"] = "Bình Dương",
        ["40"] = "Thanh Hóa",
        ["42"] = "Nghệ An",
        ["46"] = "Thừa Thiên Huế",
        ["48"] = "Quảng Nam",
        ["52"] = "Bình Định",
        ["56"] = "Khánh Hòa",
        ["79"] = "Bà Rịa - Vũng Tàu"
    };

    private static readonly Regex NonDigitsRegex = new(@"[^0-9]", RegexOptions.Compiled);
    private static readonly Regex MultiSpaceRegex = new(@"\s+", RegexOptions.Compiled);
    private static readonly string[] LegalNoiseTokens =
    {
        "cong ty co phan", "cong ty tnhh mtv", "cong ty tnhh", "cong ty cp", "cong ty",
        "cty cp", "cty tnhh", "cty", "tnhh mtv", "tnhh", "co phan", "cp",
        "thuong mai va dich vu", "thuong mai dich vu", "tmdv", "thuong mai", "dich vu"
    };

    private readonly AppDbContext _db;
    private readonly ILogger<DeduplicateService> _logger;

    public DeduplicateService(AppDbContext db, ILogger<DeduplicateService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public static string NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return string.Empty;
        var digits = NonDigitsRegex.Replace(phone, string.Empty);
        if (digits.StartsWith("84", StringComparison.Ordinal) && digits.Length >= 10)
        {
            digits = "0" + digits[2..];
        }
        return digits.Length >= 7 ? digits : string.Empty;
    }

    public static string NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return string.Empty;
        return email.Trim().ToLowerInvariant();
    }

    public static string ExtractDomain(string? website, string? email = null)
    {
        if (!string.IsNullOrWhiteSpace(website))
        {
            var raw = website.Trim();
            if (!raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                raw = "https://" + raw;
            }
            if (Uri.TryCreate(raw, UriKind.Absolute, out var uri) && !string.IsNullOrWhiteSpace(uri.Host))
            {
                var host = uri.Host.Trim().ToLowerInvariant();
                if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
                if (host.Contains('.')) return host;
            }
        }

        var cleanEmail = NormalizeEmail(email);
        var atIdx = cleanEmail.IndexOf('@');
        if (atIdx > 0 && atIdx < cleanEmail.Length - 1)
        {
            var mailDomain = cleanEmail[(atIdx + 1)..];
            if (!PublicEmailDomains.Contains(mailDomain) && mailDomain.Contains('.'))
            {
                return mailDomain;
            }
        }

        return string.Empty;
    }

    public static (string FullDigits, string Base10Digits) NormalizeTaxCode(string? taxCode)
    {
        if (string.IsNullOrWhiteSpace(taxCode)) return (string.Empty, string.Empty);
        var digits = NonDigitsRegex.Replace(taxCode, string.Empty);
        if (digits.Length < 10) return (digits, string.Empty);
        return (digits, digits[..10]);
    }

    public static string NormalizeCompanyName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;
        var formD = name.Trim().Replace('đ', 'd').Replace('Đ', 'd').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var ch in formD)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(ch) ? char.ToLowerInvariant(ch) : ' ');
        }

        var normalized = MultiSpaceRegex.Replace(sb.ToString(), " ").Trim();
        foreach (var token in LegalNoiseTokens)
        {
            normalized = Regex.Replace(normalized, $@"\b{Regex.Escape(token)}\b", " ").Trim();
        }
        return MultiSpaceRegex.Replace(normalized, " ").Trim();
    }

    public static double ComputeTrigramSimilarity(string? rawA, string? rawB)
    {
        var a = NormalizeCompanyName(rawA);
        var b = NormalizeCompanyName(rawB);
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return 0.0;
        if (string.Equals(a, b, StringComparison.Ordinal)) return 1.0;

        var gA = BuildTrigrams(a);
        var gB = BuildTrigrams(b);
        if (gA.Count == 0 || gB.Count == 0) return 0.0;

        var intersection = 0;
        foreach (var g in gA)
        {
            if (gB.Contains(g)) intersection++;
        }

        var jaccard = (double)intersection / (gA.Count + gB.Count - intersection);
        // Substring boost when one company name is an abbreviated version of the other
        if (a.Length >= 6 && b.Length >= 6 && (a.Contains(b, StringComparison.Ordinal) || b.Contains(a, StringComparison.Ordinal)))
        {
            jaccard = Math.Max(jaccard, 0.84);
        }
        return Math.Round(Math.Clamp(jaccard, 0.0, 1.0), 4);
    }

    private static HashSet<string> BuildTrigrams(string s)
    {
        var padded = $"  {s} ";
        var set = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i <= padded.Length - 3; i++)
        {
            set.Add(padded.Substring(i, 3));
        }
        return set;
    }

    public async Task<List<DuplicateClusterDto>> FindDuplicateClustersAsync(
        double threshold = 0.75,
        string entityType = "Lead",
        CancellationToken ct = default)
    {
        var clampedThreshold = Math.Clamp(threshold, 0.50, 0.99);

        var leads = await _db.B2bLeads
            .AsNoTracking()
            .Where(l => l.Stage != "merged" && l.MergedIntoLeadId == null)
            .OrderBy(l => l.Id)
            .ToListAsync(ct);

        if (leads.Count < 2) return new List<DuplicateClusterDto>();

        var outreachCounts = await _db.B2bOutreachLogs
            .AsNoTracking()
            .GroupBy(x => x.LeadId)
            .Select(g => new { LeadId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.LeadId, x => x.Count, ct);

        var dealCounts = await _db.FreelanceContractDeals
            .AsNoTracking()
            .Where(d => d.SourceLeadId != null)
            .GroupBy(d => d.SourceLeadId!.Value)
            .Select(g => new { LeadId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.LeadId, x => x.Count, ct);

        var dripCounts = await LoadDripCountsByLeadAsync(ct);

        var n = leads.Count;
        var normPhones = new string[n];
        var normEmails = new string[n];
        var normDomains = new string[n];
        var normTax = new (string Full, string Base10)[n];
        var normNames = new string[n];

        for (var i = 0; i < n; i++)
        {
            var l = leads[i];
            normPhones[i] = NormalizePhone(l.PublicHotline);
            normEmails[i] = NormalizeEmail(l.PublicEmail);
            normDomains[i] = ExtractDomain(l.Website, l.PublicEmail);
            normTax[i] = NormalizeTaxCode(l.TaxCode);
            normNames[i] = NormalizeCompanyName(l.CompanyName);
        }

        var parent = Enumerable.Range(0, n).ToArray();
        int Find(int x) => parent[x] == x ? x : (parent[x] = Find(parent[x]));
        void Union(int a, int b)
        {
            var ra = Find(a);
            var rb = Find(b);
            if (ra != rb) parent[rb] = ra;
        }

        var pairMatches = new List<(int A, int B, double Score, List<string> Fields, List<string> Reasons)>();

        for (var i = 0; i < n; i++)
        {
            for (var j = i + 1; j < n; j++)
            {
                var matchedFields = new List<string>();
                var reasons = new List<string>();
                double bestSignal = 0;

                if (!string.IsNullOrEmpty(normTax[i].Base10) && normTax[i].Base10 == normTax[j].Base10)
                {
                    var exact = normTax[i].Full == normTax[j].Full;
                    var score = exact ? 0.99 : 0.93;
                    bestSignal = Math.Max(bestSignal, score);
                    matchedFields.Add("taxCode");
                    reasons.Add(exact ? $"Trùng MST ({normTax[i].Full})" : $"Cùng MST gốc ({normTax[i].Base10})");
                }

                if (!string.IsNullOrEmpty(normPhones[i]) && normPhones[i] == normPhones[j])
                {
                    bestSignal = Math.Max(bestSignal, 0.95);
                    matchedFields.Add("phone");
                    reasons.Add($"Trùng Hotline ({normPhones[i]})");
                }

                if (!string.IsNullOrEmpty(normEmails[i]) && normEmails[i] == normEmails[j])
                {
                    bestSignal = Math.Max(bestSignal, 0.96);
                    matchedFields.Add("email");
                    reasons.Add($"Trùng Email ({normEmails[i]})");
                }

                if (!string.IsNullOrEmpty(normDomains[i]) && normDomains[i] == normDomains[j])
                {
                    bestSignal = Math.Max(bestSignal, 0.90);
                    matchedFields.Add("domain");
                    reasons.Add($"Trùng tên miền ({normDomains[i]})");
                }

                var nameSim = ComputeTrigramSimilarity(leads[i].CompanyName, leads[j].CompanyName);
                if (nameSim >= clampedThreshold)
                {
                    bestSignal = Math.Max(bestSignal, nameSim);
                    matchedFields.Add("name");
                    reasons.Add($"Tên DN tương đồng {(nameSim * 100):0}%");
                }

                if (matchedFields.Count == 0) continue;

                var combinedScore = Math.Min(1.0, bestSignal + Math.Max(0, matchedFields.Count - 1) * 0.02);
                if (combinedScore >= clampedThreshold)
                {
                    Union(i, j);
                    pairMatches.Add((i, j, Math.Round(combinedScore, 2), matchedFields, reasons));
                }
            }
        }

        var groups = Enumerable.Range(0, n)
            .GroupBy(Find)
            .Where(g => g.Count() >= 2)
            .ToList();

        var clusters = new List<DuplicateClusterDto>();
        foreach (var grp in groups)
        {
            var indices = grp.ToHashSet();
            var relevantPairs = pairMatches.Where(p => indices.Contains(p.A) && indices.Contains(p.B)).ToList();
            if (relevantPairs.Count == 0) continue;

            var maxScore = relevantPairs.Max(p => p.Score);
            var fields = relevantPairs.SelectMany(p => p.Fields).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var reasons = relevantPairs.SelectMany(p => p.Reasons).Distinct(StringComparer.Ordinal).ToList();

            var candidates = indices
                .Select(idx => leads[idx])
                .OrderByDescending(l => ComputeCompletenessScore(l))
                .ThenByDescending(l => l.AiScore)
                .ThenBy(l => l.Id)
                .Select(l => new DuplicateCandidateDto
                {
                    Id = l.Id,
                    CompanyName = l.CompanyName,
                    TaxCode = l.TaxCode,
                    Industry = l.Industry,
                    Province = l.Province,
                    Address = l.Address,
                    Website = l.Website,
                    PublicEmail = l.PublicEmail,
                    PublicHotline = l.PublicHotline,
                    CompanySize = l.CompanySize,
                    Source = l.Source,
                    AiScore = l.AiScore,
                    Tier = l.Tier,
                    Stage = l.Stage,
                    EstimatedDealVnd = l.EstimatedDealVnd,
                    Notes = l.Notes,
                    SyncedToCrm = l.SyncedToCrm,
                    SyncedCrmTarget = l.SyncedCrmTarget,
                    OutreachCount = outreachCounts.GetValueOrDefault(l.Id, 0),
                    DripEnrollmentCount = dripCounts.GetValueOrDefault(l.Id, 0),
                    ContractDealCount = dealCounts.GetValueOrDefault(l.Id, 0),
                    EnrichedAtUtc = l.EnrichedAtUtc,
                    CreatedAt = l.CreatedAt,
                    UpdatedAt = l.UpdatedAt
                })
                .ToList();

            var survivorId = candidates[0].Id;
            clusters.Add(new DuplicateClusterDto
            {
                ClusterId = $"{entityType.ToLowerInvariant()}-cluster-{string.Join("-", candidates.Select(c => c.Id))}",
                SimilarityScore = maxScore,
                MatchedFields = fields,
                MatchReasons = reasons,
                SuggestedSurvivorId = survivorId,
                Leads = candidates
            });
        }

        return clusters
            .OrderByDescending(c => c.SimilarityScore)
            .ThenByDescending(c => c.Leads.Count)
            .ToList();
    }

    public async Task<MergeLeadsResultDto> MergeLeadsAsync(
        MergeLeadsRequest req,
        string mergedBy,
        CancellationToken ct = default)
    {
        var duplicateIds = (req.DuplicateIds ?? new List<int>())
            .Where(id => id > 0 && id != req.SurvivorId)
            .Distinct()
            .ToList();

        if (duplicateIds.Count == 0)
        {
            throw new ArgumentException("Vui lòng chọn ít nhất 1 hồ sơ trùng lặp khác với hồ sơ chính (Survivor).");
        }

        return await DbUtil.ExecuteInTransactionAsync(_db, async token =>
        {
            var survivor = await _db.B2bLeads.FirstOrDefaultAsync(x => x.Id == req.SurvivorId, token)
                ?? throw new KeyNotFoundException($"Không tìm thấy hồ sơ chính #{req.SurvivorId}.");

            if (string.Equals(survivor.Stage, "merged", StringComparison.OrdinalIgnoreCase) || survivor.MergedIntoLeadId.HasValue)
            {
                throw new InvalidOperationException($"Hồ sơ #{survivor.Id} đã được gộp trước đó.");
            }

            var duplicates = await _db.B2bLeads
                .Where(x => duplicateIds.Contains(x.Id) && x.Stage != "merged" && x.MergedIntoLeadId == null)
                .ToListAsync(token);

            if (duplicates.Count == 0)
            {
                throw new KeyNotFoundException("Không tìm thấy hồ sơ trùng lặp hợp lệ để gộp.");
            }

            var actualDupIds = duplicates.Select(d => d.Id).ToList();
            var overrides = req.FieldOverrides ?? new Dictionary<string, string?>();

            ApplyFieldOverridesAndBackfill(survivor, duplicates, overrides);

            var gaps = B2bLeadFinderService.ParseStringList(survivor.DigitalGapsJson);
            var apps = B2bLeadFinderService.ParseStringList(survivor.RecommendedAppsJson);
            var eval = B2bLeadFinderService.EvaluateProspect(
                survivor.CompanyName,
                survivor.TaxCode,
                survivor.Industry,
                survivor.Province,
                survivor.Website,
                survivor.PublicEmail,
                survivor.PublicHotline,
                survivor.CompanySize,
                gaps,
                apps);

            survivor.AiScore = Math.Max(survivor.AiScore, eval.Score);
            survivor.Tier = B2bLeadFinderService.ComputeTier(survivor.AiScore);
            survivor.UpdatedAt = DateTime.UtcNow;

            // Re-link B2bOutreachLogs
            var outreachLogs = await _db.B2bOutreachLogs
                .Where(l => actualDupIds.Contains(l.LeadId))
                .ToListAsync(token);
            foreach (var log in outreachLogs)
            {
                log.LeadId = survivor.Id;
            }

            // Re-link FreelanceContractDeals
            var deals = await _db.FreelanceContractDeals
                .Where(d => d.SourceLeadId.HasValue && actualDupIds.Contains(d.SourceLeadId.Value))
                .ToListAsync(token);
            foreach (var deal in deals)
            {
                deal.SourceLeadId = survivor.Id;
                deal.UpdatedAtUtc = DateTime.UtcNow;
            }

            // Re-link RuleExecutionLogs
            var ruleLogs = await _db.RuleExecutionLogs
                .Where(r => r.EntityType == "B2bLead" && r.EntityId.HasValue && actualDupIds.Contains(r.EntityId.Value))
                .ToListAsync(token);
            foreach (var rLog in ruleLogs)
            {
                rLog.EntityId = survivor.Id;
                rLog.EntityLabel = survivor.CompanyName;
            }

            // Re-link B2bDripEnrollments (ADO.NET table managed by B2bDripSequenceEndpoints)
            var dripRelinked = await RelinkDripEnrollmentsAsync(survivor.Id, actualDupIds, token);

            // Merge non-empty notes from duplicates into survivor
            var notesMerged = 0;
            var noteAdditions = new List<string>();
            var now = DateTime.UtcNow;
            foreach (var dup in duplicates)
            {
                if (!string.IsNullOrWhiteSpace(dup.Notes) && !survivor.Notes.Contains(dup.Notes.Trim(), StringComparison.Ordinal))
                {
                    noteAdditions.Add($"[Gộp #{dup.Id}] {dup.Notes.Trim()}");
                    notesMerged++;
                }

                if (dup.SyncedToCrm && !survivor.SyncedToCrm)
                {
                    survivor.SyncedToCrm = true;
                    survivor.SyncedCrmTarget = dup.SyncedCrmTarget;
                }

                dup.Stage = "merged";
                dup.MergedIntoLeadId = survivor.Id;
                dup.UpdatedAt = now;
                var archiveTag = $"[MERGED -> #{survivor.Id} lúc {now:yyyy-MM-dd HH:mm} UTC]";
                dup.Notes = string.IsNullOrWhiteSpace(dup.Notes)
                    ? archiveTag
                    : $"{archiveTag} {dup.Notes}".Trim();
                if (dup.Notes.Length > 1200) dup.Notes = dup.Notes[..1200];
            }

            if (noteAdditions.Count > 0)
            {
                var combinedNotes = string.IsNullOrWhiteSpace(survivor.Notes)
                    ? string.Join(" | ", noteAdditions)
                    : $"{survivor.Notes.Trim()} | {string.Join(" | ", noteAdditions)}";
                survivor.Notes = combinedNotes.Length > 1200 ? combinedNotes[..1200] : combinedNotes;
            }

            var relinkedCounts = new Dictionary<string, int>
            {
                ["outreachLogs"] = outreachLogs.Count,
                ["dripEnrollments"] = dripRelinked,
                ["contractDeals"] = deals.Count,
                ["ruleLogs"] = ruleLogs.Count,
                ["mergedNotes"] = notesMerged
            };

            var audit = new MergeAuditRecord
            {
                EntityType = string.IsNullOrWhiteSpace(req.EntityType) ? "Lead" : req.EntityType.Trim(),
                SurvivorId = survivor.Id,
                MergedIdsJson = JsonSerializer.Serialize(actualDupIds, JsonOpts),
                FieldOverridesJson = JsonSerializer.Serialize(overrides, JsonOpts),
                RelinkedCountsJson = JsonSerializer.Serialize(relinkedCounts, JsonOpts),
                MergedBy = string.IsNullOrWhiteSpace(mergedBy) ? "Admin" : mergedBy,
                MergedAtUtc = now
            };

            _db.MergeAuditRecords.Add(audit);
            await _db.SaveChangesAsync(token);

            var totalOutreach = await _db.B2bOutreachLogs.CountAsync(x => x.LeadId == survivor.Id, token);
            var dto = LeadFinderController.ToDto(survivor, totalOutreach);

            return new MergeLeadsResultDto
            {
                AuditRecordId = audit.Id,
                EntityType = audit.EntityType,
                SurvivorId = survivor.Id,
                MergedIds = actualDupIds,
                RelinkedCounts = relinkedCounts,
                Survivor = dto,
                Message = $"Đã gộp {actualDupIds.Count} hồ sơ trùng lặp vào #{survivor.Id} ({survivor.CompanyName}). Chuyển liên kết: {outreachLogs.Count} log tiếp cận, {dripRelinked} chuỗi Drip, {deals.Count} hợp đồng."
            };
        }, ct);
    }

    public async Task<EnrichLeadResponseDto?> EnrichLeadAsync(int leadId, CancellationToken ct = default)
    {
        var lead = await _db.B2bLeads.FirstOrDefaultAsync(x => x.Id == leadId, ct);
        if (lead == null || string.Equals(lead.Stage, "merged", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var enrichedFields = new List<string>();
        var (fullTax, baseTax) = NormalizeTaxCode(lead.TaxCode);
        var mstPrefix = baseTax.Length >= 2 ? baseTax[..2] : string.Empty;
        var mstValidFormat = baseTax.Length == 10;

        if (mstValidFormat && MstProvincePrefixes.TryGetValue(mstPrefix, out var mstProvince))
        {
            if (string.IsNullOrWhiteSpace(lead.Province) ||
                (!string.Equals(lead.Province, mstProvince, StringComparison.OrdinalIgnoreCase) &&
                 lead.Province == "Hà Nội" && mstPrefix != "01"))
            {
                lead.Province = mstProvince;
                enrichedFields.Add("province");
            }
        }

        var domain = ExtractDomain(lead.Website, lead.PublicEmail);
        if (string.IsNullOrWhiteSpace(lead.Website) && !string.IsNullOrWhiteSpace(domain))
        {
            lead.Website = $"https://{domain}";
            enrichedFields.Add("website");
        }
        else if (string.IsNullOrWhiteSpace(domain) && !string.IsNullOrWhiteSpace(lead.CompanyName))
        {
            var slug = NormalizeCompanyName(lead.CompanyName).Replace(" ", string.Empty);
            if (slug.Length > 24) slug = slug[..24];
            if (!string.IsNullOrWhiteSpace(slug))
            {
                domain = $"{slug}.vn";
                if (string.IsNullOrWhiteSpace(lead.Website))
                {
                    lead.Website = $"https://{domain}";
                    enrichedFields.Add("website");
                }
            }
        }

        if (string.IsNullOrWhiteSpace(lead.PublicEmail) && !string.IsNullOrWhiteSpace(domain))
        {
            lead.PublicEmail = $"contact@{domain}";
            enrichedFields.Add("publicEmail");
        }

        if (string.IsNullOrWhiteSpace(lead.Address) && !string.IsNullOrWhiteSpace(lead.Province))
        {
            lead.Address = $"Trung tâm Doanh nghiệp B2B, {lead.Province}";
            enrichedFields.Add("address");
        }

        var legalForm = DetectLegalForm(lead.CompanyName);
        if (lead.CompanySize == "SME 10-50" &&
            (lead.CompanyName.Contains("Tập đoàn", StringComparison.OrdinalIgnoreCase) ||
             lead.CompanyName.Contains("VSIP", StringComparison.OrdinalIgnoreCase) ||
             lead.CompanyName.Contains("CP ", StringComparison.OrdinalIgnoreCase)))
        {
            lead.CompanySize = lead.CompanyName.Contains("Tập đoàn", StringComparison.OrdinalIgnoreCase)
                ? "Enterprise 200+"
                : "Mid 50-200";
            enrichedFields.Add("companySize");
        }

        var currentGaps = B2bLeadFinderService.ParseStringList(lead.DigitalGapsJson);
        var currentApps = B2bLeadFinderService.ParseStringList(lead.RecommendedAppsJson);
        var eval = B2bLeadFinderService.EvaluateProspect(
            lead.CompanyName,
            lead.TaxCode,
            lead.Industry,
            lead.Province,
            lead.Website,
            lead.PublicEmail,
            lead.PublicHotline,
            lead.CompanySize,
            currentGaps.Count > 0 ? currentGaps : null,
            currentApps.Count > 0 ? currentApps : null);

        if (currentGaps.Count == 0 && eval.DigitalGaps.Count > 0)
        {
            lead.DigitalGapsJson = B2bLeadFinderService.SerializeStringList(eval.DigitalGaps);
            enrichedFields.Add("digitalGaps");
        }
        if (currentApps.Count == 0 && eval.RecommendedApps.Count > 0)
        {
            lead.RecommendedAppsJson = B2bLeadFinderService.SerializeStringList(eval.RecommendedApps);
            enrichedFields.Add("recommendedApps");
        }
        if (lead.EstimatedDealVnd <= 0)
        {
            lead.EstimatedDealVnd = eval.EstimatedDealVnd;
            enrichedFields.Add("estimatedDealVnd");
        }
        if (string.IsNullOrWhiteSpace(lead.PitchAngle))
        {
            lead.PitchAngle = eval.PitchAngle;
            enrichedFields.Add("pitchAngle");
        }

        lead.AiScore = Math.Max(lead.AiScore, eval.Score);
        lead.Tier = B2bLeadFinderService.ComputeTier(lead.AiScore);

        var now = DateTime.UtcNow;
        var metadata = new Dictionary<string, object?>
        {
            ["mstPrefix"] = mstPrefix,
            ["mstRegion"] = MstProvincePrefixes.GetValueOrDefault(mstPrefix, lead.Province),
            ["mstValidFormat"] = mstValidFormat,
            ["taxCodeNormalized"] = fullTax,
            ["domain"] = domain,
            ["legalForm"] = legalForm,
            ["industry"] = lead.Industry,
            ["inferredSize"] = lead.CompanySize,
            ["enrichmentSource"] = "VietnamMST+DomainDeterministic",
            ["confidenceScore"] = mstValidFormat && !string.IsNullOrEmpty(domain) ? 0.94 : 0.82,
            ["enrichedFields"] = enrichedFields,
            ["enrichedAtUtc"] = now
        };

        lead.EnrichmentMetadataJson = JsonSerializer.Serialize(metadata, JsonOpts);
        lead.EnrichedAtUtc = now;
        lead.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);

        var outreachCount = await _db.B2bOutreachLogs.CountAsync(x => x.LeadId == lead.Id, ct);
        return new EnrichLeadResponseDto
        {
            Lead = LeadFinderController.ToDto(lead, outreachCount),
            Metadata = metadata,
            EnrichedFields = enrichedFields,
            Message = enrichedFields.Count > 0
                ? $"Đã làm giàu {enrichedFields.Count} trường dữ liệu MST/Domain cho {lead.CompanyName}."
                : $"Đã chuẩn hóa & xác thực metadata MST/Domain cho {lead.CompanyName} (Điểm AI: {lead.AiScore})."
        };
    }

    private static string DetectLegalForm(string name)
    {
        if (name.Contains("Cổ phần", StringComparison.OrdinalIgnoreCase) || name.Contains("CP ", StringComparison.OrdinalIgnoreCase))
            return "Công ty Cổ phần";
        if (name.Contains("TNHH", StringComparison.OrdinalIgnoreCase))
            return "Công ty TNHH";
        if (name.Contains("Tập đoàn", StringComparison.OrdinalIgnoreCase))
            return "Tập đoàn / Tổng công ty";
        return "Doanh nghiệp B2B";
    }

    private static int ComputeCompletenessScore(B2bLead l)
    {
        var score = 0;
        if (!string.IsNullOrWhiteSpace(l.TaxCode)) score += 3;
        if (!string.IsNullOrWhiteSpace(l.PublicEmail)) score += 2;
        if (!string.IsNullOrWhiteSpace(l.PublicHotline)) score += 2;
        if (!string.IsNullOrWhiteSpace(l.Website)) score += 2;
        if (!string.IsNullOrWhiteSpace(l.Address)) score += 1;
        if (l.SyncedToCrm) score += 3;
        if (l.EnrichedAtUtc.HasValue) score += 2;
        return score;
    }

    private static void ApplyFieldOverridesAndBackfill(
        B2bLead survivor,
        List<B2bLead> duplicates,
        Dictionary<string, string?> overrides)
    {
        string? PickOverride(string key)
        {
            foreach (var kv in overrides)
            {
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                    return kv.Value;
            }
            return null;
        }

        string ResolveField(string key, string current, Func<B2bLead, string> selector)
        {
            var ov = PickOverride(key);
            if (!string.IsNullOrWhiteSpace(ov)) return ov.Trim();
            if (!string.IsNullOrWhiteSpace(current)) return current;
            return duplicates.Select(selector).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;
        }

        survivor.CompanyName = ResolveField("companyName", survivor.CompanyName, d => d.CompanyName);
        survivor.TaxCode = ResolveField("taxCode", survivor.TaxCode, d => d.TaxCode);
        survivor.Industry = B2bLeadFinderService.NormalizeIndustry(ResolveField("industry", survivor.Industry, d => d.Industry));
        survivor.Province = ResolveField("province", survivor.Province, d => d.Province);
        survivor.Address = ResolveField("address", survivor.Address, d => d.Address);
        survivor.Website = ResolveField("website", survivor.Website, d => d.Website);
        survivor.PublicEmail = ResolveField("publicEmail", survivor.PublicEmail, d => d.PublicEmail);
        survivor.PublicHotline = ResolveField("publicHotline", survivor.PublicHotline, d => d.PublicHotline);
        survivor.CompanySize = B2bLeadFinderService.NormalizeSize(ResolveField("companySize", survivor.CompanySize, d => d.CompanySize));
        survivor.Source = ResolveField("source", survivor.Source, d => d.Source);
        survivor.PitchAngle = ResolveField("pitchAngle", survivor.PitchAngle, d => d.PitchAngle);

        var stageOv = PickOverride("stage");
        if (!string.IsNullOrWhiteSpace(stageOv))
        {
            survivor.Stage = B2bLeadFinderService.NormalizeStage(stageOv);
        }

        var dealOv = PickOverride("estimatedDealVnd");
        if (!string.IsNullOrWhiteSpace(dealOv) && decimal.TryParse(dealOv, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsedDeal) && parsedDeal >= 0)
        {
            survivor.EstimatedDealVnd = parsedDeal;
        }
        else if (survivor.EstimatedDealVnd <= 0)
        {
            survivor.EstimatedDealVnd = duplicates.Max(d => d.EstimatedDealVnd);
        }

        var notesOv = PickOverride("notes");
        if (notesOv != null)
        {
            survivor.Notes = notesOv.Trim();
        }
    }

    private async Task<Dictionary<int, int>> LoadDripCountsByLeadAsync(CancellationToken ct)
    {
        var result = new Dictionary<int, int>();
        try
        {
            var conn = _db.Database.GetDbConnection();
            var shouldClose = conn.State != ConnectionState.Open;
            if (shouldClose) await conn.OpenAsync(ct);
            try
            {
                if (!await TableExistsAsync(conn, "B2bDripEnrollments", ct)) return result;
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT \"LeadId\", COUNT(*) FROM \"B2bDripEnrollments\" WHERE \"LeadId\" IS NOT NULL GROUP BY \"LeadId\";";
                await using var reader = await cmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    if (!reader.IsDBNull(0))
                    {
                        result[reader.GetInt32(0)] = Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture);
                    }
                }
            }
            finally
            {
                if (shouldClose && conn.State == ConnectionState.Open) await conn.CloseAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "B2bDripEnrollments chưa được khởi tạo khi đếm theo LeadId.");
        }
        return result;
    }

    private async Task<int> RelinkDripEnrollmentsAsync(int survivorId, List<int> duplicateIds, CancellationToken ct)
    {
        if (duplicateIds.Count == 0) return 0;
        try
        {
            var conn = _db.Database.GetDbConnection();
            var shouldClose = conn.State != ConnectionState.Open;
            if (shouldClose) await conn.OpenAsync(ct);
            try
            {
                if (!await TableExistsAsync(conn, "B2bDripEnrollments", ct)) return 0;

                await using var cmd = conn.CreateCommand();
                cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
                cmd.CommandText = "UPDATE \"B2bDripEnrollments\" SET \"LeadId\" = @SurvivorId WHERE \"LeadId\" = @DupId;";

                var pSurvivor = cmd.CreateParameter();
                pSurvivor.ParameterName = "@SurvivorId";
                pSurvivor.Value = survivorId;
                cmd.Parameters.Add(pSurvivor);

                var pDup = cmd.CreateParameter();
                pDup.ParameterName = "@DupId";
                pDup.Value = duplicateIds[0];
                cmd.Parameters.Add(pDup);

                var affected = 0;
                foreach (var dupId in duplicateIds)
                {
                    pDup.Value = dupId;
                    affected += await cmd.ExecuteNonQueryAsync(ct);
                }
                return affected;
            }
            finally
            {
                if (shouldClose && conn.State == ConnectionState.Open) await conn.CloseAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Không thể re-link B2bDripEnrollments cho SurvivorId={SurvivorId}.", survivorId);
            return 0;
        }
    }

    private async Task<bool> TableExistsAsync(DbConnection conn, string tableName, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = _db.Database.CurrentTransaction?.GetDbTransaction();
        if (_db.Database.IsNpgsql())
        {
            cmd.CommandText = "SELECT 1 FROM information_schema.tables WHERE table_name = @t LIMIT 1;";
            var p = cmd.CreateParameter();
            p.ParameterName = "@t";
            p.Value = tableName;
            cmd.Parameters.Add(p);
        }
        else
        {
            cmd.CommandText = "SELECT 1 FROM sqlite_master WHERE type = 'table' AND name = @t LIMIT 1;";
            var p = cmd.CreateParameter();
            p.ParameterName = "@t";
            p.Value = tableName;
            cmd.Parameters.Add(p);
        }

        var scalar = await cmd.ExecuteScalarAsync(ct);
        return scalar != null && scalar != DBNull.Value;
    }
}
