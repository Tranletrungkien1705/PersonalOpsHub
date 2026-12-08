using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ xuất báo cáo Excel (.xlsx via ClosedXML) và PDF (.pdf via QuestPDF) chuẩn Unicode tiếng Việt,
/// tương thích Windows &amp; Linux Docker container.
/// </summary>
public sealed class OpsExportService
{
    private static readonly string PdfFont = OperatingSystem.IsLinux() ? "DejaVu Sans" : "Arial";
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

    static OpsExportService()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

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

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                ConfigureA4Page(page);

                page.Header().Column(col =>
                {
                    col.Item().Background(BrandTeal).Padding(12).Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("BÁO CÁO PHÂN TÍCH SKU 360°").Bold().FontSize(14).FontColor(Colors.White);
                            left.Item().PaddingTop(2).Text($"{dto.SkuCode} · {dto.ProductName}").SemiBold().FontSize(10.5f).FontColor("#CCFBF1");
                            left.Item().PaddingTop(2).Text($"Tỷ giá: {options.CnyRate:N0}đ/¥ · {FormatModeLabel(options.Mode)} · {FormatChannelLabel(options.Channel)} · Hoàn COD: {options.ReturnRatePct:0.#}%").FontSize(8.5f).FontColor("#E2E8F0");
                        });
                        row.ConstantItem(135).AlignRight().AlignMiddle().Column(right =>
                        {
                            var badgeBg = dto.Verdict == "NÊN LÀM" ? "#059669" : dto.Verdict == "COMBO / GOM LÔ" ? "#D97706" : "#DC2626";
                            right.Item().Background(badgeBg).PaddingVertical(5).PaddingHorizontal(10).AlignCenter()
                                .Text(dto.Verdict).Bold().FontSize(10).FontColor(Colors.White);
                            if (dto.IsRedOceanTrap)
                            {
                                right.Item().PaddingTop(4).Background("#991B1B").PaddingVertical(3).PaddingHorizontal(8).AlignCenter()
                                    .Text("BẪY ĐẠI DƯƠNG ĐỎ").Bold().FontSize(7.5f).FontColor(Colors.White);
                            }
                        });
                    });
                });

                page.Content().PaddingTop(10).Column(col =>
                {
                    col.Spacing(10);

                    // Meta & Verdict Reason
                    col.Item().Border(0.75f).BorderColor(BrandBorder).Background(BrandTealSoft).Padding(8).Column(c =>
                    {
                        c.Item().Text(t =>
                        {
                            t.Span("Ngành hàng: ").Bold();
                            t.Span($"{dto.Category} ({dto.SubNiche})  |  ");
                            t.Span("Nguồn: ").Bold();
                            t.Span($"{dto.SourcePlatform} · {dto.SupplierName} ({dto.BadgeTier}, {dto.TrustScore:0.0}★)  |  ");
                            t.Span("MOQ: ").Bold();
                            t.Span($"{dto.Moq} · {dto.WeightKg:0.###} kg");
                        });
                        c.Item().PaddingTop(3).Text(t =>
                        {
                            t.Span("Kết luận hệ thống: ").Bold().FontColor(BrandTeal);
                            t.Span(dto.VerdictReason);
                        });
                    });

                    // 4 KPI Cards
                    col.Item().Row(row =>
                    {
                        row.Spacing(8);
                        RenderPdfKpiCard(row, "Giá vốn về tay (Active)", FormatVnd(dto.ActiveLandedCostVnd),
                            $"Lẻ: {FormatVnd(dto.LandedCostRetailVnd)} | Lô: {FormatVnd(dto.LandedCostBulkVnd)}", BrandTeal);
                        RenderPdfKpiCard(row, "Giá bán mục tiêu & Hệ số", FormatVnd(dto.TargetSalePriceVnd),
                            $"Hệ số x{dto.PriceMultiple:0.00} · Thị trường: {FormatVnd(dto.MarketPriceTikTokVn)}", "#0284C7");
                        RenderPdfKpiCard(row, "Lãi ròng & Biên ròng", FormatVnd(dto.NetProfitVnd),
                            $"Biên ròng: {dto.NetMarginPct:0.0}% · Biên gộp: {dto.GrossMarginPct:0.0}%",
                            dto.NetProfitVnd >= 0 ? "#059669" : "#DC2626");
                        RenderPdfKpiCard(row, "Phí sàn & Hao hụt hoàn", $"-{FormatVnd(dto.ReturnLossPerOrderVnd)}/đơn",
                            $"Phí sàn: {dto.PlatformFeePctApplied:0.#}% + {FormatVnd(dto.FixedOrderFeeVnd)}", "#D97706");
                    });

                    // Section 1: 6-Platform Comparison
                    col.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("1. Bảng Đối chiếu 6 Sàn TMĐT & Nguồn hàng").Bold().FontSize(11).FontColor(BrandTeal);
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.8f);
                                c.RelativeColumn(1.4f);
                                c.RelativeColumn(1.1f);
                                c.RelativeColumn(1.2f);
                                c.RelativeColumn(2.4f);
                            });
                            RenderTableHeader(table, "Nền tảng", "Vai trò", "Giá ước tính", "Thời gian & Tin cậy", "Ghi chú");
                            for (var i = 0; i < sixPlatforms.Count; i++)
                            {
                                var p = sixPlatforms[i];
                                var bg = i % 2 == 1 ? ZebraBg : WhiteBg;
                                RenderTableCell(table, p.PlatformName, bg, bold: true);
                                RenderTableCell(table, p.RoleLabel, bg);
                                RenderTableCell(table, FormatVnd(p.EstimatedPriceVnd), bg, alignRight: true, bold: true);
                                RenderTableCell(table, $"{p.LeadTimeLabel}\n{p.TrustLevel}", bg);
                                RenderTableCell(table, p.Note, bg);
                            }
                        });
                    });

                    // Section 2: 4 P&L Scenarios
                    col.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("2. Ma trận 4 Kịch bản P&L (Bán lẻ · Combo · Lô C/O Form E · B2B)").Bold().FontSize(11).FontColor(BrandTeal);
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(2.0f);
                                c.RelativeColumn(0.7f);
                                c.RelativeColumn(1.1f);
                                c.RelativeColumn(1.1f);
                                c.RelativeColumn(1.2f);
                                c.RelativeColumn(1.1f);
                                c.RelativeColumn(1.1f);
                            });
                            RenderTableHeader(table, "Kịch bản", "SL", "Giá vốn/sp", "Doanh thu/đơn", "Phí & Ads + Hoàn", "Lãi ròng/đơn", "Biên / Kết luận");
                            for (var i = 0; i < ma.Scenarios.Count; i++)
                            {
                                var s = ma.Scenarios[i];
                                var bg = i % 2 == 1 ? ZebraBg : WhiteBg;
                                RenderTableCell(table, $"{s.Title}\n{s.KeyInsight}", bg);
                                RenderTableCell(table, s.PackSize.ToString(ViCulture), bg, alignRight: true);
                                RenderTableCell(table, FormatVnd(s.UnitLandedCostVnd), bg, alignRight: true);
                                RenderTableCell(table, FormatVnd(s.SalePriceVnd), bg, alignRight: true);
                                RenderTableCell(table, FormatVnd(s.PlatformAndAdsCostVnd + s.ReturnLossVnd), bg, alignRight: true);
                                RenderTableCell(table, FormatVnd(s.NetProfitPerOrderVnd), bg, alignRight: true, bold: true,
                                    color: s.NetProfitPerOrderVnd >= 0 ? "#059669" : "#DC2626");
                                RenderTableCell(table, $"{s.NetMarginPct:0.0}%\n{s.Verdict}", bg, bold: true);
                            }
                        });
                    });

                    // Section 3: Named VN Competitors
                    col.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("3. Đối thủ Định danh tại Thị trường Việt Nam").Bold().FontSize(11).FontColor(BrandTeal);
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(1.3f);
                                c.RelativeColumn(1.2f);
                                c.RelativeColumn(1.8f);
                                c.RelativeColumn(2.0f);
                            });
                            RenderTableHeader(table, "Đối thủ & Kênh", "Dải giá & Quy cách", "Sức cầu/tháng", "Điểm mạnh đối thủ", "Khe hở để đánh thắng");
                            for (var i = 0; i < ma.Competitors.Count; i++)
                            {
                                var comp = ma.Competitors[i];
                                var bg = i % 2 == 1 ? ZebraBg : WhiteBg;
                                RenderTableCell(table, $"{comp.CompetitorName}\n({comp.Channel})", bg, bold: true);
                                RenderTableCell(table, $"{comp.PriceRangeLabel}\nQuy cách: {comp.TypicalPackSize}", bg);
                                RenderTableCell(table, comp.MonthlyDemandSignal, bg);
                                RenderTableCell(table, comp.EdgeOverUs, bg);
                                RenderTableCell(table, comp.WeaknessToExploit, bg);
                            }
                        });
                    });

                    // Section 4: Bull/Bear & 1-2 Star Pain Points
                    col.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("4. Phản biện Bull / Bear & Điểm nghẽn Đánh giá 1–2★").Bold().FontSize(11).FontColor(BrandTeal);
                        sec.Item().Row(row =>
                        {
                            row.Spacing(8);
                            row.RelativeItem().Border(0.75f).BorderColor("#BBF7D0").Background("#F0FDF4").Padding(8).Column(b =>
                            {
                                b.Item().Text("KỊCH BẢN TÍCH CỰC (BULL CASE)").Bold().FontSize(9).FontColor("#065F46");
                                foreach (var pt in ma.BullCase)
                                {
                                    b.Item().PaddingTop(3).Text($"• {pt}").FontSize(8.8f);
                                }
                                if (!string.IsNullOrWhiteSpace(ma.GoCriteria))
                                {
                                    b.Item().PaddingTop(4).Text($"Tiêu chí Go: {ma.GoCriteria}").SemiBold().FontSize(8.5f).FontColor("#047857");
                                }
                            });
                            row.RelativeItem().Border(0.75f).BorderColor("#FECACA").Background("#FEF2F2").Padding(8).Column(b =>
                            {
                                b.Item().Text("RỦI RO CẦN CHẶN (BEAR CASE)").Bold().FontSize(9).FontColor("#991B1B");
                                foreach (var pt in ma.BearCase)
                                {
                                    b.Item().PaddingTop(3).Text($"• {pt}").FontSize(8.8f);
                                }
                                if (!string.IsNullOrWhiteSpace(ma.StopLossCriteria))
                                {
                                    b.Item().PaddingTop(4).Text($"Cắt lỗ: {ma.StopLossCriteria}").SemiBold().FontSize(8.5f).FontColor("#B91C1C");
                                }
                            });
                        });

                        if (ma.BuyerPainPoints.Count > 0)
                        {
                            sec.Item().PaddingTop(6).Table(table =>
                            {
                                table.ColumnsDefinition(c =>
                                {
                                    c.RelativeColumn(2.1f);
                                    c.RelativeColumn(1.1f);
                                    c.RelativeColumn(2.4f);
                                });
                                RenderTableHeader(table, "Phàn nàn 1–2★ thực tế của khách VN", "Tần suất", "Giải pháp phản công thắng đối thủ");
                                for (var i = 0; i < ma.BuyerPainPoints.Count; i++)
                                {
                                    var pp = ma.BuyerPainPoints[i];
                                    var bg = i % 2 == 1 ? ZebraBg : WhiteBg;
                                    RenderTableCell(table, pp.Complaint, bg);
                                    RenderTableCell(table, pp.FrequencyLabel, bg, bold: true);
                                    RenderTableCell(table, pp.WinningCounterMove, bg);
                                }
                            });
                        }
                    });

                    // Section 5: Compliance / HS Code / 2026 Platform Fees
                    col.Item().Border(0.75f).BorderColor(BrandBorder).Padding(8).Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("5. Pháp lý Nhập khẩu, HS Code, QCVN & Biểu phí Sàn 2026").Bold().FontSize(11).FontColor(BrandTeal);
                        sec.Item().Text(t => { t.Span("• HS Code tham chiếu: ").Bold(); t.Span(ma.ComplianceOps.HsCodeHint); });
                        sec.Item().PaddingTop(2).Text(t => { t.Span("• Thuế NK MFN vs C/O Form E: ").Bold(); t.Span(ma.ComplianceOps.ImportDutyMfnVsFormE); });
                        sec.Item().PaddingTop(2).Text(t => { t.Span("• Kiểm tra chuyên ngành QCVN: ").Bold(); t.Span(ma.ComplianceOps.SpecializedInspection); });
                        sec.Item().PaddingTop(2).Text(t => { t.Span("• Phí Shopee 2026: ").Bold(); t.Span(ma.ComplianceOps.ShopeeFee2026); });
                        sec.Item().PaddingTop(2).Text(t => { t.Span("• Phí TikTok Shop 2026: ").Bold(); t.Span(ma.ComplianceOps.TikTokFee2026); });
                        sec.Item().PaddingTop(2).Text(t => { t.Span("• Phí Lazada 2026: ").Bold(); t.Span(ma.ComplianceOps.LazadaFee2026); });
                        sec.Item().PaddingTop(2).Text(t => { t.Span("• Dải hoàn COD đặc trưng: ").Bold(); t.Span($"{ma.ComplianceOps.TypicalCodReturnBand} | {ma.ComplianceOps.PackagingAndWarrantyNote}"); });
                    });

                    // Section 6: Cost-Down Strategy & Combo
                    col.Item().Border(0.75f).BorderColor(BrandBorder).Background(BrandTealSoft).Padding(8).Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("6. Chiến lược Cost-Down, Combo B2B & Tìm nguồn 1688").Bold().FontSize(11).FontColor(BrandTeal);
                        sec.Item().Text(t => { t.Span("• Chiến lược hạ giá vốn: ").Bold(); t.Span(string.IsNullOrWhiteSpace(dto.CostDownStrategy) ? "Đàm phán OEM trắng bỏ hộp màu, gom lô >500kg C/O Form E." : dto.CostDownStrategy); });
                        sec.Item().PaddingTop(2).Text(t => { t.Span("• Ý tưởng Combo / B2B: ").Bold(); t.Span(string.IsNullOrWhiteSpace(dto.ComboIdea) ? "Ghép Combo 2–3 món cùng xưởng nâng AOV > 250.000đ." : dto.ComboIdea); });
                        sec.Item().PaddingTop(2).Text(t => { t.Span("• Từ khóa 1688: ").Bold(); t.Span(string.IsNullOrWhiteSpace(dto.SearchKeywordCn) ? "—" : dto.SearchKeywordCn); });
                        if (!string.IsNullOrWhiteSpace(dto.Notes))
                        {
                            sec.Item().PaddingTop(2).Text(t => { t.Span("• Ghi chú kiểm định: ").Bold(); t.Span(dto.Notes); });
                        }
                    });
                });

                RenderPdfFooter(page, "PersonalOps Hub · Báo cáo Phân tích SKU 360°");
            });
        });

        return doc.GeneratePdf();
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

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                ConfigureA4Page(page);

                page.Header().Column(col =>
                {
                    col.Item().Background(BrandTeal).Padding(12).Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("PHIẾU QUYẾT TOÁN LÔ HÀNG, P&L 7 CHẾ ĐỘ THUẾ 2026 & BÚT TOÁN KÉP").Bold().FontSize(12.5f).FontColor(Colors.White);
                            left.Item().PaddingTop(2).Text($"{batch.BatchCode} · {batch.SkuCode} · {batch.ProductName}").SemiBold().FontSize(10).FontColor("#CCFBF1");
                            left.Item().PaddingTop(2).Text($"NCC: {batch.SupplierName} · HS Code: {batch.HsCode} · {batch.ImportMode} · Chặng {batch.CurrentStage}/7").FontSize(8.5f).FontColor("#E2E8F0");
                        });
                        row.ConstantItem(130).AlignRight().AlignMiddle().Column(right =>
                        {
                            var coBg = batch.HasCoFormE ? "#059669" : "#64748B";
                            right.Item().Background(coBg).PaddingVertical(4).PaddingHorizontal(8).AlignCenter()
                                .Text(batch.HasCoFormE ? "C/O Form E · NK 0%" : "MFN · Không C/O").Bold().FontSize(8.5f).FontColor(Colors.White);
                            var slaBg = batch.SlaStatus == "Quá hạn" ? "#DC2626" : batch.SlaStatus == "Sắp đến hạn" ? "#D97706" : "#0284C7";
                            right.Item().PaddingTop(4).Background(slaBg).PaddingVertical(3).PaddingHorizontal(8).AlignCenter()
                                .Text($"SLA: {batch.SlaStatus}").Bold().FontSize(8f).FontColor(Colors.White);
                        });
                    });
                });

                page.Content().PaddingTop(10).Column(col =>
                {
                    col.Spacing(10);

                    // Meta bar
                    col.Item().Border(0.75f).BorderColor(BrandBorder).Background(BrandTealSoft).Padding(8).Column(c =>
                    {
                        c.Item().Text(t =>
                        {
                            t.Span("Chế độ thuế áp dụng: ").Bold().FontColor(BrandTeal);
                            t.Span($"{bd.TaxRegimeLabel} ({bd.TaxLawReference})");
                        });
                        c.Item().PaddingTop(2).Text(t =>
                        {
                            t.Span("Sản lượng lô: ").Bold();
                            t.Span($"Đặt {batch.QuantityOrdered:N0} · Thực nhập {batch.QuantityReceived:N0} · Đã bán {batch.QuantitySold:N0} · Lỗi {batch.QuantityDamaged:N0} · Tồn khả dụng {batch.StockAvailable:N0} sp");
                        });
                    });

                    // 4 KPI Cards
                    col.Item().Row(row =>
                    {
                        row.Spacing(8);
                        RenderPdfKpiCard(row, "Tổng vốn Landed Cost", FormatVnd(bd.TotalLandedBatchCostVnd),
                            $"Giá vốn/sp: {FormatVnd(bd.LandedCostPerUnitVnd)} ({bd.SellableUnits:N0} sp bán được)", BrandTeal);
                        RenderPdfKpiCard(row, "Doanh thu dự kiến", FormatVnd(bd.ProjectedRevenueVnd),
                            $"Giá bán: {FormatVnd(batch.ExpectedUnitSalePriceVnd)}/sp · Đã thu: {FormatVnd(bd.RealizedRevenueVnd)}", "#0284C7");
                        RenderPdfKpiCard(row, "Tổng thuế phải nộp", FormatVnd(bd.TotalTaxPayableVnd),
                            $"Tiết kiệm C/O Form E: {FormatVnd(bd.CoFormEDutySavingsVnd)}", "#D97706");
                        RenderPdfKpiCard(row, "Lãi ròng sau thuế", FormatVnd(bd.NetProfitAfterTaxVnd),
                            $"Biên ròng: {bd.NetMarginAfterTaxPct:0.0}% · ROI: {bd.RoiPct:0.0}% · Hòa vốn: {bd.BreakEvenUnits:N0} sp",
                            bd.NetProfitAfterTaxVnd >= 0 ? "#059669" : "#DC2626");
                    });

                    // Section 1: Waterfall P&L
                    col.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("1. Cấu trúc Giá vốn Landed Cost, Thuế & Waterfall P&L").Bold().FontSize(11).FontColor(BrandTeal);
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(2.4f);
                                c.RelativeColumn(1.2f);
                                c.RelativeColumn(2.4f);
                                c.RelativeColumn(1.2f);
                            });
                            RenderTableHeader(table, "Khoản mục Giá vốn & Nhập khẩu", "Số tiền (đ)", "Khoản mục Doanh thu, Chi phí & Thuế", "Số tiền (đ)");

                            var rows = new (string LLabel, decimal LVal, string RLabel, decimal RVal)[]
                            {
                                ($"Tiền hàng xưởng ({batch.QuantityOrdered:N0} × ¥{batch.FactoryUnitPriceCny:0.##})", bd.FactoryTotalVnd, "Doanh thu dự kiến (gồm VAT)", bd.ProjectedRevenueVnd),
                                ("Cước nội địa TQ + Quốc tế", bd.DomesticCnFreightVnd + bd.InternationalFreightVnd, "Doanh thu thuần (ex-VAT)", bd.NetRevenueExVatVnd),
                                ("Trị giá CIF tính thuế", bd.CifValueVnd, "Giá vốn hàng bán (COGS ex-VAT)", bd.CogsExVatVnd),
                                ($"Thuế NK ({(batch.HasCoFormE ? "0% C/O Form E" : $"{batch.ImportDutyRatePct:0.#}%")})", bd.ImportDutyVnd, $"Phí sàn TMĐT ({batch.PlatformFeePct:0.#}%)", bd.PlatformFeeVnd),
                                ($"Thuế GTGT khâu NK ({batch.ImportVatRatePct:0.#}%)", bd.ImportVatVnd, "Ngân sách Quảng cáo / Affiliate", bd.AdsCostVnd),
                                ("Dịch vụ hải quan & Phát sinh", bd.CustomsBrokerFeeVnd + bd.TotalIncidentalExpensesVnd, $"Hao hụt hoàn COD ({batch.ReturnRatePct:0.#}%)", bd.CodReturnLossVnd),
                                ("Tổng vốn Landed cả lô", bd.TotalLandedBatchCostVnd, "VAT phải nộp & Thuế TNDN/TNCN", bd.NetVatPayableVnd + bd.IncomeTaxVnd)
                            };

                            for (var i = 0; i < rows.Length; i++)
                            {
                                var item = rows[i];
                                var bg = i == rows.Length - 1 ? BrandTealSoft : (i % 2 == 1 ? ZebraBg : WhiteBg);
                                RenderTableCell(table, item.LLabel, bg, bold: i == rows.Length - 1);
                                RenderTableCell(table, FormatVnd(item.LVal), bg, alignRight: true, bold: true);
                                RenderTableCell(table, item.RLabel, bg, bold: i == rows.Length - 1);
                                RenderTableCell(table, FormatVnd(item.RVal), bg, alignRight: true, bold: true);
                            }
                        });
                    });

                    // Section 2: 7 Tax Regimes Comparison
                    col.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("2. Bảng Đối chiếu 7 Chế độ Thuế Việt Nam 2026 (Cùng Lô hàng)").Bold().FontSize(11).FontColor(BrandTeal);
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(2.4f);
                                c.RelativeColumn(0.9f);
                                c.RelativeColumn(1.1f);
                                c.RelativeColumn(1.1f);
                                c.RelativeColumn(1.2f);
                                c.RelativeColumn(0.8f);
                            });
                            RenderTableHeader(table, "Chế độ thuế 2026", "Khấu trừ VAT", "VAT nộp", "TNDN/TNCN", "Lãi ròng sau thuế", "Biên");
                            for (var i = 0; i < cmp.Regimes.Count; i++)
                            {
                                var reg = cmp.Regimes[i];
                                var rbd = reg.Breakdown;
                                var bg = reg.IsHighestNetProfit ? "#ECFDF5" : (i % 2 == 1 ? ZebraBg : WhiteBg);
                                var label = reg.IsHighestNetProfit ? $"{reg.RegimeName} [TỐI ƯU]" : reg.RegimeName;
                                RenderTableCell(table, $"{label}\n{reg.LawCitation}", bg, bold: reg.IsHighestNetProfit);
                                RenderTableCell(table, reg.VatDeductionEligible ? "Có" : "Không", bg);
                                RenderTableCell(table, FormatVnd(rbd.NetVatPayableVnd), bg, alignRight: true);
                                RenderTableCell(table, FormatVnd(rbd.IncomeTaxVnd), bg, alignRight: true);
                                RenderTableCell(table, FormatVnd(rbd.NetProfitAfterTaxVnd), bg, alignRight: true, bold: true,
                                    color: rbd.NetProfitAfterTaxVnd >= 0 ? "#059669" : "#DC2626");
                                RenderTableCell(table, $"{rbd.NetMarginAfterTaxPct:0.0}%", bg, alignRight: true, bold: true);
                            }
                        });
                    });

                    // Section 3: 7 Double-Entry Accounting Journal Entries (TT 133/200)
                    col.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("3. 7 Bút toán Kế toán kép Chuẩn Thông tư 133 / 200").Bold().FontSize(11).FontColor(BrandTeal);
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.3f);
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(0.9f);
                                c.RelativeColumn(0.9f);
                                c.RelativeColumn(2.6f);
                                c.RelativeColumn(1.1f);
                            });
                            RenderTableHeader(table, "Chứng từ", "Chặng hạch toán", "TK Nợ", "TK Có", "Diễn giải nghiệp vụ", "Số tiền (đ)");
                            for (var i = 0; i < batch.AccountingEntries.Count; i++)
                            {
                                var e = batch.AccountingEntries[i];
                                var bg = i % 2 == 1 ? ZebraBg : WhiteBg;
                                RenderTableCell(table, e.VoucherCode, bg, bold: true);
                                RenderTableCell(table, e.StageLabel, bg);
                                RenderTableCell(table, e.DebitAccount, bg, bold: true, color: "#0284C7");
                                RenderTableCell(table, e.CreditAccount, bg, bold: true, color: "#0F766E");
                                RenderTableCell(table, e.Description, bg);
                                RenderTableCell(table, FormatVnd(e.AmountVnd), bg, alignRight: true, bold: true);
                            }
                        });
                    });

                    // Section 4: Workflow Stages & Expenses/Movements Summary
                    col.Item().Row(row =>
                    {
                        row.Spacing(8);
                        row.RelativeItem().Border(0.75f).BorderColor(BrandBorder).Padding(8).Column(c =>
                        {
                            c.Item().Text("4. Tiến độ 7 Chặng & Tọa độ Tuyến").Bold().FontSize(10).FontColor(BrandTeal);
                            foreach (var st in batch.WorkflowStages)
                            {
                                c.Item().PaddingTop(2).Text($"Bước {st.Stage}: {st.Title} [{st.Status}] · {st.ActionSummary}").FontSize(8.5f);
                            }
                        });
                        row.RelativeItem().Border(0.75f).BorderColor(BrandBorder).Padding(8).Column(c =>
                        {
                            c.Item().Text("5. Chi phí Phát sinh & Nhật ký Kho MiniWMS").Bold().FontSize(10).FontColor(BrandTeal);
                            if (batch.Expenses.Count == 0)
                            {
                                c.Item().PaddingTop(2).Text("• Không có chi phí phát sinh thêm.").FontSize(8.5f);
                            }
                            else
                            {
                                foreach (var exp in batch.Expenses.Take(6))
                                {
                                    c.Item().PaddingTop(2).Text($"• {exp.ExpenseType}: {FormatVnd(exp.AmountVnd)} ({(exp.HasVatInvoice ? "Có VAT" : "Không VAT")})").FontSize(8.5f);
                                }
                            }
                            foreach (var mov in batch.Movements.Take(6))
                            {
                                c.Item().PaddingTop(2).Text($"• [{mov.MovementType}] {mov.Quantity:N0} sp tại {mov.WarehouseName} ({mov.MovedAtUtc:dd/MM})").FontSize(8.5f);
                            }
                        });
                    });
                });

                RenderPdfFooter(page, "PersonalOps Hub · Phiếu Quyết toán Lô hàng & Thuế 2026");
            });
        });

        return doc.GeneratePdf();
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 5. PDF: SỔ TAY 12 PLAYBOOK NGHIỆP VỤ, THUẾ 2026 & ĐỐI CHIẾU PHÁP LÝ
    // ═══════════════════════════════════════════════════════════════════════════

    public byte[] ExportPlaybooksLawPdf()
    {
        var resp = _ledger.GetTaxPlaybooks();

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                ConfigureA4Page(page);

                page.Header().Column(col =>
                {
                    col.Item().Background(BrandTeal).Padding(12).Row(row =>
                    {
                        row.RelativeItem().Column(left =>
                        {
                            left.Item().Text("SỔ TAY 12 PLAYBOOK NGHIỆP VỤ, THUẾ 2026 & ĐỐI CHIẾU PHÁP LÝ TMĐT VIỆT NAM").Bold().FontSize(12.5f).FontColor(Colors.White);
                            left.Item().PaddingTop(2).Text($"Tổng hợp {resp.Total} Playbook chuẩn hóa theo Nghị định 141/2026, NĐ 117/2025, NĐ 70/2025, Luật Thuế TNDN/GTGT & Thông tư 133/200/88").FontSize(8.5f).FontColor("#CCFBF1");
                        });
                        row.ConstantItem(115).AlignRight().AlignMiddle().Text($"Ngày xuất:\n{DateTime.UtcNow.AddHours(7):dd/MM/yyyy}").FontSize(8.5f).FontColor(Colors.White);
                    });
                });

                page.Content().PaddingTop(10).Column(col =>
                {
                    col.Spacing(10);

                    // Index Table
                    col.Item().Column(sec =>
                    {
                        sec.Item().PaddingBottom(4).Text("Mục lục Tổng hợp 12 Playbook Nghiệp vụ & Pháp lý 2026").Bold().FontSize(11).FontColor(BrandTeal);
                        sec.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(1.0f);
                                c.RelativeColumn(1.5f);
                                c.RelativeColumn(3.0f);
                                c.RelativeColumn(2.0f);
                            });
                            RenderTableHeader(table, "Mã PB", "Lĩnh vực", "Tiêu đề Playbook", "Công thức / Quy tắc nhanh");
                            for (var i = 0; i < resp.Playbooks.Count; i++)
                            {
                                var pb = resp.Playbooks[i];
                                var bg = i % 2 == 1 ? ZebraBg : WhiteBg;
                                RenderTableCell(table, pb.Code, bg, bold: true, color: BrandTeal);
                                RenderTableCell(table, pb.Domain, bg);
                                RenderTableCell(table, pb.Title, bg, bold: true);
                                RenderTableCell(table, pb.QuickFormulaOrRule, bg);
                            }
                        });
                    });

                    // Full Playbooks Detail
                    foreach (var pb in resp.Playbooks)
                    {
                        col.Item().Border(0.75f).BorderColor(BrandBorder).Padding(10).Column(card =>
                        {
                            card.Spacing(5);

                            card.Item().Background(BrandTealSoft).Padding(7).Column(head =>
                            {
                                head.Item().Text($"{pb.Code} · {pb.Domain}").Bold().FontSize(9).FontColor(BrandTeal);
                                head.Item().PaddingTop(1).Text(pb.Title).Bold().FontSize(10.5f).FontColor(SlateDark);
                                head.Item().PaddingTop(2).Text(pb.Summary).FontSize(8.8f).FontColor(SlateMuted);
                            });

                            if (pb.LegalCitations.Count > 0)
                            {
                                card.Item().Text(t =>
                                {
                                    t.DefaultTextStyle(s => s.FontSize(8.8f));
                                    t.Span("Căn cứ pháp lý: ").Bold().FontColor("#0284C7");
                                    t.Span(string.Join(" | ", pb.LegalCitations));
                                });
                            }

                            if (!string.IsNullOrWhiteSpace(pb.QuickFormulaOrRule))
                            {
                                card.Item().Border(0.5f).BorderColor("#6EE7B7").Background("#ECFDF5").Padding(6).Text(t =>
                                {
                                    t.DefaultTextStyle(s => s.FontSize(8.8f));
                                    t.Span("Quy tắc cốt lõi: ").Bold().FontColor("#065F46");
                                    t.Span(pb.QuickFormulaOrRule).SemiBold().FontColor("#064E3B");
                                });
                            }

                            foreach (var st in pb.Steps)
                            {
                                card.Item().BorderBottom(0.5f).BorderColor("#E2E8F0").PaddingBottom(4).Column(s =>
                                {
                                    s.Item().Text(t =>
                                    {
                                        t.DefaultTextStyle(x => x.FontSize(9f));
                                        t.Span($"Bước {st.StepOrder}: {st.Title} ").Bold();
                                        if (!string.IsNullOrWhiteSpace(st.LawReference))
                                        {
                                            t.Span($"[{st.LawReference}]").SemiBold().FontColor("#0284C7");
                                        }
                                    });
                                    s.Item().PaddingTop(1).Text(st.Explanation).FontSize(8.6f);
                                    if (!string.IsNullOrWhiteSpace(st.PracticalExample))
                                    {
                                        s.Item().PaddingTop(1).Text($"Ví dụ thực tế: {st.PracticalExample}").Italic().FontSize(8.4f).FontColor(SlateMuted);
                                    }
                                });
                            }

                            if (pb.CommonPitfalls.Count > 0)
                            {
                                card.Item().Background("#FEF2F2").Border(0.5f).BorderColor("#FECACA").Padding(6).Column(pit =>
                                {
                                    pit.Item().Text("Bẫy dễ bị phạt / Sai sót thường gặp:").Bold().FontSize(8.8f).FontColor("#991B1B");
                                    foreach (var p in pb.CommonPitfalls)
                                    {
                                        pit.Item().PaddingTop(1).Text($"• {p}").FontSize(8.4f).FontColor("#7F1D1D");
                                    }
                                });
                            }
                        });
                    }
                });

                RenderPdfFooter(page, "PersonalOps Hub · Sổ tay 12 Playbook Nghiệp vụ & Pháp lý TMĐT 2026");
            });
        });

        return doc.GeneratePdf();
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
            ws3.Cell(r3, 12).Value = d.InvoiceNumber;
            StyleBodyRow(ws3, r3, cols3.Length);
            r3++;
        }

        return SaveWorkbookToBytes(wb);
    }

    public async Task<byte[]> ExportCashflowBiPdfAsync(CancellationToken ct = default)
    {
        var bi = await _cashflowBi.BuildBiReportAsync(ct);
        var deals = await _db.FreelanceContractDeals.AsNoTracking().OrderByDescending(x => x.UpdatedAtUtc).Take(12).ToListAsync(ct);

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                ConfigureA4Page(page);

                page.Header().Background(BrandTeal).Padding(12).Row(row =>
                {
                    row.RelativeItem().Column(left =>
                    {
                        left.Item().Text("BÁO CÁO DÒNG TIỀN ĐA NGUỒN, TIẾT KIỆM RÒNG & RUNWAY BI 2026").Bold().FontSize(13).FontColor(Colors.White);
                        left.Item().PaddingTop(2).Text("Part-time / Freelance · Lãi ròng Dropship 1688 · Dự phòng Thuế NĐ141/NĐ117 · Pipeline Hợp đồng")
                            .FontSize(8.5f).FontColor("#CCFBF1");
                    });
                    row.ConstantItem(130).AlignRight().AlignMiddle().Column(right =>
                    {
                        right.Item().Text($"Runway: {bi.RunwayMonths:0.0} tháng").Bold().FontSize(10.5f).FontColor(Colors.White);
                        right.Item().Text($"Ngưỡng 1 tỷ: {bi.TaxThreshold1BnPct:0.0}%").FontSize(8.5f).FontColor("#CCFBF1");
                    });
                });

                page.Content().PaddingTop(10).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Row(row =>
                    {
                        row.Spacing(8);
                        RenderPdfKpiCard(row, "Tổng Thu Đa Nguồn", FormatVnd(bi.TotalIncomeVnd),
                            $"Part-time: {FormatVnd(bi.TotalPartTimeIncomeVnd)} | Dropship: {FormatVnd(bi.TotalDropshipNetProfitVnd)}", BrandTeal);
                        RenderPdfKpiCard(row, "Tiết kiệm Ròng Lũy kế", FormatVnd(bi.NetCumulativeSavingsVnd),
                            $"TB tháng: {FormatVnd(bi.AvgMonthlyNetSavingsVnd)}", "#059669");
                        RenderPdfKpiCard(row, "Runway Cá nhân", $"{bi.RunwayMonths:0.0} tháng",
                            $"Burn TB: {FormatVnd(bi.AvgMonthlyBurnVnd)}/tháng", "#0284C7");
                        RenderPdfKpiCard(row, "Dự phòng Thuế 2026", FormatVnd(bi.TotalTaxReservedVnd),
                            $"Ước tính phải nộp: {FormatVnd(bi.EstimatedTax2026DueVnd)} ({bi.TaxReserveCoveragePct:0.#}%)", "#D97706");
                    });

                    col.Item().Border(0.75f).BorderColor(BrandBorder).Background(BrandTealSoft).Padding(8).Column(c =>
                    {
                        c.Item().Text(t =>
                        {
                            t.Span("Kiểm soát Ngưỡng Thuế HKD 2026 (NĐ 141/2026): ").Bold().FontColor(BrandTeal);
                            t.Span($"{FormatVnd(bi.YtdGrossRevenueVnd)} / 1.000.000.000đ ({bi.TaxThreshold1BnPct:0.0}%) — {bi.TaxThresholdStatus}");
                        });
                    });

                    col.Item().Text("1. Diễn biến Thu – Chi – Dự phòng Thuế & Tiết kiệm Ròng Theo Tháng").Bold().FontSize(10.5f).FontColor(BrandTeal);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(55);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(1.2f);
                            c.RelativeColumn(1.1f);
                            c.RelativeColumn(1.2f);
                            c.ConstantColumn(55);
                        });
                        RenderTableHeader(table, "Tháng", "Part-time", "Dropship", "Chi phí", "Thuế 2026", "Tiết kiệm ròng", "Tỷ lệ");
                        for (var i = 0; i < bi.MonthlySeries.Count; i++)
                        {
                            var m = bi.MonthlySeries[i];
                            var bg = i % 2 == 1 ? ZebraBg : WhiteBg;
                            RenderTableCell(table, m.MonthLabel, bg, bold: true);
                            RenderTableCell(table, FormatVnd(m.PartTimeIncomeVnd), bg, alignRight: true);
                            RenderTableCell(table, FormatVnd(m.DropshipNetProfitVnd), bg, alignRight: true);
                            RenderTableCell(table, FormatVnd(m.TotalExpenseVnd), bg, alignRight: true);
                            RenderTableCell(table, FormatVnd(m.TaxReserveVnd), bg, alignRight: true);
                            RenderTableCell(table, FormatVnd(m.NetSavingsVnd), bg, alignRight: true, bold: true, color: m.NetSavingsVnd >= 0 ? "#059669" : "#DC2626");
                            RenderTableCell(table, $"{m.SavingsRatePct:0.0}%", bg, alignRight: true);
                        }
                    });

                    col.Item().Text("2. Pipeline Hợp đồng Freelance & Công nợ Thực thu").Bold().FontSize(10.5f).FontColor(BrandTeal);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(80);
                            c.RelativeColumn(2.1f);
                            c.RelativeColumn(1.4f);
                            c.ConstantColumn(80);
                            c.ConstantColumn(82);
                            c.ConstantColumn(82);
                        });
                        RenderTableHeader(table, "Mã HĐ", "Dự án", "Khách hàng", "Chặng", "Giá trị HĐ", "Đã thu");
                        for (var i = 0; i < deals.Count; i++)
                        {
                            var d = deals[i];
                            var bg = i % 2 == 1 ? ZebraBg : WhiteBg;
                            RenderTableCell(table, d.DealCode, bg, bold: true);
                            RenderTableCell(table, d.ProjectTitle, bg);
                            RenderTableCell(table, d.ClientName, bg);
                            RenderTableCell(table, d.PipelineStage, bg, bold: true);
                            RenderTableCell(table, FormatVnd(d.ContractValueVnd), bg, alignRight: true);
                            RenderTableCell(table, FormatVnd(d.PaidAmountVnd), bg, alignRight: true, color: "#059669");
                        }
                    });
                });

                RenderPdfFooter(page, "PersonalOps Hub · Báo cáo Cashflow, Runway BI & Pipeline Hợp đồng 2026");
            });
        });

        return doc.GeneratePdf();
    }

    public async Task<byte[]> ExportJobsPdfAsync(CancellationToken ct = default)
    {
        var jobs = await _db.ScheduledJobs.AsNoTracking().OrderBy(j => j.Id).ToListAsync(ct);
        var logs = await _db.JobExecutionLogs.AsNoTracking().OrderByDescending(l => l.StartedAt).Take(25).ToListAsync(ct);

        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                ConfigureA4Page(page);
                page.Header().Background(BrandTeal).Padding(12).Column(col =>
                {
                    col.Item().Text("BÁO CÁO LỊCH TRÌNH SCHEDULED JOBS & NHẬT KÝ THỰC THI").Bold().FontSize(13).FontColor(Colors.White);
                    col.Item().PaddingTop(2).Text($"Tổng {jobs.Count} Jobs · {jobs.Count(j => j.IsEnabled)} Đang bật · {logs.Count} Nhật ký gần nhất")
                        .FontSize(8.5f).FontColor("#CCFBF1");
                });

                page.Content().PaddingTop(10).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Text("1. Danh sách Scheduled Jobs").Bold().FontSize(10.5f).FontColor(BrandTeal);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(95);
                            c.RelativeColumn(2f);
                            c.ConstantColumn(85);
                            c.ConstantColumn(65);
                            c.ConstantColumn(60);
                        });
                        RenderTableHeader(table, "Mã Job", "Tên tác vụ", "Lịch chạy", "Trạng thái", "Lượt chạy");
                        for (var i = 0; i < jobs.Count; i++)
                        {
                            var j = jobs[i];
                            var bg = i % 2 == 1 ? ZebraBg : WhiteBg;
                            RenderTableCell(table, j.Code, bg, bold: true);
                            RenderTableCell(table, j.Name, bg);
                            RenderTableCell(table, j.ScheduleCron, bg);
                            RenderTableCell(table, j.LastStatus, bg);
                            RenderTableCell(table, j.TotalRuns.ToString(ViCulture), bg, alignRight: true);
                        }
                    });

                    col.Item().Text("2. Lịch sử Thực thi Gần nhất").Bold().FontSize(10.5f).FontColor(BrandTeal);
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(c =>
                        {
                            c.ConstantColumn(82);
                            c.RelativeColumn(1.5f);
                            c.ConstantColumn(55);
                            c.ConstantColumn(52);
                            c.RelativeColumn(2.2f);
                        });
                        RenderTableHeader(table, "Thời điểm", "Tên Job", "Trạng thái", "Độ trễ", "Tóm tắt kết quả");
                        for (var i = 0; i < logs.Count; i++)
                        {
                            var l = logs[i];
                            var bg = i % 2 == 1 ? ZebraBg : WhiteBg;
                            RenderTableCell(table, l.StartedAt.ToString("dd/MM HH:mm", ViCulture), bg);
                            RenderTableCell(table, l.JobName, bg, bold: true);
                            RenderTableCell(table, l.Status, bg);
                            RenderTableCell(table, $"{l.DurationMs}ms", bg, alignRight: true);
                            RenderTableCell(table, l.Summary, bg);
                        }
                    });
                });

                RenderPdfFooter(page, "PersonalOps Hub · Báo cáo Scheduled Jobs & Execution Audit");
            });
        });

        return doc.GeneratePdf();
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // SHARED HELPERS (ClosedXML + QuestPDF + Data Mapping)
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

    private static void ConfigureA4Page(PageDescriptor page)
    {
        page.Size(PageSizes.A4);
        page.Margin(22);
        page.PageColor(Colors.White);
        page.DefaultTextStyle(x => x.FontFamily(PdfFont).FontSize(9.5f).FontColor(SlateDark));
    }

    private static void RenderPdfFooter(PageDescriptor page, string leftTitle)
    {
        page.Footer().PaddingTop(6).BorderTop(0.5f).BorderColor(BrandBorder).Row(row =>
        {
            row.RelativeItem().Text(leftTitle).FontSize(8).FontColor(SlateMuted);
            row.ConstantItem(120).AlignRight().Text(x =>
            {
                x.DefaultTextStyle(s => s.FontSize(8).FontColor(SlateMuted));
                x.Span("Trang ");
                x.CurrentPageNumber();
                x.Span(" / ");
                x.TotalPages();
            });
        });
    }

    private static void RenderPdfKpiCard(RowDescriptor row, string label, string value, string sub, string accentHex)
    {
        row.RelativeItem().Border(0.75f).BorderColor(BrandBorder).Background(ZebraBg).Padding(8).Column(c =>
        {
            c.Item().Text(label).FontSize(8).FontColor(SlateMuted);
            c.Item().PaddingTop(2).Text(value).Bold().FontSize(12).FontColor(accentHex);
            c.Item().PaddingTop(2).Text(sub).FontSize(7.8f).FontColor(SlateMuted);
        });
    }

    private static void RenderTableHeader(TableDescriptor table, params string[] headers)
    {
        table.Header(header =>
        {
            foreach (var h in headers)
            {
                header.Cell().Background(BrandTeal).Padding(5).Text(h).Bold().FontSize(8.5f).FontColor(Colors.White);
            }
        });
    }

    private static void RenderTableCell(
        TableDescriptor table,
        string text,
        string bgHex,
        bool alignRight = false,
        bool bold = false,
        string? color = null)
    {
        var cell = table.Cell().Background(bgHex).BorderBottom(0.5f).BorderColor(BrandBorder).Padding(5);
        var aligned = alignRight ? cell.AlignRight() : cell;
        aligned.Text(span =>
        {
            var s = span.Span(text).FontSize(8.5f);
            if (bold) s.Bold();
            if (!string.IsNullOrWhiteSpace(color)) s.FontColor(color);
        });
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
}
