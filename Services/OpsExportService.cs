using System.Globalization;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

public sealed record OpsExportTableRequest(
    string Title,
    string Subtitle,
    List<string> Columns,
    List<List<object?>> Rows,
    string? FileName = null);

/// <summary>
/// Dịch vụ xuất báo cáo Excel (.xlsx via ClosedXML) và PDF (.pdf via PdfSharpCore) chuẩn Unicode tiếng Việt,
/// tương thích Windows &amp; Linux Docker container và tối ưu RAM &lt; 256MB cho Render Free.
/// </summary>
public sealed class OpsExportService
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    private const string BrandTeal = "#0F766E";
    private const string BrandTealSoft = "#F0FDFA";
    private const string BrandBorder = "#CBD5E1";
    private const string SlateDark = "#0F172A";
    private const string SlateMuted = "#475569";
    private const string ZebraBg = "#F8FAFC";
    private const string WhiteBg = "#FFFFFF";

    private readonly AppDbContext _db;
    private readonly ISourcingCalculatorService _calc;
    private readonly SourcingIntelligenceService _intelligence;
    private readonly IShipmentLedgerService _ledger;
    private readonly CashflowBiService _cashflowBi;

    public OpsExportService(
        AppDbContext db,
        ISourcingCalculatorService calc,
        SourcingIntelligenceService intelligence,
        IShipmentLedgerService ledger,
        CashflowBiService cashflowBi)
    {
        _db = db;
        _calc = calc;
        _intelligence = intelligence;
        _ledger = ledger;
        _cashflowBi = cashflowBi;
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 1. EXCEL: NGUỒN HÀNG 1688 & PHÂN TÍCH 6 SÀN / 15 NGÀNH
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<byte[]> ExportSourcingWorkbookAsync(
        decimal? cnyRate,
        string? mode,
        string? channel,
        decimal? returnRatePct,
        string? category,
        string? verdict,
        string? search,
        string? platform = null,
        string? sort = null,
        CancellationToken ct = default)
    {
        var options = _calc.NormalizeOptions(cnyRate, mode, channel, returnRatePct);
        var allRows = await _db.SupplierOffers.AsNoTracking().ToListAsync(ct);
        var allEvaluated = allRows.Select(r => _calc.Evaluate(r, options)).ToList();

        IEnumerable<SupplierOfferEvaluatedDto> filteredQuery = allEvaluated;

        if (!string.IsNullOrWhiteSpace(category) && !string.Equals(category.Trim(), "Tất cả", StringComparison.OrdinalIgnoreCase))
        {
            var catTrim = category.Trim();
            filteredQuery = filteredQuery.Where(x => string.Equals(x.Category, catTrim, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(platform) && !string.Equals(platform.Trim(), "Tất cả", StringComparison.OrdinalIgnoreCase))
        {
            var platTrim = platform.Trim();
            filteredQuery = filteredQuery.Where(x => string.Equals(x.SourcePlatform, platTrim, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(verdict) && !string.Equals(verdict.Trim(), "Tất cả", StringComparison.OrdinalIgnoreCase))
        {
            var vTrim = verdict.Trim();
            filteredQuery = filteredQuery.Where(x => string.Equals(x.Verdict, vTrim, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            filteredQuery = filteredQuery.Where(x =>
                ContainsIgnoreCase(x.SkuCode, term) ||
                ContainsIgnoreCase(x.ProductName, term) ||
                ContainsIgnoreCase(x.SupplierName, term) ||
                ContainsIgnoreCase(x.SupplierRegion, term) ||
                ContainsIgnoreCase(x.SubNiche, term) ||
                ContainsIgnoreCase(x.SearchKeywordCn, term) ||
                ContainsIgnoreCase(x.Category, term));
        }

        var sortKey = (sort ?? "cheapest").Trim().ToLowerInvariant();
        var filtered = sortKey switch
        {
            "margin" => filteredQuery.OrderByDescending(x => x.NetMarginPct).ThenByDescending(x => x.NetProfitVnd).ToList(),
            "trust" => filteredQuery.OrderByDescending(x => x.TrustScore).ThenByDescending(x => x.RepeatBuyerRatePct).ToList(),
            "price_multiple" => filteredQuery.OrderByDescending(x => x.PriceMultiple).ThenByDescending(x => x.NetMarginPct).ToList(),
            _ => filteredQuery.OrderBy(x => x.ActiveLandedCostVnd).ThenByDescending(x => x.NetMarginPct).ToList()
        };

        var summary = _intelligence.BuildSummary(allEvaluated);

        using var wb = new XLWorkbook();

        // Sheet 1: NguonHang_1688
        var ws1 = wb.Worksheets.Add("NguonHang_1688");
        var cols1 = new (string Title, double Width)[]
        {
            ("Mã SKU", 18),
            ("Tên sản phẩm", 34),
            ("Ngành hàng", 24),
            ("Phân khúc ngách", 22),
            ("Nền tảng nguồn", 16),
            ("Nhà cung cấp", 28),
            ("Khu vực kho/xưởng", 22),
            ("Huy hiệu", 18),
            ("Uy tín (★)", 12),
            ("Năm HĐ", 10),
            ("Quay lại (%)", 13),
            ("MOQ", 10),
            ("Giá xưởng (CNY)", 16),
            ("Ship TQ (CNY)", 15),
            ("Giá kho VN (đ)", 17),
            ("Cân nặng (kg)", 14),
            ("Giá vốn Lẻ (đ)", 18),
            ("Giá vốn Lô (đ)", 18),
            ("Giá vốn Đang tính (đ)", 20),
            ("Giá TikTok VN (đ)", 18),
            ("Giá bán mục tiêu (đ)", 19),
            ("Hệ số giá (x)", 14),
            ("Biên gộp (%)", 14),
            ("Phí sàn áp dụng (%)", 18),
            ("Phí cố định/đơn (đ)", 18),
            ("Hao hụt hoàn COD (đ)", 19),
            ("Lãi ròng/đơn (đ)", 18),
            ("Biên ròng (%)", 14),
            ("Chênh lệch TT (đ)", 18),
            ("Kết luận", 17),
            ("Bẫy ĐĐĐ", 11),
            ("Lý do đánh giá", 42),
            ("Chiến lược Cost-Down", 38),
            ("Ý tưởng Combo B2B", 38),
            ("Từ khóa 1688", 26)
        };
        ApplyHeaderRow(ws1, cols1);

        var r1 = 2;
        foreach (var item in filtered)
        {
            ws1.Cell(r1, 1).Value = item.SkuCode;
            ws1.Cell(r1, 2).Value = item.ProductName;
            ws1.Cell(r1, 3).Value = item.Category;
            ws1.Cell(r1, 4).Value = item.SubNiche;
            ws1.Cell(r1, 5).Value = item.SourcePlatform;
            ws1.Cell(r1, 6).Value = item.SupplierName;
            ws1.Cell(r1, 7).Value = item.SupplierRegion;
            ws1.Cell(r1, 8).Value = item.BadgeTier;
            SetDecimalCell(ws1.Cell(r1, 9), item.TrustScore, "0.0");
            SetIntCell(ws1.Cell(r1, 10), item.YearsInBusiness);
            SetPercentCell(ws1.Cell(r1, 11), item.RepeatBuyerRatePct);
            SetIntCell(ws1.Cell(r1, 12), item.Moq);
            SetDecimalCell(ws1.Cell(r1, 13), item.FactoryPriceCny, "#,##0.00");
            SetDecimalCell(ws1.Cell(r1, 14), item.DomesticCnShipCny, "#,##0.00");
            SetVndCell(ws1.Cell(r1, 15), item.LocalWholesaleVnd);
            SetDecimalCell(ws1.Cell(r1, 16), item.WeightKg, "0.000");
            SetVndCell(ws1.Cell(r1, 17), item.LandedCostRetailVnd);
            SetVndCell(ws1.Cell(r1, 18), item.LandedCostBulkVnd);
            SetVndCell(ws1.Cell(r1, 19), item.ActiveLandedCostVnd);
            SetVndCell(ws1.Cell(r1, 20), item.MarketPriceTikTokVn);
            SetVndCell(ws1.Cell(r1, 21), item.TargetSalePriceVnd);
            SetDecimalCell(ws1.Cell(r1, 22), item.PriceMultiple, "0.00");
            SetPercentCell(ws1.Cell(r1, 23), item.GrossMarginPct);
            SetPercentCell(ws1.Cell(r1, 24), item.PlatformFeePctApplied);
            SetVndCell(ws1.Cell(r1, 25), item.FixedOrderFeeVnd);
            SetVndCell(ws1.Cell(r1, 26), item.ReturnLossPerOrderVnd);
            SetVndCell(ws1.Cell(r1, 27), item.NetProfitVnd);
            SetPercentCell(ws1.Cell(r1, 28), item.NetMarginPct);
            SetVndCell(ws1.Cell(r1, 29), item.MarketGapVnd);
            ws1.Cell(r1, 30).Value = item.Verdict;
            ws1.Cell(r1, 31).Value = item.IsRedOceanTrap ? "Có" : "Không";
            ws1.Cell(r1, 32).Value = item.VerdictReason;
            ws1.Cell(r1, 33).Value = item.CostDownStrategy;
            ws1.Cell(r1, 34).Value = item.ComboIdea;
            ws1.Cell(r1, 35).Value = item.SearchKeywordCn;

            StyleBodyRow(ws1, r1, cols1.Length);
            r1++;
        }

        // Sheet 2: SoSanh_6San
        var ws2 = wb.Worksheets.Add("SoSanh_6San");
        var cols2 = new (string Title, double Width)[]
        {
            ("Mã SKU", 18),
            ("Tên sản phẩm", 32),
            ("Ngành hàng", 24),
            ("Kết luận SKU", 17),
            ("Nền tảng", 30),
            ("Vai trò kênh", 28),
            ("Giá ước tính (đ)", 18),
            ("Thời gian giao", 22),
            ("Độ tin cậy", 26),
            ("Ghi chú vận hành", 52)
        };
        ApplyHeaderRow(ws2, cols2);

        var r2 = 2;
        foreach (var item in filtered)
        {
            foreach (var bench in GetSixPlatforms(item))
            {
                ws2.Cell(r2, 1).Value = item.SkuCode;
                ws2.Cell(r2, 2).Value = item.ProductName;
                ws2.Cell(r2, 3).Value = item.Category;
                ws2.Cell(r2, 4).Value = item.Verdict;
                ws2.Cell(r2, 5).Value = bench.PlatformName;
                ws2.Cell(r2, 6).Value = bench.RoleLabel;
                SetVndCell(ws2.Cell(r2, 7), bench.EstimatedPriceVnd);
                ws2.Cell(r2, 8).Value = bench.LeadTimeLabel;
                ws2.Cell(r2, 9).Value = bench.TrustLevel;
                ws2.Cell(r2, 10).Value = bench.Note;

                StyleBodyRow(ws2, r2, cols2.Length);
                r2++;
            }
        }

        // Sheet 3: TongHop_15Nganh
        var ws3 = wb.Worksheets.Add("TongHop_15Nganh");
        var cols3 = new (string Title, double Width)[]
        {
            ("Ngành hàng", 28),
            ("Tổng SKU", 12),
            ("NÊN LÀM", 12),
            ("COMBO / GOM LÔ", 16),
            ("LOẠI", 10),
            ("Tỷ lệ Winner (%)", 16),
            ("Giá vốn thấp nhất (đ)", 21),
            ("Biên ròng cao nhất (%)", 20),
            ("Biên ròng TB (%)", 18),
            ("Hệ số giá TB (x)", 16),
            ("Kênh triển khai tối ưu", 38),
            ("Playbook khuyến nghị", 50)
        };
        ApplyHeaderRow(ws3, cols3);

        var r3 = 2;
        foreach (var cat in summary.Categories)
        {
            ws3.Cell(r3, 1).Value = cat.Category;
            SetIntCell(ws3.Cell(r3, 2), cat.TotalOffers);
            SetIntCell(ws3.Cell(r3, 3), cat.WinnerCount);
            SetIntCell(ws3.Cell(r3, 4), cat.ComboOrBulkCount);
            SetIntCell(ws3.Cell(r3, 5), cat.TrapCount);
            SetPercentCell(ws3.Cell(r3, 6), cat.WinnerRatePct);
            SetVndCell(ws3.Cell(r3, 7), cat.CheapestLandedCostVnd);
            SetPercentCell(ws3.Cell(r3, 8), cat.BestNetMarginPct);
            SetPercentCell(ws3.Cell(r3, 9), cat.AvgNetMarginPct);
            SetDecimalCell(ws3.Cell(r3, 10), cat.AvgPriceMultiple, "0.00");
            ws3.Cell(r3, 11).Value = cat.BestChannels;
            ws3.Cell(r3, 12).Value = cat.RecommendedPlaybook;

            StyleBodyRow(ws3, r3, cols3.Length);
            r3++;
        }

        return SaveWorkbookToBytes(wb);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 2. PDF: BÁO CÁO PHÂN TÍCH SKU 360°
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<byte[]?> ExportSkuReportPdfAsync(
        int id,
        decimal? cnyRate,
        string? mode,
        string? channel,
        decimal? returnRatePct,
        CancellationToken ct = default)
    {
        var offer = await _db.SupplierOffers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (offer == null) return null;

        var options = _calc.NormalizeOptions(cnyRate, mode, channel, returnRatePct);
        var dto = _calc.Evaluate(offer, options);
        var sixPlatforms = GetSixPlatforms(dto);
        var ma = dto.MultiAngle;

        using var pdf = new PdfLayoutWriter(
            topLabel: "BÁO CÁO PHÂN TÍCH SKU 360°",
            title: $"{dto.SkuCode} · {dto.ProductName}",
            subtitle: $"Tỷ giá: {options.CnyRate:N0}đ/¥ · {FormatModeLabel(options.Mode)} · {FormatChannelLabel(options.Channel)} · Hoàn COD: {options.ReturnRatePct:0.#}%",
            metaRight:
            [
                $"Ngành: {dto.Category}",
                $"Ngày xuất: {DateTime.UtcNow.AddHours(7):dd/MM/yyyy}"
            ],
            footerLeft: "PersonalOps Hub · Báo cáo Phân tích SKU 360°",
            landscape: false,
            badgeText: dto.IsRedOceanTrap ? $"{dto.Verdict} · BẪY ĐỎ" : dto.Verdict);

        pdf.AddBulletBox("THÔNG TIN NGUỒN HÀNG & KẾT LUẬN HỆ THỐNG", [
            $"Ngành hàng: {dto.Category} ({dto.SubNiche}) | Nguồn: {dto.SourcePlatform} · {dto.SupplierName} ({dto.BadgeTier}, {dto.TrustScore:0.0}★) | MOQ: {dto.Moq} · {dto.WeightKg:0.###} kg",
            $"Kết luận hệ thống: {dto.VerdictReason}"
        ], tone: dto.IsRedOceanTrap ? "danger" : "teal");

        pdf.AddKpiRow([
            ("Giá vốn về tay", FormatVnd(dto.ActiveLandedCostVnd), $"Lẻ: {FormatVnd(dto.LandedCostRetailVnd)} | Lô: {FormatVnd(dto.LandedCostBulkVnd)}", "teal"),
            ("Giá mục tiêu & Hệ số", FormatVnd(dto.TargetSalePriceVnd), $"Hệ số x{dto.PriceMultiple:0.00} · TT: {FormatVnd(dto.MarketPriceTikTokVn)}", "slate"),
            ("Lãi ròng & Biên ròng", FormatVnd(dto.NetProfitVnd), $"Ròng: {dto.NetMarginPct:0.0}% · Gộp: {dto.GrossMarginPct:0.0}%", dto.NetProfitVnd >= 0 ? "ok" : "danger"),
            ("Phí sàn & Hao hụt hoàn", $"-{FormatVnd(dto.ReturnLossPerOrderVnd)}/đơn", $"Sàn: {dto.PlatformFeePctApplied:0.#}% + {FormatVnd(dto.FixedOrderFeeVnd)}", "warn")
        ]);

        pdf.AddSectionHeading("1. Bảng Đối chiếu 6 Sàn TMĐT & Nguồn hàng");
        pdf.AddTable(
            headers: ["Nền tảng", "Vai trò", "Giá ước tính", "Giao & Tin cậy", "Ghi chú"],
            weights: [1.8f, 1.4f, 1.1f, 1.3f, 2.4f],
            rows: sixPlatforms.Select(p => (IReadOnlyList<string>)
            [
                p.PlatformName,
                p.RoleLabel,
                FormatVnd(p.EstimatedPriceVnd),
                $"{p.LeadTimeLabel} / {p.TrustLevel}",
                p.Note
            ]).ToList(),
            rightAlign: [false, false, true, false, false]);

        pdf.AddSectionHeading("2. Ma trận 4 Kịch bản P&L (Bán lẻ · Combo · Lô C/O Form E · B2B)");
        pdf.AddTable(
            headers: ["Kịch bản", "SL", "Giá vốn/sp", "Doanh thu/đơn", "Phí + Ads + Hoàn", "Lãi ròng/đơn", "Biên / KQ"],
            weights: [2.0f, 0.6f, 1.1f, 1.1f, 1.2f, 1.1f, 1.1f],
            rows: ma.Scenarios.Select(s => (IReadOnlyList<string>)
            [
                $"{s.Title} — {s.KeyInsight}",
                s.PackSize.ToString(ViCulture),
                FormatVnd(s.UnitLandedCostVnd),
                FormatVnd(s.SalePriceVnd),
                FormatVnd(s.PlatformAndAdsCostVnd + s.ReturnLossVnd),
                FormatVnd(s.NetProfitPerOrderVnd),
                $"{s.NetMarginPct:0.0}% · {s.Verdict}"
            ]).ToList(),
            rightAlign: [false, true, true, true, true, true, false]);

        pdf.AddSectionHeading("3. Đối thủ Định danh tại Thị trường Việt Nam");
        pdf.AddTable(
            headers: ["Đối thủ & Kênh", "Dải giá & Quy cách", "Sức cầu/tháng", "Điểm mạnh đối thủ", "Khe hở phản công"],
            weights: [1.5f, 1.3f, 1.2f, 1.8f, 2.0f],
            rows: ma.Competitors.Select(c => (IReadOnlyList<string>)
            [
                $"{c.CompetitorName} ({c.Channel})",
                $"{c.PriceRangeLabel} | QC: {c.TypicalPackSize}",
                c.MonthlyDemandSignal,
                c.EdgeOverUs,
                c.WeaknessToExploit
            ]).ToList());

        pdf.AddSectionHeading("4. Phản biện Bull / Bear & Điểm nghẽn Đánh giá 1–2★");
        var bullLines = ma.BullCase.Select(pt => $"• {pt}").ToList();
        if (!string.IsNullOrWhiteSpace(ma.GoCriteria)) bullLines.Add($"Tiêu chí Go: {ma.GoCriteria}");
        var bearLines = ma.BearCase.Select(pt => $"• {pt}").ToList();
        if (!string.IsNullOrWhiteSpace(ma.StopLossCriteria)) bearLines.Add($"Cắt lỗ: {ma.StopLossCriteria}");
        pdf.AddTwoColumnInfoBoxes(
            "KỊCH BẢN TÍCH CỰC (BULL CASE)", bullLines,
            "RỦI RO CẦN CHẶN (BEAR CASE)", bearLines,
            leftTone: "ok", rightTone: "danger");

        if (ma.BuyerPainPoints.Count > 0)
        {
            pdf.AddTable(
                headers: ["Phàn nàn 1–2★ thực tế của khách VN", "Tần suất", "Giải pháp phản công thắng đối thủ"],
                weights: [2.1f, 1.1f, 2.4f],
                rows: ma.BuyerPainPoints.Select(pp => (IReadOnlyList<string>)
                [
                    pp.Complaint,
                    pp.FrequencyLabel,
                    pp.WinningCounterMove
                ]).ToList());
        }

        pdf.AddSectionHeading("5. Pháp lý Nhập khẩu, HS Code, QCVN & Biểu phí Sàn 2026");
        pdf.AddBulletBox(string.Empty, [
            $"• HS Code tham chiếu: {ma.ComplianceOps.HsCodeHint}",
            $"• Thuế NK MFN vs C/O Form E: {ma.ComplianceOps.ImportDutyMfnVsFormE}",
            $"• Kiểm tra chuyên ngành QCVN: {ma.ComplianceOps.SpecializedInspection}",
            $"• Phí Shopee 2026: {ma.ComplianceOps.ShopeeFee2026}",
            $"• Phí TikTok Shop 2026: {ma.ComplianceOps.TikTokFee2026}",
            $"• Phí Lazada 2026: {ma.ComplianceOps.LazadaFee2026}",
            $"• Dải hoàn COD đặc trưng: {ma.ComplianceOps.TypicalCodReturnBand} | {ma.ComplianceOps.PackagingAndWarrantyNote}"
        ], tone: "slate");

        pdf.AddSectionHeading("6. Chiến lược Cost-Down, Combo B2B & Tìm nguồn 1688");
        var costLines = new List<string>
        {
            $"• Chiến lược hạ giá vốn: {(string.IsNullOrWhiteSpace(dto.CostDownStrategy) ? "Đàm phán OEM trắng bỏ hộp màu, gom lô >500kg C/O Form E." : dto.CostDownStrategy)}",
            $"• Ý tưởng Combo / B2B: {(string.IsNullOrWhiteSpace(dto.ComboIdea) ? "Ghép Combo 2–3 món cùng xưởng nâng AOV > 250.000đ." : dto.ComboIdea)}",
            $"• Từ khóa 1688: {(string.IsNullOrWhiteSpace(dto.SearchKeywordCn) ? "—" : dto.SearchKeywordCn)}"
        };
        if (!string.IsNullOrWhiteSpace(dto.Notes))
        {
            costLines.Add($"• Ghi chú kiểm định: {dto.Notes}");
        }
        pdf.AddBulletBox(string.Empty, costLines, tone: "teal");

        return pdf.Build();
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 3. EXCEL: SỔ CÁI LÔ HÀNG, 7 CHẾ ĐỘ THUẾ, BÚT TOÁN KÉP & KHO MINIWMS
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<byte[]> ExportLedgerWorkbookAsync(
        int? stage = null,
        string? taxEntity = null,
        string? q = null,
        CancellationToken ct = default)
    {
        var overview = await _ledger.GetOverviewAsync(_db, stage, taxEntity, q, ct);

        using var wb = new XLWorkbook();

        // Sheet 1: LoHang_TongHop
        var ws1 = wb.Worksheets.Add("LoHang_TongHop");
        var cols1 = new (string Title, double Width)[]
        {
            ("Mã lô", 18),
            ("Mã SKU", 18),
            ("Tên sản phẩm", 32),
            ("Ngành hàng", 22),
            ("Nhà cung cấp", 26),
            ("HS Code", 14),
            ("Hình thức NK", 22),
            ("Chế độ thuế", 22),
            ("C/O Form E", 12),
            ("Chặng (1-7)", 12),
            ("SLA", 14),
            ("SL Đặt", 10),
            ("SL Nhập", 10),
            ("SL Bán", 10),
            ("SL Lỗi", 10),
            ("Tồn khả dụng", 13),
            ("Giá vốn/sp (đ)", 17),
            ("Tổng vốn Landed (đ)", 20),
            ("Giá bán DK (đ)", 17),
            ("DT Dự kiến (đ)", 20),
            ("DT Thực thu (đ)", 20),
            ("Tiết kiệm Form E (đ)", 19),
            ("Tổng thuế nộp (đ)", 19),
            ("Lãi ròng sau thuế (đ)", 21),
            ("Biên ròng (%)", 14),
            ("ROI (%)", 12),
            ("Điểm hòa vốn (sp)", 16)
        };
        ApplyHeaderRow(ws1, cols1);

        var r1 = 2;
        foreach (var b in overview.Batches)
        {
            var bd = b.Breakdown;
            ws1.Cell(r1, 1).Value = b.BatchCode;
            ws1.Cell(r1, 2).Value = b.SkuCode;
            ws1.Cell(r1, 3).Value = b.ProductName;
            ws1.Cell(r1, 4).Value = b.Category;
            ws1.Cell(r1, 5).Value = b.SupplierName;
            ws1.Cell(r1, 6).Value = b.HsCode;
            ws1.Cell(r1, 7).Value = b.ImportMode;
            ws1.Cell(r1, 8).Value = b.TaxEntityType;
            ws1.Cell(r1, 9).Value = b.HasCoFormE ? "Có (0% NK)" : "Không";
            SetIntCell(ws1.Cell(r1, 10), b.CurrentStage);
            ws1.Cell(r1, 11).Value = b.SlaStatus;
            SetIntCell(ws1.Cell(r1, 12), b.QuantityOrdered);
            SetIntCell(ws1.Cell(r1, 13), b.QuantityReceived);
            SetIntCell(ws1.Cell(r1, 14), b.QuantitySold);
            SetIntCell(ws1.Cell(r1, 15), b.QuantityDamaged);
            SetIntCell(ws1.Cell(r1, 16), b.StockAvailable);
            SetVndCell(ws1.Cell(r1, 17), bd.LandedCostPerUnitVnd);
            SetVndCell(ws1.Cell(r1, 18), bd.TotalLandedBatchCostVnd);
            SetVndCell(ws1.Cell(r1, 19), b.ExpectedUnitSalePriceVnd);
            SetVndCell(ws1.Cell(r1, 20), bd.ProjectedRevenueVnd);
            SetVndCell(ws1.Cell(r1, 21), bd.RealizedRevenueVnd);
            SetVndCell(ws1.Cell(r1, 22), bd.CoFormEDutySavingsVnd);
            SetVndCell(ws1.Cell(r1, 23), bd.TotalTaxPayableVnd);
            SetVndCell(ws1.Cell(r1, 24), bd.NetProfitAfterTaxVnd);
            SetPercentCell(ws1.Cell(r1, 25), bd.NetMarginAfterTaxPct);
            SetPercentCell(ws1.Cell(r1, 26), bd.RoiPct);
            SetIntCell(ws1.Cell(r1, 27), bd.BreakEvenUnits);

            StyleBodyRow(ws1, r1, cols1.Length);
            r1++;
        }

        // Sheet 2: SoSanh_7CheDoThue
        var ws2 = wb.Worksheets.Add("SoSanh_7CheDoThue");
        var cols2 = new (string Title, double Width)[]
        {
            ("Mã lô", 18),
            ("Mã SKU", 18),
            ("Mã chế độ", 22),
            ("Tên chế độ thuế 2026", 42),
            ("Mốc doanh thu", 16),
            ("Khấu trừ VAT", 14),
            ("Doanh thu thuần (đ)", 19),
            ("Giá vốn ex-VAT (đ)", 19),
            ("Thuế NK (đ)", 15),
            ("VAT phải nộp (đ)", 18),
            ("Thuế TNDN/TNCN (đ)", 19),
            ("Tổng thuế nộp (đ)", 19),
            ("Lãi ròng sau thuế (đ)", 21),
            ("Biên ròng (%)", 14),
            ("ROI (%)", 12),
            ("Tối ưu nhất", 13),
            ("Căn cứ pháp lý", 40)
        };
        ApplyHeaderRow(ws2, cols2);

        var r2 = 2;
        foreach (var batch in overview.Batches)
        {
            var cmp = _ledger.CompareAllRegimes(BuildSimRequestFromBatch(batch));
            foreach (var reg in cmp.Regimes)
            {
                var bd = reg.Breakdown;
                ws2.Cell(r2, 1).Value = batch.BatchCode;
                ws2.Cell(r2, 2).Value = batch.SkuCode;
                ws2.Cell(r2, 3).Value = reg.RegimeCode;
                ws2.Cell(r2, 4).Value = reg.RegimeName;
                ws2.Cell(r2, 5).Value = reg.RevenueTierLabel;
                ws2.Cell(r2, 6).Value = reg.VatDeductionEligible ? "Có" : "Không";
                SetVndCell(ws2.Cell(r2, 7), bd.NetRevenueExVatVnd);
                SetVndCell(ws2.Cell(r2, 8), bd.CogsExVatVnd);
                SetVndCell(ws2.Cell(r2, 9), bd.ImportDutyVnd);
                SetVndCell(ws2.Cell(r2, 10), bd.NetVatPayableVnd);
                SetVndCell(ws2.Cell(r2, 11), bd.IncomeTaxVnd);
                SetVndCell(ws2.Cell(r2, 12), bd.TotalTaxPayableVnd);
                SetVndCell(ws2.Cell(r2, 13), bd.NetProfitAfterTaxVnd);
                SetPercentCell(ws2.Cell(r2, 14), bd.NetMarginAfterTaxPct);
                SetPercentCell(ws2.Cell(r2, 15), bd.RoiPct);
                ws2.Cell(r2, 16).Value = reg.IsHighestNetProfit ? "Tối ưu" : "";
                ws2.Cell(r2, 17).Value = reg.LawCitation;

                StyleBodyRow(ws2, r2, cols2.Length);
                r2++;
            }
        }

        // Sheet 3: ButToanKep_TT133
        var ws3 = wb.Worksheets.Add("ButToanKep_TT133");
        var cols3 = new (string Title, double Width)[]
        {
            ("Mã lô", 18),
            ("Mã SKU", 18),
            ("STT", 8),
            ("Số chứng từ", 22),
            ("Chặng hạch toán", 28),
            ("TK Nợ", 16),
            ("TK Có", 16),
            ("Diễn giải nghiệp vụ", 56),
            ("Số tiền (đ)", 20)
        };
        ApplyHeaderRow(ws3, cols3);

        var r3 = 2;
        foreach (var batch in overview.Batches)
        {
            foreach (var entry in batch.AccountingEntries)
            {
                ws3.Cell(r3, 1).Value = batch.BatchCode;
                ws3.Cell(r3, 2).Value = batch.SkuCode;
                SetIntCell(ws3.Cell(r3, 3), entry.LineNo);
                ws3.Cell(r3, 4).Value = entry.VoucherCode;
                ws3.Cell(r3, 5).Value = entry.StageLabel;
                ws3.Cell(r3, 6).Value = entry.DebitAccount;
                ws3.Cell(r3, 7).Value = entry.CreditAccount;
                ws3.Cell(r3, 8).Value = entry.Description;
                SetVndCell(ws3.Cell(r3, 9), entry.AmountVnd);

                StyleBodyRow(ws3, r3, cols3.Length);
                r3++;
            }
        }

        // Sheet 4: ChiPhi_TonKho
        var ws4 = wb.Worksheets.Add("ChiPhi_TonKho");
        var cols4 = new (string Title, double Width)[]
        {
            ("Mã lô", 18),
            ("Mã SKU", 18),
            ("Phân hệ", 22),
            ("Loại nghiệp vụ / Chi phí", 28),
            ("Kho / Hóa đơn VAT", 26),
            ("Số lượng (sp)", 14),
            ("Số tiền (đ)", 18),
            ("Chứng từ / Tham chiếu", 22),
            ("Mô tả / Ghi chú", 44),
            ("Thời gian (UTC)", 20)
        };
        ApplyHeaderRow(ws4, cols4);

        var r4 = 2;
        foreach (var batch in overview.Batches)
        {
            foreach (var exp in batch.Expenses)
            {
                ws4.Cell(r4, 1).Value = batch.BatchCode;
                ws4.Cell(r4, 2).Value = batch.SkuCode;
                ws4.Cell(r4, 3).Value = "Chi phí phát sinh";
                ws4.Cell(r4, 4).Value = exp.ExpenseType;
                ws4.Cell(r4, 5).Value = exp.HasVatInvoice ? "Có HĐ VAT khấu trừ" : "Không HĐ VAT";
                SetIntCell(ws4.Cell(r4, 6), 0);
                SetVndCell(ws4.Cell(r4, 7), exp.AmountVnd);
                ws4.Cell(r4, 8).Value = $"EXP-{exp.Id}";
                ws4.Cell(r4, 9).Value = exp.Description;
                ws4.Cell(r4, 10).Value = exp.IncurredAtUtc.ToString("dd/MM/yyyy HH:mm", ViCulture);

                StyleBodyRow(ws4, r4, cols4.Length);
                r4++;
            }

            foreach (var mov in batch.Movements)
            {
                ws4.Cell(r4, 1).Value = batch.BatchCode;
                ws4.Cell(r4, 2).Value = batch.SkuCode;
                ws4.Cell(r4, 3).Value = "Kho vận MiniWMS";
                ws4.Cell(r4, 4).Value = mov.MovementType;
                ws4.Cell(r4, 5).Value = mov.WarehouseName;
                SetIntCell(ws4.Cell(r4, 6), mov.Quantity);
                SetVndCell(ws4.Cell(r4, 7), 0m);
                ws4.Cell(r4, 8).Value = mov.ReferenceCode;
                ws4.Cell(r4, 9).Value = mov.Note;
                ws4.Cell(r4, 10).Value = mov.MovedAtUtc.ToString("dd/MM/yyyy HH:mm", ViCulture);

                StyleBodyRow(ws4, r4, cols4.Length);
                r4++;
            }
        }

        return SaveWorkbookToBytes(wb);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 4. PDF: PHIẾU QUYẾT TOÁN LÔ HÀNG, P&L 7 CHẾ ĐỘ THUẾ & 7 BÚT TOÁN KÉP
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<byte[]?> ExportBatchPnlPdfAsync(int id, CancellationToken ct = default)
    {
        var batch = await _ledger.GetBatchByIdAsync(_db, id, ct);
        if (batch == null) return null;

        var cmp = _ledger.CompareAllRegimes(BuildSimRequestFromBatch(batch));
        var bd = batch.Breakdown;

        using var pdf = new PdfLayoutWriter(
            topLabel: "PHIẾU QUYẾT TOÁN LÔ HÀNG, P&L 7 CHẾ ĐỘ THUẾ 2026 & BÚT TOÁN KÉP",
            title: $"{batch.BatchCode} · {batch.SkuCode} · {batch.ProductName}",
            subtitle: $"NCC: {batch.SupplierName} · HS Code: {batch.HsCode} · {batch.ImportMode} · Chặng {batch.CurrentStage}/7",
            metaRight:
            [
                batch.HasCoFormE ? "C/O Form E · NK 0%" : "MFN · Không C/O",
                $"SLA: {batch.SlaStatus}"
            ],
            footerLeft: "PersonalOps Hub · Phiếu Quyết toán Lô hàng & Thuế 2026",
            landscape: false,
            badgeText: batch.HasCoFormE ? "C/O Form E 0%" : "MFN");

        pdf.AddBulletBox("THÔNG TIN PHÁP LÝ & SẢN LƯỢNG LÔ HÀNG", [
            $"Chế độ thuế áp dụng: {bd.TaxRegimeLabel} ({bd.TaxLawReference})",
            $"Sản lượng: Đặt {batch.QuantityOrdered:N0} · Thực nhập {batch.QuantityReceived:N0} · Đã bán {batch.QuantitySold:N0} · Lỗi {batch.QuantityDamaged:N0} · Tồn khả dụng {batch.StockAvailable:N0} sp"
        ], tone: "teal");

        pdf.AddKpiRow([
            ("Tổng vốn Landed Cost", FormatVnd(bd.TotalLandedBatchCostVnd), $"Giá vốn/sp: {FormatVnd(bd.LandedCostPerUnitVnd)} ({bd.SellableUnits:N0} sp)", "teal"),
            ("Doanh thu dự kiến", FormatVnd(bd.ProjectedRevenueVnd), $"Giá bán: {FormatVnd(batch.ExpectedUnitSalePriceVnd)} · Thu: {FormatVnd(bd.RealizedRevenueVnd)}", "slate"),
            ("Tổng thuế phải nộp", FormatVnd(bd.TotalTaxPayableVnd), $"Tiết kiệm C/O Form E: {FormatVnd(bd.CoFormEDutySavingsVnd)}", "warn"),
            ("Lãi ròng sau thuế", FormatVnd(bd.NetProfitAfterTaxVnd), $"Biên: {bd.NetMarginAfterTaxPct:0.0}% · ROI: {bd.RoiPct:0.0}% · HV: {bd.BreakEvenUnits:N0}sp", bd.NetProfitAfterTaxVnd >= 0 ? "ok" : "danger")
        ]);

        var waterfallRows = new (string LLabel, decimal LVal, string RLabel, decimal RVal)[]
        {
            ($"Tiền hàng xưởng ({batch.QuantityOrdered:N0} x ¥{batch.FactoryUnitPriceCny:0.##})", bd.FactoryTotalVnd, "Doanh thu dự kiến (gồm VAT)", bd.ProjectedRevenueVnd),
            ("Cước nội địa TQ + Quốc tế", bd.DomesticCnFreightVnd + bd.InternationalFreightVnd, "Doanh thu thuần (ex-VAT)", bd.NetRevenueExVatVnd),
            ("Trị giá CIF tính thuế", bd.CifValueVnd, "Giá vốn hàng bán (COGS ex-VAT)", bd.CogsExVatVnd),
            ($"Thuế NK ({(batch.HasCoFormE ? "0% C/O Form E" : $"{batch.ImportDutyRatePct:0.#}%")})", bd.ImportDutyVnd, $"Phí sàn TMĐT ({batch.PlatformFeePct:0.#}%)", bd.PlatformFeeVnd),
            ($"Thuế GTGT khâu NK ({batch.ImportVatRatePct:0.#}%)", bd.ImportVatVnd, "Ngân sách Quảng cáo / Affiliate", bd.AdsCostVnd),
            ("Dịch vụ hải quan & Phát sinh", bd.CustomsBrokerFeeVnd + bd.TotalIncidentalExpensesVnd, $"Hao hụt hoàn COD ({batch.ReturnRatePct:0.#}%)", bd.CodReturnLossVnd),
            ("Tổng vốn Landed cả lô", bd.TotalLandedBatchCostVnd, "VAT phải nộp & Thuế TNDN/TNCN", bd.NetVatPayableVnd + bd.IncomeTaxVnd)
        };

        pdf.AddSectionHeading("1. Cấu trúc Giá vốn Landed Cost, Thuế & Waterfall P&L");
        pdf.AddTable(
            headers: ["Khoản mục Giá vốn & Nhập khẩu", "Số tiền (đ)", "Khoản mục Doanh thu, Chi phí & Thuế", "Số tiền (đ)"],
            weights: [2.4f, 1.2f, 2.4f, 1.2f],
            rows: waterfallRows.Select(item => (IReadOnlyList<string>)
            [
                item.LLabel,
                FormatVnd(item.LVal),
                item.RLabel,
                FormatVnd(item.RVal)
            ]).ToList(),
            rightAlign: [false, true, false, true]);

        pdf.AddSectionHeading("2. Bảng Đối chiếu 7 Chế độ Thuế Việt Nam 2026 (Cùng Lô hàng)");
        pdf.AddTable(
            headers: ["Chế độ thuế 2026", "Khấu trừ VAT", "VAT nộp", "TNDN/TNCN", "Lãi ròng sau thuế", "Biên"],
            weights: [2.4f, 0.9f, 1.1f, 1.1f, 1.2f, 0.8f],
            rows: cmp.Regimes.Select(reg =>
            {
                var rbd = reg.Breakdown;
                var label = reg.IsHighestNetProfit ? $"{reg.RegimeName} [TỐI ƯU]" : reg.RegimeName;
                return (IReadOnlyList<string>)
                [
                    $"{label} — {reg.LawCitation}",
                    reg.VatDeductionEligible ? "Có" : "Không",
                    FormatVnd(rbd.NetVatPayableVnd),
                    FormatVnd(rbd.IncomeTaxVnd),
                    FormatVnd(rbd.NetProfitAfterTaxVnd),
                    $"{rbd.NetMarginAfterTaxPct:0.0}%"
                ];
            }).ToList(),
            rightAlign: [false, false, true, true, true, true]);

        pdf.AddSectionHeading("3. 7 Bút toán Kế toán kép Chuẩn Thông tư 133 / 200");
        pdf.AddTable(
            headers: ["Chứng từ", "Chặng hạch toán", "TK Nợ", "TK Có", "Diễn giải nghiệp vụ", "Số tiền (đ)"],
            weights: [1.3f, 1.5f, 0.8f, 0.8f, 2.6f, 1.1f],
            rows: batch.AccountingEntries.Select(e => (IReadOnlyList<string>)
            [
                e.VoucherCode,
                e.StageLabel,
                e.DebitAccount,
                e.CreditAccount,
                e.Description,
                FormatVnd(e.AmountVnd)
            ]).ToList(),
            rightAlign: [false, false, false, false, false, true]);

        var stageLines = batch.WorkflowStages.Select(st => $"Bước {st.Stage}: {st.Title} [{st.Status}] · {st.ActionSummary}").ToList();
        var expLines = new List<string>();
        if (batch.Expenses.Count == 0)
        {
            expLines.Add("• Không có chi phí phát sinh thêm.");
        }
        else
        {
            expLines.AddRange(batch.Expenses.Take(6).Select(exp =>
                $"• {exp.ExpenseType}: {FormatVnd(exp.AmountVnd)} ({(exp.HasVatInvoice ? "Có VAT" : "Không VAT")})"));
        }
        expLines.AddRange(batch.Movements.Take(6).Select(mov =>
            $"• [{mov.MovementType}] {mov.Quantity:N0} sp tại {mov.WarehouseName} ({mov.MovedAtUtc:dd/MM})"));

        pdf.AddTwoColumnInfoBoxes(
            "4. Tiến độ 7 Chặng & Tọa độ Tuyến", stageLines,
            "5. Chi phí Phát sinh & Nhật ký Kho MiniWMS", expLines,
            leftTone: "slate", rightTone: "teal");

        pdf.AddSignatureRow(["Người lập phiếu", "Kế toán trưởng", "Giám đốc duyệt"]);

        return pdf.Build();
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 5. PDF: SỔ TAY 12 PLAYBOOK NGHIỆP VỤ, THUẾ 2026 & ĐỐI CHIẾU PHÁP LÝ
    // ═══════════════════════════════════════════════════════════════════════════

    public byte[] ExportPlaybooksLawPdf()
    {
        var resp = _ledger.GetTaxPlaybooks();

        using var pdf = new PdfLayoutWriter(
            topLabel: "SỔ TAY NGHIỆP VỤ & PHÁP LÝ TMĐT VIỆT NAM 2026",
            title: "SỔ TAY 12 PLAYBOOK NGHIỆP VỤ, THUẾ 2026 & ĐỐI CHIẾU PHÁP LÝ",
            subtitle: $"Tổng hợp {resp.Total} Playbook chuẩn hóa theo NĐ 141/2026, NĐ 117/2025, NĐ 70/2025, Luật Thuế & TT 133/200/88",
            metaRight:
            [
                $"Tổng Playbook: {resp.Total}",
                $"Ngày xuất: {DateTime.UtcNow.AddHours(7):dd/MM/yyyy}"
            ],
            footerLeft: "PersonalOps Hub · Sổ tay 12 Playbook Nghiệp vụ & Pháp lý TMĐT 2026");

        pdf.AddSectionHeading("Mục lục Tổng hợp 12 Playbook Nghiệp vụ & Pháp lý 2026");
        pdf.AddTable(
            headers: ["Mã PB", "Lĩnh vực", "Tiêu đề Playbook", "Công thức / Quy tắc nhanh"],
            weights: [1.0f, 1.5f, 3.0f, 2.0f],
            rows: resp.Playbooks.Select(pb => (IReadOnlyList<string>)
            [
                pb.Code,
                pb.Domain,
                pb.Title,
                pb.QuickFormulaOrRule
            ]).ToList());

        foreach (var pb in resp.Playbooks)
        {
            pdf.AddSectionHeading($"{pb.Code} · {pb.Domain} — {pb.Title}");
            var metaLines = new List<string> { pb.Summary };
            if (pb.LegalCitations.Count > 0)
                metaLines.Add($"Căn cứ pháp lý: {string.Join(" | ", pb.LegalCitations)}");
            if (!string.IsNullOrWhiteSpace(pb.QuickFormulaOrRule))
                metaLines.Add($"Quy tắc cốt lõi: {pb.QuickFormulaOrRule}");
            pdf.AddBulletBox("TÓM TẮT & CĂN CỨ PHÁP LÝ", metaLines, tone: "teal");

            if (pb.Steps.Count > 0)
            {
                pdf.AddTable(
                    headers: ["Bước", "Quy trình & Giải thích", "Căn cứ & Ví dụ thực tế"],
                    weights: [0.8f, 3.2f, 2.5f],
                    rows: pb.Steps.Select(st => (IReadOnlyList<string>)
                    [
                        $"Bước {st.StepOrder}",
                        $"{st.Title}: {st.Explanation}",
                        string.IsNullOrWhiteSpace(st.PracticalExample)
                            ? st.LawReference
                            : $"{st.LawReference} | VD: {st.PracticalExample}"
                    ]).ToList());
            }

            if (pb.CommonPitfalls.Count > 0)
            {
                pdf.AddBulletBox("Bẫy dễ bị phạt / Sai sót thường gặp:",
                    pb.CommonPitfalls.Select(p => $"• {p}").ToList(),
                    tone: "danger");
            }
        }

        return pdf.Build();
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 6. EXCEL: LỊCH TRÌNH JOBS TỰ ĐỘNG & NHẬT KÝ THỰC THI (ADMIN ONLY)
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<byte[]> ExportJobsWorkbookAsync(CancellationToken ct = default)
    {
        var jobs = await _db.ScheduledJobs.AsNoTracking()
            .OrderByDescending(j => j.IsEnabled)
            .ThenBy(j => j.Id)
            .ToListAsync(ct);

        var logs = await _db.JobExecutionLogs.AsNoTracking()
            .OrderByDescending(l => l.StartedAt)
            .Take(200)
            .ToListAsync(ct);

        using var wb = new XLWorkbook();

        // Sheet 1: LichTrinh_Jobs
        var ws1 = wb.Worksheets.Add("LichTrinh_Jobs");
        var cols1 = new (string Title, double Width)[]
        {
            ("ID", 8),
            ("Mã Job", 22),
            ("Tên Job", 34),
            ("Loại Executor", 24),
            ("Phân loại", 18),
            ("Lịch chạy", 20),
            ("Chu kỳ (phút)", 14),
            ("Trạng thái bật", 14),
            ("Lần chạy cuối (UTC)", 20),
            ("Kết quả cuối", 14),
            ("Tổng lượt chạy", 14),
            ("Tóm tắt lần chạy cuối", 44),
            ("Cấu hình JSON (Đã ẩn secret)", 48)
        };
        ApplyHeaderRow(ws1, cols1);

        var r1 = 2;
        foreach (var j in jobs)
        {
            ws1.Cell(r1, 1).Value = j.Id;
            ws1.Cell(r1, 2).Value = j.Code;
            ws1.Cell(r1, 3).Value = j.Name;
            ws1.Cell(r1, 4).Value = j.JobType;
            ws1.Cell(r1, 5).Value = j.Category;
            ws1.Cell(r1, 6).Value = j.ScheduleCron;
            SetIntCell(ws1.Cell(r1, 7), j.IntervalMinutes);
            ws1.Cell(r1, 8).Value = j.IsEnabled ? "Đang bật" : "Đang tắt";
            ws1.Cell(r1, 9).Value = j.LastRunAt.HasValue ? j.LastRunAt.Value.ToString("dd/MM/yyyy HH:mm", ViCulture) : "—";
            ws1.Cell(r1, 10).Value = j.LastStatus;
            SetIntCell(ws1.Cell(r1, 11), j.TotalRuns);
            ws1.Cell(r1, 12).Value = j.LastSummary;
            ws1.Cell(r1, 13).Value = ConfigJsonRedactor.MaskSecrets(j.ConfigJson);

            StyleBodyRow(ws1, r1, cols1.Length);
            r1++;
        }

        // Sheet 2: NhatKy_ThucThi
        var ws2 = wb.Worksheets.Add("NhatKy_ThucThi");
        var cols2 = new (string Title, double Width)[]
        {
            ("Log ID", 10),
            ("Job ID", 10),
            ("Tên Job", 32),
            ("Nguồn kích hoạt", 16),
            ("Bắt đầu (UTC)", 20),
            ("Thời lượng (ms)", 15),
            ("Trạng thái", 13),
            ("Số mục xử lý", 14),
            ("Tóm tắt kết quả", 54)
        };
        ApplyHeaderRow(ws2, cols2);

        var r2 = 2;
        foreach (var l in logs)
        {
            ws2.Cell(r2, 1).Value = l.Id;
            ws2.Cell(r2, 2).Value = l.JobId;
            ws2.Cell(r2, 3).Value = l.JobName;
            ws2.Cell(r2, 4).Value = l.Trigger;
            ws2.Cell(r2, 5).Value = l.StartedAt.ToString("dd/MM/yyyy HH:mm:ss", ViCulture);
            SetIntCell(ws2.Cell(r2, 6), l.DurationMs);
            ws2.Cell(r2, 7).Value = l.Status;
            SetIntCell(ws2.Cell(r2, 8), l.ItemsProcessed);
            ws2.Cell(r2, 9).Value = l.Summary;

            StyleBodyRow(ws2, r2, cols2.Length);
            r2++;
        }

        return SaveWorkbookToBytes(wb);
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 7. EXCEL & PDF: BÁO CÁO DÒNG TIỀN ĐA NGUỒN, RUNWAY BI & PIPELINE HỢP ĐỒNG
    // ═══════════════════════════════════════════════════════════════════════════

    public async Task<byte[]> ExportCashflowBiWorkbookAsync(CancellationToken ct = default)
    {
        var bi = await _cashflowBi.BuildBiReportAsync(ct);
        var entries = await _db.CashflowEntries.AsNoTracking().OrderByDescending(x => x.OccurredDate).ToListAsync(ct);
        var deals = await _db.FreelanceContractDeals.AsNoTracking().OrderByDescending(x => x.UpdatedAtUtc).ToListAsync(ct);

        using var wb = new XLWorkbook();

        var ws1 = wb.Worksheets.Add("BaoCao_Thang_Runway");
        var cols1 = new (string Title, double Width)[]
        {
            ("Tháng", 14),
            ("Thu Part-time/Freelance (đ)", 24),
            ("Lãi ròng Dropship (đ)", 22),
            ("Thu nhập khác (đ)", 18),
            ("Tổng Thu (đ)", 18),
            ("Tổng Chi tiêu & Ops (đ)", 22),
            ("Dự phòng Thuế 2026 (đ)", 22),
            ("Tiết kiệm Ròng (đ)", 20),
            ("Tỷ lệ Tiết kiệm (%)", 18)
        };
        ApplyHeaderRow(ws1, cols1);
        var r1 = 2;
        foreach (var m in bi.MonthlySeries)
        {
            ws1.Cell(r1, 1).Value = m.MonthLabel;
            SetVndCell(ws1.Cell(r1, 2), m.PartTimeIncomeVnd);
            SetVndCell(ws1.Cell(r1, 3), m.DropshipNetProfitVnd);
            SetVndCell(ws1.Cell(r1, 4), m.OtherIncomeVnd);
            SetVndCell(ws1.Cell(r1, 5), m.TotalIncomeVnd);
            SetVndCell(ws1.Cell(r1, 6), m.TotalExpenseVnd);
            SetVndCell(ws1.Cell(r1, 7), m.TaxReserveVnd);
            SetVndCell(ws1.Cell(r1, 8), m.NetSavingsVnd);
            SetPercentCell(ws1.Cell(r1, 9), m.SavingsRatePct);
            StyleBodyRow(ws1, r1, cols1.Length);
            r1++;
        }

        var ws2 = wb.Worksheets.Add("DongTien_ChiTiet");
        var cols2 = new (string Title, double Width)[]
        {
            ("Mã GD", 18),
            ("Ngày phát sinh", 16),
            ("Loại", 14),
            ("Nhóm nguồn", 20),
            ("Nội dung", 36),
            ("Đối tác / Kênh", 26),
            ("Tiền tệ", 10),
            ("Số nguyên tệ", 16),
            ("Tỷ giá", 12),
            ("Quy đổi VND (đ)", 18),
            ("Thuế khấu trừ (đ)", 18),
            ("Tham chiếu", 18)
        };
        ApplyHeaderRow(ws2, cols2);
        var r2 = 2;
        foreach (var e in entries)
        {
            ws2.Cell(r2, 1).Value = e.EntryCode;
            ws2.Cell(r2, 2).Value = e.OccurredDate.ToString("dd/MM/yyyy", ViCulture);
            ws2.Cell(r2, 3).Value = e.EntryType;
            ws2.Cell(r2, 4).Value = e.SourceCategory;
            ws2.Cell(r2, 5).Value = e.Title;
            ws2.Cell(r2, 6).Value = e.Counterparty;
            ws2.Cell(r2, 7).Value = e.Currency;
            SetDecimalCell(ws2.Cell(r2, 8), e.OriginalAmount, "#,##0.##");
            SetDecimalCell(ws2.Cell(r2, 9), e.FxRateToVnd, "#,##0");
            SetVndCell(ws2.Cell(r2, 10), e.AmountVnd);
            SetVndCell(ws2.Cell(r2, 11), e.TaxWithheldVnd);
            ws2.Cell(r2, 12).Value = e.LinkedReferenceCode;
            StyleBodyRow(ws2, r2, cols2.Length);
            r2++;
        }

        var ws3 = wb.Worksheets.Add("Pipeline_HopDong_Freelance");
        var cols3 = new (string Title, double Width)[]
        {
            ("Mã HĐ", 18),
            ("Dự án", 34),
            ("Khách hàng", 24),
            ("Giai đoạn", 18),
            ("Mô hình", 14),
            ("Đơn giá", 16),
            ("Số giờ DK", 12),
            ("Giá trị HĐ (đ)", 18),
            ("Đã xuất HĐ (đ)", 18),
            ("Đã thực thu (đ)", 18),
            ("Dự phòng Thuế 7% (đ)", 20),
            ("Số Invoice", 18)
        };
        ApplyHeaderRow(ws3, cols3);
        var r3 = 2;
        foreach (var d in deals)
        {
            ws3.Cell(r3, 1).Value = d.DealCode;
            ws3.Cell(r3, 2).Value = d.ProjectTitle;
            ws3.Cell(r3, 3).Value = d.ClientName;
            ws3.Cell(r3, 4).Value = d.PipelineStage;
            ws3.Cell(r3, 5).Value = d.BillingModel;
            SetDecimalCell(ws3.Cell(r3, 6), d.HourlyOrFixedRate, "#,##0.##");
            SetDecimalCell(ws3.Cell(r3, 7), d.EstimatedHours, "0.#");
            SetVndCell(ws3.Cell(r3, 8), d.ContractValueVnd);
            SetVndCell(ws3.Cell(r3, 9), d.InvoicedAmountVnd);
            SetVndCell(ws3.Cell(r3, 10), d.PaidAmountVnd);
            SetVndCell(ws3.Cell(r3, 11), d.TaxReserve7PctVnd);
            ws3.Cell(r3, 12).Value = d.InvoiceNumber == $"INV-{d.DealCode}" ? $"{d.InvoiceNumber} (Mã nội bộ)" : d.InvoiceNumber;
            StyleBodyRow(ws3, r3, cols3.Length);
            r3++;
        }

        return SaveWorkbookToBytes(wb);
    }

    public async Task<byte[]> ExportCashflowBiPdfAsync(CancellationToken ct = default)
    {
        var bi = await _cashflowBi.BuildBiReportAsync(ct);
        var deals = await _db.FreelanceContractDeals.AsNoTracking().OrderByDescending(x => x.UpdatedAtUtc).Take(12).ToListAsync(ct);

        using var pdf = new PdfLayoutWriter(
            topLabel: "BÁO CÁO TÀI CHÍNH CÁ NHÂN & PIPELINE",
            title: "BÁO CÁO DÒNG TIỀN ĐA NGUỒN, TIẾT KIỆM RÒNG & RUNWAY BI 2026",
            subtitle: "Part-time / Freelance · Lãi ròng Dropship 1688 · Dự phòng Thuế NĐ 141/117 · Pipeline Hợp đồng",
            metaRight:
            [
                $"Runway: {bi.RunwayMonths:0.0} tháng",
                $"Ngưỡng 1 tỷ: {bi.TaxThreshold1BnPct:0.0}%"
            ],
            footerLeft: "PersonalOps Hub · Báo cáo Cashflow, Runway BI & Pipeline Hợp đồng 2026",
            badgeText: $"Runway {bi.RunwayMonths:0.0}T");

        pdf.AddKpiRow([
            ("Tổng Thu Đa Nguồn", FormatVnd(bi.TotalIncomeVnd), $"PT: {FormatVnd(bi.TotalPartTimeIncomeVnd)} | DS: {FormatVnd(bi.TotalDropshipNetProfitVnd)}", "teal"),
            ("Tiết kiệm Ròng Lũy kế", FormatVnd(bi.NetCumulativeSavingsVnd), $"TB tháng: {FormatVnd(bi.AvgMonthlyNetSavingsVnd)}", "ok"),
            ("Runway Cá nhân", $"{bi.RunwayMonths:0.0} tháng", $"Burn TB: {FormatVnd(bi.AvgMonthlyBurnVnd)}/tháng", "slate"),
            ("Dự phòng Thuế 2026", FormatVnd(bi.TotalTaxReservedVnd), $"Phải nộp: {FormatVnd(bi.EstimatedTax2026DueVnd)} ({bi.TaxReserveCoveragePct:0.#}%)", "warn")
        ]);

        pdf.AddBulletBox("KIỂM SOÁT NGƯỠNG THUẾ HKD 2026 (NĐ 141/2026)", [
            $"{FormatVnd(bi.YtdGrossRevenueVnd)} / 1.000.000.000đ ({bi.TaxThreshold1BnPct:0.0}%) — {bi.TaxThresholdStatus}"
        ], tone: bi.TaxThreshold1BnPct >= 85 ? "warn" : "teal");

        pdf.AddSectionHeading("1. Diễn biến Thu – Chi – Dự phòng Thuế & Tiết kiệm Ròng Theo Tháng");
        pdf.AddTable(
            headers: ["Tháng", "Part-time", "Dropship", "Chi phí", "Thuế 2026", "Tiết kiệm ròng", "Tỷ lệ"],
            weights: [0.9f, 1.2f, 1.2f, 1.2f, 1.1f, 1.2f, 0.8f],
            rows: bi.MonthlySeries.Select(m => (IReadOnlyList<string>)
            [
                m.MonthLabel,
                FormatVnd(m.PartTimeIncomeVnd),
                FormatVnd(m.DropshipNetProfitVnd),
                FormatVnd(m.TotalExpenseVnd),
                FormatVnd(m.TaxReserveVnd),
                FormatVnd(m.NetSavingsVnd),
                $"{m.SavingsRatePct:0.0}%"
            ]).ToList(),
            rightAlign: [false, true, true, true, true, true, true]);

        pdf.AddSectionHeading("2. Pipeline Hợp đồng Freelance & Công nợ Thực thu");
        pdf.AddTable(
            headers: ["Mã HĐ", "Dự án", "Khách hàng", "Chặng", "Giá trị HĐ", "Đã thu"],
            weights: [1.1f, 2.2f, 1.4f, 1.0f, 1.1f, 1.1f],
            rows: deals.Select(d => (IReadOnlyList<string>)
            [
                d.DealCode,
                d.ProjectTitle,
                d.ClientName,
                d.PipelineStage,
                FormatVnd(d.ContractValueVnd),
                FormatVnd(d.PaidAmountVnd)
            ]).ToList(),
            rightAlign: [false, false, false, false, true, true]);

        return pdf.Build();
    }

    public async Task<byte[]> ExportJobsPdfAsync(CancellationToken ct = default)
    {
        var jobs = await _db.ScheduledJobs.AsNoTracking().OrderBy(j => j.Id).ToListAsync(ct);
        var logs = await _db.JobExecutionLogs.AsNoTracking().OrderByDescending(l => l.StartedAt).Take(25).ToListAsync(ct);

        using var pdf = new PdfLayoutWriter(
            topLabel: "BÁO CÁO LỊCH TRÌNH & NHẬT KÝ TỰ ĐỘNG",
            title: "BÁO CÁO LỊCH TRÌNH SCHEDULED JOBS & NHẬT KÝ THỰC THI",
            subtitle: $"Tổng {jobs.Count} Jobs · {jobs.Count(j => j.IsEnabled)} Đang bật · {logs.Count} Nhật ký gần nhất",
            metaRight:
            [
                $"Jobs đang bật: {jobs.Count(j => j.IsEnabled)}/{jobs.Count}",
                $"Ngày xuất: {DateTime.UtcNow.AddHours(7):dd/MM/yyyy}"
            ],
            footerLeft: "PersonalOps Hub · Báo cáo Scheduled Jobs & Execution Audit");

        pdf.AddSectionHeading("1. Danh sách Scheduled Jobs");
        pdf.AddTable(
            headers: ["Mã Job", "Tên tác vụ", "Lịch chạy", "Trạng thái", "Lượt chạy"],
            weights: [1.3f, 2.2f, 1.2f, 0.9f, 0.8f],
            rows: jobs.Select(j => (IReadOnlyList<string>)
            [
                j.Code,
                j.Name,
                j.ScheduleCron,
                j.LastStatus,
                j.TotalRuns.ToString(ViCulture)
            ]).ToList(),
            rightAlign: [false, false, false, false, true]);

        pdf.AddSectionHeading("2. Lịch sử Thực thi Gần nhất");
        pdf.AddTable(
            headers: ["Thời điểm", "Tên Job", "Trạng thái", "Độ trễ", "Tóm tắt kết quả"],
            weights: [1.1f, 1.6f, 0.8f, 0.8f, 2.3f],
            rows: logs.Select(l => (IReadOnlyList<string>)
            [
                l.StartedAt.ToString("dd/MM HH:mm", ViCulture),
                l.JobName,
                l.Status,
                $"{l.DurationMs}ms",
                l.Summary
            ]).ToList(),
            rightAlign: [false, false, false, true, false]);

        return pdf.Build();
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // SHARED HELPERS (ClosedXML + PdfSharpCore + Data Mapping)
    // ═══════════════════════════════════════════════════════════════════════════

    private static void ApplyHeaderRow(IXLWorksheet ws, (string Title, double Width)[] columns)
    {
        ws.Row(1).Height = 26;
        for (var i = 0; i < columns.Length; i++)
        {
            var colIdx = i + 1;
            ws.Column(colIdx).Width = columns[i].Width;
            var cell = ws.Cell(1, colIdx);
            cell.Value = columns[i].Title;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml(BrandTeal);
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            cell.Style.Alignment.WrapText = true;
            cell.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            cell.Style.Border.OutsideBorderColor = XLColor.FromHtml("#0D9488");
        }
        ws.SheetView.FreezeRows(1);
    }

    private static void StyleBodyRow(IXLWorksheet ws, int rowIdx, int colCount)
    {
        for (var col = 1; col <= colCount; col++)
        {
            var cell = ws.Cell(rowIdx, col);
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            cell.Style.Alignment.WrapText = true;
            cell.Style.Border.BottomBorder = XLBorderStyleValues.Hair;
            cell.Style.Border.BottomBorderColor = XLColor.FromHtml(BrandBorder);
            if (rowIdx % 2 == 1)
            {
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml(ZebraBg);
            }
        }
    }

    private static void SetVndCell(IXLCell cell, decimal value)
    {
        cell.Value = value;
        cell.Style.NumberFormat.Format = "#,##0\"đ\"";
    }

    private static void SetPercentCell(IXLCell cell, decimal pctValue)
    {
        cell.Value = pctValue / 100m;
        cell.Style.NumberFormat.Format = "0.0%";
    }

    private static void SetDecimalCell(IXLCell cell, decimal value, string format)
    {
        cell.Value = value;
        cell.Style.NumberFormat.Format = format;
    }

    private static void SetIntCell(IXLCell cell, int value)
    {
        cell.Value = value;
        cell.Style.NumberFormat.Format = "#,##0";
    }

    private static byte[] SaveWorkbookToBytes(XLWorkbook wb)
    {
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    private static List<PlatformBenchmarkDto> GetSixPlatforms(SupplierOfferEvaluatedDto dto)
    {
        var list = dto.PlatformBenchmarks.ToList();
        if (list.Count == 5)
        {
            var tiktokPrice = dto.MarketPriceTikTokVn > 0 ? dto.MarketPriceTikTokVn : dto.TargetSalePriceVnd;
            list.Add(new PlatformBenchmarkDto
            {
                PlatformName = "Lazada VN (LazMall / Sỉ B2B)",
                RoleLabel = "Kênh dự phòng & Đấu thầu giá sỉ",
                EstimatedPriceVnd = Math.Round(tiktokPrice * 1.03m, 0, MidpointRounding.AwayFromZero),
                LeadTimeLabel = "Giao 2–4 ngày toàn quốc",
                TrustLevel = "Hoàn đơn thấp hơn 3–5%",
                Note = "Phù hợp đẩy đơn Combo > 250k và tệp khách tìm kiếm có chủ đích ít bùng COD."
            });
        }
        return list.Take(6).ToList();
    }

    private static SimulateTaxPnlRequest BuildSimRequestFromBatch(ShipmentBatchEvaluatedDto batch)
    {
        var incidentalTotal = batch.Expenses.Sum(x => x.AmountVnd);
        var hasVat = batch.Expenses.Any(x => x.HasVatInvoice);
        return new SimulateTaxPnlRequest
        {
            SkuCode = batch.SkuCode,
            ProductName = batch.ProductName,
            TaxEntityType = batch.TaxEntityType,
            HasCoFormE = batch.HasCoFormE,
            QuantityOrdered = Math.Max(1, batch.QuantityOrdered),
            QuantityDamaged = Math.Max(0, batch.QuantityDamaged),
            FactoryUnitPriceCny = batch.FactoryUnitPriceCny,
            CnyRate = batch.CnyRate,
            DomesticCnFreightVnd = batch.DomesticCnFreightVnd,
            InternationalFreightVnd = batch.InternationalFreightVnd,
            CustomsBrokerFeeVnd = batch.CustomsBrokerFeeVnd,
            ImportDutyRatePct = batch.ImportDutyRatePct,
            ImportVatRatePct = batch.ImportVatRatePct,
            ExpectedUnitSalePriceVnd = Math.Max(1m, batch.ExpectedUnitSalePriceVnd),
            PlatformFeePct = batch.PlatformFeePct,
            AdsBudgetVnd = batch.AdsBudgetVnd,
            ReturnRatePct = batch.ReturnRatePct,
            IncidentalExpensesVnd = incidentalTotal,
            IncidentalExpensesHasVat = hasVat || incidentalTotal == 0m,
            ActivityType = string.IsNullOrWhiteSpace(batch.Breakdown.ActivityType) ? "GOODS" : batch.Breakdown.ActivityType,
            IncludeForeignAdsFct = batch.Breakdown.IncludeForeignAdsFct
        };
    }

    private static string FormatVnd(decimal val)
        => $"{Math.Round(val, 0, MidpointRounding.AwayFromZero).ToString("#,##0", ViCulture)}đ";

    private static string FormatModeLabel(string mode) => mode switch
    {
        "bulk" => "Lô >500kg / Form E",
        "vn_warehouse" => "Tổng kho VN",
        _ => "Nhập lẻ Test mẫu"
    };

    private static string FormatChannelLabel(string channel) => channel switch
    {
        "ads_landing" => "Landing Page Ads",
        "shopee_search" => "Shopee Search 2026",
        _ => "TikTok Shop Affiliate 2026"
    };

    private static bool ContainsIgnoreCase(string? source, string needle)
        => !string.IsNullOrEmpty(source) && source.Contains(needle, StringComparison.OrdinalIgnoreCase);

    public byte[] BuildTableWorkbook(OpsExportTableRequest req)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("DuLieu_ManHinh");
        var cols = req.Columns;
        var rows = req.Rows ?? [];
        var specs = new (string Title, double Width)[cols.Count];
        for (int c = 0; c < cols.Count; c++)
        {
            int maxLen = cols[c].Length;
            for (int r = 0; r < Math.Min(rows.Count, 100); r++)
            {
                if (c < rows[r].Count)
                    maxLen = Math.Max(maxLen, FormatTableCell(rows[r][c]).Length);
            }
            specs[c] = (cols[c], Math.Clamp(maxLen + 5, 13, 46));
        }
        ApplyHeaderRow(ws, specs);

        for (int r = 0; r < rows.Count; r++)
        {
            var row = rows[r];
            for (int c = 0; c < cols.Count; c++)
            {
                var raw = c < row.Count ? row[c] : null;
                var cell = ws.Cell(r + 2, c + 1);
                if (raw is JsonElement je && je.ValueKind == JsonValueKind.Number && je.TryGetDecimal(out var dec))
                {
                    SetDecimalCell(cell, dec, "#,##0.##");
                }
                else if (raw is decimal d) SetDecimalCell(cell, d, "#,##0.##");
                else if (raw is double dbVal) SetDecimalCell(cell, (decimal)dbVal, "#,##0.##");
                else if (raw is int iv) SetIntCell(cell, iv);
                else if (raw is long lv) SetDecimalCell(cell, lv, "#,##0");
                else cell.Value = FormatTableCell(raw);
            }
            StyleBodyRow(ws, r + 2, cols.Count);
        }
        return SaveWorkbookToBytes(wb);
    }

    public byte[] BuildTablePdf(OpsExportTableRequest req)
    {
        var headers = req.Columns;
        var rows = (req.Rows ?? [])
            .Select(r => (IReadOnlyList<string>)Enumerable.Range(0, headers.Count)
                .Select(i => i < r.Count ? FormatTableCell(r[i]) : "")
                .ToList())
            .ToList();

        var weights = new float[headers.Count];
        for (int c = 0; c < headers.Count; c++)
        {
            int maxLen = headers[c].Length;
            for (int r = 0; r < Math.Min(rows.Count, 40); r++)
                maxLen = Math.Max(maxLen, rows[r][c].Length);
            weights[c] = Math.Clamp(maxLen / 6f, 0.7f, 2.8f);
        }

        var upperTitle = (string.IsNullOrWhiteSpace(req.Title) ? "BÁO CÁO PERSONALOPS HUB" : req.Title).ToUpper(ViCulture);
        using var pdf = new PdfLayoutWriter(
            "PERSONALOPS HUB · BÁO CÁO MÀN HÌNH CHUYÊN BIỆT",
            upperTitle,
            string.IsNullOrWhiteSpace(req.Subtitle) ? $"Tổng số bản ghi: {rows.Count}" : req.Subtitle,
            [$"Số bản ghi: {rows.Count}", $"Ngày xuất: {DateTime.UtcNow.AddHours(7):dd/MM/yyyy HH:mm}"],
            $"PersonalOps Hub — {req.Title}",
            landscape: headers.Count >= 6);

        pdf.AddTable(headers, weights, rows);
        return pdf.Build();
    }

    private static string FormatTableCell(object? raw)
    {
        if (raw is null) return "";
        if (raw is JsonElement je)
        {
            return je.ValueKind switch
            {
                JsonValueKind.Null or JsonValueKind.Undefined => "",
                JsonValueKind.String => je.GetString() ?? "",
                JsonValueKind.Number => je.TryGetInt64(out var l)
                    ? l.ToString("#,##0", ViCulture)
                    : je.TryGetDecimal(out var dec) ? dec.ToString("#,##0.##", ViCulture) : je.ToString(),
                JsonValueKind.True => "Có",
                JsonValueKind.False => "Không",
                _ => je.ToString()
            };
        }
        return Convert.ToString(raw, ViCulture) ?? "";
    }
}
