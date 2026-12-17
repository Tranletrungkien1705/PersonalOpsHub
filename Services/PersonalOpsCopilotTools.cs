using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;
using VinaCore.Core.Copilot;

namespace PersonalOpsHub.Services;

public static partial class PersonalOpsCopilotHelper
{
    public static CopilotActorContext ResolveActor(HttpContext http)
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            var uid = http.User.FindFirstValue("sub")
                ?? http.User.FindFirstValue(ClaimTypes.NameIdentifier)
                ?? http.User.FindFirstValue("email")
                ?? http.User.Identity.Name
                ?? "personalops-admin";

            var email = http.User.FindFirstValue("email") ?? http.User.FindFirstValue(ClaimTypes.Email);
            var fullName = http.User.FindFirstValue("name") ?? http.User.FindFirstValue(ClaimTypes.Name) ?? email ?? "Chủ sở hữu cá nhân";
            var roles = http.User.FindAll(ClaimTypes.Role)
                .Concat(http.User.FindAll("role"))
                .Concat(http.User.FindAll("roles"))
                .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (!roles.Contains("Owner", StringComparer.OrdinalIgnoreCase))
            {
                roles.Add("Owner");
            }
            if (!roles.Contains("Admin", StringComparer.OrdinalIgnoreCase))
            {
                roles.Add("Admin");
            }

            return new CopilotActorContext(
                UserId: uid,
                Email: email,
                FullName: fullName,
                Roles: roles,
                IpAddress: http.Connection.RemoteIpAddress?.ToString());
        }

        return new CopilotActorContext(
            UserId: "guest",
            Email: null,
            FullName: "Khách truy cập (Chưa đăng nhập Quản trị)",
            Roles: ["Guest"],
            IpAddress: http.Connection.RemoteIpAddress?.ToString());
    }

    public static string? ExtractSegment(string? query, params string[] markers)
    {
        if (string.IsNullOrWhiteSpace(query)) return null;
        foreach (var marker in markers)
        {
            var idx = query.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx < 0) continue;
            var after = query[(idx + marker.Length)..].Trim();
            var m = SegmentStopRegex().Match(after);
            if (m.Success && !string.IsNullOrWhiteSpace(m.Groups[1].Value))
            {
                return m.Groups[1].Value.Trim();
            }
        }
        return null;
    }

    public static (decimal Amount, string Currency) ExtractAmountAndCurrency(
        IReadOnlyDictionary<string, object?> args,
        string? query)
    {
        var currency = args.TryGetValue("currency", out var curObj) && !string.IsNullOrWhiteSpace(curObj?.ToString())
            ? curObj!.ToString()!.Trim().ToUpperInvariant()
            : string.Empty;

        if (args.TryGetValue("amount", out var amtObj) && amtObj is not null &&
            decimal.TryParse(amtObj.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var argAmt) &&
            argAmt > 0m)
        {
            var resolvedCur = string.IsNullOrEmpty(currency) ? (argAmt >= 100_000m ? "VND" : "USD") : currency;
            return (argAmt, resolvedCur);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var norm = VinaVietnameseIntentRouter.Normalize(query);
            var m = MoneyRegex().Match(norm);
            if (m.Success)
            {
                var numStr = m.Groups["num"].Value.Replace(".", string.Empty).Replace(",", ".");
                if (decimal.TryParse(numStr, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) && parsed > 0m)
                {
                    var unit = m.Groups["unit"].Value.ToLowerInvariant();
                    if (unit is "trieu" or "tr" or "m") return (parsed * 1_000_000m, "VND");
                    if (unit is "k" or "nghin" or "ngan") return (parsed * 1_000m, "VND");
                    if (unit is "vnd" or "d" or "dong") return (parsed, "VND");
                    if (unit is "usd" or "$") return (parsed, "USD");
                    return parsed >= 100_000m ? (parsed, "VND") : (parsed, string.IsNullOrEmpty(currency) ? "USD" : currency);
                }
            }
        }

        return (1200m, string.IsNullOrEmpty(currency) ? "USD" : currency);
    }

    [GeneratedRegex(@"^([A-Za-zÀ-ỹ0-9\s._&-]{2,50}?)(?=\s+(?:khach hang|client|gia|tri gia|muc gia|usd|vnd|trieu|kenh|tu)|$|,|\.)", RegexOptions.IgnoreCase)]
    private static partial Regex SegmentStopRegex();

    [GeneratedRegex(@"(?<num>\d+(?:[.,]\d{1,3})*)\s*(?<unit>usd|\$|trieu|tr|nghin|ngan|k|m|vnd|dong|d)?\b")]
    private static partial Regex MoneyRegex();
}

public sealed class GetCashflowAndRunwaySummaryTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "get_cashflow_and_runway_summary";
    public string DisplayName => "Tổng Hợp Dòng Tiền Đa Nguồn & Runway";
    public string Description => "Đọc thu nhập đa nguồn (Part-time/Freelance + Dropship), chi phí, quỹ thuế dự phòng, tiết kiệm ròng và số tháng Runway từ CashflowBiService.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Owner", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("query", "string", "Câu hỏi tổng hợp dòng tiền & runway", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "dong tien", "runway", "tiet kiem", "thu chi", "da nguon", "burn rate", "cashflow"
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var bi = scope.ServiceProvider.GetRequiredService<CashflowBiService>();
        var r = await bi.BuildBiReportAsync(ct);

        List<IReadOnlyList<string>> rows =
        [
            ["Thu nhập Freelance / Part-time", $"{r.TotalPartTimeIncomeVnd:N0}đ", $"Đã thu thực tế HĐ: {r.LiveFreelancePaidVnd:N0}đ"],
            ["Lợi nhuận ròng Dropship", $"{r.TotalDropshipNetProfitVnd:N0}đ", $"Đơn TMĐT live: {r.LiveEcommerceNetProfitVnd:N0}đ"],
            ["Thu nhập khác", $"{r.TotalOtherIncomeVnd:N0}đ", $"Tổng thu nhập: {r.TotalIncomeVnd:N0}đ"],
            ["Tổng chi tiêu & Vận hành", $"{r.TotalLivingAndOpsExpenseVnd:N0}đ", $"Burn bình quân: {r.AvgMonthlyBurnVnd:N0}đ/tháng"],
            ["Quỹ dự phòng thuế đã trích", $"{r.TotalTaxReservedVnd:N0}đ", $"Độ phủ thuế 2026: {r.TaxReserveCoveragePct:0.1}%"],
            ["Tiết kiệm ròng lũy kế", $"{r.NetCumulativeSavingsVnd:N0}đ", $"TB {r.AvgMonthlyNetSavingsVnd:N0}đ/tháng"],
            ["RUNWAY CÁ NHÂN", $"{r.RunwayMonths:0.1} tháng", r.RunwayMonths >= 6m ? "An toàn (>= 6 tháng)" : "Cần tăng dự phòng tiền mặt"]
        ];

        return new CopilotToolResult(
            Summary: $"Tổng hợp Dòng tiền Đa nguồn: Tổng thu {r.TotalIncomeVnd:N0}đ, tổng chi {r.TotalLivingAndOpsExpenseVnd:N0}đ, trích quỹ thuế {r.TotalTaxReservedVnd:N0}đ → Tiết kiệm ròng lũy kế {r.NetCumulativeSavingsVnd:N0}đ, Runway đạt **{r.RunwayMonths:0.1} tháng**.",
            Table: new CopilotTableData(
                Title: "Báo cáo Dòng tiền Đa nguồn & Runway BI",
                Columns: ["Chỉ tiêu tài chính", "Số tiền / Chỉ số", "Ghi chú đối soát"],
                Rows: rows),
            ExportLinks:
            [
                new CopilotExportLink("Xuất Excel Cashflow BI", "xlsx", "/api/v1/export/cashflow-bi.xlsx"),
                new CopilotExportLink("Xuất PDF Cashflow BI", "pdf", "/api/v1/export/cashflow-bi.pdf")
            ]);
    }
}

public sealed class CheckHkd1BillionTaxThresholdTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "check_hkd_1billion_tax_threshold";
    public string DisplayName => "Kiểm Tra Ngưỡng Thuế HKD 1 Tỷ (NĐ 141/2026)";
    public string Description => "Theo dõi doanh thu lũy kế YTD so với ngưỡng 1 tỷ đồng/năm theo Nghị định 141/2026 & NĐ 117/2025, kèm khoảng trống quỹ dự phòng thuế.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Owner", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("query", "string", "Câu hỏi kiểm tra ngưỡng thuế 1 tỷ", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "1 ty", "nguong thue", "hkd", "nd 141", "nd141", "du phong thue", "doanh thu ytd", "hddt", "thue 2026"
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var bi = scope.ServiceProvider.GetRequiredService<CashflowBiService>();
        var r = await bi.BuildBiReportAsync(ct);

        var remaining = Math.Max(0m, 1_000_000_000m - r.YtdGrossRevenueVnd);
        List<IReadOnlyList<string>> rows =
        [
            ["Doanh thu YTD tính ngưỡng", $"{r.YtdGrossRevenueVnd:N0}đ", $"{r.TaxThreshold1BnPct:0.1}% so với mốc 1.000.000.000đ"],
            ["Dư địa còn lại dưới 1 tỷ", $"{remaining:N0}đ", r.TaxThresholdStatus],
            ["Thuế 2026 ước tính phải nộp", $"{r.EstimatedTax2026DueVnd:N0}đ", "7% Freelance HKD + 1.5% TMĐT (NĐ 117/2025)"],
            ["Quỹ thuế đã trích lập", $"{r.TotalTaxReservedVnd:N0}đ", $"Bao phủ {r.TaxReserveCoveragePct:0.1}%"],
            ["Chênh lệch quỹ thuế", $"{r.TaxReserveGapVnd:N0}đ", r.TaxReserveGapVnd > 0m ? "Cần trích bổ sung" : "Đã trích đủ dự phòng"]
        ];

        return new CopilotToolResult(
            Summary: $"Tiến độ ngưỡng thuế HKD 1 tỷ (NĐ 141/2026): Doanh thu YTD đạt **{r.YtdGrossRevenueVnd:N0}đ ({r.TaxThreshold1BnPct:0.1}%)** — {r.TaxThresholdStatus}. Dư địa còn lại: {remaining:N0}đ; Quỹ thuế đã trích {r.TotalTaxReservedVnd:N0}đ / ước tính {r.EstimatedTax2026DueVnd:N0}đ.",
            Table: new CopilotTableData(
                Title: "Theo dõi Ngưỡng Thuế HKD 1 Tỷ (NĐ 141/2026 & NĐ 117/2025)",
                Columns: ["Chỉ tiêu thuế 2026", "Giá trị", "Trạng thái / Ghi chú"],
                Rows: rows),
            ExportLinks:
            [
                new CopilotExportLink("Xuất Excel Sổ Thuế & Cashflow", "xlsx", "/api/v1/export/cashflow-bi.xlsx"),
                new CopilotExportLink("Xuất PDF Báo cáo Thuế & BI", "pdf", "/api/v1/export/cashflow-bi.pdf")
            ]);
    }
}

public sealed class ListFreelanceDealPipelineTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "list_freelance_deal_pipeline";
    public string DisplayName => "Danh Sách Pipeline Hợp Đồng Freelance";
    public string Description => "Truy vấn các hợp đồng Freelance/Part-time 6 chặng (Lead -> Applied -> Interview -> ActiveContract -> Invoiced -> Paid) từ DB PersonalOpsHub.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Owner", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("stage", "string", "Chặng pipeline cần lọc (tùy chọn)", false),
        new("query", "string", "Từ khóa tên dự án hoặc khách hàng", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "danh sach pipeline", "xem pipeline", "pipeline hop dong", "pipeline", "6 chang", "danh sach deal", "dang theo doi", "invoiced", "activecontract"
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var stage = arguments.TryGetValue("stage", out var stObj) ? stObj?.ToString()?.Trim() : null;
        var dealsQuery = db.FreelanceContractDeals.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(stage) && !stage.Equals("ALL", StringComparison.OrdinalIgnoreCase))
        {
            dealsQuery = dealsQuery.Where(d => d.PipelineStage.Equals(stage, StringComparison.OrdinalIgnoreCase));
        }

        var deals = await dealsQuery
            .AsNoTracking()
            .OrderByDescending(d => d.UpdatedAtUtc)
            .ThenByDescending(d => d.Id)
            .Take(12)
            .ToListAsync(ct);

        var totalVal = deals.Sum(d => d.ContractValueVnd);
        var paidVal = deals.Sum(d => d.PaidAmountVnd);
        var rows = deals.Select(d => (IReadOnlyList<string>)
        [
            d.DealCode,
            d.ProjectTitle,
            d.ClientName,
            d.PipelineStage,
            $"{d.ContractValueVnd:N0}đ",
            $"{d.TaxReserve7PctVnd:N0}đ",
            $"{d.PaidAmountVnd:N0}đ"
        ]).ToList();

        return new CopilotToolResult(
            Summary: $"Pipeline Hợp đồng Freelance hiện có {deals.Count} hồ sơ tiêu biểu, tổng giá trị {totalVal:N0}đ (đã thanh toán {paidVal:N0}đ, dự phòng thuế 7%: {deals.Sum(d => d.TaxReserve7PctVnd):N0}đ).",
            Table: new CopilotTableData(
                Title: "Pipeline Hợp đồng Freelance 6 Chặng",
                Columns: ["Mã HĐ", "Dự án", "Khách hàng", "Chặng", "Giá trị HĐ", "Thuế 7%", "Đã thu"],
                Rows: rows));
    }
}

public sealed class CreateFreelanceDealDraftTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "create_freelance_deal_draft";
    public string DisplayName => "Tạo Nháp Hợp Đồng Freelance";
    public string Description => "Thêm hợp đồng Freelance mới vào Pipeline 6 chặng (trạng thái Lead), tự quy đổi VND và trích dự phòng thuế 7% (yêu cầu Thẻ Xác Nhận).";
    public CopilotAccessMode AccessMode => CopilotAccessMode.Mutating;
    public IReadOnlyList<string> AllowedRoles => ["Owner", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("projectTitle", "string", "Tên dự án hoặc phạm vi công việc", true),
        new("clientName", "string", "Tên khách hàng / Doanh nghiệp", true),
        new("amount", "number", "Giá trị hợp đồng (theo currency)", false),
        new("currency", "string", "Loại tiền: USD | VND", false, ["USD", "VND"]),
        new("platformSource", "string", "Nguồn khách (Direct, Upwork, LinkedIn...)", false),
        new("query", "string", "Câu lệnh tiếng Việt", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "tao nhap hop dong", "tao hop dong", "them hop dong", "tao nhap", "them deal", "hop dong moi", "tao deal", "freelance moi", "tao nhap deal"
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var rawQuery = arguments.TryGetValue("query", out var qObj) ? qObj?.ToString() : null;
        var projectTitle = arguments.TryGetValue("projectTitle", out var pObj) && !string.IsNullOrWhiteSpace(pObj?.ToString())
            ? pObj!.ToString()!.Trim()
            : (PersonalOpsCopilotHelper.ExtractSegment(rawQuery, "du an ", "dự án ", "hop dong ", "hợp đồng ") ?? "Tư vấn & Triển khai Hệ thống AI");

        var clientName = arguments.TryGetValue("clientName", out var cObj) && !string.IsNullOrWhiteSpace(cObj?.ToString())
            ? cObj!.ToString()!.Trim()
            : (PersonalOpsCopilotHelper.ExtractSegment(rawQuery, "khach hang ", "khách hàng ", "client ") ?? "Khách hàng Direct VN");

        var (amount, currency) = PersonalOpsCopilotHelper.ExtractAmountAndCurrency(arguments, rawQuery);
        var fxRate = currency == "VND" ? 1m : 25_450m;
        var contractVnd = Math.Round(amount * fxRate, 0, MidpointRounding.AwayFromZero);
        var tax7 = Math.Round(contractVnd * 0.07m, 0, MidpointRounding.AwayFromZero);
        var platform = arguments.TryGetValue("platformSource", out var srcObj) && !string.IsNullOrWhiteSpace(srcObj?.ToString())
            ? srcObj!.ToString()!.Trim()
            : "Direct";

        var deal = new FreelanceContractDeal
        {
            DealCode = $"DEAL-{DateTime.UtcNow:yyMMdd}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}",
            ProjectTitle = projectTitle,
            ClientName = clientName,
            PlatformSource = platform,
            PipelineStage = "Lead",
            BillingModel = "Fixed",
            Currency = currency,
            HourlyOrFixedRate = amount,
            EstimatedHours = 40m,
            FxRateToVnd = fxRate,
            ContractValueVnd = contractVnd,
            TaxReserve7PctVnd = tax7,
            StartDateUtc = DateTime.UtcNow,
            DueDateUtc = DateTime.UtcNow.AddDays(30),
            Notes = $"Khởi tạo qua PersonalOpsCopilot bởi {actor.FullName ?? actor.UserId}",
            UpdatedAtUtc = DateTime.UtcNow
        };

        db.FreelanceContractDeals.Add(deal);
        await db.SaveChangesAsync(ct);

        return new CopilotToolResult(
            Summary: $"Đã lưu hợp đồng nháp **{deal.DealCode}** ({deal.ProjectTitle} — {deal.ClientName}) ở chặng **Lead**. Giá trị quy đổi: {deal.ContractValueVnd:N0}đ (Dự phòng thuế 7%: {deal.TaxReserve7PctVnd:N0}đ).",
            Table: new CopilotTableData(
                Title: $"Hợp đồng Freelance Mới ({deal.DealCode})",
                Columns: ["Mã HĐ", "Dự án", "Khách hàng", "Chặng", "Giá gốc", "Giá trị VND", "Thuế 7%"],
                Rows:
                [
                    [
                        deal.DealCode,
                        deal.ProjectTitle,
                        deal.ClientName,
                        deal.PipelineStage,
                        $"{deal.HourlyOrFixedRate:N0} {deal.Currency}",
                        $"{deal.ContractValueVnd:N0}đ",
                        $"{deal.TaxReserve7PctVnd:N0}đ"
                    ]
                ]),
            EntityCode: deal.DealCode);
    }
}

public sealed class GenerateAiVideoStudioTool(IServiceScopeFactory scopeFactory) : IVinaCopilotTool
{
    public string Name => "generate_ai_video_studio";
    public string DisplayName => "Tạo & Render Video AI (Người dẫn Live + Sản phẩm)";
    public string Description => "Gọi AI Studio (Cloudflare Flux-1-Schnell + LLM Script) để tạo Người dẫn Live AI, 2 ảnh sản phẩm và kịch bản 5 cảnh theo yêu cầu, đồng thời trả chỉ lệnh mở Video Studio và tự động render file .webm 9:16.";
    public CopilotAccessMode AccessMode => CopilotAccessMode.ReadOnly;
    public IReadOnlyList<string> AllowedRoles => ["Owner", "Admin"];
    public IReadOnlyList<VinaCopilotParameter> Parameters =>
    [
        new("productRequest", "string", "Yêu cầu chủ đề, sản phẩm, dịp lễ, giá bán và phong cách video cần tạo", true),
        new("productName", "string", "Tên sản phẩm ngắn gọn (tùy chọn)", false),
        new("productPrice", "string", "Giá ưu đãi hiển thị trên video (tùy chọn)", false),
        new("presenterStyle", "string", "Phong cách Người dẫn Live AI: mc_youthful | koc_elegant | tech_expert", false, ["mc_youthful", "koc_elegant", "tech_expert"]),
        new("format", "string", "Định dạng video: tiktok_review_30s | before_after_20s | compare_trap_30s | livestream_60s", false),
        new("tone", "string", "Tông giọng: honest_deal | expert_review | genz_trend", false),
        new("query", "string", "Câu yêu cầu gốc tiếng Việt của người dùng", false)
    ];
    public IReadOnlyList<string> VietnameseKeywords =>
    [
        "render video", "tao video", "lam video", "dung video", "video ai",
        "video ban hang", "video tiktok", "video quang cao", "video gioi thieu",
        "video giang sinh", "video noel", "render 1 video", "render cho toi",
        "xuat video", "kich ban video", "nguoi dan live", "clip ban hang", "render clip",
        "video", "render"
    ];

    public async Task<CopilotToolResult> ExecuteAsync(
        IReadOnlyDictionary<string, object?> arguments,
        CopilotActorContext actor,
        CancellationToken ct = default)
    {
        using var scope = scopeFactory.CreateScope();
        var videoService = scope.ServiceProvider.GetRequiredService<VideoScriptService>();

        var rawQuery = arguments.TryGetValue("query", out var qObj) ? qObj?.ToString()?.Trim() : null;
        var productRequest = arguments.TryGetValue("productRequest", out var prObj) && !string.IsNullOrWhiteSpace(prObj?.ToString())
            ? prObj!.ToString()!.Trim()
            : (!string.IsNullOrWhiteSpace(rawQuery) ? rawQuery : "Sản phẩm xu hướng TikTok Live giá ưu đãi, chốt đơn nhanh");

        var productName = arguments.TryGetValue("productName", out var pnObj) ? pnObj?.ToString()?.Trim() : null;
        var productPrice = arguments.TryGetValue("productPrice", out var ppObj) ? ppObj?.ToString()?.Trim() : null;
        var presenterStyle = arguments.TryGetValue("presenterStyle", out var psObj) && !string.IsNullOrWhiteSpace(psObj?.ToString())
            ? psObj!.ToString()!.Trim()
            : InferPresenterStyle(productRequest);
        var format = arguments.TryGetValue("format", out var fmtObj) && !string.IsNullOrWhiteSpace(fmtObj?.ToString())
            ? fmtObj!.ToString()!.Trim()
            : "tiktok_review_30s";
        var tone = arguments.TryGetValue("tone", out var toneObj) && !string.IsNullOrWhiteSpace(toneObj?.ToString())
            ? toneObj!.ToString()!.Trim()
            : "honest_deal";

        var studio = await videoService.GenerateAiStudioAsync(new AiVideoStudioRequest
        {
            ProductRequest = productRequest,
            ProductName = productName,
            ProductPrice = productPrice,
            PresenterStyle = presenterStyle,
            Format = format,
            Tone = tone
        }, ct);

        var rows = studio.Scenes.Select(sc => (IReadOnlyList<string>)
        [
            $"Cảnh {sc.Index} ({sc.StartSec}s–{sc.EndSec}s)",
            sc.Phase,
            sc.Headline,
            sc.VoiceoverVi
        ]).ToList();

        var summary =
            $"Đã tạo xong Người dẫn Live AI + ảnh sản phẩm ({studio.GeneratedImageCount}/3 ảnh từ `{studio.AiModels.ImageModel}`) + kịch bản {studio.Scenes.Count} cảnh cho **{studio.CustomProductName}** ({studio.CustomPrice}) và đang mở Studio tự động render video .webm cho bạn!";

        var actionDirective = new
        {
            action = "openVideoStudio",
            productRequest,
            productName = studio.CustomProductName,
            productPrice = studio.CustomPrice,
            presenterStyle,
            format,
            tone,
            autoRender = true,
            studioResult = studio
        };

        return new CopilotToolResult(
            Summary: summary,
            Table: new CopilotTableData(
                Title: $"Kịch bản Video AI 9:16 — {studio.CustomProductName}",
                Columns: ["Phân cảnh", "Pha", "Tiêu đề Hook / Banner", "Lời thoại MC Live AI"],
                Rows: rows),
            EntityCode: "AI-VIDEO-STUDIO",
            RawData: actionDirective);
    }

    private static string InferPresenterStyle(string text)
    {
        var norm = VinaVietnameseIntentRouter.Normalize(text);
        if (norm.Contains("sang trong") || norm.Contains("thanh lich") || norm.Contains("koc") || norm.Contains("cao cap"))
            return "koc_elegant";
        if (norm.Contains("cong nghe") || norm.Contains("tech") || norm.Contains("chuyen gia"))
            return "tech_expert";
        return "mc_youthful";
    }
}
