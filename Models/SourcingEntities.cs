using System.ComponentModel.DataAnnotations;

namespace PersonalOpsHub.Models;

/// <summary>
/// Hồ sơ nguồn hàng &amp; nhà cung cấp 1688 / TikTok Shop VN / Tổng kho VN phục vụ đối chiếu giá vốn (Unit Economics VN).
/// </summary>
public class SupplierOffer
{
    /// <summary>Khóa chính.</summary>
    public int Id { get; set; }

    /// <summary>Mã SKU định danh duy nhất (VD: OFF-LIGHTBAR-PRO).</summary>
    [Required, MaxLength(60)]
    public string SkuCode { get; set; } = string.Empty;

    /// <summary>Tên sản phẩm nguồn hàng.</summary>
    [Required, MaxLength(200)]
    public string ProductName { get; set; } = string.Empty;

    /// <summary>Ngành hàng (6 nhóm chuẩn).</summary>
    [Required, MaxLength(80)]
    public string Category { get; set; } = "Vật dụng văn phòng";

    /// <summary>Phân khúc ngách (Micro-niche).</summary>
    [MaxLength(100)]
    public string SubNiche { get; set; } = string.Empty;

    /// <summary>Nền tảng nguồn: 1688 | TikTok Shop VN | Tổng kho VN.</summary>
    [Required, MaxLength(50)]
    public string SourcePlatform { get; set; } = "1688";

    /// <summary>Tên xưởng / nhà cung cấp.</summary>
    [Required, MaxLength(180)]
    public string SupplierName { get; set; } = string.Empty;

    /// <summary>Cụm công nghiệp / khu vực kho (VD: Thâm Quyến (Quảng Đông), Tổng kho Hà Nội).</summary>
    [MaxLength(100)]
    public string SupplierRegion { get; set; } = string.Empty;

    /// <summary>Huy hiệu uy tín: Đầu Trâu 1688 | Xưởng Thực lực 1688 | TikTok Mall / Top Shop | Tổng kho Sỉ VN.</summary>
    [MaxLength(60)]
    public string BadgeTier { get; set; } = "Đầu Trâu 1688";

    /// <summary>Điểm uy tín NCC (0..5.0).</summary>
    [Range(0, 5)]
    public decimal TrustScore { get; set; } = 4.8m;

    /// <summary>Số năm hoạt động của xưởng/shop.</summary>
    [Range(0, 100)]
    public int YearsInBusiness { get; set; } = 4;

    /// <summary>Tỷ lệ khách mua lại (%).</summary>
    [Range(0, 100)]
    public decimal RepeatBuyerRatePct { get; set; } = 32m;

    /// <summary>Số lượng đặt tối thiểu (MOQ).</summary>
    [Range(1, 100000)]
    public int Moq { get; set; } = 2;

    /// <summary>Giá xuất xưởng tại Trung Quốc (Nhân dân tệ - CNY, bằng 0 nếu là tổng kho VN).</summary>
    [Range(0, 1000000)]
    public decimal FactoryPriceCny { get; set; }

    /// <summary>Phí ship nội địa Trung Quốc về kho Bằng Tường / Đông Hưng (CNY).</summary>
    [Range(0, 100000)]
    public decimal DomesticCnShipCny { get; set; }

    /// <summary>Giá nhập sỉ tại Tổng kho Việt Nam (VND, nếu lấy nguồn nội địa).</summary>
    [Range(0, 1000000000)]
    public decimal LocalWholesaleVnd { get; set; }

    /// <summary>Trọng lượng quy đổi thực tế mỗi đơn vị (kg).</summary>
    [Range(0.01, 1000)]
    public decimal WeightKg { get; set; } = 0.35m;

    /// <summary>Giá bán lẻ tham chiếu đang chạy trên TikTok Shop VN / Shopee VN (VND).</summary>
    [Range(0, 1000000000)]
    public decimal MarketPriceTikTokVn { get; set; }

    /// <summary>Giá bán mục tiêu / giá combo đề xuất (VND).</summary>
    [Range(1, 1000000000)]
    public decimal TargetSalePriceVnd { get; set; }

    /// <summary>Từ khóa tiếng Trung chuẩn để tìm trực tiếp trên 1688.</summary>
    [MaxLength(160)]
    public string SearchKeywordCn { get; set; } = string.Empty;

    /// <summary>Liên kết tìm nguồn / gian hàng HTTPS an toàn (s.1688.com / tiktok.com).</summary>
    [MaxLength(500)]
    public string SourceUrl { get; set; } = string.Empty;

    /// <summary>Liên kết tham chiếu giá bán lẻ trên TikTok Shop VN.</summary>
    [MaxLength(500)]
    public string TikTokBenchmarkUrl { get; set; } = string.Empty;

    /// <summary>Chiến lược phá vỡ giá vốn (OEM trắng, ghép cont, bỏ hộp lẻ...).</summary>
    [MaxLength(500)]
    public string CostDownStrategy { get; set; } = string.Empty;

    /// <summary>Gợi ý đóng gói Combo / Bundle hoặc Set quà B2B nâng AOV.</summary>
    [MaxLength(400)]
    public string ComboIdea { get; set; } = string.Empty;

    /// <summary>Cờ cảnh báo bẫy đại dương đỏ (giá vốn về tay tiệm cận/cao hơn giá sàn VN).</summary>
    public bool IsRedOceanTrap { get; set; }

    /// <summary>Ghi chú kiểm định thị trường VN.</summary>
    [MaxLength(600)]
    public string Notes { get; set; } = string.Empty;

    /// <summary>Thời điểm cập nhật gần nhất (UTC).</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Tham số tính toán Unit Economics động cho nguồn hàng TQ-VN.</summary>
public class SourcingEvalOptions
{
    public decimal CnyRate { get; set; } = 3550m;
    public string Mode { get; set; } = "retail";
    public string Channel { get; set; } = "tiktok_affiliate";
    public decimal ReturnRatePct { get; set; } = 15m;
}

/// <summary>Kết quả phân tích giá vốn và lãi ròng của một nguồn hàng.</summary>
public class SupplierOfferEvaluatedDto
{
    public int Id { get; set; }
    public string SkuCode { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string SubNiche { get; set; } = string.Empty;
    public string SourcePlatform { get; set; } = string.Empty;
    public string SupplierName { get; set; } = string.Empty;
    public string SupplierRegion { get; set; } = string.Empty;
    public string BadgeTier { get; set; } = string.Empty;
    public decimal TrustScore { get; set; }
    public int YearsInBusiness { get; set; }
    public decimal RepeatBuyerRatePct { get; set; }
    public int Moq { get; set; }
    public decimal FactoryPriceCny { get; set; }
    public decimal DomesticCnShipCny { get; set; }
    public decimal LocalWholesaleVnd { get; set; }
    public decimal WeightKg { get; set; }
    public decimal MarketPriceTikTokVn { get; set; }
    public decimal TargetSalePriceVnd { get; set; }
    public string SearchKeywordCn { get; set; } = string.Empty;
    public string SourceUrl { get; set; } = string.Empty;
    public string TikTokBenchmarkUrl { get; set; } = string.Empty;
    public string CostDownStrategy { get; set; } = string.Empty;
    public string ComboIdea { get; set; } = string.Empty;
    public bool IsRedOceanTrap { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTime UpdatedAt { get; set; }

    public decimal LandedCostRetailVnd { get; set; }
    public decimal LandedCostBulkVnd { get; set; }
    public decimal ActiveLandedCostVnd { get; set; }
    public decimal PriceMultiple { get; set; }
    public decimal GrossMarginPct { get; set; }
    public decimal NetProfitVnd { get; set; }
    public decimal NetMarginPct { get; set; }
    public decimal MarketGapVnd { get; set; }
    public decimal ReturnLossPerOrderVnd { get; set; }
    public decimal PlatformFeePctApplied { get; set; }
    public decimal FixedOrderFeeVnd { get; set; }
    public int SampleOrderQtyUsed { get; set; }
    public string Verdict { get; set; } = "COMBO / GOM LÔ";
    public string VerdictReason { get; set; } = string.Empty;

    public List<string> Strengths { get; set; } = new();
    public List<string> Weaknesses { get; set; } = new();
    public List<string> BestPlatforms { get; set; } = new();
    public List<PlatformBenchmarkDto> PlatformBenchmarks { get; set; } = new();
    public MultiAngleAnalysisDto MultiAngle { get; set; } = new();
}

/// <summary>Phân tích đa chiều 360° (đối thủ thực tế VN, 4 kịch bản AOV/pack-size, lỗi 1-2★, Bull/Bear, pháp lý 2026 &amp; 8 link tìm kiếm sống).</summary>
public class MultiAngleAnalysisDto
{
    public List<CompetitorBenchmarkDto> Competitors { get; set; } = new();
    public List<ScenarioComparisonDto> Scenarios { get; set; } = new();
    public List<BuyerPainPointDto> BuyerPainPoints { get; set; } = new();
    public List<string> BullCase { get; set; } = new();
    public List<string> BearCase { get; set; } = new();
    public string GoCriteria { get; set; } = string.Empty;
    public string StopLossCriteria { get; set; } = string.Empty;
    public string PackSizeWarning { get; set; } = string.Empty;
    public ComplianceOpsDto ComplianceOps { get; set; } = new();
    public List<LiveSearchLinkDto> LiveSearchLinks { get; set; } = new();
}

/// <summary>Đối thủ đang bán thực tế tại thị trường VN (Shopee Mall / TikTok Shop / Lazada / Tiki / B2B).</summary>
public class CompetitorBenchmarkDto
{
    public string CompetitorName { get; set; } = string.Empty;
    public string Channel { get; set; } = string.Empty;
    public string PriceRangeLabel { get; set; } = string.Empty;
    public string TypicalPackSize { get; set; } = string.Empty;
    public string MonthlyDemandSignal { get; set; } = string.Empty;
    public string EdgeOverUs { get; set; } = string.Empty;
    public string WeaknessToExploit { get; set; } = string.Empty;
}

/// <summary>So sánh P&amp;L theo 4 kịch bản bán hàng (Bán lẻ, Combo, Lô C/O Form E, B2B).</summary>
public class ScenarioComparisonDto
{
    public string ScenarioCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public int PackSize { get; set; }
    public decimal UnitLandedCostVnd { get; set; }
    public decimal SalePriceVnd { get; set; }
    public decimal PlatformAndAdsCostVnd { get; set; }
    public decimal ReturnLossVnd { get; set; }
    public decimal NetProfitPerOrderVnd { get; set; }
    public decimal NetMarginPct { get; set; }
    public string Verdict { get; set; } = string.Empty;
    public string KeyInsight { get; set; } = string.Empty;
}

/// <summary>Điểm nghẽn 1-2 sao thực tế từ khách hàng Việt Nam và cách tạo lợi thế cạnh tranh.</summary>
public class BuyerPainPointDto
{
    public string Complaint { get; set; } = string.Empty;
    public string FrequencyLabel { get; set; } = string.Empty;
    public string WinningCounterMove { get; set; } = string.Empty;
}

/// <summary>Khung pháp lý nhập khẩu, thuế GTGT/C/O Form E, kiểm tra chuyên ngành QCVN và phí sàn 2025-2026.</summary>
public class ComplianceOpsDto
{
    public string HsCodeHint { get; set; } = string.Empty;
    public string ImportDutyMfnVsFormE { get; set; } = string.Empty;
    public string SpecializedInspection { get; set; } = string.Empty;
    public string ShopeeFee2026 { get; set; } = string.Empty;
    public string TikTokFee2026 { get; set; } = string.Empty;
    public string LazadaFee2026 { get; set; } = string.Empty;
    public string TypicalCodReturnBand { get; set; } = string.Empty;
    public string PackagingAndWarrantyNote { get; set; } = string.Empty;
}

/// <summary>Liên kết tìm kiếm trực tiếp đa sàn được URL-encode sẵn.</summary>
public class LiveSearchLinkDto
{
    public string Platform { get; set; } = string.Empty;
    public string Label { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string Purpose { get; set; } = string.Empty;
}

/// <summary>Tín hiệu tin tức/giá cả thị trường thu thập từ Google News VN RSS hoặc dữ liệu nền.</summary>
public class CompetitorLiveSignalDto
{
    public string Title { get; set; } = string.Empty;
    public string Source { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string SignalTag { get; set; } = string.Empty;
    public DateTime PublishedAtUtc { get; set; }
}

/// <summary>Kết quả dò đối thủ &amp; tín hiệu thị trường 2025-2026 cho từ khóa/ngành hàng.</summary>
public class CompetitorProbeResponseDto
{
    public string Query { get; set; } = string.Empty;
    public string MatchedCategory { get; set; } = string.Empty;
    public DateTime FetchedAtUtc { get; set; }
    public bool IsLive { get; set; }
    public string LiveSourceSummary { get; set; } = string.Empty;
    public List<CompetitorBenchmarkDto> Competitors { get; set; } = new();
    public List<CompetitorLiveSignalDto> LiveSignals { get; set; } = new();
    public ComplianceOpsDto MarketBaseline { get; set; } = new();
    public List<LiveSearchLinkDto> SearchLinks { get; set; } = new();
}

/// <summary>Đối chiếu giá và độ tin cậy nguồn hàng đa nền tảng (1688, Taobao, TikTok, Shopee, Tổng kho VN).</summary>
public class PlatformBenchmarkDto
{
    public string PlatformName { get; set; } = string.Empty;
    public string RoleLabel { get; set; } = string.Empty;
    public decimal EstimatedPriceVnd { get; set; }
    public string LeadTimeLabel { get; set; } = string.Empty;
    public string TrustLevel { get; set; } = string.Empty;
    public string Note { get; set; } = string.Empty;
}

/// <summary>DTO tạo hoặc cập nhật nguồn hàng nhà cung cấp.</summary>
public class UpsertSupplierOfferRequest
{
    [Required, MaxLength(60)]
    public string SkuCode { get; set; } = string.Empty;

    [Required, MaxLength(200)]
    public string ProductName { get; set; } = string.Empty;

    [Required, MaxLength(80)]
    public string Category { get; set; } = "Vật dụng văn phòng";

    [MaxLength(100)]
    public string SubNiche { get; set; } = string.Empty;

    [Required, MaxLength(50)]
    public string SourcePlatform { get; set; } = "1688";

    [Required, MaxLength(180)]
    public string SupplierName { get; set; } = string.Empty;

    [MaxLength(100)]
    public string SupplierRegion { get; set; } = string.Empty;

    [MaxLength(60)]
    public string BadgeTier { get; set; } = "Đầu Trâu 1688";

    [Range(0, 5)]
    public decimal TrustScore { get; set; } = 4.7m;

    [Range(0, 100)]
    public int YearsInBusiness { get; set; } = 3;

    [Range(0, 100)]
    public decimal RepeatBuyerRatePct { get; set; } = 28m;

    [Range(1, 100000)]
    public int Moq { get; set; } = 2;

    [Range(0, 1000000)]
    public decimal FactoryPriceCny { get; set; }

    [Range(0, 100000)]
    public decimal DomesticCnShipCny { get; set; }

    [Range(0, 1000000000)]
    public decimal LocalWholesaleVnd { get; set; }

    [Range(0.01, 1000)]
    public decimal WeightKg { get; set; } = 0.35m;

    [Range(0, 1000000000)]
    public decimal MarketPriceTikTokVn { get; set; }

    [Range(1, 1000000000)]
    public decimal TargetSalePriceVnd { get; set; }

    [MaxLength(160)]
    public string SearchKeywordCn { get; set; } = string.Empty;

    [MaxLength(500)]
    public string SourceUrl { get; set; } = string.Empty;

    [MaxLength(500)]
    public string TikTokBenchmarkUrl { get; set; } = string.Empty;

    [MaxLength(500)]
    public string CostDownStrategy { get; set; } = string.Empty;

    [MaxLength(400)]
    public string ComboIdea { get; set; } = string.Empty;

    public bool IsRedOceanTrap { get; set; }

    [MaxLength(600)]
    public string Notes { get; set; } = string.Empty;
}

/// <summary>DTO tùy chọn khi đẩy nguồn hàng sang danh mục SKU TMĐT.</summary>
public class PromoteSupplierRequest
{
    public decimal? CnyRate { get; set; }
    public string? Mode { get; set; }
    public string? Channel { get; set; }
    public decimal? ReturnRatePct { get; set; }
    public int? InitialStockQty { get; set; }
}

/// <summary>Thống kê theo từng ngành hàng để kiểm định Pivot.</summary>
public class SourcingCategorySummaryDto
{
    public string Category { get; set; } = string.Empty;
    public int TotalOffers { get; set; }
    public int WinnerCount { get; set; }
    public int ComboOrBulkCount { get; set; }
    public int TrapCount { get; set; }
    public decimal WinnerRatePct { get; set; }
    public decimal CheapestLandedCostVnd { get; set; }
    public decimal BestNetMarginPct { get; set; }
    public decimal AvgNetMarginPct { get; set; }
    public decimal AvgPriceMultiple { get; set; }

    public List<string> Strengths { get; set; } = new();
    public List<string> Weaknesses { get; set; } = new();
    public string BestChannels { get; set; } = string.Empty;
    public string RecommendedPlaybook { get; set; } = string.Empty;
}

/// <summary>Tổng hợp chỉ số toàn sàn nguồn hàng 1688 - TikTok Shop VN.</summary>
public class SourcingSummaryResponse
{
    public int TotalOffers { get; set; }
    public int WinnerCount { get; set; }
    public int ComboOrBulkCount { get; set; }
    public int TrapCount { get; set; }
    public decimal AvgWinnerMarginPct { get; set; }
    public decimal CheapestWinnerLandedVnd { get; set; }
    public List<SourcingCategorySummaryDto> Categories { get; set; } = new();
    public List<SupplierOfferEvaluatedDto> TopWinners { get; set; } = new();
}
