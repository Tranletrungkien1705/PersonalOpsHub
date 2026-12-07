using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Tính toán Unit Economics thực chiến TQ -> VN (1688, Tổng kho VN, TikTok Affiliate, Shopee Search, Ads Landing Page)
/// áp dụng biểu phí sàn 2025–2026 (hoa hồng theo ngành + 6% phí xử lý giao dịch + 3.000đ phí hạ tầng/xử lý đơn + 2.000đ PiShip Shopee + 18% KOC/GMV Max TikTok / 12% Ads+Voucher Xtra Shopee),
/// phân bổ đúng phí ship nội địa TQ theo số lượng đơn mẫu/lô thay vì dồn 100% lên 1 đơn vị nhỏ.
/// </summary>
public class SourcingCalculatorService : ISourcingCalculatorService
{
    private const decimal DefaultCnyRate = 3550m;
    private const decimal DefaultReturnRatePct = 15m;
    private const decimal CodReturnShipLossVnd = 28000m;

    internal readonly record struct ChannelCostProfile(
        decimal PlatformFeePct,
        decimal FixedOrderFeeVnd,
        decimal AdsPct,
        decimal LocalShipVnd,
        decimal ReturnShipLossBaseVnd);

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
            "shopee_search" => "shopee_search",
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

    internal static ChannelCostProfile ResolveChannelCostProfile(string category, string channel)
    {
        if (channel == "ads_landing")
        {
            return new ChannelCostProfile(0.02m, 0m, 0.26m, 26000m, CodReturnShipLossVnd);
        }

        var cat = (category ?? string.Empty).Trim();

        if (channel == "shopee_search")
        {
            var commission = cat switch
            {
                "Phụ kiện Ô tô & Du lịch" => 0.035m,
                "Công nghệ & Desk Setup" or "Thiết bị Livestream & Creator" or "Smart Home & Decor" => 0.110m,
                "Mẹ & Bé" => 0.105m,
                "Gia dụng thông minh" or "Dụng cụ DIY & Sửa chữa" or "Cắm trại & Outdoor"
                    or "Sức khỏe & Thể thao" or "Thú cưng & Học tập"
                    or "Đồ chơi Giáo dục & STEM" or "Quà tặng Doanh nghiệp B2B" => 0.130m,
                "Thời trang & Phụ kiện (Không size)" => 0.135m,
                "Vật dụng văn phòng" => 0.140m,
                "Chăm sóc cá nhân" => 0.155m,
                _ => 0.135m
            };

            // Shopee 2025-2026: Commission (3.5%-15.5%) + 6% phí giao dịch + 3.000đ hạ tầng + 2.000đ PiShip + 12% Shopee Ads & Voucher Xtra (8% Ads + 4% Voucher) + 2.000đ đóng gói + 3.000đ hao hụt kiểm hoàn
            return new ChannelCostProfile(commission + 0.06m, 5000m, 0.12m, 2000m, 3000m);
        }

        // tiktok_affiliate (TikTok Shop VN 2025-2026)
        var ttCommission = cat switch
        {
            "Phụ kiện Ô tô & Du lịch" => 0.085m,
            "Công nghệ & Desk Setup" or "Thiết bị Livestream & Creator" or "Smart Home & Decor" => 0.105m,
            "Mẹ & Bé" or "Dụng cụ DIY & Sửa chữa" => 0.115m,
            "Gia dụng thông minh" or "Sức khỏe & Thể thao" or "Cắm trại & Outdoor"
                or "Thú cưng & Học tập" or "Đồ chơi Giáo dục & STEM"
                or "Quà tặng Doanh nghiệp B2B" => 0.125m,
            "Vật dụng văn phòng" or "Thời trang & Phụ kiện (Không size)" => 0.135m,
            "Chăm sóc cá nhân" => 0.150m,
            _ => 0.135m
        };

        // TikTok Shop 2025-2026: Commission (8.5%-15%) + 6% phí giao dịch + 3.000đ phí xử lý đơn hàng + 18% KOC Affiliate & GMV Max Ads (10% KOC + 8% Ads/Voucher) + 2.000đ đóng gói + 18.000đ ship hoàn Non-Mall
        return new ChannelCostProfile(ttCommission + 0.06m, 3000m, 0.18m, 2000m, 18000m);
    }

    public SupplierOfferEvaluatedDto Evaluate(SupplierOffer offer, SourcingEvalOptions options)
    {
        var opt = NormalizeOptions(options.CnyRate, options.Mode, options.Channel, options.ReturnRatePct);

        var sampleUnits = Math.Clamp(offer.Moq, 10, 50);
        var bulkUnits = Math.Max(offer.Moq, 200);
        int sampleOrderQtyUsed;

        decimal landedRetail;
        decimal landedBulk;
        decimal landedVnWarehouse;

        if (offer.LocalWholesaleVnd > 0 && offer.FactoryPriceCny <= 0)
        {
            landedRetail = Math.Round(offer.LocalWholesaleVnd, 0, MidpointRounding.AwayFromZero);
            landedBulk = Math.Round(offer.LocalWholesaleVnd * 0.90m, 0, MidpointRounding.AwayFromZero);
            landedVnWarehouse = landedRetail;
            sampleOrderQtyUsed = opt.Mode == "bulk" ? bulkUnits : Math.Max(offer.Moq, 10);
        }
        else
        {
            var goodsRetailVnd = offer.FactoryPriceCny * opt.CnyRate;
            var cnShipRetailVnd = (offer.DomesticCnShipCny / sampleUnits) * opt.CnyRate;
            var intlRetailVnd = offer.WeightKg * 26000m;
            var agentFeeRetailVnd = (goodsRetailVnd + cnShipRetailVnd) * 0.02m;
            landedRetail = Math.Round(goodsRetailVnd + cnShipRetailVnd + intlRetailVnd + agentFeeRetailVnd, 0, MidpointRounding.AwayFromZero);

            var goodsBulkVnd = offer.FactoryPriceCny * 0.88m * opt.CnyRate;
            var cnShipBulkVnd = (offer.DomesticCnShipCny / bulkUnits) * opt.CnyRate;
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

            sampleOrderQtyUsed = (opt.Mode == "bulk" || opt.Mode == "vn_warehouse") ? bulkUnits : sampleUnits;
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

        var feeProfile = ResolveChannelCostProfile(offer.Category, opt.Channel);

        var returnRate = opt.ReturnRatePct / 100m;
        var adsSpendPerOrder = salePrice * feeProfile.AdsPct;
        var platformFeePerDelivered = salePrice * feeProfile.PlatformFeePct + feeProfile.FixedOrderFeeVnd;
        var returnShipLoss = feeProfile.ReturnShipLossBaseVnd * returnRate;
        var wastedAdsOnReturns = adsSpendPerOrder * returnRate;
        var totalReturnLossPerOrder = Math.Round(returnShipLoss + wastedAdsOnReturns, 0, MidpointRounding.AwayFromZero);

        // Doanh thu & giá vốn thực thu trên (1 - tỷ lệ hoàn); toàn bộ Ads vẫn tiêu tốn trên 100% đơn xuất đi + chi phí hoàn theo sàn
        var netProfit = Math.Round(
            (salePrice - activeLanded - platformFeePerDelivered - feeProfile.LocalShipVnd) * (1m - returnRate)
            - adsSpendPerOrder
            - returnShipLoss,
            0,
            MidpointRounding.AwayFromZero);

        var netMarginPct = salePrice > 0
            ? Math.Round((netProfit / salePrice) * 100m, 1, MidpointRounding.AwayFromZero)
            : 0m;

        var marketGap = Math.Round(offer.MarketPriceTikTokVn - activeLanded, 0, MidpointRounding.AwayFromZero);
        var platformFeePctApplied = Math.Round(feeProfile.PlatformFeePct * 100m, 1, MidpointRounding.AwayFromZero);

        var (verdict, reason) = DetermineVerdict(
            offer, opt, activeLanded, landedBulk, salePrice, priceMultiple, netProfit, netMarginPct,
            platformFeePctApplied, feeProfile.FixedOrderFeeVnd);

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
            PlatformFeePctApplied = platformFeePctApplied,
            FixedOrderFeeVnd = feeProfile.FixedOrderFeeVnd,
            SampleOrderQtyUsed = sampleOrderQtyUsed,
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
        decimal netMarginPct,
        decimal platformFeePctApplied,
        decimal fixedOrderFeeVnd)
    {
        if (offer.IsRedOceanTrap)
        {
            if (salePrice < 30000m && fixedOrderFeeVnd > 0m)
            {
                return ("LOẠI", $"Bẫy AOV thấp & đại dương đỏ: dù giá vốn chỉ ~{activeLanded:N0}đ, phí cố định {fixedOrderFeeVnd:N0}đ/đơn + {platformFeePctApplied:0.#}% phí sàn + đóng gói ăn sạch 100% đơn giá {salePrice:N0}đ.");
            }
            return ("LOẠI", "Bẫy đại dương đỏ: hàng phổ thông giá vốn về tay sát hoặc cao hơn giá bán lẻ trên sàn VN.");
        }

        if (netProfit <= 0 || activeLanded >= salePrice || (netMarginPct < 5m && landedBulk > salePrice * 0.65m))
        {
            return ("LOẠI", $"Lãi ròng âm ({netProfit:N0}đ/đơn) sau khi trừ phí sàn {platformFeePctApplied:0.#}% + {fixedOrderFeeVnd:N0}đ/đơn, Ads và hoàn đơn COD.");
        }

        var requiredMultiple = opt.Channel == "ads_landing" ? 2.35m : (opt.Channel == "shopee_search" ? 1.90m : 1.95m);
        if (netMarginPct >= 15m && priceMultiple >= requiredMultiple)
        {
            return ("NÊN LÀM", $"Đạt chuẩn sống còn VN 2026: biên ròng {netMarginPct:0.0}% (>=15%), hệ số giá {priceMultiple:0.00}x sau phí sàn {platformFeePctApplied:0.#}% + {fixedOrderFeeVnd:N0}đ.");
        }

        return (
            "COMBO / GOM LÔ",
            opt.Mode == "retail"
                ? $"Biên nhập lẻ {netMarginPct:0.0}% còn mỏng; hãy chuyển Lô >500kg hoặc đóng Combo tăng AOV để vượt ngưỡng 15%."
                : $"Biên {netMarginPct:0.0}% chưa tối ưu; cần ghép Combo hoặc đàm phán OEM trắng giảm thêm 10-15% giá xưởng."
        );
    }
}
