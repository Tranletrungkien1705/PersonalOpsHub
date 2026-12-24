using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ tính toán Thuế nhập khẩu (C/O Form E), 7 chế độ thuế Việt Nam 2026 (NĐ 141/2026, NĐ 117/2025, NĐ 70/2025, Luật TNDN 15%/17%/20%),
/// P&amp;L lô hàng, hạch toán kế toán kép MiniAccounting, SLA, GPS và 5 Playbook nghiệp vụ tương tác.
/// </summary>
public interface IShipmentLedgerService
{
    Task<LedgerOverviewResponse> GetOverviewAsync(
        AppDbContext db,
        int? stage,
        string? taxEntity,
        string? q,
        CancellationToken ct = default);

    Task<ShipmentBatchEvaluatedDto?> GetBatchByIdAsync(AppDbContext db, int id, CancellationToken ct = default);

    SimulateTaxPnlResponse SimulateTaxAndPnl(SimulateTaxPnlRequest req);

    CompareTaxRegimesResponse CompareAllRegimes(SimulateTaxPnlRequest req);

    TaxPlaybooksResponse GetTaxPlaybooks();

    ShipmentBatchEvaluatedDto EvaluateBatch(
        ShipmentBatch batch,
        IReadOnlyList<ShipmentExpenseItem> expenses,
        IReadOnlyList<WarehouseMovementLog> movements,
        DateTime? nowUtc = null);

    Task<ShipmentBatchEvaluatedDto> CreateBatchAsync(AppDbContext db, CreateShipmentBatchRequest req, CancellationToken ct = default);

    Task<(bool Found, ShipmentBatchEvaluatedDto? Batch)> AddExpenseAsync(
        AppDbContext db,
        int batchId,
        AddShipmentExpenseRequest req,
        CancellationToken ct = default);

    Task<bool> DeleteExpenseAsync(AppDbContext db, int expenseId, CancellationToken ct = default);

    Task<(bool Found, string? Error, ShipmentBatchEvaluatedDto? Batch)> AddMovementAsync(
        AppDbContext db,
        int batchId,
        AddWarehouseMovementRequest req,
        CancellationToken ct = default);

    Task<(bool Found, ShipmentBatchEvaluatedDto? Batch)> AdvanceStageAsync(
        AppDbContext db,
        int batchId,
        AdvanceStageRequest? req,
        CancellationToken ct = default);
}

public class ShipmentLedgerService : IShipmentLedgerService
{
    private const decimal CodReturnShipLossVnd = 28000m;

    private static readonly HashSet<string> AllowedMovementTypes = new(StringComparer.Ordinal)
    {
        "NHẬP KHO",
        "XUẤT BÁN",
        "HOÀN COD NHẬP LẠI",
        "XUẤT HỦY / LỖI",
        "ĐIỀU CHUYỂN KHO"
    };

    private static readonly (int Stage, string Code, string Title, string PartnerApp, string PartnerUrl)[] StageDefinitions =
    {
        (1, "STAGE_1_ORDER", "Đặt hàng xưởng & Ký HĐ 1688", "PersonalOps Sourcing", "https://personalopshub.onrender.com/"),
        (2, "STAGE_2_TRANSIT", "Vận chuyển TQ -> Biên giới (GPS)", "MiniGeo & GPS Tracker", "https://minigeo.onrender.com/"),
        (3, "STAGE_3_CUSTOMS", "Thông quan C/O Form E & Tờ khai HQ", "MiniOrigin & C/O Form E", "https://miniorigin-huug.onrender.com/"),
        (4, "STAGE_4_WAREHOUSE", "Nhập kho & Quản lý tồn kho", "MiniWMS", "https://miniwms-iegk.onrender.com/"),
        (5, "STAGE_5_MINISTAMP", "Cấp tem QR truy xuất nguồn gốc", "MiniStamp & MiniTrace", "https://ministamp-adcz.onrender.com/Verify"),
        (6, "STAGE_6_QINVOICE", "Phát hành Hóa đơn điện tử", "QinvoiceLite & MiniTVAN", "https://qinvoicelite.onrender.com/"),
        (7, "STAGE_7_ACCOUNTING", "Khấu trừ thuế, Hạch toán kép & P&L", "MiniAccounting", "https://miniaccounting-ezw7.onrender.com/")
    };

    private sealed record RegimeMeta(
        string Code,
        string Name,
        string RevenueTierLabel,
        string LawCitation,
        bool VatDeductionEligible);

    private static readonly RegimeMeta[] AllRegimeMetas =
    {
        new(
            "INDIVIDUAL_EXEMPT_1B",
            "Cá nhân / HKD <= 1 tỷ/năm (Miễn GTGT & TNCN)",
            "<= 1 tỷ/năm",
            "Nghị định 141/2026/NĐ-CP & NĐ 117/2025/NĐ-CP",
            false),
        new(
            "HKD_1B_3B_REVENUE",
            "HKD 1 – 3 tỷ/năm (% Doanh thu: Hàng hóa 1.5% / Affiliate 7%)",
            "1 – 3 tỷ/năm",
            "NĐ 117/2025/NĐ-CP & NĐ 70/2025/NĐ-CP (Bỏ thuế khoán)",
            false),
        new(
            "HKD_1B_3B_PROFIT",
            "HKD 1 – 3 tỷ/năm (GTGT 1% + TNCN 15% Lợi nhuận thực)",
            "1 – 3 tỷ/năm",
            "Luật Thuế TNCN sửa đổi 2025/2026 & TT 88",
            false),
        new(
            "HKD_3B_50B_PROFIT",
            "HKD Quy mô lớn 3 – 50 tỷ/năm (GTGT 1% + TNCN 17% Lợi nhuận)",
            "3 – 50 tỷ/năm",
            "Luật Thuế TNCN sửa đổi 2025/2026, TT 88 & NĐ 70/2025",
            false),
        new(
            "CORP_MICRO_15",
            "Công ty TNHH/CP Siêu nhỏ <= 3 tỷ/năm (Khấu trừ VAT + TNDN 15%)",
            "<= 3 tỷ/năm",
            "Luật Thuế TNDN mới 2025/2026 (Ưu đãi DN siêu nhỏ 15%)",
            true),
        new(
            "CORP_SMALL_17",
            "Công ty Nhỏ 3 – 50 tỷ/năm (Khấu trừ VAT + TNDN 17%)",
            "3 – 50 tỷ/năm",
            "Luật Thuế TNDN mới 2025/2026 (Ưu đãi DN nhỏ 17%)",
            true),
        new(
            "CORP_STD_20",
            "Doanh nghiệp > 50 tỷ/năm (Khấu trừ VAT + TNDN chuẩn 20%)",
            "> 50 tỷ/năm",
            "Luật Thuế TNDN & Luật Thuế GTGT (TT 200/133)",
            true)
    };

    public async Task<LedgerOverviewResponse> GetOverviewAsync(
        AppDbContext db,
        int? stage,
        string? taxEntity,
        string? q,
        CancellationToken ct = default)
    {
        var query = db.ShipmentBatches.AsNoTracking().AsQueryable();

        if (stage.HasValue && stage.Value is >= 1 and <= 7)
        {
            query = query.Where(x => x.CurrentStage == stage.Value);
        }

        if (!string.IsNullOrWhiteSpace(taxEntity) && !string.Equals(taxEntity.Trim(), "ALL", StringComparison.OrdinalIgnoreCase))
        {
            var normTax = NormalizeTaxEntity(taxEntity);
            var matchingCodes = ExpandAliasSet(normTax);
            query = query.Where(x => matchingCodes.Contains(x.TaxEntityType));
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = db.Database.IsNpgsql()
                ? query.Where(x =>
                    EF.Functions.ILike(x.BatchCode, pattern) ||
                    EF.Functions.ILike(x.SkuCode, pattern) ||
                    EF.Functions.ILike(x.ProductName, pattern) ||
                    EF.Functions.ILike(x.SupplierName, pattern) ||
                    EF.Functions.ILike(x.CustomsDeclarationNo, pattern) ||
                    EF.Functions.ILike(x.MiniStampBatchCode, pattern) ||
                    EF.Functions.ILike(x.InvoiceNumber, pattern))
                : query.Where(x =>
                    EF.Functions.Like(x.BatchCode, pattern) ||
                    EF.Functions.Like(x.SkuCode, pattern) ||
                    EF.Functions.Like(x.ProductName, pattern) ||
                    EF.Functions.Like(x.SupplierName, pattern) ||
                    EF.Functions.Like(x.CustomsDeclarationNo, pattern) ||
                    EF.Functions.Like(x.MiniStampBatchCode, pattern) ||
                    EF.Functions.Like(x.InvoiceNumber, pattern));
        }

        var batches = await query
            .AsNoTracking()
            .OrderByDescending(x => x.UpdatedAtUtc)
            .ThenBy(x => x.BatchCode)
            .ToListAsync(ct);

        var batchIds = batches.Select(x => x.Id).ToList();
        var expensesByBatch = (await db.ShipmentExpenseItems.AsNoTracking()
                .Where(x => batchIds.Contains(x.BatchId))
                .OrderByDescending(x => x.IncurredAtUtc)
                .ToListAsync(ct))
            .GroupBy(x => x.BatchId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ShipmentExpenseItem>)g.ToList());

        var movementsByBatch = (await db.WarehouseMovementLogs.AsNoTracking()
                .Where(x => batchIds.Contains(x.BatchId))
                .OrderByDescending(x => x.MovedAtUtc)
                .ToListAsync(ct))
            .GroupBy(x => x.BatchId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<WarehouseMovementLog>)g.ToList());

        var now = DateTime.UtcNow;
        var evaluated = batches.Select(b => EvaluateBatch(
            b,
            expensesByBatch.TryGetValue(b.Id, out var exps) ? exps : Array.Empty<ShipmentExpenseItem>(),
            movementsByBatch.TryGetValue(b.Id, out var movs) ? movs : Array.Empty<WarehouseMovementLog>(),
            now)).ToList();

        return new LedgerOverviewResponse
        {
            TotalBatches = evaluated.Count,
            InTransitCount = evaluated.Count(x => x.CurrentStage is 1 or 2),
            CustomsCount = evaluated.Count(x => x.CurrentStage == 3),
            CompletedCount = evaluated.Count(x => x.CurrentStage == 7),
            OverdueSlaCount = evaluated.Count(x => x.SlaStatus == "Quá hạn"),
            TotalLandedCapitalVnd = evaluated.Sum(x => x.Breakdown.TotalLandedBatchCostVnd),
            TotalProjectedRevenueVnd = evaluated.Sum(x => x.Breakdown.ProjectedRevenueVnd),
            TotalNetProfitAfterTaxVnd = evaluated.Sum(x => x.Breakdown.NetProfitAfterTaxVnd),
            TotalTaxPayableVnd = evaluated.Sum(x => x.Breakdown.TotalTaxPayableVnd),
            TotalCoFormESavingsVnd = evaluated.Sum(x => x.Breakdown.CoFormEDutySavingsVnd),
            TotalStockAvailable = evaluated.Sum(x => x.StockAvailable),
            Batches = evaluated
        };
    }

    public async Task<ShipmentBatchEvaluatedDto?> GetBatchByIdAsync(AppDbContext db, int id, CancellationToken ct = default)
    {
        var batch = await db.ShipmentBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (batch == null) return null;

        var expenses = await db.ShipmentExpenseItems.AsNoTracking()
            .Where(x => x.BatchId == id)
            .OrderByDescending(x => x.IncurredAtUtc)
            .ToListAsync(ct);

        var movements = await db.WarehouseMovementLogs.AsNoTracking()
            .Where(x => x.BatchId == id)
            .OrderByDescending(x => x.MovedAtUtc)
            .ToListAsync(ct);

        return EvaluateBatch(batch, expenses, movements, DateTime.UtcNow);
    }

    public SimulateTaxPnlResponse SimulateTaxAndPnl(SimulateTaxPnlRequest req)
    {
        var regime = NormalizeTaxEntity(req.TaxEntityType);
        var activity = NormalizeActivityType(req.ActivityType);
        var (syntheticBatch, expenses) = BuildSyntheticInputs(req, regime);

        var activeBreakdown = CalculateBreakdown(syntheticBatch, expenses, activity, req.IncludeForeignAdsFct);
        var hkdBreakdown = CalculateBreakdown(CloneWithTaxRegime(syntheticBatch, "HKD_1B_3B_REVENUE"), expenses, activity, req.IncludeForeignAdsFct);
        var corpBreakdown = CalculateBreakdown(CloneWithTaxRegime(syntheticBatch, "CORP_SMALL_17"), expenses, activity, req.IncludeForeignAdsFct);
        var entries = BuildAccountingEntries(syntheticBatch, activeBreakdown);

        return new SimulateTaxPnlResponse
        {
            SkuCode = syntheticBatch.SkuCode,
            ProductName = syntheticBatch.ProductName,
            TaxEntityType = regime,
            ActivityType = activity,
            HasCoFormE = syntheticBatch.HasCoFormE,
            IncludeForeignAdsFct = req.IncludeForeignAdsFct,
            Breakdown = activeBreakdown,
            HkdComparison = hkdBreakdown,
            CorpComparison = corpBreakdown,
            AccountingEntries = entries
        };
    }

    public CompareTaxRegimesResponse CompareAllRegimes(SimulateTaxPnlRequest req)
    {
        var activity = NormalizeActivityType(req.ActivityType);
        var (baseBatch, expenses) = BuildSyntheticInputs(req, "CORP_SMALL_17");

        var computed = AllRegimeMetas.Select(meta =>
        {
            var breakdown = CalculateBreakdown(
                CloneWithTaxRegime(baseBatch, meta.Code),
                expenses,
                activity,
                req.IncludeForeignAdsFct);

            return new TaxRegimeComparisonItemDto
            {
                RegimeCode = meta.Code,
                RegimeName = meta.Name,
                RevenueTierLabel = meta.RevenueTierLabel,
                LawCitation = meta.LawCitation,
                VatDeductionEligible = meta.VatDeductionEligible,
                Breakdown = breakdown
            };
        }).ToList();

        var bestItem = computed
            .OrderByDescending(x => x.Breakdown.NetProfitAfterTaxVnd)
            .ThenBy(x => x.Breakdown.TotalTaxPayableVnd)
            .First();

        var worstNetProfit = computed.Min(x => x.Breakdown.NetProfitAfterTaxVnd);
        var highestTaxItem = computed.OrderByDescending(x => x.Breakdown.TotalTaxPayableVnd).First();

        foreach (var item in computed)
        {
            item.IsHighestNetProfit = string.Equals(item.RegimeCode, bestItem.RegimeCode, StringComparison.Ordinal);
            item.NetProfitDiffVsWorstVnd = item.Breakdown.NetProfitAfterTaxVnd - worstNetProfit;
            item.TaxSavingsVsHighestTaxVnd = highestTaxItem.Breakdown.TotalTaxPayableVnd - item.Breakdown.TotalTaxPayableVnd;
        }

        return new CompareTaxRegimesResponse
        {
            SkuCode = baseBatch.SkuCode,
            ProductName = baseBatch.ProductName,
            ActivityType = activity,
            HasCoFormE = baseBatch.HasCoFormE,
            IncludeForeignAdsFct = req.IncludeForeignAdsFct,
            BestRegimeCode = bestItem.RegimeCode,
            BestRegimeName = bestItem.RegimeName,
            BestNetProfitAfterTaxVnd = bestItem.Breakdown.NetProfitAfterTaxVnd,
            HighestTaxRegimeCode = highestTaxItem.RegimeCode,
            BestRegimeTaxSavingsVnd = highestTaxItem.Breakdown.TotalTaxPayableVnd - bestItem.Breakdown.TotalTaxPayableVnd,
            NetProfitAdvantageVnd = bestItem.Breakdown.NetProfitAfterTaxVnd - worstNetProfit,
            Regimes = computed
        };
    }

    public TaxPlaybooksResponse GetTaxPlaybooks()
    {
        var playbooks = new List<TaxPlaybookDto>
        {
            new()
            {
                Code = "PB-TAX-01",
                Domain = "Thuế & Pháp nhân 2026",
                Title = "Pháp nhân & 6 Chế độ Thuế 2026 (Cá nhân <= 1 tỷ NĐ 141/2026 · HKD 1–3 tỷ / 3–50 tỷ · Công ty 15%/17%/20%)",
                LegalCitations = new()
                {
                    "Nghị định 141/2026/NĐ-CP (Ngưỡng miễn thuế <= 1 tỷ/năm)",
                    "Nghị định 117/2025/NĐ-CP & Nghị định 70/2025/NĐ-CP (Bỏ thuế khoán & HĐĐT máy tính tiền)",
                    "Luật Thuế TNDN mới 2025/2026 (Ưu đãi 15% DN siêu nhỏ, 17% DN nhỏ, 20% DN lớn)"
                },
                Summary = "Nắm trọn cấu trúc thuế Việt Nam 2026 theo 3 mốc doanh thu 1 tỷ — 3 tỷ — 50 tỷ/năm: từ miễn thuế cá nhân <= 1 tỷ, chuyển từ thuế khoán sang kê khai HKD (% doanh thu 1.5% hoặc lợi nhuận 15%/17%), đến Công ty TNHH khấu trừ 100% VAT nhập khẩu.",
                QuickFormulaOrRule = "<= 1 tỷ: 0% | HKD 1–3 tỷ: 1.5% DT hoặc 1% GTGT + 15% LN | HKD 3–50 tỷ: 1% GTGT + 17% LN | Công ty: Khấu trừ VAT + TNDN 15% / 17% / 20%",
                EcosystemAppName = "PersonalOps Tax Simulator",
                EcosystemAppUrl = "https://personalopshub.onrender.com/",
                Steps = new()
                {
                    new()
                    {
                        StepOrder = 1,
                        Title = "Ngưỡng <= 1 tỷ/năm: Cá nhân / HKD được miễn GTGT 0% & TNCN 0%",
                        Explanation = "Theo Nghị định 141/2026/NĐ-CP, cá nhân và hộ kinh doanh có tổng doanh thu đa kênh trong năm <= 1 tỷ đồng không phải nộp GTGT và TNCN nội địa.",
                        LawReference = "NĐ 141/2026/NĐ-CP",
                        PracticalExample = "Doanh thu năm 820 triệu đồng -> Thuế GTGT & TNCN nội địa = 0đ; chỉ tính VAT nhập khẩu 8% vào giá vốn hàng hóa."
                    },
                    new()
                    {
                        StepOrder = 2,
                        Title = "Ngưỡng 1 – 3 tỷ/năm: So sánh % Doanh thu (1.5%) vs Lợi nhuận thực (15%)",
                        Explanation = "Từ 2026 bỏ thuế khoán. HKD có thể nộp 1% GTGT + 0.5% TNCN theo doanh thu, hoặc chọn nộp 1% GTGT + 15% TNCN trên Lợi nhuận thực (max(0, EBIT)) nếu có đủ hóa đơn chứng từ đầu vào.",
                        LawReference = "Luật Thuế TNCN sửa đổi & NĐ 70/2025",
                        PracticalExample = "Lô doanh thu 100tr, lãi trước thuế chỉ 5tr: theo % doanh thu mất 1.5tr; theo Lợi nhuận mất 1tr GTGT + 750k TNCN (nếu lỗ thì TNCN = 0đ)."
                    },
                    new()
                    {
                        StepOrder = 3,
                        Title = "Công ty TNHH/CP (15% / 17% / 20% TNDN) & Quyền khấu trừ VAT nhập khẩu",
                        Explanation = "Khi nhập hàng chính ngạch đóng VAT 8–10% ở cửa khẩu, pháp nhân Công ty được khấu trừ 100% VAT nhập khẩu và VAT chi phí đầu vào, đồng thời hưởng TNDN 15% (<= 3 tỷ) hoặc 17% (3–50 tỷ).",
                        LawReference = "Luật Thuế TNDN 2025/2026",
                        PracticalExample = "Lô 200 Đèn màn hình VAT NK ~18tr: Công ty được khấu trừ toàn bộ vào TK 1331, dòng tiền tốt hơn HKD rõ rệt."
                    }
                },
                CommonPitfalls = new()
                {
                    "Tưởng <= 1 tỷ là miễn cả VAT nhập khẩu ở cửa khẩu (VAT NK vẫn phải nộp khi thông quan).",
                    "HKD chọn tính thuế theo lợi nhuận nhưng không có tờ khai hải quan & hóa đơn chi phí đầu vào hợp lệ.",
                    "Quên cộng doanh thu nhiều kênh (Shopee + TikTok + Zalo) khi xác định mốc 1 tỷ / 3 tỷ."
                }
            },
            new()
            {
                Code = "PB-TAX-02",
                Domain = "Sàn TMĐT & Khấu trừ",
                Title = "Sàn TMĐT Khấu trừ Thuế (NĐ 117/2025 — Hàng hóa 1.5%, Affiliate 7%, SX/Vận tải 4.5%) & HĐ Máy tính tiền (NĐ 70/2025)",
                LegalCitations = new()
                {
                    "Nghị định 117/2025/NĐ-CP (Sàn TMĐT khấu trừ & nộp thay thuế)",
                    "Nghị định 70/2025/NĐ-CP (Hóa đơn điện tử máy tính tiền từ >= 1 tỷ/năm)",
                    "Thông tư 40/2021/TT-BTC (Biểu thuế suất theo ngành nghề)"
                },
                Summary = "Làm rõ cơ chế sàn Shopee/TikTok Shop khấu trừ thuế tự động trước khi giải ngân, phân biệt rạch ròi thuế bán hàng hóa (1.5%) với hoa hồng Affiliate/KOC (7%), và nghĩa vụ xuất hóa đơn máy tính tiền kết nối CQT.",
                QuickFormulaOrRule = "Hàng hóa: 1% + 0.5% = 1.5% | SX/Vận tải: 3% + 1.5% = 4.5% | Affiliate/Dịch vụ: 5% + 2% = 7%",
                EcosystemAppName = "QinvoiceLite",
                EcosystemAppUrl = "https://qinvoicelite.onrender.com/",
                Steps = new()
                {
                    new()
                    {
                        StepOrder = 1,
                        Title = "Cơ chế sàn TMĐT khấu trừ tại nguồn theo NĐ 117/2025",
                        Explanation = "Các sàn có chức năng thanh toán trực tuyến tự động trích 1.5% (với hàng hóa của cá nhân/HKD cư trú) ngay khi đơn giao thành công và nộp thay vào NSNN.",
                        LawReference = "NĐ 117/2025/NĐ-CP",
                        PracticalExample = "Đơn TikTok Shop 449.000đ -> Sàn khấu trừ 6.735đ nộp thay thuế; nếu cả năm <= 1 tỷ thì cuối năm làm hồ sơ hoàn lại số thuế đã tạm thu."
                    },
                    new()
                    {
                        StepOrder = 2,
                        Title = "Phân biệt Thuế Affiliate / KOC (7%) vs Thuế Bán hàng hóa (1.5%)",
                        Explanation = "Thu nhập từ tiếp thị liên kết (Affiliate), hoa hồng giới thiệu, booking video là hoạt động Dịch vụ nên chịu 5% GTGT + 2% TNCN = 7% (cao gấp 4.6 lần bán hàng hóa).",
                        LawReference = "TT 40/2021/TT-BTC & NĐ 117/2025",
                        PracticalExample = "Nhận 50 triệu hoa hồng Affiliate TikTok -> Thuế đúng là 3.500.000đ (7%), không được kê nhầm 750.000đ (1.5%)."
                    },
                    new()
                    {
                        StepOrder = 3,
                        Title = "Xuất Hóa đơn điện tử khởi tạo từ máy tính tiền (NĐ 70/2025)",
                        Explanation = "HKD có doanh thu từ 1 tỷ/năm trở lên và mọi Doanh nghiệp bán lẻ trực tiếp bắt buộc dùng HĐĐT kết nối chuyển dữ liệu với Tổng cục Thuế.",
                        LawReference = "NĐ 70/2025/NĐ-CP",
                        PracticalExample = "Kích hoạt QinvoiceLite xuất hóa đơn ký số 1C26TVC-... cho từng đơn hoàn tất."
                    }
                },
                CommonPitfalls = new()
                {
                    "Kê khai nhầm thu nhập Affiliate 7% vào nhóm bán hàng hóa 1.5% dẫn đến truy thu và phạt 20%.",
                    "Bỏ sót doanh thu bán ngoài sàn (COD Zalo/Facebook/Website) không tự kê khai nộp thuế.",
                    "Không xuất hóa đơn cho khách lẻ dù đã vượt ngưỡng 1 tỷ/năm."
                }
            },
            new()
            {
                Code = "PB-CUSTOMS-03",
                Domain = "Cước phí & Hải quan TQ-VN",
                Title = "Cước phí Quốc tế (Cân nặng vs Thể tích D×R×C/7000, Incoterms), Chính ngạch C/O Form E (0%) & Kiểm tra Chuyên ngành",
                LegalCitations = new()
                {
                    "Hiệp định ACFTA (Quy tắc xuất xứ C/O Form E)",
                    "Incoterms 2020 (EXW / FOB / CIF / DDP)",
                    "Luật Hải quan & Thông tư 38/2015/TT-BTC (sửa đổi TT 39/2018)"
                },
                Summary = "Hướng dẫn tính cước vận chuyển thực tế (so sánh cân nặng thực vs quy đổi thể tích), chọn điều kiện Incoterms phù hợp, kiểm tra mã HS Code & Hợp quy CR trước khi nhập, và dùng C/O Form E đưa thuế NK về 0%.",
                QuickFormulaOrRule = "Cước tính theo Max(Cân nặng thực kg, D×R×C / 7000) | CIF = Giá xưởng + Ship nội địa TQ + Cước QT | C/O Form E => Thuế NK = 0%",
                EcosystemAppName = "PersonalOps Ledger",
                EcosystemAppUrl = "https://personalopshub.onrender.com/",
                Steps = new()
                {
                    new()
                    {
                        StepOrder = 1,
                        Title = "Tính Cước phí thực tế & Chọn Incoterms (EXW / FOB / CIF)",
                        Explanation = "Hàng cồng kềnh (đèn, hộp quà, nhựa gia dụng) bị tính theo khối hoặc trọng lượng thể tích D×R×C/7000 (cm). Cần chốt rõ giá xưởng EXW tại kho Quảng Đông hay FOB cảng Thâm Quyến để không phát sinh phí ẩn.",
                        LawReference = "Incoterms 2020",
                        PracticalExample = "Thùng Đèn màn hình 60×40×35cm nặng 9kg: trọng lượng quy đổi = 84.000/7000 = 12kg -> Hãng tàu tính cước theo 12kg."
                    },
                    new()
                    {
                        StepOrder = 2,
                        Title = "Tra mã HS Code & Kiểm tra chuyên ngành / Hợp quy CR trước khi đặt hàng",
                        Explanation = "Kiểm tra trước mã HS 8 số để biết thuế suất NK thông thường, VAT (8% hay 10%) và xem sản phẩm có nằm trong danh mục phải dán nhãn năng lượng, hợp quy CR hoặc công bố ATTP không.",
                        LawReference = "Biểu thuế XNK 2026 & Luật Chất lượng SP hàng hóa",
                        PracticalExample = "Đế sạc không dây Qi2 (HS 8504.40.90) và Máy massage EMS (HS 9019.10.10) cần chuẩn bị sẵn thông số kỹ thuật tiếng Anh/Việt để thông quan nhanh."
                    },
                    new()
                    {
                        StepOrder = 3,
                        Title = "Xin C/O Form E giảm Thuế Nhập khẩu từ 10–15% xuống 0%",
                        Explanation = "Yêu cầu xưởng 1688 hoặc đơn vị xuất khẩu TQ cấp C/O Form E chuẩn ACFTA khớp 100% Invoice & Packing List để hưởng thuế NK 0%, giảm luôn cả phần VAT tính chồng trên thuế NK.",
                        LawReference = "ACFTA C/O Form E",
                        PracticalExample = "Lô 200 bộ Đèn màn hình tiết kiệm 22.8 triệu tiền thuế NK; trong khi Lô Máy hút bụi ô tô 12000Pa không có C/O phải chịu đủ 10% thuế NK."
                    }
                },
                CommonPitfalls = new()
                {
                    "Nhập lô hàng lớn mà quên kiểm tra yêu cầu hợp quy CR dẫn đến kẹt cảng tốn phí lưu container.",
                    "Sai tên đơn vị nhập khẩu hoặc mã HS 6 số trên C/O Form E khiến hải quan bác miễn thuế 0%.",
                    "Tính giá vốn chỉ lấy cân nặng tịnh mà quên thể tích thùng carton cồng kềnh."
                }
            },
            new()
            {
                Code = "PB-ACCOUNTING-04",
                Domain = "Kế toán kép & Chi phí hợp lý",
                Title = "Kế toán Hạch toán Nợ/Có TMĐT (TT 88 HKD vs TT 133/200 DN), Thuế Nhà thầu Ads (FCT 5%+5%), Hoàn COD & Không tiền mặt",
                LegalCitations = new()
                {
                    "Thông tư 88/2021/TT-BTC (Sổ sách kế toán Hộ kinh doanh)",
                    "Thông tư 133/2016/TT-BTC & Thông tư 200/2014/TT-BTC",
                    "Thông tư 103/2014/TT-BTC (Thuế Nhà thầu nước ngoài FCT 5% GTGT + 5% TNDN)"
                },
                Summary = "Nắm chắc sơ đồ định khoản Nợ/Có chuẩn cho lô hàng nhập khẩu & bán TMĐT (TK 156, 1331, 331, 3333, 33312, 511, 33311, 632, 641, 8211), điều kiện hợp lệ hóa chi phí Ads Meta/TikTok qua FCT và xử lý thanh toán không tiền mặt.",
                QuickFormulaOrRule = "Nhập kho: Nợ 156 / Có 331 | VAT NK DN: Nợ 1331 / Có 33312 | Bán: Nợ 112 / Có 511, 33311 | Ads ngoại chưa VAT VN => FCT 5% GTGT + 5% TNDN",
                EcosystemAppName = "MiniAccounting",
                EcosystemAppUrl = "https://miniaccounting-ezw7.onrender.com/",
                Steps = new()
                {
                    new()
                    {
                        StepOrder = 1,
                        Title = "7 Bút toán khép kín vòng đời lô hàng (TK 156 -> TK 1331 -> TK 511 -> TK 632/641 -> TK 8211)",
                        Explanation = "Ghi nhận đủ: (1) Giá CIF & phí về kho vào TK 156; (2) Thuế NK TK 3333; (3) VAT NK vào TK 1331 (DN) hoặc TK 156 (HKD); (4) Nộp thuế qua TK 112; (5) Doanh thu TK 511 & VAT ra TK 33311; (6) Giá vốn TK 632 & Phí sàn/Ads/COD TK 641; (7) Thuế TNDN/TNCN TK 8211.",
                        LawReference = "TT 133/2016/TT-BTC & TT 200/2014/TT-BTC",
                        PracticalExample = "Mỗi lô hàng trên PersonalOpsHub tự sinh đủ 7 dòng định khoản cân đối sẵn sàng đẩy sang MiniAccounting."
                    },
                    new()
                    {
                        StepOrder = 2,
                        Title = "Thuế Nhà thầu (FCT 5% GTGT + 5% TNDN) cho Quảng cáo Meta / TikTok / Google",
                        Explanation = "Nếu chạy Ads xuyên biên giới không nhận được hóa đơn VAT từ pháp nhân tại Việt Nam, doanh nghiệp phải tự kê khai và nộp thay FCT (5% GTGT + 5% TNDN) để chi phí Ads được tính là chi phí hợp lý.",
                        LawReference = "TT 103/2014/TT-BTC & TT 80/2021/TT-BTC",
                        PracticalExample = "Ngân sách Ads 10 triệu/lô -> FCT phát sinh 500k GTGT (được khấu trừ TK 1331) + 500k TNDN."
                    },
                    new()
                    {
                        StepOrder = 3,
                        Title = "Điều kiện thanh toán không dùng tiền mặt & Hoàn COD",
                        Explanation = "Hóa đơn đầu vào phải chuyển khoản từ tài khoản công ty/HKD đăng ký thuế để đủ điều kiện khấu trừ VAT và tính chi phí. Đơn hoàn COD phải có chứng từ hoàn trả nhập kho để giảm trừ doanh thu.",
                        LawReference = "Luật Thuế GTGT sửa đổi 2025/2026",
                        PracticalExample = "Thanh toán phí kiểm hóa, phí forwarder, in tem MiniStamp qua chuyển khoản ngân hàng công ty 100%."
                    }
                },
                CommonPitfalls = new()
                {
                    "Dùng thẻ cá nhân quẹt tiền Ads Meta mà không kê khai FCT -> Bị xuất toán toàn bộ chi phí Ads.",
                    "Thanh toán tiền mặt cho các hóa đơn dịch vụ logistics dẫn đến mất quyền khấu trừ VAT đầu vào.",
                    "Quên hạch toán giảm trừ hàng hoàn COD làm lãi ảo trên sổ sách."
                }
            },
            new()
            {
                Code = "PB-CONTRACT-05",
                Domain = "Hợp đồng & Pháp lý",
                Title = "Hợp đồng Ngoại thương (Sales Contract), Ủy thác Nhập khẩu, Hợp đồng KOC/Affiliate (Khấu trừ 10%) & B2B",
                LegalCitations = new()
                {
                    "Bộ luật Dân sự 2015 & Luật Thương mại 2005",
                    "Thông tư 111/2013/TT-BTC (Khấu trừ 10% TNCN thu nhập vãng lai >= 2 triệu/lần)",
                    "Nghị định 52/2013/NĐ-CP & NĐ 85/2021/NĐ-CP (TMĐT)"
                },
                Summary = "Chuẩn hóa 4 loại hợp đồng xương sống khi vận hành TMĐT & nhập khẩu: Sales Contract với xưởng TQ, Hợp đồng Ủy thác nhập khẩu, Hợp đồng thuê KOC/Affiliate (nhớ khấu trừ 10% TNCN) và Hợp đồng cung cấp quà tặng doanh nghiệp B2B.",
                QuickFormulaOrRule = "Chi trả cá nhân/KOC không kinh doanh >= 2.000.000đ/lần => Bắt buộc khấu trừ tại nguồn 10% TNCN & cấp chứng từ khấu trừ",
                EcosystemAppName = "MiniContract",
                EcosystemAppUrl = "https://minicontract-512u.onrender.com/",
                Steps = new()
                {
                    new()
                    {
                        StepOrder = 1,
                        Title = "Sales Contract & Hợp đồng Ủy thác Nhập khẩu",
                        Explanation = "Quy định rõ điều kiện Incoterms, tiêu chuẩn QC, cam kết bồi thường hàng lỗi (>2%), và điều khoản bắt buộc xưởng xuất C/O Form E, Commercial Invoice, Packing List hợp lệ.",
                        LawReference = "Luật Thương mại 2005",
                        PracticalExample = "Lô LOT-202612-001 ký Sales Contract với điều khoản phạt chậm giao và giữ lại 10% thanh toán sau QC."
                    },
                    new()
                    {
                        StepOrder = 2,
                        Title = "Hợp đồng Booking KOC / Affiliate & Khấu trừ TNCN 10%",
                        Explanation = "Khi doanh nghiệp ký hợp đồng dịch vụ với KOC/Reviewer cá nhân không có ĐKKD HKD, mọi khoản chi >= 2 triệu đồng/lần phải khấu trừ 10% thuế TNCN trước khi chuyển khoản.",
                        LawReference = "Điều 25 Thông tư 111/2013/TT-BTC",
                        PracticalExample = "Booking KOC quay video review 5.000.000đ -> Chuyển khoản KOC 4.500.000đ, giữ lại 500.000đ nộp thuế TNCN và xuất chứng từ khấu trừ."
                    },
                    new()
                    {
                        StepOrder = 3,
                        Title = "Hợp đồng Kinh tế B2B & Điều khoản bảo hành / giao nhận",
                        Explanation = "Với đơn Quà tặng doanh nghiệp (VD: LOT-202612-002), ký hợp đồng B2B quy định rõ tiến độ giao hàng, nghiệm thu biên bản bàn giao, điều khoản bảo hành 1 đổi 1 và thời hạn xuất hóa đơn VAT QinvoiceLite.",
                        LawReference = "Bộ luật Dân sự 2015",
                        PracticalExample = "Quản lý mẫu hợp đồng và trạng thái ký số đồng bộ trên MiniContract."
                    }
                },
                CommonPitfalls = new()
                {
                    "Chuyển 100% tiền booking KOC >= 2 triệu mà quên khấu trừ 10% TNCN -> Bị phạt và truy thu khi quyết toán thuế năm.",
                    "Đặt hàng 1688 qua trung gian miệng không có phụ lục ủy thác/Sales Contract, khi mất hàng hoặc sai mẫu không khiếu nại được.",
                    "Hợp đồng B2B thiếu điều khoản nghiệm thu dẫn đến tranh chấp công nợ."
                }
            },
            new()
            {
                Code = "PB-WARRANTY-06",
                Domain = "Tem nhãn & Bảo hành",
                Title = "Tem nhãn Phụ Tiếng Việt (NĐ 43 & NĐ 111/2021), Tem QR MiniStamp, Bảo hành Điện tử & Luật Bảo vệ NTD 2023",
                LegalCitations = new()
                {
                    "Nghị định 43/2017/NĐ-CP & NĐ 111/2021/NĐ-CP (Nhãn hàng hóa nhập khẩu)",
                    "Luật Bảo vệ Quyền lợi Người tiêu dùng 2023 (19/2023/QH15)",
                    "Hệ thống truy xuất & bảo hành điện tử MiniStamp / MiniService"
                },
                Summary = "Đảm bảo 100% hàng nhập khẩu lưu thông hợp pháp tại VN với Tem nhãn phụ tiếng Việt chuẩn NĐ 43, kích hoạt Tem QR chống giả & Bảo hành điện tử qua MiniStamp, và tuân thủ nghĩa vụ hậu mãi theo Luật Bảo vệ NTD 2023.",
                QuickFormulaOrRule = "Nhãn phụ NĐ 43 bắt buộc: Tên hàng + Xuất xứ (Trung Quốc) + Tổ chức NK + Thông số/HDSD + Cảnh báo an toàn + QR MiniStamp",
                EcosystemAppName = "MiniStamp",
                EcosystemAppUrl = "https://ministamp-adcz.onrender.com/Verify",
                Steps = new()
                {
                    new()
                    {
                        StepOrder = 1,
                        Title = "Thiết kế & Dán Nhãn phụ Tiếng Việt chuẩn NĐ 43/2017 & NĐ 111/2021",
                        Explanation = "Hàng hóa nhập khẩu có nhãn gốc tiếng Trung/Anh bắt buộc phải dán nhãn phụ tiếng Việt trước khi đưa ra thị trường, thể hiện đủ: Tên hàng hóa, Xuất xứ, Tên/Địa chỉ thương nhân chịu trách nhiệm, Định lượng, Năm sản xuất & Cảnh báo.",
                        LawReference = "NĐ 43/2017/NĐ-CP & NĐ 111/2021/NĐ-CP",
                        PracticalExample = "Dán nhãn phụ + tem QR ngay tại bước 5 ở Kho Thủ Đức / Kho Long Biên trước khi xuất bán."
                    },
                    new()
                    {
                        StepOrder = 2,
                        Title = "Cấp lô Tem QR Chống giả & Kích hoạt Bảo hành Điện tử (MiniStamp)",
                        Explanation = "Mỗi lô hàng sau nhập kho được cấp một dải mã QR duy nhất (VD: MS-2026-LB01) giúp khách hàng quét xác thực hàng chính hãng và kích hoạt bảo hành 12 tháng trực tuyến.",
                        LawReference = "Luật Bảo vệ Quyền lợi Người tiêu dùng 2023",
                        PracticalExample = "Khách quét QR trên hộp Đèn màn hình tại https://ministamp-adcz.onrender.com/Verify?batch=MS-2026-LB01."
                    },
                    new()
                    {
                        StepOrder = 3,
                        Title = "Quy trình Dịch vụ Sau bán hàng & Đổi trả lỗi NSX (MiniService)",
                        Explanation = "Thiết lập chính sách đổi mới trong 7–15 ngày nếu lỗi kỹ thuật, lưu lịch sử bảo hành theo số serial/mã tem để kiểm soát tỷ lệ lỗi thực tế từng xưởng.",
                        LawReference = "Luật 19/2023/QH15 (Điều 28–31 Bảo hành hàng hóa)",
                        PracticalExample = "Ghi nhận 2 bộ lỗi nguồn vào phiếu XUẤT HỦY / LỖI để vừa giữ uy tín shop vừa đối chiếu yêu cầu xưởng đền bù lô sau."
                    }
                },
                CommonPitfalls = new()
                {
                    "Bán hàng nguyên hộp chữ Trung Quốc không nhãn phụ tiếng Việt -> Bị QLTT xử phạt hàng không rõ nguồn gốc.",
                    "Không có tem QR định danh lô hàng dẫn đến bị trà trộn hàng giả hoàn đơn (tráo hàng khi hoàn COD).",
                    "Quên lưu nhật ký bảo hành khiến không đo được tỷ lệ lỗi thực của nhà cung cấp."
                }
            },
            new()
            {
                Code = "PB-INVOICE-07",
                Domain = "Hóa đơn & Kho vận",
                Title = "Nghiệp vụ Hóa đơn Đầu vào – Đầu ra, Chứng từ Kho PNK/PXK & Hóa đơn Điều chỉnh Hoàn đơn COD (NĐ 123 & NĐ 70/2025)",
                LegalCitations = new()
                {
                    "Nghị định 123/2020/NĐ-CP & Nghị định 70/2025/NĐ-CP (Hóa đơn, chứng từ điện tử)",
                    "Thông tư 78/2021/TT-BTC (Hướng dẫn hóa đơn điện tử)",
                    "Liên thông MiniWMS <-> QinvoiceLite"
                },
                Summary = "Quản trị trọn vẹn vòng chứng từ Kho - Hóa đơn: đối chiếu Tờ khai Hải quan với Phiếu nhập kho (PNK), xuất Phiếu xuất kho (PXK) & Hóa đơn điện tử QinvoiceLite khớp từng SKU, và xử lý Hóa đơn điều chỉnh/thay thế khi khách hoàn COD.",
                QuickFormulaOrRule = "Tồn kho cuối = Nhập kho (PNK) - Xuất bán (PXK) + Hoàn COD nhập lại - Xuất hủy | 100% Xuất bán phải khớp QinvoiceLite",
                EcosystemAppName = "QinvoiceLite",
                EcosystemAppUrl = "https://qinvoicelite.onrender.com/",
                Steps = new()
                {
                    new()
                    {
                        StepOrder = 1,
                        Title = "Khớp Tờ khai Hải quan Đầu vào <-> Phiếu Nhập kho (MiniWMS)",
                        Explanation = "Số lượng thực nhập trên PNK phải đối chiếu chặt chẽ với Tờ khai hải quan. Nếu thiếu hoặc vỡ hỏng khi mở container, phải lập biên bản kiểm nhận & xuất hủy lỗi ngay.",
                        LawReference = "NĐ 123/2020/NĐ-CP & TT 133/200",
                        PracticalExample = "LOT-202612-001: Tờ khai 200 bộ -> PNK-2612-001 nhập 200 bộ -> PXH-2612-001 ghi nhận 2 bộ móp vỏ."
                    },
                    new()
                    {
                        StepOrder = 2,
                        Title = "Xuất Hóa đơn Điện tử Đầu ra (QinvoiceLite) theo thời điểm chuyển giao hàng",
                        Explanation = "Khi giao hàng cho đơn vị vận chuyển/khách B2B, xuất hóa đơn điện tử ký số có mã CQT (hoặc hóa đơn máy tính tiền với bán lẻ). NĐ 70/2025 quy định rõ thời điểm lập hóa đơn với TMĐT và xuất trả lại hàng.",
                        LawReference = "NĐ 70/2025/NĐ-CP (Sửa đổi Điều 9, Điều 19 NĐ 123)",
                        PracticalExample = "LOT-202612-002 xuất hóa đơn B2B ngay khi bàn giao 120 set quà."
                    },
                    new()
                    {
                        StepOrder = 3,
                        Title = "Xử lý Hóa đơn Điều chỉnh / Thay thế khi Khách Hoàn đơn COD",
                        Explanation = "Nếu đã lỡ xuất hóa đơn đầu ra trước khi khách nhận nhưng đơn bị hoàn COD về kho, lập biên bản thu hồi/hóa đơn điều chỉnh giảm theo NĐ 70/2025 đồng thời tạo phiếu HOÀN COD NHẬP LẠI trên MiniWMS.",
                        LawReference = "Điều 19 NĐ 123/2020 & NĐ 70/2025",
                        PracticalExample = "6 bộ hoàn COD nhập lại kệ A2 (PHT-2612-003) -> Tồn kho tự động cộng +6 và điều chỉnh giảm doanh thu chịu thuế."
                    }
                },
                CommonPitfalls = new()
                {
                    "Tự ý xóa/hủy hóa đơn điện tử sai quy định thay vì lập hóa đơn điều chỉnh/thay thế theo NĐ 70/2025.",
                    "Xuất hóa đơn cho mã hàng không có trong kho (âm kho sổ sách) -> Rủi ro bị quy kết sử dụng hóa đơn không hợp pháp.",
                    "Xuất hóa đơn chậm sang kỳ thuế khác sau khi đã ghi nhận tiền về ví sàn."
                }
            },
            new()
            {
                Code = "PB-CUSTOMER-08",
                Domain = "Khách hàng & CSKH",
                Title = "Quản trị Thông tin Khách hàng, Bảo vệ Dữ liệu Cá nhân (NĐ 13/2023), Chống bom COD, ZNS/CSKH & Khách VIP/B2B",
                LegalCitations = new()
                {
                    "Nghị định 13/2023/NĐ-CP (Bảo vệ dữ liệu cá nhân)",
                    "Luật An toàn thông tin mạng & Luật Bảo vệ NTD 2023",
                    "Liên thông MiniCSKH & MiniLoyalty"
                },
                Summary = "Xây dựng quy trình thu thập, bảo mật dữ liệu khách hàng đúng Nghị định 13/2023, chấm điểm rủi ro bom hàng COD trước khi đóng gói, tự động hóa chăm sóc sau bán qua ZNS/Email và nâng tỷ lệ mua lại nhóm VIP/B2B.",
                QuickFormulaOrRule = "Tối ưu ROI = Giảm tỷ lệ hoàn COD (tiết kiệm 28.000đ/đơn hoàn) + Tăng tỷ lệ tái mua VIP/B2B (Ads = 0đ)",
                EcosystemAppName = "MiniCSKH",
                EcosystemAppUrl = "https://minicskh-2afa.onrender.com/",
                Steps = new()
                {
                    new()
                    {
                        StepOrder = 1,
                        Title = "Tuân thủ Bảo vệ Dữ liệu Cá nhân theo NĐ 13/2023/NĐ-CP",
                        Explanation = "Chỉ thu thập thông tin tối thiểu phục vụ giao hàng, xuất hóa đơn & bảo hành (Tên, SĐT, Địa chỉ, Email/MST); mã hóa và phân quyền chặt chẽ, tuyệt đối không mua bán hoặc lộ lọt danh sách khách hàng.",
                        LawReference = "NĐ 13/2023/NĐ-CP",
                        PracticalExample = "Che/ẩn một phần dữ liệu nhạy cảm trên giao diện công khai; chỉ tài khoản Admin được phép xuất hoặc gửi chiến dịch CSKH."
                    },
                    new()
                    {
                        StepOrder = 2,
                        Title = "Chấm điểm Chống bom COD & Xác nhận đơn giá trị cao",
                        Explanation = "Kiểm tra lịch sử nhận hàng, gọi/nhắn ZNS xác nhận với các đơn COD giá trị cao (>500k) hoặc vùng tỷ lệ hoàn cao để giảm thiệt hại cước 2 chiều 28.000đ/đơn và chi phí Ads bị đốt.",
                        LawReference = "Quy trình kiểm soát rủi ro MiniWMS / MiniCSKH",
                        PracticalExample = "Giảm tỷ lệ hoàn từ 15% xuống 6% trên lô 200 bộ Đèn màn hình giúp tiết kiệm ngay ~504.000đ cước hoàn trực tiếp."
                    },
                    new()
                    {
                        StepOrder = 3,
                        Title = "Phân khúc VIP / B2B & Tự động hóa CSKH sau bán (MiniCSKH + MiniLoyalty)",
                        Explanation = "Gắn thẻ khách hàng mua lại nhiều lần hoặc đặt đơn B2B, gửi hướng dẫn sử dụng qua Email/ZNS sau khi giao thành công và tặng voucher tái mua giảm chi phí Ads.",
                        LawReference = "Nghị định 52/2013 & Luật Bảo vệ NTD 2023 (Không spam trái phép)",
                        PracticalExample = "Khách mua Đèn màn hình được gợi ý combo Arm màn hình & Thảm bàn da PU với chi phí quảng cáo gần như 0đ."
                    }
                },
                CommonPitfalls = new()
                {
                    "Lưu trữ tràn lan file Excel danh sách SĐT/địa chỉ khách không phân quyền, vi phạm NĐ 13/2023.",
                    "Gửi tin nhắn quảng cáo hàng loạt cho khách đã hủy đăng ký (Unsubscribed).",
                    "Không phân tích nguyên nhân đơn hoàn COD theo từng tỉnh/kênh bán để tối ưu lại quảng cáo."
                }
            },
            new()
            {
                Code = "PB-SALES-09",
                Domain = "Bán hàng & Đại lý",
                Title = "Bán hàng Lõi (MiniHTC 7 phân hệ / 952 màn hình), Phân phối Đại lý (MiniDMS SOR/DC/VIN/LXX), Showroom 360° & Khuyến mãi NĐ 81/2018",
                LegalCitations = new()
                {
                    "Luật Thương mại 2005 (Mua bán hàng hóa & Đại lý thương mại)",
                    "Nghị định 81/2018/NĐ-CP (Hạn mức, thông báo & đăng ký khuyến mãi)",
                    "Nghị định 70/2025/NĐ-CP (Xuất hóa đơn điện tử tại thời điểm chuyển giao / bàn giao)"
                },
                Summary = "Chuẩn hóa chuỗi thương mại từ danh mục sản phẩm (MiniPIM), định giá biên lãi (MiniPricing), khuyến mãi (MiniPromo), trải nghiệm Showroom 360° & lái thử (MiniShowroom), đơn hàng đặt cọc (MiniSales) tới bán hàng lõi MiniHTC và phân phối đại lý MiniDMS theo luồng SOR/DC/VIN/LXX.",
                QuickFormulaOrRule = "MiniPIM + MiniPricing -> MiniShowroom/MiniPromo -> MiniSales (Đặt cọc) -> MiniHTC / MiniDMS (SOR->DC->VIN->LXX) -> Xuất HĐĐT khi bàn giao",
                EcosystemAppName = "MiniHTC & MiniDMS",
                EcosystemAppUrl = "https://minihtc-vbx1.onrender.com/",
                Steps = new()
                {
                    new()
                    {
                        StepOrder = 1,
                        Title = "Chuẩn hóa Danh mục (MiniPIM), Định giá (MiniPricing) & Khuyến mãi (MiniPromo)",
                        Explanation = "Thiết lập cấu trúc SKU thống nhất trên MiniPIM, kiểm soát giá sàn theo Landed Cost trên MiniPricing và giới hạn mức giảm giá tối đa 50% (hoặc theo chương trình tập trung) đúng NĐ 81/2018 trên MiniPromo.",
                        LawReference = "NĐ 81/2018/NĐ-CP & Luật Thương mại 2005",
                        PracticalExample = "SKU Đèn màn hình Pro giá vốn Landed Cost 215.000đ -> Niêm yết 449.000đ, voucher MiniPromo tối đa 45.000đ (10%) giữ biên ròng > 18%."
                    },
                    new()
                    {
                        StepOrder = 2,
                        Title = "Phễu Showroom 360°, Đơn đặt cọc (MiniSales) & Hệ thống lõi (MiniHTC)",
                        Explanation = "Khách xem mẫu/lái thử qua MiniShowroom, chốt giữ hàng đặt cọc trên MiniSales và đồng bộ về MiniHTC (7 phân hệ, 952 màn hình) để điều phối bàn giao.",
                        LawReference = "Luật Thương mại 2005 & Bộ luật Dân sự 2015 (Điều 328 Đặt cọc)",
                        PracticalExample = "Đơn đại lý đặt cọc 30.000.000đ (30%) cho 300 sản phẩm qua MiniSales; tiền cọc hạch toán TK 131 chưa ghi nhận doanh thu tới khi bàn giao."
                    },
                    new()
                    {
                        StepOrder = 3,
                        Title = "Phân phối Đại lý SOR/DC/VIN/LXX (MiniDMS) & Xuất hóa đơn bàn giao (NĐ 70/2025)",
                        Explanation = "MiniDMS quản lý chỉ tiêu đặt hàng SOR, điều chuyển kho DC, định danh số khung/serial VIN và xuất phiếu giao LXX cho đại lý; kế toán xuất hóa đơn ngay tại thời điểm bàn giao hàng.",
                        LawReference = "NĐ 70/2025/NĐ-CP (Thời điểm lập HĐĐT)",
                        PracticalExample = "Khi MiniDMS chuyển trạng thái LXX hoàn tất bàn giao lô 100.000.000đ cho đại lý cấp 1, QinvoiceLite lập HĐĐT 100tr + VAT 8tr cùng ngày."
                    }
                },
                CommonPitfalls = new()
                {
                    "Chạy khuyến mãi giảm giá > 50% hoặc tặng quà mà không thông báo Sở Công Thương theo NĐ 81/2018.",
                    "Ghi nhận tiền đặt cọc đơn hàng vào doanh thu chịu thuế ngay trước khi bàn giao hàng hóa.",
                    "Xuất hàng từ kho DC cho đại lý theo luồng LXX nhưng chậm xuất hóa đơn sang tháng sau."
                }
            },
            new()
            {
                Code = "PB-SERVICE-10",
                Domain = "Dịch vụ sau bán & Bảo hành",
                Title = "Đặt lịch xưởng (MiniBooking/MiniMobile), Lệnh RO đa dòng -> FNS (MiniService), Phụ tùng, Hồ sơ VIN, Bảo hiểm & CSKH 24h/72h/MACE",
                LegalCitations = new()
                {
                    "Luật Bảo vệ Quyền lợi Người tiêu dùng 2023 (19/2023/QH15 — Nghĩa vụ bảo hành & minh bạch báo giá)",
                    "Luật Kinh doanh Bảo hiểm 2022 (08/2022/QH15 — Giám định & bồi thường tổn thất)",
                    "Thông tư 200/2014 & TT 133/2016 (Trích lập dự phòng bảo hành sản phẩm TK 352)"
                },
                Summary = "Vận hành khép kín dịch vụ sau bán: đặt lịch xưởng (MiniBooking, MiniMobile), quản lý hồ sơ VIN/tài sản (MiniVehicle), xuất kho & luân chuyển phụ tùng (MiniParts), xử lý lệnh sửa chữa đa dòng RO (Công việc + Phụ tùng -> FNS) và bảo hành NPP/Hãng (MiniService), giám định bảo hiểm (MiniInsurance), CSKH 24h/72h/MACE & cộng điểm (MiniLoyalty).",
                QuickFormulaOrRule = "MiniBooking/MiniMobile -> MiniVehicle (VIN) -> MiniService RO (Công việc + MiniParts -> FNS) -> MiniInsurance / Bảo hành TK 352 -> CSKH 24h/72h/MACE + MiniLoyalty",
                EcosystemAppName = "MiniService",
                EcosystemAppUrl = "https://miniservice-ev12.onrender.com/",
                Steps = new()
                {
                    new()
                    {
                        StepOrder = 1,
                        Title = "Đặt lịch xưởng (MiniBooking/MiniMobile), Tra cứu VIN (MiniVehicle) & Kho Phụ tùng (MiniParts)",
                        Explanation = "Khách đặt hẹn qua MiniMobile hoặc MiniBooking; cố vấn dịch vụ mở hồ sơ tài sản/VIN trên MiniVehicle để xem lịch sử và giữ phụ tùng từ MiniParts trước khi xe/thiết bị vào xưởng.",
                        LawReference = "Luật 19/2023/QH15 (Công khai bảng giá dịch vụ & linh kiện)",
                        PracticalExample = "Lịch hẹn bảo dưỡng 09:00 giữ trước bộ lọc & phụ tùng trị giá 1.850.000đ trên MiniParts, giảm 40% thời gian chờ tại xưởng."
                    },
                    new()
                    {
                        StepOrder = 2,
                        Title = "Lệnh sửa chữa đa dòng RO (Công việc + Phụ tùng -> FNS), Bảo hành NPP/Hãng & Dự phòng TK 352",
                        Explanation = "MiniService tách rõ dòng tiền công KTV và dòng phụ tùng trên RO tới khi chốt FNS; với ca bảo hành NPP/Hãng, chi phí bảo hành thực tế bù đắp từ quỹ dự phòng TK 3521.",
                        LawReference = "TT 200/2014 & TT 133/2016 (TK 352 Dự phòng phải trả bảo hành)",
                        PracticalExample = "RO-2026-088 gồm Công thay thế 450.000đ + Phụ tùng 2.100.000đ -> Chốt FNS 2.550.000đ; doanh nghiệp trích dự phòng bảo hành 1.5% doanh thu (~3.000.000đ/lô) vào TK 3521."
                    },
                    new()
                    {
                        StepOrder = 3,
                        Title = "Giám định Bảo hiểm (MiniInsurance), CSKH 24h/72h/MACE & Tích điểm (MiniLoyalty)",
                        Explanation = "Ca tổn thất vật chất chuyển qua MiniInsurance lập hồ sơ giám định bồi thường; sau giao trả FNS, hệ thống chạy CSKH 24h/72h/khảo sát MACE và cộng điểm MiniLoyalty.",
                        LawReference = "Luật Kinh doanh Bảo hiểm 2022 & Luật Bảo vệ NTD 2023",
                        PracticalExample = "Ca bồi thường bảo hiểm 18.000.000đ (miễn thường khách trả 500.000đ, bảo hiểm trả 17.500.000đ); sau 24h khách nhận tin nhắn khảo sát MACE và +180 điểm Loyalty."
                    }
                },
                CommonPitfalls = new()
                {
                    "Thay thế phụ tùng phát sinh ngoài báo giá ban đầu mà không có xác nhận đồng ý của khách hàng (vi phạm Luật BVQL NTD 2023).",
                    "Không trích lập dự phòng bảo hành TK 352 dẫn đến biến động chi phí đột biến khi phát sinh lỗi hàng loạt.",
                    "Quên đối soát xác lỗi phụ tùng bảo hành để thu hồi công nợ từ NPP/Hãng."
                }
            },
            new()
            {
                Code = "PB-PAY-11",
                Domain = "Thanh toán, Ký số & TVAN",
                Title = "Thu hộ không tiền mặt VietQR/VNPay/MoMo (MiniPay), Đối soát tự động (MiniReconcile), Ký số (MiniSign) & Truyền nhận CQT 202 (MiniTVAN)",
                LegalCitations = new()
                {
                    "Luật Thuế GTGT sửa đổi 2025/2026 (Điều kiện chứng từ thanh toán không dùng tiền mặt để khấu trừ VAT)",
                    "Luật Giao dịch điện tử 2023 (20/2023/QH15 — Giá trị pháp lý chữ ký số & chứng từ điện tử)",
                    "Nghị định 123/2020/NĐ-CP & Nghị định 70/2025/NĐ-CP (Chuẩn truyền nhận dữ liệu HĐĐT 202)"
                },
                Summary = "Đảm bảo 100% dòng tiền minh bạch và hợp lệ thuế: thu hộ VietQR/VNPay/MoMo qua MiniPay, đối soát tự động sao kê ngân hàng & tiền sàn/COD trên MiniReconcile, ký số tập trung RSA/XAdES/OTP trên MiniSign và truyền nhận thông điệp 202 trực tiếp Tổng cục Thuế qua MiniTVAN.",
                QuickFormulaOrRule = "MiniPay (VietQR/VNPay/MoMo) -> MiniReconcile (Khớp sao kê & COD) -> MiniSign (RSA/XAdES) -> MiniTVAN (Thông điệp 202 CQT)",
                EcosystemAppName = "MiniPay & MiniReconcile",
                EcosystemAppUrl = "https://minipay-yvvf.onrender.com/",
                Steps = new()
                {
                    new()
                    {
                        StepOrder = 1,
                        Title = "Thu hộ & Chi trả không dùng tiền mặt (MiniPay: VietQR / VNPay / MoMo)",
                        Explanation = "Tạo mã VietQR động gắn định danh đơn hàng/lô hàng và thực hiện thanh toán đầu vào qua chuyển khoản ngân hàng công ty để bảo toàn 100% quyền khấu trừ thuế GTGT đầu vào.",
                        LawReference = "Luật Thuế GTGT sửa đổi 2025/2026",
                        PracticalExample = "Thanh toán phí logistics 8.500.000đ và hóa đơn dịch vụ 4.200.000đ bằng chuyển khoản qua tài khoản công ty -> Đủ điều kiện khấu trừ toàn bộ VAT TK 1331."
                    },
                    new()
                    {
                        StepOrder = 2,
                        Title = "Đối soát tự động Sao kê Ngân hàng, Ví sàn & Tiền thu hộ COD (MiniReconcile)",
                        Explanation = "Khớp tự động từng giao dịch ngân hàng, bảng kê giải ngân Shopee/TikTok và đối soát cước hoàn COD để phát hiện ngay chênh lệch phí sàn hoặc đơn thất lạc.",
                        LawReference = "TT 200/2014 & NĐ 117/2025 (Đối soát thuế sàn khấu trừ)",
                        PracticalExample = "Phát hiện nhanh chênh lệch 1.240.000đ tiền COD chưa đối soát trên tổng 185 đơn tháng 12 trong 3 giây."
                    },
                    new()
                    {
                        StepOrder = 3,
                        Title = "Ký số tập trung XAdES/OTP (MiniSign) & Truyền nhận HĐĐT 202 tới CQT (MiniTVAN)",
                        Explanation = "Sử dụng HSM/ký số tập trung chuẩn RSA/XAdES/OTP trên MiniSign để ký hàng loạt hợp đồng và hóa đơn, sau đó MiniTVAN gửi thông điệp 202 tới CQT và nhận mã xác thực.",
                        LawReference = "Luật Giao dịch điện tử 2023 & NĐ 70/2025",
                        PracticalExample = "Ký số & truyền 250 hóa đơn máy tính tiền cuối ngày qua thông điệp 202 với thời gian cấp mã CQT trung bình < 2 giây/hóa đơn."
                    }
                },
                CommonPitfalls = new()
                {
                    "Thanh toán tiền mặt cho hóa đơn mua hàng hóa/dịch vụ dẫn đến bị loại quyền khấu trừ VAT đầu vào theo quy định mới 2025/2026.",
                    "Không đối soát bảng kê giải ngân sàn TMĐT khiến mất tiền phí phụ thu ẩn hoặc hạch toán sai số thuế sàn đã nộp thay.",
                    "Xuất hóa đơn ký số nhưng lỗi truyền nhận thông điệp 202 lên CQT mà không theo dõi trạng thái cấp mã trên MiniTVAN."
                }
            },
            new()
            {
                Code = "PB-GOV-12",
                Domain = "Quản trị, Nhân sự & Hạ tầng",
                Title = "Định danh 1 cửa MiniSSO (OIDC/RS256), Phân quyền MiniRBAC, Nhân sự/Hoa hồng MiniHR (BHXH 2024), Địa giới MiniGeo 2025, MiniForm, MiniGate & MacroFlowAtlas",
                LegalCitations = new()
                {
                    "Bộ luật Lao động 2019 (Hợp đồng lao động, tiền lương, thời giờ làm việc)",
                    "Luật Bảo hiểm xã hội 2024 (41/2024/QH15 — Hiệu lực từ 01/07/2025)",
                    "Nghị định 13/2023/NĐ-CP (Bảo vệ dữ liệu cá nhân của nhân sự và khách hàng)"
                },
                Summary = "Hoàn thiện nền tảng quản trị & hạ tầng cho toàn bộ 35 ứng dụng: đăng nhập 1 cửa OIDC/RS256 (MiniSSO), phân quyền công khai vs quản trị (MiniRBAC), tính lương & hoa hồng Sales/KTV theo Luật BHXH 2024 (MiniHR), địa giới hành chính VN 2025 (MiniGeo), phê duyệt biểu mẫu (MiniForm), API Gateway (MiniGate) và dữ liệu vĩ mô 10 năm (MacroFlowAtlas).",
                QuickFormulaOrRule = "MiniSSO (RS256) + MiniRBAC (Role Guard) -> MiniHR (Lương + Hoa hồng + BHXH 2024) + MiniForm -> MiniGeo 2025 + MiniGate + MacroFlowAtlas",
                EcosystemAppName = "MiniSSO & MiniHR",
                EcosystemAppUrl = "https://minisso-pw2f.onrender.com/",
                Steps = new()
                {
                    new()
                    {
                        StepOrder = 1,
                        Title = "Định danh OIDC/RS256 (MiniSSO) & Phân quyền RBAC bảo vệ dữ liệu NĐ 13/2023 (MiniRBAC)",
                        Explanation = "Mọi nhân sự đăng nhập tập trung qua MiniSSO (JWT ký RS256 xác thực qua JWKS); MiniRBAC tách bạch rạch ròi giao diện công khai (chỉ xem mô phỏng) với quyền Admin/Kế toán/Sales.",
                        LawReference = "NĐ 13/2023/NĐ-CP & Tiêu chuẩn an toàn OAuth2/OIDC",
                        PracticalExample = "Tài khoản Sales chỉ xem được giá bán & tồn kho khả dụng, không xem được bảng lương MiniHR hay cấu hình API key hệ thống."
                    },
                    new()
                    {
                        StepOrder = 2,
                        Title = "Quản trị Nhân sự, Hoa hồng Sales/KTV, BHXH 2024 (MiniHR) & Luồng duyệt (MiniForm)",
                        Explanation = "MiniHR tự động tính hoa hồng theo đơn giao thành công / lệnh RO FNS, trích BHXH bắt buộc theo Luật BHXH 2024 (áp dụng cho cả HĐLĐ >= 1 tháng và nhóm mở rộng), kết hợp MiniForm duyệt tạm ứng/chi phí.",
                        LawReference = "Bộ luật Lao động 2019 & Luật BHXH 2024 (hiệu lực 07/2025)",
                        PracticalExample = "Nhân viên kinh doanh đạt doanh số 250.000.000đ nhận lương cứng 9.000.000đ + hoa hồng 2% = 5.000.000đ; tính đúng tỷ lệ BHXH DN 21.5% & NLĐ 10.5%."
                    },
                    new()
                    {
                        StepOrder = 3,
                        Title = "Địa giới VN 2025 (MiniGeo), API Gateway (MiniGate) & Tín hiệu Vĩ mô 10 năm (MacroFlowAtlas)",
                        Explanation = "MiniGeo chuẩn hóa danh mục tỉnh/xã sau sắp xếp 2025 cho vận đơn & hóa đơn; MiniGate kiểm soát Rate Limit & health check toàn cụm; MacroFlowAtlas theo dõi chu kỳ tỷ giá CNY/VND 10 năm.",
                        LawReference = "Nghị quyết sắp xếp đơn vị hành chính 2025",
                        PracticalExample = "Khi tỷ giá CNY/VND trên MacroFlowAtlas tăng vượt 3.600đ, PersonalOpsHub tự động cảnh báo điều chỉnh giá bán trên MiniPricing."
                    }
                },
                CommonPitfalls = new()
                {
                    "Dùng chung tài khoản Admin cho mọi nhân viên bán hàng/kho dẫn đến lộ lọt dữ liệu cá nhân theo NĐ 13/2023.",
                    "Quên rà soát đối tượng đóng BHXH bắt buộc mở rộng theo Luật BHXH 2024 có hiệu lực từ 07/2025.",
                    "Không cập nhật địa giới hành chính mới trên địa chỉ xuất hóa đơn dẫn đến sai thông tin người mua trên HĐĐT."
                }
            }
        };

        return new TaxPlaybooksResponse
        {
            Total = playbooks.Count,
            Playbooks = playbooks
        };
    }

    public ShipmentBatchEvaluatedDto EvaluateBatch(
        ShipmentBatch batch,
        IReadOnlyList<ShipmentExpenseItem> expenses,
        IReadOnlyList<WarehouseMovementLog> movements,
        DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var breakdown = CalculateBreakdown(batch, expenses, "GOODS", includeForeignAdsFct: false);
        var entries = BuildAccountingEntries(batch, breakdown);
        var workflow = BuildWorkflowStages(batch);
        var waypoints = BuildRouteWaypoints(batch);
        var (slaStatus, slaDetail) = EvaluateSla(batch, now);
        var stockAvailable = Math.Max(0, batch.QuantityReceived - batch.QuantitySold - batch.QuantityDamaged);

        var stageMeta = StageDefinitions.FirstOrDefault(s => s.Stage == batch.CurrentStage);

        return new ShipmentBatchEvaluatedDto
        {
            Id = batch.Id,
            BatchCode = batch.BatchCode,
            SkuCode = batch.SkuCode,
            ProductName = batch.ProductName,
            Category = batch.Category,
            SupplierName = batch.SupplierName,
            HsCode = batch.HsCode,
            ImportMode = batch.ImportMode,
            TaxEntityType = NormalizeTaxEntity(batch.TaxEntityType),
            HasCoFormE = batch.HasCoFormE,
            QuantityOrdered = batch.QuantityOrdered,
            QuantityReceived = batch.QuantityReceived,
            QuantitySold = batch.QuantitySold,
            QuantityDamaged = batch.QuantityDamaged,
            StockAvailable = stockAvailable,
            FactoryUnitPriceCny = batch.FactoryUnitPriceCny,
            CnyRate = batch.CnyRate,
            DomesticCnFreightVnd = batch.DomesticCnFreightVnd,
            InternationalFreightVnd = batch.InternationalFreightVnd,
            CustomsBrokerFeeVnd = batch.CustomsBrokerFeeVnd,
            ImportDutyRatePct = batch.ImportDutyRatePct,
            ImportVatRatePct = batch.ImportVatRatePct,
            ExpectedUnitSalePriceVnd = batch.ExpectedUnitSalePriceVnd,
            PlatformFeePct = batch.PlatformFeePct,
            AdsBudgetVnd = batch.AdsBudgetVnd,
            ReturnRatePct = batch.ReturnRatePct,
            CurrentStage = batch.CurrentStage,
            CurrentStageLabel = stageMeta.Title ?? $"Bước {batch.CurrentStage}",
            OriginHubName = batch.OriginHubName,
            OriginLat = batch.OriginLat,
            OriginLng = batch.OriginLng,
            BorderGateName = batch.BorderGateName,
            BorderLat = batch.BorderLat,
            BorderLng = batch.BorderLng,
            CurrentLocationName = batch.CurrentLocationName,
            CurrentLat = batch.CurrentLat,
            CurrentLng = batch.CurrentLng,
            DestinationWarehouse = batch.DestinationWarehouse,
            DestLat = batch.DestLat,
            DestLng = batch.DestLng,
            CarrierName = batch.CarrierName,
            TrackingCode = batch.TrackingCode,
            CustomsDeclarationNo = batch.CustomsDeclarationNo,
            CustomsNumberIsTemporary = IsTemporaryCustomsNumber(batch.Id, batch.CustomsDeclarationNo),
            MiniStampBatchCode = batch.MiniStampBatchCode,
            MiniStampQuantity = batch.MiniStampQuantity,
            MiniStampVerifyUrl = batch.MiniStampVerifyUrl,
            InvoiceNumber = batch.InvoiceNumber,
            InvoiceStatus = InvoiceStatusOf(batch),
            InvoiceNumberIsTemporary = IsTemporaryInvoiceNumber(batch),
            OrderDateUtc = batch.OrderDateUtc,
            CustomsDeadlineUtc = batch.CustomsDeadlineUtc,
            WarehouseDeadlineUtc = batch.WarehouseDeadlineUtc,
            TargetSelloutDeadlineUtc = batch.TargetSelloutDeadlineUtc,
            SlaStatus = slaStatus,
            SlaDetail = slaDetail,
            Notes = batch.Notes,
            UpdatedAtUtc = batch.UpdatedAtUtc,
            Breakdown = breakdown,
            Expenses = expenses.ToList(),
            Movements = movements.ToList(),
            AccountingEntries = entries,
            WorkflowStages = workflow,
            RouteWaypoints = waypoints
        };
    }

    public async Task<ShipmentBatchEvaluatedDto> CreateBatchAsync(
        AppDbContext db,
        CreateShipmentBatchRequest req,
        CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var batchCode = req.BatchCode.Trim().ToUpperInvariant();
        var skuCode = req.SkuCode.Trim().ToUpperInvariant();
        var regime = NormalizeTaxEntity(req.TaxEntityType);

        var entity = new ShipmentBatch
        {
            BatchCode = batchCode,
            SkuCode = skuCode,
            ProductName = req.ProductName.Trim(),
            Category = req.Category.Trim(),
            SupplierName = req.SupplierName.Trim(),
            HsCode = req.HsCode.Trim(),
            ImportMode = string.IsNullOrWhiteSpace(req.ImportMode)
                ? (req.HasCoFormE ? "Chính ngạch C/O Form E" : "Chính ngạch Không C/O")
                : req.ImportMode.Trim(),
            TaxEntityType = regime,
            HasCoFormE = req.HasCoFormE,
            QuantityOrdered = req.QuantityOrdered,
            QuantityReceived = req.CurrentStage >= 4 ? req.QuantityOrdered : 0,
            QuantitySold = 0,
            QuantityDamaged = Math.Min(req.QuantityDamaged, req.QuantityOrdered),
            FactoryUnitPriceCny = req.FactoryUnitPriceCny,
            CnyRate = req.CnyRate,
            DomesticCnFreightVnd = req.DomesticCnFreightVnd,
            InternationalFreightVnd = req.InternationalFreightVnd,
            CustomsBrokerFeeVnd = req.CustomsBrokerFeeVnd,
            ImportDutyRatePct = req.ImportDutyRatePct,
            ImportVatRatePct = req.ImportVatRatePct,
            ExpectedUnitSalePriceVnd = req.ExpectedUnitSalePriceVnd,
            PlatformFeePct = req.PlatformFeePct,
            AdsBudgetVnd = req.AdsBudgetVnd,
            ReturnRatePct = req.ReturnRatePct,
            CurrentStage = Math.Clamp(req.CurrentStage, 1, 7),
            OriginHubName = req.OriginHubName.Trim(),
            OriginLat = req.OriginLat,
            OriginLng = req.OriginLng,
            BorderGateName = req.BorderGateName.Trim(),
            BorderLat = req.BorderLat,
            BorderLng = req.BorderLng,
            CurrentLocationName = req.CurrentLocationName.Trim(),
            CurrentLat = req.CurrentLat,
            CurrentLng = req.CurrentLng,
            DestinationWarehouse = req.DestinationWarehouse.Trim(),
            DestLat = req.DestLat,
            DestLng = req.DestLng,
            CarrierName = req.CarrierName.Trim(),
            TrackingCode = string.IsNullOrWhiteSpace(req.TrackingCode) ? $"VL-{now:yyMMdd}-{Random.Shared.Next(100, 999)}" : req.TrackingCode.Trim(),
            OrderDateUtc = now,
            CustomsDeadlineUtc = now.AddDays(7),
            WarehouseDeadlineUtc = now.AddDays(10),
            TargetSelloutDeadlineUtc = now.AddDays(45),
            Notes = req.Notes.Trim(),
            UpdatedAtUtc = now
        };

        db.ShipmentBatches.Add(entity);
        await db.SaveChangesAsync(ct);

        return EvaluateBatch(entity, Array.Empty<ShipmentExpenseItem>(), Array.Empty<WarehouseMovementLog>(), now);
    }

    public async Task<(bool Found, ShipmentBatchEvaluatedDto? Batch)> AddExpenseAsync(
        AppDbContext db,
        int batchId,
        AddShipmentExpenseRequest req,
        CancellationToken ct = default)
    {
        var batch = await db.ShipmentBatches.FirstOrDefaultAsync(x => x.Id == batchId, ct);
        if (batch == null) return (false, null);

        var now = DateTime.UtcNow;
        var item = new ShipmentExpenseItem
        {
            BatchId = batchId,
            ExpenseType = req.ExpenseType.Trim(),
            Description = req.Description.Trim(),
            AmountVnd = req.AmountVnd,
            HasVatInvoice = req.HasVatInvoice,
            IncurredAtUtc = now
        };

        db.ShipmentExpenseItems.Add(item);
        batch.UpdatedAtUtc = now;
        await db.SaveChangesAsync(ct);

        var evaluated = await GetBatchByIdAsync(db, batchId, ct);
        return (true, evaluated);
    }

    public async Task<bool> DeleteExpenseAsync(AppDbContext db, int expenseId, CancellationToken ct = default)
    {
        var item = await db.ShipmentExpenseItems.FirstOrDefaultAsync(x => x.Id == expenseId, ct);
        if (item == null) return false;

        var batch = await db.ShipmentBatches.FirstOrDefaultAsync(x => x.Id == item.BatchId, ct);
        if (batch != null)
        {
            batch.UpdatedAtUtc = DateTime.UtcNow;
        }

        db.ShipmentExpenseItems.Remove(item);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<(bool Found, string? Error, ShipmentBatchEvaluatedDto? Batch)> AddMovementAsync(
        AppDbContext db,
        int batchId,
        AddWarehouseMovementRequest req,
        CancellationToken ct = default)
    {
        var moveType = req.MovementType.Trim().ToUpperInvariant();
        if (!AllowedMovementTypes.Contains(moveType))
        {
            return (true, $"Loại biến động kho '{req.MovementType}' không hợp lệ.", null);
        }

        return await DbUtil.ExecuteInTransactionAsync(db, async token =>
        {
            var batch = await db.ShipmentBatches.FirstOrDefaultAsync(x => x.Id == batchId, token);
            if (batch == null)
            {
                return (false, (string?)null, (ShipmentBatchEvaluatedDto?)null);
            }

            var available = Math.Max(0, batch.QuantityReceived - batch.QuantitySold - batch.QuantityDamaged);

            switch (moveType)
            {
                case "NHẬP KHO":
                    batch.QuantityReceived += req.Quantity;
                    if (batch.CurrentStage < 4)
                    {
                        batch.CurrentStage = 4;
                        batch.CurrentLocationName = batch.DestinationWarehouse;
                        batch.CurrentLat = batch.DestLat;
                        batch.CurrentLng = batch.DestLng;
                    }
                    break;

                case "XUẤT BÁN":
                    if (req.Quantity > available)
                    {
                        return (true, $"Tồn kho khả dụng chỉ còn {available} sản phẩm, không thể xuất bán {req.Quantity}.", null);
                    }
                    batch.QuantitySold += req.Quantity;
                    break;

                case "HOÀN COD NHẬP LẠI":
                    if (req.Quantity > batch.QuantitySold)
                    {
                        return (true, $"Số lượng hoàn COD ({req.Quantity}) vượt quá số lượng đã xuất bán ({batch.QuantitySold}).", null);
                    }
                    batch.QuantitySold -= req.Quantity;
                    break;

                case "XUẤT HỦY / LỖI":
                    if (req.Quantity > available)
                    {
                        return (true, $"Tồn kho khả dụng chỉ còn {available} sản phẩm, không thể xuất hủy {req.Quantity}.", null);
                    }
                    batch.QuantityDamaged += req.Quantity;
                    break;

                case "ĐIỀU CHUYỂN KHO":
                    if (!string.IsNullOrWhiteSpace(req.WarehouseName))
                    {
                        batch.DestinationWarehouse = req.WarehouseName.Trim();
                        batch.CurrentLocationName = req.WarehouseName.Trim();
                    }
                    break;
            }

            var now = DateTime.UtcNow;
            var warehouseName = string.IsNullOrWhiteSpace(req.WarehouseName)
                ? batch.DestinationWarehouse
                : req.WarehouseName.Trim();
            var refCode = string.IsNullOrWhiteSpace(req.ReferenceCode)
                ? $"WMS-{now:yyMMddHHmm}"
                : req.ReferenceCode.Trim();

            var log = new WarehouseMovementLog
            {
                BatchId = batchId,
                MovementType = moveType,
                WarehouseName = warehouseName,
                Quantity = req.Quantity,
                ReferenceCode = refCode,
                Note = req.Note.Trim(),
                MovedAtUtc = now
            };

            batch.UpdatedAtUtc = now;
            db.WarehouseMovementLogs.Add(log);
            await db.SaveChangesAsync(token);

            var expenses = await db.ShipmentExpenseItems.AsNoTracking()
                .Where(x => x.BatchId == batchId)
                .OrderByDescending(x => x.IncurredAtUtc)
                .ToListAsync(token);
            var movements = await db.WarehouseMovementLogs.AsNoTracking()
                .Where(x => x.BatchId == batchId)
                .OrderByDescending(x => x.MovedAtUtc)
                .ToListAsync(token);

            return (true, (string?)null, EvaluateBatch(batch, expenses, movements, now));
        }, ct);
    }

    public async Task<(bool Found, ShipmentBatchEvaluatedDto? Batch)> AdvanceStageAsync(
        AppDbContext db,
        int batchId,
        AdvanceStageRequest? req,
        CancellationToken ct = default)
    {
        return await DbUtil.ExecuteInTransactionAsync(db, async token =>
        {
            var batch = await db.ShipmentBatches.FirstOrDefaultAsync(x => x.Id == batchId, token);
            if (batch == null)
            {
                return (false, (ShipmentBatchEvaluatedDto?)null);
            }

            var now = DateTime.UtcNow;
            var nextStage = req?.TargetStage.HasValue == true
                ? Math.Clamp(req.TargetStage.Value, 1, 7)
                : Math.Min(7, batch.CurrentStage + 1);

            batch.CurrentStage = Math.Max(batch.CurrentStage, nextStage);

            if (!string.IsNullOrWhiteSpace(req?.CustomsDeclarationNo) && !IsTemporaryCustomsNumber(batch.Id, req.CustomsDeclarationNo.Trim()))
            {
                batch.CustomsDeclarationNo = req.CustomsDeclarationNo.Trim();
            }
            if (!string.IsNullOrWhiteSpace(req?.MiniStampBatchCode))
            {
                batch.MiniStampBatchCode = req.MiniStampBatchCode.Trim();
            }
            if (!string.IsNullOrWhiteSpace(req?.InvoiceNumber) && !IsTemporaryInvoiceNumber(batch.Id, batch.BatchCode, req.InvoiceNumber.Trim()))
            {
                batch.InvoiceNumber = req.InvoiceNumber.Trim();
                batch.InvoiceStatus = "Đã phát hành";
            }

            if (batch.CurrentStage == 2 && string.IsNullOrWhiteSpace(req?.CurrentLocationName))
            {
                batch.CurrentLocationName = $"Đang trung chuyển tới {batch.BorderGateName}";
                batch.CurrentLat = (batch.OriginLat + batch.BorderLat) / 2.0;
                batch.CurrentLng = (batch.OriginLng + batch.BorderLng) / 2.0;
            }

            if (batch.CurrentStage >= 3)
            {
                if (batch.CurrentStage == 3 && string.IsNullOrWhiteSpace(req?.CurrentLocationName))
                {
                    batch.CurrentLocationName = batch.BorderGateName;
                    batch.CurrentLat = batch.BorderLat;
                    batch.CurrentLng = batch.BorderLng;
                }
            }

            if (batch.CurrentStage >= 4)
            {
                if (batch.QuantityReceived == 0)
                {
                    batch.QuantityReceived = batch.QuantityOrdered;
                }

                batch.CurrentLocationName = batch.DestinationWarehouse;
                batch.CurrentLat = batch.DestLat;
                batch.CurrentLng = batch.DestLng;

                var hasInbound = await db.WarehouseMovementLogs
                    .AnyAsync(x => x.BatchId == batchId && x.MovementType == "NHẬP KHO", token);

                if (!hasInbound)
                {
                    db.WarehouseMovementLogs.Add(new WarehouseMovementLog
                    {
                        BatchId = batchId,
                        MovementType = "NHẬP KHO",
                        WarehouseName = batch.DestinationWarehouse,
                        Quantity = batch.QuantityReceived,
                        ReferenceCode = $"PNK-{now:yyMM}-{batch.Id:D3}",
                        Note = string.IsNullOrWhiteSpace(req?.Note)
                            ? $"Tự động nhập kho {batch.DestinationWarehouse} sau bước thông quan ({CustomsNumberText(batch)})"
                            : req.Note.Trim(),
                        MovedAtUtc = now
                    });
                }
            }

            if (batch.CurrentStage >= 5)
            {
                if (string.IsNullOrWhiteSpace(batch.MiniStampBatchCode))
                {
                    batch.MiniStampBatchCode = $"MS-{now:yyyy}-{batch.Id:D4}";
                }
                if (batch.MiniStampQuantity == 0)
                {
                    batch.MiniStampQuantity = Math.Max(1, batch.QuantityOrdered - batch.QuantityDamaged);
                }
                if (string.IsNullOrWhiteSpace(batch.MiniStampVerifyUrl))
                {
                    batch.MiniStampVerifyUrl = $"https://ministamp-adcz.onrender.com/Verify?batch={Uri.EscapeDataString(batch.MiniStampBatchCode)}";
                }
            }

            if (batch.CurrentStage >= 6)
            {
                if (string.IsNullOrWhiteSpace(batch.InvoiceNumber)) batch.InvoiceStatus = "Chờ phát hành hóa đơn";
            }

            if (!string.IsNullOrWhiteSpace(req?.CurrentLocationName))
            {
                batch.CurrentLocationName = req.CurrentLocationName.Trim();
            }
            if (req?.CurrentLat.HasValue == true)
            {
                batch.CurrentLat = req.CurrentLat.Value;
            }
            if (req?.CurrentLng.HasValue == true)
            {
                batch.CurrentLng = req.CurrentLng.Value;
            }
            if (!string.IsNullOrWhiteSpace(req?.Note))
            {
                batch.Notes = req.Note.Trim();
            }

            batch.UpdatedAtUtc = now;
            await db.SaveChangesAsync(token);

            var expenses = await db.ShipmentExpenseItems.AsNoTracking()
                .Where(x => x.BatchId == batchId)
                .OrderByDescending(x => x.IncurredAtUtc)
                .ToListAsync(token);
            var movements = await db.WarehouseMovementLogs.AsNoTracking()
                .Where(x => x.BatchId == batchId)
                .OrderByDescending(x => x.MovedAtUtc)
                .ToListAsync(token);

            return (true, EvaluateBatch(batch, expenses, movements, now));
        }, ct);
    }

    public static TaxAndPnlBreakdownDto CalculateBreakdown(
        ShipmentBatch batch,
        IReadOnlyList<ShipmentExpenseItem> expenses,
        string activityType = "GOODS",
        bool includeForeignAdsFct = false)
    {
        var regime = NormalizeTaxEntity(batch.TaxEntityType);
        var normActivity = NormalizeActivityType(activityType);
        var meta = GetRegimeMeta(regime);

        var factoryTotalVnd = Round0(batch.QuantityOrdered * batch.FactoryUnitPriceCny * batch.CnyRate);
        var domesticCnVnd = Round0(batch.DomesticCnFreightVnd);
        var intlFreightVnd = Round0(batch.InternationalFreightVnd);
        var cifValueVnd = factoryTotalVnd + domesticCnVnd + intlFreightVnd;

        var standardImportDutyVnd = Round0(cifValueVnd * (batch.ImportDutyRatePct / 100m));
        var importDutyVnd = batch.HasCoFormE ? 0m : standardImportDutyVnd;
        var coFormEDutySavingsVnd = batch.HasCoFormE ? standardImportDutyVnd : 0m;
        var importVatVnd = Round0((cifValueVnd + importDutyVnd) * (batch.ImportVatRatePct / 100m));
        var customsBrokerFeeVnd = Round0(batch.CustomsBrokerFeeVnd);

        var totalIncidentalVnd = Round0(expenses.Sum(e => e.AmountVnd));
        var vatExpenseTotal = expenses.Where(e => e.HasVatInvoice).Sum(e => e.AmountVnd);
        var expenseInputVatVnd = Math.Round(vatExpenseTotal * 0.08m / 1.08m, 0, MidpointRounding.AwayFromZero);

        var totalLandedBatchCostVnd = cifValueVnd + importDutyVnd + importVatVnd + customsBrokerFeeVnd + totalIncidentalVnd;
        var sellableUnits = Math.Max(1, batch.QuantityOrdered - batch.QuantityDamaged);
        var landedCostPerUnitVnd = Round0(totalLandedBatchCostVnd / sellableUnits);

        var projectedRevenueVnd = Round0(sellableUnits * batch.ExpectedUnitSalePriceVnd);
        var realizedRevenueVnd = Round0(batch.QuantitySold * batch.ExpectedUnitSalePriceVnd);

        var platformFeeVnd = Round0(projectedRevenueVnd * (batch.PlatformFeePct / 100m));
        var adsCostVnd = Round0(batch.AdsBudgetVnd);
        var codReturnLossVnd = Round0(sellableUnits * (batch.ReturnRatePct / 100m) * CodReturnShipLossVnd);

        var foreignAdsFctVatVnd = includeForeignAdsFct ? Round0(adsCostVnd * 0.05m) : 0m;
        var foreignAdsFctCitVnd = includeForeignAdsFct ? Round0(adsCostVnd * 0.05m) : 0m;
        var foreignAdsFctTaxVnd = foreignAdsFctVatVnd + foreignAdsFctCitVnd;

        var (activityVatRate, activityPitRate) = normActivity switch
        {
            "AFFILIATE_SERVICE" => (0.05m, 0.02m),
            "MANUFACTURING_TRANSPORT" => (0.03m, 0.015m),
            _ => (0.01m, 0.005m)
        };

        decimal domesticOutputVatVnd;
        decimal deductibleInputVatVnd;
        decimal netVatPayableVnd;
        decimal incomeTaxVnd;
        decimal totalTaxPayableVnd;
        decimal netRevenueExVatVnd;
        decimal cogsExVatVnd;
        decimal ebitVnd;
        decimal grossProfitVnd;
        decimal netProfitAfterTaxVnd;
        int breakEvenUnits;

        var legalNotes = new List<string>();
        var platformWithholdingNote = string.Empty;

        switch (regime)
        {
            case "INDIVIDUAL_EXEMPT_1B":
            {
                domesticOutputVatVnd = 0m;
                incomeTaxVnd = 0m;
                deductibleInputVatVnd = 0m;
                netVatPayableVnd = 0m;
                totalTaxPayableVnd = importDutyVnd + importVatVnd + foreignAdsFctTaxVnd;

                netRevenueExVatVnd = projectedRevenueVnd;
                cogsExVatVnd = totalLandedBatchCostVnd;
                grossProfitVnd = projectedRevenueVnd - totalLandedBatchCostVnd;
                ebitVnd = projectedRevenueVnd - (totalLandedBatchCostVnd + platformFeeVnd + adsCostVnd + codReturnLossVnd);
                netProfitAfterTaxVnd = ebitVnd - foreignAdsFctTaxVnd;

                var contribPerUnit = (projectedRevenueVnd - platformFeeVnd - codReturnLossVnd) / sellableUnits;
                var fixedCost = totalLandedBatchCostVnd + adsCostVnd + foreignAdsFctTaxVnd;
                breakEvenUnits = contribPerUnit > 0m
                    ? SafeCeilToInt(fixedCost / int.MaxValue >= contribPerUnit ? int.MaxValue : fixedCost / contribPerUnit)
                    : 0;

                var platformHold = Round0(projectedRevenueVnd * (activityVatRate + activityPitRate));
                platformWithholdingNote = $"Sàn TMĐT có thanh toán tạm khấu trừ {((activityVatRate + activityPitRate) * 100m):0.##}% (~{platformHold:N0}đ) theo NĐ 117/2025; cuối năm hoàn thuế nếu tổng doanh thu <= 1 tỷ/năm.";
                legalNotes.Add("NĐ 141/2026/NĐ-CP: Miễn 0% GTGT và 0% TNCN nội địa cho cá nhân/HKD doanh thu <= 1 tỷ/năm.");
                legalNotes.Add("VAT nhập khẩu tại cửa khẩu không được khấu trừ, cộng trực tiếp vào giá vốn hàng bán.");
                break;
            }

            case "HKD_1B_3B_REVENUE":
            {
                domesticOutputVatVnd = Round0(projectedRevenueVnd * activityVatRate);
                incomeTaxVnd = Round0(projectedRevenueVnd * activityPitRate);
                deductibleInputVatVnd = 0m;
                netVatPayableVnd = domesticOutputVatVnd;
                totalTaxPayableVnd = importDutyVnd + importVatVnd + domesticOutputVatVnd + incomeTaxVnd + foreignAdsFctTaxVnd;

                netRevenueExVatVnd = projectedRevenueVnd;
                cogsExVatVnd = totalLandedBatchCostVnd;
                grossProfitVnd = projectedRevenueVnd - totalLandedBatchCostVnd;
                ebitVnd = projectedRevenueVnd - (totalLandedBatchCostVnd + platformFeeVnd + adsCostVnd + codReturnLossVnd);
                netProfitAfterTaxVnd = ebitVnd - domesticOutputVatVnd - incomeTaxVnd - foreignAdsFctTaxVnd;

                var contribPerUnit = (projectedRevenueVnd - platformFeeVnd - codReturnLossVnd - domesticOutputVatVnd - incomeTaxVnd) / sellableUnits;
                var fixedCost = totalLandedBatchCostVnd + adsCostVnd + foreignAdsFctTaxVnd;
                breakEvenUnits = contribPerUnit > 0m
                    ? SafeCeilToInt(fixedCost / int.MaxValue >= contribPerUnit ? int.MaxValue : fixedCost / contribPerUnit)
                    : 0;

                platformWithholdingNote = $"Sàn TMĐT khấu trừ thay {((activityVatRate + activityPitRate) * 100m):0.##}% = {(domesticOutputVatVnd + incomeTaxVnd):N0}đ (NĐ 117/2025). Bắt buộc HĐĐT máy tính tiền từ 1 tỷ/năm (NĐ 70/2025).";
                legalNotes.Add(normActivity == "AFFILIATE_SERVICE"
                    ? "Hoạt động Affiliate/Dịch vụ: chịu thuế suất 5% GTGT + 2% TNCN = 7% trên doanh thu."
                    : normActivity == "MANUFACTURING_TRANSPORT"
                        ? "Hoạt động Sản xuất/Gia công/Vận tải: chịu 3% GTGT + 1.5% TNCN = 4.5% trên doanh thu."
                        : "Hoạt động Phân phối Hàng hóa: chịu 1% GTGT + 0.5% TNCN = 1.5% trên doanh thu (đã bỏ thuế khoán).");
                legalNotes.Add("Không được khấu trừ VAT nhập khẩu đầu vào.");
                break;
            }

            case "HKD_1B_3B_PROFIT":
            case "HKD_3B_50B_PROFIT":
            {
                var pitProfitRate = regime == "HKD_3B_50B_PROFIT" ? 0.17m : 0.15m;
                domesticOutputVatVnd = Round0(projectedRevenueVnd * activityVatRate);
                deductibleInputVatVnd = 0m;
                netVatPayableVnd = domesticOutputVatVnd;

                netRevenueExVatVnd = projectedRevenueVnd;
                cogsExVatVnd = totalLandedBatchCostVnd;
                grossProfitVnd = projectedRevenueVnd - totalLandedBatchCostVnd;
                ebitVnd = projectedRevenueVnd - (totalLandedBatchCostVnd + platformFeeVnd + adsCostVnd + codReturnLossVnd) - foreignAdsFctTaxVnd;
                incomeTaxVnd = Math.Max(0m, Round0(ebitVnd * pitProfitRate));
                totalTaxPayableVnd = importDutyVnd + importVatVnd + domesticOutputVatVnd + incomeTaxVnd + foreignAdsFctTaxVnd;
                netProfitAfterTaxVnd = ebitVnd - domesticOutputVatVnd - incomeTaxVnd;

                var contribPerUnit = (projectedRevenueVnd - platformFeeVnd - codReturnLossVnd - domesticOutputVatVnd) / sellableUnits;
                var fixedCost = totalLandedBatchCostVnd + adsCostVnd + foreignAdsFctTaxVnd;
                breakEvenUnits = contribPerUnit > 0m
                    ? SafeCeilToInt(fixedCost / int.MaxValue >= contribPerUnit ? int.MaxValue : fixedCost / contribPerUnit)
                    : 0;

                platformWithholdingNote = $"GTGT trực tiếp {(activityVatRate * 100m):0.##}% = {domesticOutputVatVnd:N0}đ; TNCN tính {(pitProfitRate * 100m):0}% trên lợi nhuận thực (EBIT <= 0 thì TNCN = 0đ).";
                legalNotes.Add($"Bắt buộc sổ sách kế toán TT 88 & HĐĐT máy tính tiền NĐ 70/2025; TNCN {(pitProfitRate * 100m):0}% trên max(0, EBIT).");
                legalNotes.Add("Không được khấu trừ VAT nhập khẩu đầu vào.");
                break;
            }

            default:
            {
                var citRate = regime switch
                {
                    "CORP_MICRO_15" => 0.15m,
                    "CORP_STD_20" => 0.20m,
                    _ => 0.17m
                };

                var vatDivisor = 1m + (batch.ImportVatRatePct / 100m);
                netRevenueExVatVnd = vatDivisor > 0m ? Round0(projectedRevenueVnd / vatDivisor) : projectedRevenueVnd;
                domesticOutputVatVnd = projectedRevenueVnd - netRevenueExVatVnd;
                deductibleInputVatVnd = importVatVnd + expenseInputVatVnd + foreignAdsFctVatVnd;
                netVatPayableVnd = Math.Max(0m, domesticOutputVatVnd - deductibleInputVatVnd);

                cogsExVatVnd = totalLandedBatchCostVnd - importVatVnd - expenseInputVatVnd;
                grossProfitVnd = netRevenueExVatVnd - cogsExVatVnd;
                ebitVnd = netRevenueExVatVnd - cogsExVatVnd - platformFeeVnd - adsCostVnd - codReturnLossVnd - foreignAdsFctCitVnd;
                incomeTaxVnd = Math.Max(0m, Round0(ebitVnd * citRate));
                totalTaxPayableVnd = importDutyVnd + netVatPayableVnd + incomeTaxVnd + foreignAdsFctTaxVnd;
                netProfitAfterTaxVnd = ebitVnd - incomeTaxVnd;

                var contribPerUnit = (netRevenueExVatVnd - platformFeeVnd - codReturnLossVnd) / sellableUnits;
                var fixedCost = cogsExVatVnd + adsCostVnd + foreignAdsFctCitVnd;
                breakEvenUnits = contribPerUnit > 0m
                    ? SafeCeilToInt(fixedCost / int.MaxValue >= contribPerUnit ? int.MaxValue : fixedCost / contribPerUnit)
                    : 0;

                platformWithholdingNote = $"Doanh nghiệp tự kê khai VAT khấu trừ & TNDN {(citRate * 100m):0}%, không bị sàn khấu trừ theo tỷ lệ HKD.";
                legalNotes.Add($"Khấu trừ 100% VAT nhập khẩu ({importVatVnd:N0}đ) & VAT chi phí có hóa đơn ({expenseInputVatVnd:N0}đ).");
                legalNotes.Add($"Thuế suất TNDN {(citRate * 100m):0}% trên thu nhập chịu thuế theo Luật Thuế TNDN 2025/2026.");
                break;
            }
        }

        var fctWarning = adsCostVnd > 0m
            ? includeForeignAdsFct
                ? $"Đã cộng Thuế Nhà thầu nước ngoài (FCT 5% GTGT = {foreignAdsFctVatVnd:N0}đ + 5% TNDN = {foreignAdsFctCitVnd:N0}đ) cho ngân sách Ads."
                : "Cảnh báo FCT: Nếu chạy Ads Meta/TikTok không có hóa đơn VAT VN, cần trích thêm Thuế Nhà thầu 10% (5% GTGT + 5% TNDN) để chi phí Ads được tính hợp lý."
            : string.Empty;

        var netMarginPct = projectedRevenueVnd > 0m
            ? Math.Round(netProfitAfterTaxVnd * 100m / projectedRevenueVnd, 2, MidpointRounding.AwayFromZero)
            : 0m;

        var roiPct = totalLandedBatchCostVnd > 0m
            ? Math.Round(netProfitAfterTaxVnd * 100m / totalLandedBatchCostVnd, 2, MidpointRounding.AwayFromZero)
            : 0m;

        return new TaxAndPnlBreakdownDto
        {
            FactoryTotalVnd = factoryTotalVnd,
            DomesticCnFreightVnd = domesticCnVnd,
            InternationalFreightVnd = intlFreightVnd,
            CifValueVnd = cifValueVnd,
            ImportDutyVnd = importDutyVnd,
            ImportVatVnd = importVatVnd,
            CustomsBrokerFeeVnd = customsBrokerFeeVnd,
            TotalIncidentalExpensesVnd = totalIncidentalVnd,
            ExpenseInputVatVnd = expenseInputVatVnd,
            TotalLandedBatchCostVnd = totalLandedBatchCostVnd,
            SellableUnits = sellableUnits,
            LandedCostPerUnitVnd = landedCostPerUnitVnd,
            ProjectedRevenueVnd = projectedRevenueVnd,
            RealizedRevenueVnd = realizedRevenueVnd,
            PlatformFeeVnd = platformFeeVnd,
            AdsCostVnd = adsCostVnd,
            CodReturnLossVnd = codReturnLossVnd,
            TaxEntityType = regime,
            HasCoFormE = batch.HasCoFormE,
            CoFormEDutySavingsVnd = coFormEDutySavingsVnd,
            DomesticOutputVatVnd = domesticOutputVatVnd,
            DeductibleInputVatVnd = deductibleInputVatVnd,
            NetVatPayableVnd = netVatPayableVnd,
            IncomeTaxVnd = incomeTaxVnd,
            TotalTaxPayableVnd = totalTaxPayableVnd,
            NetRevenueExVatVnd = netRevenueExVatVnd,
            CogsExVatVnd = cogsExVatVnd,
            EbitVnd = ebitVnd,
            GrossProfitVnd = grossProfitVnd,
            NetProfitAfterTaxVnd = netProfitAfterTaxVnd,
            NetMarginAfterTaxPct = netMarginPct,
            RoiPct = roiPct,
            BreakEvenUnits = breakEvenUnits,
            ActivityType = normActivity,
            IncludeForeignAdsFct = includeForeignAdsFct,
            ForeignAdsFctTaxVnd = foreignAdsFctTaxVnd,
            ForeignAdsFctVatVnd = foreignAdsFctVatVnd,
            ForeignAdsFctCitVnd = foreignAdsFctCitVnd,
            TaxRegimeLabel = meta.Name,
            TaxLawReference = meta.LawCitation,
            PlatformWithholdingNote = platformWithholdingNote,
            FctWarning = fctWarning,
            LegalNotes = legalNotes
        };
    }

    public static List<AccountingJournalEntryDto> BuildAccountingEntries(ShipmentBatch batch, TaxAndPnlBreakdownDto b)
    {
        var regime = NormalizeTaxEntity(batch.TaxEntityType);
        var isCorp = IsCorporateRegime(regime);
        var voucherPrefix = batch.BatchCode;

        var inventoryBaseExDutyVnd = Math.Max(0m,
            b.CifValueVnd + b.CustomsBrokerFeeVnd + b.TotalIncidentalExpensesVnd - (isCorp ? b.ExpenseInputVatVnd : 0m));

        var entries = new List<AccountingJournalEntryDto>
        {
            new()
            {
                LineNo = 1,
                VoucherCode = $"{voucherPrefix}-BT01",
                StageLabel = "Nhập hàng & Cước về kho",
                DebitAccount = "TK 156",
                CreditAccount = "TK 331",
                Description = "Ghi nhận giá trị CIF xưởng TQ, cước vận chuyển, phí hải quan & chi phí mua hàng",
                AmountVnd = inventoryBaseExDutyVnd
            },
            new()
            {
                LineNo = 2,
                VoucherCode = $"{voucherPrefix}-BT02",
                StageLabel = "Thuế nhập khẩu (C/O Form E)",
                DebitAccount = "TK 156",
                CreditAccount = "TK 3333",
                Description = batch.HasCoFormE
                    ? "Miễn thuế nhập khẩu 0% theo C/O Form E (tiết kiệm thuế NK)"
                    : $"Thuế nhập khẩu {batch.ImportDutyRatePct:0.##}% tính vào giá vốn hàng nhập kho",
                AmountVnd = b.ImportDutyVnd
            },
            new()
            {
                LineNo = 3,
                VoucherCode = $"{voucherPrefix}-BT03",
                StageLabel = "Thuế GTGT hàng nhập khẩu",
                DebitAccount = isCorp ? "TK 1331" : "TK 156",
                CreditAccount = "TK 33312",
                Description = isCorp
                    ? "Thuế GTGT hàng nhập khẩu được khấu trừ đầu vào (TK 1331)"
                    : "Thuế GTGT hàng nhập khẩu tính trực tiếp vào giá vốn HKD/Cá nhân",
                AmountVnd = b.ImportVatVnd
            },
            new()
            {
                LineNo = 4,
                VoucherCode = $"{voucherPrefix}-BT04",
                StageLabel = "Nộp thuế hải quan qua NH",
                DebitAccount = "TK 3333 / TK 33312",
                CreditAccount = "TK 112",
                Description = "Chuyển khoản nộp thuế nhập khẩu & VAT khâu nhập khẩu vào NSNN",
                AmountVnd = b.ImportDutyVnd + b.ImportVatVnd
            },
            new()
            {
                LineNo = 5,
                VoucherCode = $"{voucherPrefix}-BT05",
                StageLabel = "Ghi nhận Doanh thu & VAT đầu ra",
                DebitAccount = "TK 112",
                CreditAccount = "TK 511 / TK 33311",
                Description = isCorp
                    ? $"Doanh thu thuần {b.NetRevenueExVatVnd:N0}đ (TK 511) + VAT đầu ra {b.DomesticOutputVatVnd:N0}đ (TK 33311)"
                    : $"Doanh thu {b.ProjectedRevenueVnd:N0}đ (TK 511) & GTGT trực tiếp {b.DomesticOutputVatVnd:N0}đ (TK 33311)",
                AmountVnd = b.ProjectedRevenueVnd
            },
            new()
            {
                LineNo = 6,
                VoucherCode = $"{voucherPrefix}-BT06",
                StageLabel = "Kết chuyển Giá vốn & Chi phí bán hàng",
                DebitAccount = "TK 632 / TK 641",
                CreditAccount = "TK 156 / TK 112",
                Description = $"Kết chuyển giá vốn {b.CogsExVatVnd:N0}đ (TK 632) + Phí sàn, Ads & Hoàn COD {b.PlatformFeeVnd + b.AdsCostVnd + b.CodReturnLossVnd:N0}đ (TK 641)",
                AmountVnd = b.CogsExVatVnd + b.PlatformFeeVnd + b.AdsCostVnd + b.CodReturnLossVnd
            },
            new()
            {
                LineNo = 7,
                VoucherCode = $"{voucherPrefix}-BT07",
                StageLabel = isCorp ? "Thuế TNDN cuối kỳ" : "Thuế TNCN HKD",
                DebitAccount = "TK 8211",
                CreditAccount = "TK 3334",
                Description = isCorp
                    ? $"Trích chi phí thuế TNDN ({b.TaxRegimeLabel}) = {b.IncomeTaxVnd:N0}đ"
                    : $"Nghĩa vụ thuế TNCN ({b.TaxRegimeLabel}) = {b.IncomeTaxVnd:N0}đ",
                AmountVnd = b.IncomeTaxVnd
            }
        };

        return entries;
    }

    private static List<WorkflowStageStatusDto> BuildWorkflowStages(ShipmentBatch batch)
    {
        var regime = NormalizeTaxEntity(batch.TaxEntityType);
        var meta = GetRegimeMeta(regime);
        var list = new List<WorkflowStageStatusDto>(StageDefinitions.Length);

        foreach (var def in StageDefinitions)
        {
            var status = (def.Stage == 6 && batch.CurrentStage > 6 && (string.IsNullOrWhiteSpace(batch.InvoiceNumber) || IsTemporaryInvoiceNumber(batch)))
                || (def.Stage == 3 && batch.CurrentStage > 3 && !HasRealCustomsNumber(batch))
                ? "Chờ xử lý"
                : def.Stage < batch.CurrentStage || (batch.CurrentStage == 7 && def.Stage == 7)
                ? "Hoàn tất"
                : def.Stage == batch.CurrentStage
                    ? "Đang thực hiện"
                    : "Chờ xử lý";

            var refCode = def.Stage switch
            {
                1 => batch.BatchCode,
                2 => batch.TrackingCode,
                3 => HasRealCustomsNumber(batch) ? batch.CustomsDeclarationNo : string.Empty,
                4 => batch.DestinationWarehouse,
                5 => batch.MiniStampBatchCode,
                6 => IsTemporaryInvoiceNumber(batch) ? string.Empty : batch.InvoiceNumber,
                _ => batch.BatchCode
            };

            var actionSummary = def.Stage switch
            {
                1 => $"Đặt {batch.QuantityOrdered:N0} sp · Giá xưởng ¥{batch.FactoryUnitPriceCny:0.##}",
                2 => $"{batch.CarrierName} · {batch.CurrentLocationName}",
                3 => (batch.CurrentStage >= 3 && !HasRealCustomsNumber(batch) ? $"{CustomsNumberText(batch)} · " : string.Empty)
                    + (batch.HasCoFormE ? "C/O Form E miễn thuế NK 0%" : $"Thuế NK {batch.ImportDutyRatePct:0.##}%"),
                4 => $"Thực nhập {batch.QuantityReceived:N0} · Tồn {Math.Max(0, batch.QuantityReceived - batch.QuantitySold - batch.QuantityDamaged):N0}",
                5 => string.IsNullOrWhiteSpace(batch.MiniStampBatchCode) ? "Chờ cấp lô tem QR" : $"{batch.MiniStampBatchCode} ({batch.MiniStampQuantity:N0} tem)",
                6 => string.IsNullOrWhiteSpace(batch.InvoiceNumber) ? InvoiceStatusOf(batch) : $"{batch.InvoiceNumber} ({InvoiceStatusOf(batch)})",
                _ => meta.Name
            };

            var url = def.Stage == 5 && !string.IsNullOrWhiteSpace(batch.MiniStampVerifyUrl)
                ? batch.MiniStampVerifyUrl
                : def.PartnerUrl;

            list.Add(new WorkflowStageStatusDto
            {
                Stage = def.Stage,
                Code = def.Code,
                Title = def.Title,
                Status = status,
                PartnerAppName = def.PartnerApp,
                PartnerAppUrl = url,
                PartnerReferenceCode = refCode,
                ActionSummary = actionSummary
            });
        }
        return list;
    }

    /// <summary>
    /// Nhận ra số hóa đơn do bản cũ tự sinh: đúng mẫu "1C{yy}TVC-" hoặc "HKD{yy}-" cộng mã lô 8 chữ số của chính lô đó,
    /// hoặc đúng số của ba lô dữ liệu mẫu. Số khác là số người dùng nhập, không gắn nhãn.
    /// </summary>
    public static bool IsTemporaryInvoiceNumber(int batchId, string batchCode, string? number) =>
        !string.IsNullOrWhiteSpace(number)
        && (System.Text.RegularExpressions.Regex.IsMatch(number, $"^(1C[0-9]{{2}}TVC|HKD[0-9]{{2}})-{batchId:D8}$")
            || (batchCode, number) is ("LOT-202612-001", "1C26TVC-00001842") or ("LOT-202612-002", "1C26TVC-00001879") or ("LOT-202612-008", "HKD26-00000915"));

    /// <summary>Số tờ khai do bản cũ tự sinh: "TK-", ngày 8 chữ số, rồi mã của chính lô đó.</summary>
    public static bool IsTemporaryCustomsNumber(int batchId, string? number) =>
        number != null && System.Text.RegularExpressions.Regex.IsMatch(number, $"^TK-[0-9]{{8}}{batchId:D4}$");

    private static bool HasRealCustomsNumber(ShipmentBatch batch) =>
        !string.IsNullOrWhiteSpace(batch.CustomsDeclarationNo) && !IsTemporaryCustomsNumber(batch.Id, batch.CustomsDeclarationNo);

    private static string CustomsNumberText(ShipmentBatch batch) =>
        string.IsNullOrWhiteSpace(batch.CustomsDeclarationNo) ? "Chờ số tờ khai"
        : HasRealCustomsNumber(batch) ? batch.CustomsDeclarationNo
        : $"{batch.CustomsDeclarationNo} (Số tạm, chưa khai báo)";

    public static bool IsTemporaryInvoiceNumber(ShipmentBatch batch) => IsTemporaryInvoiceNumber(batch.Id, batch.BatchCode, batch.InvoiceNumber);

    public static string InvoiceStatusOf(ShipmentBatch batch) =>
        IsTemporaryInvoiceNumber(batch) ? "Số tạm, chưa phát hành" : batch.InvoiceStatus;

    private static List<RouteWaypointDto> BuildRouteWaypoints(ShipmentBatch batch)
    {
        return new List<RouteWaypointDto>
        {
            new()
            {
                Order = 1,
                Role = "Điểm xuất phát (Xưởng TQ)",
                Name = batch.OriginHubName,
                Lat = batch.OriginLat,
                Lng = batch.OriginLng,
                Status = batch.CurrentStage >= 1 ? "Đã rời điểm" : "Chờ xử lý"
            },
            new()
            {
                Order = 2,
                Role = "Cửa khẩu / Cảng thông quan",
                Name = batch.BorderGateName,
                Lat = batch.BorderLat,
                Lng = batch.BorderLng,
                Status = batch.CurrentStage > 3 ? "Đã thông quan" : batch.CurrentStage == 3 ? "Đang thông quan" : "Đang hướng tới"
            },
            new()
            {
                Order = 3,
                Role = "Vị trí hiện tại (GPS Live)",
                Name = batch.CurrentLocationName,
                Lat = batch.CurrentLat,
                Lng = batch.CurrentLng,
                Status = batch.CurrentStage >= 4 ? "Đã cập kho" : "Đang di chuyển"
            },
            new()
            {
                Order = 4,
                Role = "Kho đích Việt Nam",
                Name = batch.DestinationWarehouse,
                Lat = batch.DestLat,
                Lng = batch.DestLng,
                Status = batch.CurrentStage >= 4 ? "Đã nhập kho" : "Chờ nhận hàng"
            }
        };
    }

    private static (string SlaStatus, string SlaDetail) EvaluateSla(ShipmentBatch batch, DateTime now)
    {
        if (batch.CurrentStage >= 7)
        {
            return ("Đúng hạn", "Lô hàng đã hoàn tất toàn bộ 7 bước và chốt P&L.");
        }

        if (batch.CurrentStage <= 3)
        {
            var hoursLeft = (batch.CustomsDeadlineUtc - now).TotalHours;
            if (hoursLeft < 0)
            {
                return ("Quá hạn", $"Quá hạn thông quan {Math.Abs(hoursLeft):0} giờ.");
            }
            if (hoursLeft <= 24)
            {
                return ("Sắp đến hạn", $"Còn {hoursLeft:0} giờ tới hạn thông quan hải quan.");
            }
            return ("Đúng hạn", $"Còn {Math.Ceiling(hoursLeft / 24):0} ngày tới hạn thông quan.");
        }

        var selloutHoursLeft = (batch.TargetSelloutDeadlineUtc - now).TotalHours;
        if (selloutHoursLeft < 0)
        {
            return ("Quá hạn", $"Quá hạn mục tiêu xả lô {Math.Ceiling(Math.Abs(selloutHoursLeft) / 24):0} ngày.");
        }
        if (selloutHoursLeft <= 48)
        {
            return ("Sắp đến hạn", $"Còn {selloutHoursLeft:0} giờ tới hạn xả hết lô.");
        }
        return ("Đúng hạn", $"Còn {Math.Ceiling(selloutHoursLeft / 24):0} ngày tới hạn xả hết lô.");
    }

    public static string NormalizeTaxEntity(string? raw)
    {
        var key = (raw ?? string.Empty).Trim().ToUpperInvariant();
        return key switch
        {
            "INDIVIDUAL_EXEMPT_1B" => "INDIVIDUAL_EXEMPT_1B",
            "HKD_1_5" or "HKD_1B_3B_REVENUE" => "HKD_1B_3B_REVENUE",
            "HKD_1B_3B_PROFIT" => "HKD_1B_3B_PROFIT",
            "HKD_3B_50B_PROFIT" => "HKD_3B_50B_PROFIT",
            "CORP_MICRO_15" => "CORP_MICRO_15",
            "CORP_VAT_CIT" or "CORP_SMALL_17" => "CORP_SMALL_17",
            "CORP_STD_20" => "CORP_STD_20",
            _ => "CORP_SMALL_17"
        };
    }

    private static string[] ExpandAliasSet(string canonical) => canonical switch
    {
        "HKD_1B_3B_REVENUE" => new[] { "HKD_1B_3B_REVENUE", "HKD_1_5" },
        "CORP_SMALL_17" => new[] { "CORP_SMALL_17", "CORP_VAT_CIT" },
        _ => new[] { canonical }
    };

    private static bool IsCorporateRegime(string canonical)
        => canonical is "CORP_MICRO_15" or "CORP_SMALL_17" or "CORP_STD_20";

    private static RegimeMeta GetRegimeMeta(string canonical)
        => AllRegimeMetas.FirstOrDefault(x => x.Code == canonical) ?? AllRegimeMetas[^2];

    private static string NormalizeActivityType(string? raw)
    {
        var key = (raw ?? "GOODS").Trim().ToUpperInvariant();
        return key switch
        {
            "AFFILIATE_SERVICE" => "AFFILIATE_SERVICE",
            "MANUFACTURING_TRANSPORT" => "MANUFACTURING_TRANSPORT",
            _ => "GOODS"
        };
    }

    private static (ShipmentBatch Batch, List<ShipmentExpenseItem> Expenses) BuildSyntheticInputs(
        SimulateTaxPnlRequest req,
        string regime)
    {
        var syntheticBatch = new ShipmentBatch
        {
            BatchCode = "SIM-2026-PREVIEW",
            SkuCode = string.IsNullOrWhiteSpace(req.SkuCode) ? "SIM-SKU" : req.SkuCode.Trim().ToUpperInvariant(),
            ProductName = string.IsNullOrWhiteSpace(req.ProductName) ? "Mô phỏng lô hàng" : req.ProductName.Trim(),
            TaxEntityType = regime,
            HasCoFormE = req.HasCoFormE,
            QuantityOrdered = Math.Max(1, req.QuantityOrdered),
            QuantityDamaged = Math.Max(0, req.QuantityDamaged),
            FactoryUnitPriceCny = Math.Max(0m, req.FactoryUnitPriceCny),
            CnyRate = Math.Clamp(req.CnyRate, 1000m, 10000m),
            DomesticCnFreightVnd = Math.Max(0m, req.DomesticCnFreightVnd),
            InternationalFreightVnd = Math.Max(0m, req.InternationalFreightVnd),
            CustomsBrokerFeeVnd = Math.Max(0m, req.CustomsBrokerFeeVnd),
            ImportDutyRatePct = Math.Clamp(req.ImportDutyRatePct, 0m, 200m),
            ImportVatRatePct = Math.Clamp(req.ImportVatRatePct, 0m, 100m),
            ExpectedUnitSalePriceVnd = Math.Max(1m, req.ExpectedUnitSalePriceVnd),
            PlatformFeePct = Math.Clamp(req.PlatformFeePct, 0m, 100m),
            AdsBudgetVnd = Math.Max(0m, req.AdsBudgetVnd),
            ReturnRatePct = Math.Clamp(req.ReturnRatePct, 0m, 100m)
        };

        var expenses = req.IncidentalExpensesVnd > 0m
            ? new List<ShipmentExpenseItem>
            {
                new()
                {
                    ExpenseType = "Chi phí phát sinh mô phỏng",
                    Description = "Lưu kho, kiểm hóa, tem nhãn & hợp quy",
                    AmountVnd = req.IncidentalExpensesVnd,
                    HasVatInvoice = req.IncidentalExpensesHasVat
                }
            }
            : new List<ShipmentExpenseItem>();

        return (syntheticBatch, expenses);
    }

    private static ShipmentBatch CloneWithTaxRegime(ShipmentBatch source, string regime) => new()
    {
        BatchCode = source.BatchCode,
        SkuCode = source.SkuCode,
        ProductName = source.ProductName,
        TaxEntityType = regime,
        HasCoFormE = source.HasCoFormE,
        QuantityOrdered = source.QuantityOrdered,
        QuantityDamaged = source.QuantityDamaged,
        FactoryUnitPriceCny = source.FactoryUnitPriceCny,
        CnyRate = source.CnyRate,
        DomesticCnFreightVnd = source.DomesticCnFreightVnd,
        InternationalFreightVnd = source.InternationalFreightVnd,
        CustomsBrokerFeeVnd = source.CustomsBrokerFeeVnd,
        ImportDutyRatePct = source.ImportDutyRatePct,
        ImportVatRatePct = source.ImportVatRatePct,
        ExpectedUnitSalePriceVnd = source.ExpectedUnitSalePriceVnd,
        PlatformFeePct = source.PlatformFeePct,
        AdsBudgetVnd = source.AdsBudgetVnd,
        ReturnRatePct = source.ReturnRatePct
    };

    private static decimal Round0(decimal value) => Math.Round(value, 0, MidpointRounding.AwayFromZero);

    private static int SafeCeilToInt(decimal value)
    {
        if (value <= 0m) return 0;
        if (value >= int.MaxValue) return int.MaxValue;
        return (int)Math.Ceiling(value);
    }
}
