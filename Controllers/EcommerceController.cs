using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Controllers;

/// <summary>Quản lý SKU TMĐT, mô phỏng lãi ròng và đơn hàng đa kênh.</summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/ecommerce")]
public class EcommerceController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IProfitCalculatorService _profitCalc;

    public EcommerceController(AppDbContext db, IProfitCalculatorService profitCalc)
    {
        _db = db;
        _profitCalc = profitCalc;
    }

    [HttpGet("products")]
    public async Task<IActionResult> GetProducts([FromQuery] string? q, [FromQuery] string? channel, CancellationToken ct)
    {
        var query = _db.EcommerceProducts.AsQueryable();

        if (!string.IsNullOrWhiteSpace(channel) && channel != "Tất cả")
        {
            query = query.Where(p => p.Channel == channel);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(p => EF.Functions.ILike(p.Name, pattern) || EF.Functions.ILike(p.Sku, pattern) || EF.Functions.ILike(p.Category, pattern))
                : query.Where(p => EF.Functions.Like(p.Name, pattern) || EF.Functions.Like(p.Sku, pattern) || EF.Functions.Like(p.Category, pattern));
        }

        var items = (await query.AsNoTracking().ToListAsync(ct)).OrderByDescending(p => p.NetProfit).ToList();
        return Ok(items);
    }

    [HttpPost("products")]
    public async Task<IActionResult> CreateProduct([FromBody] UpsertProductRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var sku = req.Sku.Trim().ToUpperInvariant();
        if (await _db.EcommerceProducts.AnyAsync(p => p.Sku == sku, ct))
        {
            return BadRequest(new { message = $"SKU '{sku}' đã tồn tại." });
        }

        var product = new EcommerceProduct
        {
            Sku = sku,
            Name = req.Name.Trim(),
            Channel = req.Channel.Trim(),
            Category = req.Category.Trim(),
            CostPrice = req.CostPrice,
            SalePrice = req.SalePrice,
            PlatformFeePercent = req.PlatformFeePercent,
            ShippingFee = req.ShippingFee,
            AdsCostPerUnit = req.AdsCostPerUnit,
            StockQty = req.StockQty,
            ReorderPoint = req.ReorderPoint
        };

        _profitCalc.ApplyProductCalculations(product);
        _db.EcommerceProducts.Add(product);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(nameof(GetProducts), new { id = product.Id }, product);
    }

    [HttpPut("products/{id:int}")]
    public async Task<IActionResult> UpdateProduct(int id, [FromBody] UpsertProductRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var product = await _db.EcommerceProducts.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (product == null) return NotFound(new { message = "Không tìm thấy SKU." });

        product.Name = req.Name.Trim();
        product.Channel = req.Channel.Trim();
        product.Category = req.Category.Trim();
        product.CostPrice = req.CostPrice;
        product.SalePrice = req.SalePrice;
        product.PlatformFeePercent = req.PlatformFeePercent;
        product.ShippingFee = req.ShippingFee;
        product.AdsCostPerUnit = req.AdsCostPerUnit;
        product.StockQty = req.StockQty;
        product.ReorderPoint = req.ReorderPoint;

        _profitCalc.ApplyProductCalculations(product);
        await _db.SaveChangesAsync(ct);
        return Ok(product);
    }

    [HttpDelete("products/{id:int}")]
    public async Task<IActionResult> DeleteProduct(int id, CancellationToken ct)
    {
        var product = await _db.EcommerceProducts.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (product == null) return NotFound(new { message = "Không tìm thấy SKU." });

        _db.EcommerceProducts.Remove(product);
        await _db.SaveChangesAsync(ct);
        return Ok(new { deleted = true, id = product.Id, sku = product.Sku });
    }

    [HttpPost("products/simulate-margin")]
    public IActionResult SimulateMargin([FromBody] SimulateMarginRequest req)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        var result = _profitCalc.CalculateProductMargin(req.CostPrice, req.SalePrice, req.PlatformFeePercent, req.ShippingFee, req.AdsCostPerUnit);
        return Ok(result);
    }

    [HttpGet("orders")]
    public async Task<IActionResult> GetOrders([FromQuery] string? q, [FromQuery] string? status, [FromQuery] string? channel, CancellationToken ct)
    {
        var query = _db.EcommerceOrders.AsQueryable();

        if (!string.IsNullOrWhiteSpace(status) && status != "Tất cả")
        {
            query = query.Where(o => o.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(channel) && channel != "Tất cả")
        {
            query = query.Where(o => o.Channel == channel);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(o => EF.Functions.ILike(o.OrderCode, pattern) || EF.Functions.ILike(o.CustomerName, pattern) || EF.Functions.ILike(o.ProductSku, pattern))
                : query.Where(o => EF.Functions.Like(o.OrderCode, pattern) || EF.Functions.Like(o.CustomerName, pattern) || EF.Functions.Like(o.ProductSku, pattern));
        }

        var items = await query.AsNoTracking().OrderByDescending(o => o.CreatedAt).ToListAsync(ct);
        return Ok(items);
    }

    [HttpPost("orders")]
    public async Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var sku = req.ProductSku.Trim().ToUpperInvariant();
        var product = await _db.EcommerceProducts.AsNoTracking().FirstOrDefaultAsync(p => p.Sku == sku, ct);
        if (product == null)
        {
            return BadRequest(new { message = $"Không tìm thấy SKU '{sku}' trong danh mục." });
        }

        var code = string.IsNullOrWhiteSpace(req.OrderCode)
            ? $"ORD-{DateTime.UtcNow:yyMMddHHmmss}-{Guid.NewGuid().ToString("N")[..4].ToUpperInvariant()}"
            : req.OrderCode.Trim().ToUpperInvariant();

        if (await _db.EcommerceOrders.AnyAsync(o => o.OrderCode == code, ct))
        {
            return BadRequest(new { message = $"Mã đơn hàng '{code}' đã tồn tại." });
        }

        var txResult = await DbUtil.ExecuteInTransactionAsync(_db, async token =>
        {
            var affected = await _db.EcommerceProducts
                .Where(p => p.Id == product.Id && p.StockQty >= req.Quantity)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.StockQty, p => p.StockQty - req.Quantity)
                    .SetProperty(p => p.UpdatedAt, DateTime.UtcNow), token);

            if (affected == 0)
            {
                return (Order: (EcommerceOrder?)null, StatusCode: 409, Error: $"Tồn kho SKU '{sku}' không đủ để xuất {req.Quantity}.");
            }

            var newOrd = new EcommerceOrder
            {
                OrderCode = code,
                Channel = req.Channel.Trim(),
                CustomerName = req.CustomerName.Trim(),
                CustomerEmail = req.CustomerEmail.Trim(),
                ProductSku = product.Sku,
                Quantity = req.Quantity,
                Status = "Mới",
                Rating = req.Rating,
                Notes = req.Notes.Trim(),
                CreatedAt = DateTime.UtcNow
            };

            _profitCalc.ApplyOrderFinancials(newOrd, product);
            _db.EcommerceOrders.Add(newOrd);
            await _db.SaveChangesAsync(token);
            return (Order: (EcommerceOrder?)newOrd, StatusCode: 201, Error: (string?)null);
        }, ct);

        if (txResult.StatusCode == 400)
        {
            return BadRequest(new { message = txResult.Error });
        }
        if (txResult.StatusCode == 409)
        {
            return Conflict(new { message = txResult.Error });
        }

        return CreatedAtAction(nameof(GetOrders), new { id = txResult.Order!.Id }, txResult.Order);
    }

    [HttpPatch("orders/{id:int}/status")]
    public async Task<IActionResult> UpdateOrderStatus(int id, [FromBody] UpdateOrderStatusRequest req, CancellationToken ct)
    {
        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var newStatus = req.Status.Trim();
        var txResult = await DbUtil.ExecuteInTransactionAsync(_db, async token =>
        {
            var order = await _db.EcommerceOrders.FirstOrDefaultAsync(o => o.Id == id, token);
            if (order == null)
            {
                return (Order: (EcommerceOrder?)null, StatusCode: 404, Error: "Không tìm thấy đơn hàng.");
            }

            var wasCancelled = string.Equals(order.Status, "Hoàn/Hủy", StringComparison.OrdinalIgnoreCase);
            var willBeCancelled = string.Equals(newStatus, "Hoàn/Hủy", StringComparison.OrdinalIgnoreCase);

            if (!wasCancelled && willBeCancelled)
            {
                await _db.EcommerceProducts
                    .Where(p => p.Sku == order.ProductSku)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(p => p.StockQty, p => p.StockQty + order.Quantity)
                        .SetProperty(p => p.UpdatedAt, DateTime.UtcNow), token);
            }
            else if (wasCancelled && !willBeCancelled)
            {
                var affected = await _db.EcommerceProducts
                    .Where(p => p.Sku == order.ProductSku && p.StockQty >= order.Quantity)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(p => p.StockQty, p => p.StockQty - order.Quantity)
                        .SetProperty(p => p.UpdatedAt, DateTime.UtcNow), token);

                if (affected == 0)
                {
                    return (Order: (EcommerceOrder?)null, StatusCode: 409, Error: $"Tồn kho SKU '{order.ProductSku}' không đủ để khôi phục đơn ({order.Quantity}).");
                }
            }

            order.Status = newStatus;
            if (req.Rating.HasValue) order.Rating = req.Rating;
            if (req.Notes != null) order.Notes = req.Notes.Trim();

            await _db.SaveChangesAsync(token);
            return (Order: (EcommerceOrder?)order, StatusCode: 200, Error: (string?)null);
        }, ct);

        if (txResult.StatusCode == 404) return NotFound(new { message = txResult.Error });
        if (txResult.StatusCode == 409) return Conflict(new { message = txResult.Error });
        return Ok(txResult.Order);
    }

    [HttpDelete("orders/{id:int}")]
    public async Task<IActionResult> DeleteOrder(int id, CancellationToken ct)
    {
        var txResult = await DbUtil.ExecuteInTransactionAsync(_db, async token =>
        {
            var order = await _db.EcommerceOrders.FirstOrDefaultAsync(o => o.Id == id, token);
            if (order == null)
            {
                return (Found: false, OrderId: 0, OrderCode: string.Empty);
            }

            if (!string.Equals(order.Status, "Hoàn/Hủy", StringComparison.OrdinalIgnoreCase))
            {
                await _db.EcommerceProducts
                    .Where(p => p.Sku == order.ProductSku)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(p => p.StockQty, p => p.StockQty + order.Quantity)
                        .SetProperty(p => p.UpdatedAt, DateTime.UtcNow), token);
            }

            _db.EcommerceOrders.Remove(order);
            await _db.SaveChangesAsync(token);
            return (Found: true, OrderId: order.Id, OrderCode: order.OrderCode);
        }, ct);

        if (!txResult.Found) return NotFound(new { message = "Không tìm thấy đơn hàng." });
        return Ok(new { deleted = true, id = txResult.OrderId, orderCode = txResult.OrderCode });
    }
}
