using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Dịch vụ tính toán lãi ròng và biên lợi nhuận SKU/đơn hàng TMĐT chính xác.
/// </summary>
public class ProfitCalculatorService : IProfitCalculatorService
{
    public ProfitCalculationResult CalculateProductMargin(
        decimal costPrice,
        decimal salePrice,
        decimal platformFeePercent,
        decimal shippingFee,
        decimal adsCostPerUnit)
    {
        var platformFeeAmount = Math.Round(salePrice * (platformFeePercent / 100m), 2, MidpointRounding.AwayFromZero);
        var totalDeductions = costPrice + platformFeeAmount + shippingFee + adsCostPerUnit;
        var netProfit = Math.Round(salePrice - totalDeductions, 2, MidpointRounding.AwayFromZero);
        var marginPercent = salePrice > 0m
            ? Math.Round((netProfit / salePrice) * 100m, 2, MidpointRounding.AwayFromZero)
            : 0m;

        var healthBadge = marginPercent switch
        {
            >= 25m => "Xuất sắc",
            >= 15m => "Tốt",
            >= 5m => "Mỏng",
            _ => "Cảnh báo lỗ"
        };

        return new ProfitCalculationResult
        {
            SalePrice = salePrice,
            CostPrice = costPrice,
            PlatformFeeAmount = platformFeeAmount,
            ShippingFee = shippingFee,
            AdsCostPerUnit = adsCostPerUnit,
            TotalDeductions = totalDeductions,
            NetProfit = netProfit,
            MarginPercent = marginPercent,
            HealthBadge = healthBadge
        };
    }

    public void ApplyProductCalculations(EcommerceProduct product)
    {
        var calc = CalculateProductMargin(
            product.CostPrice,
            product.SalePrice,
            product.PlatformFeePercent,
            product.ShippingFee,
            product.AdsCostPerUnit);

        product.NetProfit = calc.NetProfit;
        product.MarginPercent = calc.MarginPercent;
        product.UpdatedAt = DateTime.UtcNow;
    }

    public void ApplyOrderFinancials(EcommerceOrder order, EcommerceProduct product)
    {
        var qty = Math.Max(1, order.Quantity);
        order.ProductName = product.Name;
        order.UnitPrice = product.SalePrice;

        var revenue = product.SalePrice * qty;
        order.PlatformFee = Math.Round(revenue * (product.PlatformFeePercent / 100m), 2, MidpointRounding.AwayFromZero);
        order.ShippingFee = Math.Round(product.ShippingFee * qty, 2, MidpointRounding.AwayFromZero);
        order.AdsCost = Math.Round(product.AdsCostPerUnit * qty, 2, MidpointRounding.AwayFromZero);
        order.CostTotal = Math.Round(product.CostPrice * qty, 2, MidpointRounding.AwayFromZero);
        order.NetProfit = Math.Round(revenue - order.PlatformFee - order.ShippingFee - order.AdsCost - order.CostTotal, 2, MidpointRounding.AwayFromZero);
    }
}
