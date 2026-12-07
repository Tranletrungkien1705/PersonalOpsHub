using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Tính toán Unit Economics thực chiến TQ -> VN (1688, Tổng kho VN, TikTok Affiliate, Ads Landing Page)
/// có tính đủ cước cân nặng, phí mua hộ, hoàn đơn COD 28.000đ và chi phí Ads bị đốt trên đơn hoàn.
/// </summary>
public class SourcingCalculatorService : ISourcingCalculatorService
{
    private const decimal DefaultCnyRate = 3550m;
    private const decimal DefaultReturnRatePct = 15m;
    private const decimal CodReturnShipLossVnd = 28000m;

    private readonly SourcingIntelligenceService _intelligence;

    public SourcingCalculatorService() : this(new SourcingIntelligenceService())
    {
    }

    public SourcingCalculatorService(SourcingIntelligenceService intelligence)
    {
        _intelligence = intelligence;
    }

    public SourcingEvalOptions NormalizeOptions(decimal? cnyRate, string? mode, string? channel, decimal? returnRatePct)
    {
        var rate = Math.Clamp(cnyRate ?? DefaultCnyRate, 2500m, 5000m);
        var ret = Math.Clamp(returnRatePct ?? DefaultReturnRatePct, 0m, 50m);

        var normMode = (mode ?? "retail").Trim().ToLowerInvariant() switch
        {
            "bulk" => "bulk",
            "vn_warehouse" => "vn_warehouse",
            _ => "retail"
        };

        var normChannel = (channel ?? "tiktok_affiliate").Trim().ToLowerInvariant() switch
        {
            "ads_landing" => "ads_landing",
            _ => "tiktok_affiliate"
        };

        return new SourcingEvalOptions
        {
            CnyRate = rate,
            Mode = normMode,
            Channel = normChannel,
            ReturnRatePct = ret
        };
    }

    public SupplierOfferEvaluatedDto Evaluate(SupplierOffer offer, SourcingEvalOptions options)
    {
        var opt = NormalizeOptions(options.CnyRate, options.Mode, options.Channel, options.ReturnRatePct);

        decimal landedRetail;
        decimal landedBulk;
        decimal landedVnWarehouse;

        if (offer.LocalWholesaleVnd > 0 && offer.FactoryPriceCny <= 0)
        {
            landedRetail = Math.Round(offer.LocalWholesaleVnd, 0, MidpointRounding.AwayFromZero);
            landedBulk = Math.Round(offer.LocalWholesaleVnd * 0.90m, 0, MidpointRounding.AwayFromZero);
            landedVnWarehouse = landedRetail;
        }
        else
        {
            var goodsRetailVnd = offer.FactoryPriceCny * opt.CnyRate;
            var cnShipRetailVnd = offer.DomesticCnShipCny * opt.CnyRate;
            var intlRetailVnd = offer.WeightKg * 30000m;
            var agentFeeRetailVnd = (goodsRetailVnd + cnShipRetailVnd) * 0.02m;
            landedRetail = Math.Round(goodsRetailVnd + cnShipRetailVnd + intlRetailVnd + agentFeeRetailVnd, 0, MidpointRounding.AwayFromZero);

            var goodsBulkVnd = offer.FactoryPriceCny * 0.88m * opt.CnyRate;
            var cnShipBulkVnd = Math.Min(offer.DomesticCnShipCny, 1.5m) * opt.CnyRate;
            var intlBulkVnd = offer.WeightKg * 18000m;
            var agentFeeBulkVnd = (goodsBulkVnd + cnShipBulkVnd) * 0.01m;
            landedBulk = Math.Round(goodsBulkVnd + cnShipBulkVnd + intlBulkVnd + agentFeeBulkVnd, 0, MidpointRounding.AwayFromZero);

            if (offer.LocalWholesaleVnd > 0)
            {
                landedVnWarehouse = Math.Round(offer.LocalWholesaleVnd, 0, MidpointRounding.AwayFromZero);
            }
            else
            {
                var intlContVnd = offer.WeightKg * 16000m;
                landedVnWarehouse = Math.Round(goodsBulkVnd + cnShipBulkVnd + intlContVnd + agentFeeBulkVnd, 0, MidpointRounding.AwayFromZero);
            }
        }

        var activeLanded = opt.Mode switch
        {
            "bulk" => landedBulk,
            "vn_warehouse" => landedVnWarehouse,
            _ => landedRetail
        };

        var salePrice = offer.TargetSalePriceVnd > 0
            ? offer.TargetSalePriceVnd
            : (offer.MarketPriceTikTokVn > 0 ? offer.MarketPriceTikTokVn : 1m);

        var priceMultiple = activeLanded > 0
            ? Math.Round(salePrice / activeLanded, 2, MidpointRounding.AwayFromZero)
            : 0m;

        var grossMarginPct = salePrice > 0
            ? Math.Round(((salePrice - activeLanded) / salePrice) * 100m, 1, MidpointRounding.AwayFromZero)
            : 0m;

        var (platformFeePct, adsPct, localShipVnd) = opt.Channel == "ads_landing"
            ? (0.02m, 0.26m, 26000m)
            : (0.14m, 0.08m, 18000m);

        var returnRate = opt.ReturnRatePct / 100m;
        var adsSpendPerOrder = salePrice * adsPct;
        var platformFeePerDelivered = salePrice * platformFeePct;
        var returnShipLoss = CodReturnShipLossVnd * returnRate;
        var wastedAdsOnReturns = adsSpendPerOrder * returnRate;
        var totalReturnLossPerOrder = Math.Round(returnShipLoss + wastedAdsOnReturns, 0, MidpointRounding.AwayFromZero);

        // Doanh thu & giá vốn thực thu trên (1 - tỷ lệ hoàn); toàn bộ Ads vẫn tiêu tốn trên 100% đơn xuất đi + mất 28k ship hoàn mỗi đơn hoàn
        var netProfit = Math.Round(
            (salePrice - activeLanded - platformFeePerDelivered - localShipVnd) * (1m - returnRate)
            - adsSpendPerOrder
            - returnShipLoss,
            0,
            MidpointRounding.AwayFromZero);

        var netMarginPct = salePrice > 0
            ? Math.Round((netProfit / salePrice) * 100m, 1, MidpointRounding.AwayFromZero)
            : 0m;

        var marketGap = Math.Round(offer.MarketPriceTikTokVn - activeLanded, 0, MidpointRounding.AwayFromZero);

        var (verdict, reason) = DetermineVerdict(offer, opt, activeLanded, landedBulk, salePrice, priceMultiple, netProfit, netMarginPct);

        var dto = new SupplierOfferEvaluatedDto
        {
            Id = offer.Id,
            SkuCode = offer.SkuCode,
            ProductName = offer.ProductName,
            Category = offer.Category,
            SubNiche = offer.SubNiche,
            SourcePlatform = offer.SourcePlatform,
            SupplierName = offer.SupplierName,
            SupplierRegion = offer.SupplierRegion,
            BadgeTier = offer.BadgeTier,
            TrustScore = offer.TrustScore,
            YearsInBusiness = offer.YearsInBusiness,
            RepeatBuyerRatePct = offer.RepeatBuyerRatePct,
            Moq = offer.Moq,
            FactoryPriceCny = offer.FactoryPriceCny,
            DomesticCnShipCny = offer.DomesticCnShipCny,
            LocalWholesaleVnd = offer.LocalWholesaleVnd,
            WeightKg = offer.WeightKg,
            MarketPriceTikTokVn = offer.MarketPriceTikTokVn,
            TargetSalePriceVnd = offer.TargetSalePriceVnd,
            SearchKeywordCn = offer.SearchKeywordCn,
            SourceUrl = offer.SourceUrl,
            TikTokBenchmarkUrl = offer.TikTokBenchmarkUrl,
            CostDownStrategy = offer.CostDownStrategy,
            ComboIdea = offer.ComboIdea,
            IsRedOceanTrap = offer.IsRedOceanTrap,
            Notes = offer.Notes,
            UpdatedAt = offer.UpdatedAt,
            LandedCostRetailVnd = landedRetail,
            LandedCostBulkVnd = landedBulk,
            ActiveLandedCostVnd = activeLanded,
            PriceMultiple = priceMultiple,
            GrossMarginPct = grossMarginPct,
            NetProfitVnd = netProfit,
            NetMarginPct = netMarginPct,
            MarketGapVnd = marketGap,
            ReturnLossPerOrderVnd = totalReturnLossPerOrder,
            Verdict = verdict,
            VerdictReason = reason
        };

        _intelligence.EnrichOffer(offer, dto, opt);
        return dto;
    }

    private static (string Verdict, string Reason) DetermineVerdict(
        SupplierOffer offer,
        SourcingEvalOptions opt,
        decimal activeLanded,
        decimal landedBulk,
        decimal salePrice,
        decimal priceMultiple,
        decimal netProfit,
        decimal netMarginPct)
    {
        if (offer.IsRedOceanTrap)
        {
            return ("LOẠI", "Bẫy đại dương đỏ: hàng phổ thông giá vốn về tay sát hoặc cao hơn giá bán lẻ trên sàn VN.");
        }

        if (netProfit <= 0 || activeLanded >= salePrice || (netMarginPct < 5m && landedBulk > salePrice * 0.65m))
        {
            return ("LOẠI", "Lãi ròng âm hoặc giá vốn quá cao so với giá bán mục tiêu sau khi trừ phí sàn, Ads và hoàn đơn.");
        }

        var requiredMultiple = opt.Channel == "ads_landing" ? 2.35m : 1.95m;
        if (netMarginPct >= 15m && priceMultiple >= requiredMultiple)
        {
            return ("NÊN LÀM", $"Đạt chuẩn sống còn VN: biên ròng {netMarginPct:0.0}% (>=15%), hệ số giá {priceMultiple:0.00}x.");
        }

        return (
            "COMBO / GOM LÔ",
            opt.Mode == "retail"
                ? $"Biên nhập lẻ {netMarginPct:0.0}% còn mỏng; hãy chuyển Lô >500kg hoặc đóng Combo tăng AOV để vượt ngưỡng 15%."
                : $"Biên {netMarginPct:0.0}% chưa tối ưu; cần ghép Combo hoặc đàm phán OEM trắng giảm thêm 10-15% giá xưởng."
        );
    }
}
