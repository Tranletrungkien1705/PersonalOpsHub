using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Controllers;

/// <summary>
/// Quản lý nguồn hàng &amp; nhà cung cấp 1688, TikTok Shop VN, Tổng kho VN kèm tính toán Unit Economics trực tiếp.
/// </summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/sourcing")]
public class SourcingController : ControllerBase
{
    private static readonly string[] CategoryOrder =
    {
        "Vật dụng văn phòng",
        "Công nghệ & Desk Setup",
        "Gia dụng thông minh",
        "Chăm sóc cá nhân",
        "Phụ kiện Ô tô & Du lịch",
        "Thú cưng & Học tập",
        "Mẹ & Bé",
        "Sức khỏe & Thể thao",
        "Thời trang & Phụ kiện (Không size)",
        "Smart Home & Decor",
        "Cắm trại & Outdoor",
        "Dụng cụ DIY & Sửa chữa",
        "Thiết bị Livestream & Creator",
        "Quà tặng Doanh nghiệp B2B",
        "Đồ chơi Giáo dục & STEM"
    };

    private readonly AppDbContext _db;
    private readonly ISourcingCalculatorService _calc;
    private readonly IProfitCalculatorService _profitCalc;
    private readonly IUrlSafetyValidator _urlSafety;
    private readonly DatabaseReadyState _readyState;
    private readonly LiveFxRateService _fxService;
    private readonly SourcingIntelligenceService _intelligence;
    private readonly SourcingScannerService _scanner;
    private readonly VideoScriptService _videoScript;

    public SourcingController(
        AppDbContext db,
        ISourcingCalculatorService calc,
        IProfitCalculatorService profitCalc,
        IUrlSafetyValidator urlSafety,
        DatabaseReadyState readyState,
        LiveFxRateService fxService,
        SourcingIntelligenceService intelligence,
        SourcingScannerService scanner,
        VideoScriptService videoScript)
    {
        _db = db;
        _calc = calc;
        _profitCalc = profitCalc;
        _urlSafety = urlSafety;
        _readyState = readyState;
        _fxService = fxService;
        _intelligence = intelligence;
        _scanner = scanner;
        _videoScript = videoScript;
    }

    [HttpGet("suppliers")]
    [AllowAnonymous]
    public async Task<IActionResult> GetSuppliers(
        [FromQuery] string? category,
        [FromQuery] string? platform,
        [FromQuery] string? verdict,
        [FromQuery] string? q,
        [FromQuery] string? sort,
        [FromQuery] decimal? cnyRate,
        [FromQuery] string? mode,
        [FromQuery] string? channel,
        [FromQuery] decimal? returnRatePct,
        CancellationToken ct = default)
    {
        var options = _calc.NormalizeOptions(cnyRate, mode, channel, returnRatePct);

        if (!_readyState.IsReady)
        {
            return Ok(new
            {
                warmingUp = true,
                lastError = _readyState.LastError,
                options,
                total = 0,
                items = Array.Empty<SupplierOfferEvaluatedDto>()
            });
        }

        var query = _db.SupplierOffers.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(category) && category != "Tất cả")
        {
            var catTrim = category.Trim();
            query = query.Where(x => x.Category == catTrim);
        }

        if (!string.IsNullOrWhiteSpace(platform) && platform != "Tất cả")
        {
            var platTrim = platform.Trim();
            query = query.Where(x => x.SourcePlatform == platTrim);
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            var pattern = $"%{q.Trim()}%";
            query = _db.Database.IsNpgsql()
                ? query.Where(x =>
                    EF.Functions.ILike(x.SkuCode, pattern) ||
                    EF.Functions.ILike(x.ProductName, pattern) ||
                    EF.Functions.ILike(x.SupplierName, pattern) ||
                    EF.Functions.ILike(x.SupplierRegion, pattern) ||
                    EF.Functions.ILike(x.SubNiche, pattern) ||
                    EF.Functions.ILike(x.SearchKeywordCn, pattern))
                : query.Where(x =>
                    EF.Functions.Like(x.SkuCode, pattern) ||
                    EF.Functions.Like(x.ProductName, pattern) ||
                    EF.Functions.Like(x.SupplierName, pattern) ||
                    EF.Functions.Like(x.SupplierRegion, pattern) ||
                    EF.Functions.Like(x.SubNiche, pattern) ||
                    EF.Functions.Like(x.SearchKeywordCn, pattern));
        }

        var rows = await query.ToListAsync(ct);
        var evaluated = rows.Select(r => _calc.Evaluate(r, options)).ToList();

        if (!string.IsNullOrWhiteSpace(verdict) && verdict != "Tất cả")
        {
            var vTrim = verdict.Trim();
            evaluated = evaluated
                .Where(x => string.Equals(x.Verdict, vTrim, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        var sortKey = (sort ?? "cheapest").Trim().ToLowerInvariant();
        evaluated = sortKey switch
        {
            "margin" => evaluated.OrderByDescending(x => x.NetMarginPct).ThenByDescending(x => x.NetProfitVnd).ToList(),
            "trust" => evaluated.OrderByDescending(x => x.TrustScore).ThenByDescending(x => x.RepeatBuyerRatePct).ToList(),
            "price_multiple" => evaluated.OrderByDescending(x => x.PriceMultiple).ThenByDescending(x => x.NetMarginPct).ToList(),
            _ => evaluated.OrderBy(x => x.ActiveLandedCostVnd).ThenByDescending(x => x.NetMarginPct).ToList()
        };

        return Ok(new
        {
            options,
            total = evaluated.Count,
            items = evaluated
        });
    }

    [HttpGet("summary")]
    [AllowAnonymous]
    public async Task<IActionResult> GetSummary(
        [FromQuery] decimal? cnyRate,
        [FromQuery] string? mode,
        [FromQuery] string? channel,
        [FromQuery] decimal? returnRatePct,
        CancellationToken ct = default)
    {
        var options = _calc.NormalizeOptions(cnyRate, mode, channel, returnRatePct);

        if (!_readyState.IsReady)
        {
            return Ok(new
            {
                warmingUp = true,
                lastError = _readyState.LastError,
                options,
                summary = new SourcingSummaryResponse()
            });
        }

        var allRows = await _db.SupplierOffers.AsNoTracking().ToListAsync(ct);
        var evaluated = allRows.Select(r => _calc.Evaluate(r, options)).ToList();
        var summary = BuildSummaryResponse(evaluated);

        return Ok(new { options, summary });
    }

    [HttpGet("fx-live")]
    [AllowAnonymous]
    public async Task<IActionResult> GetLiveFx(CancellationToken ct = default)
    {
        var fx = await _fxService.GetLiveFxAsync(false, ct);
        return Ok(fx);
    }

    [HttpGet("scanner")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPublicScanner(CancellationToken ct = default)
    {
        var result = await _scanner.GetScannerStatusAsync(_db, _calc, _fxService, _readyState, ct);
        return Ok(result);
    }

    [HttpGet("competitor-probe")]
    [AllowAnonymous]
    [EnableRateLimiting("public-scan")]
    public async Task<IActionResult> ProbeCompetitors(
        [FromQuery] string? q = null,
        [FromQuery] string? category = null,
        CancellationToken ct = default)
    {
        var result = await _scanner.ProbeCompetitorsAsync(q, category, ct);
        return Ok(result);
    }

    [HttpPost("scanner/run")]
    [AllowAnonymous]
    [EnableRateLimiting("public-scan")]
    public async Task<IActionResult> RunPublicMarketScan(CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var result = await _scanner.RunPublicScanAsync(_db, _calc, _fxService, _readyState, ct);
        return Ok(result);
    }

    [HttpGet("workflows")]
    [AllowAnonymous]
    public IActionResult GetPublicWorkflows()
    {
        var workflows = _intelligence.GetWorkflowTemplates();
        return Ok(new
        {
            total = workflows.Count,
            items = workflows
        });
    }

    [HttpPost("workflows/simulate")]
    [AllowAnonymous]
    public async Task<IActionResult> SimulateSourcingWorkflow(
        [FromBody] WorkflowSimulateRequest req,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        if (string.IsNullOrWhiteSpace(req.SkuCode))
        {
            return BadRequest(new { message = "Vui lòng chọn mã SKU để mô phỏng quy trình." });
        }

        var offer = await FindSupplierOfferBySkuAsync(req.SkuCode, ct);
        if (offer == null)
        {
            return NotFound(new { message = $"Không tìm thấy nguồn hàng với mã SKU '{req.SkuCode.Trim()}'." });
        }

        var cnyRate = req.CnyRate;
        if (!cnyRate.HasValue)
        {
            var fx = await _fxService.GetLiveFxAsync(false, ct);
            cnyRate = fx.CnyToVnd;
        }

        var options = _calc.NormalizeOptions(cnyRate, req.Mode, req.Channel, req.ReturnRatePct);
        var evaluated = _calc.Evaluate(offer, options);
        var result = _intelligence.SimulateWorkflow(req, offer, evaluated, options);
        return Ok(result);
    }

    [HttpPost("video/script")]
    [AllowAnonymous]
    public async Task<IActionResult> GenerateVideoScript(
        [FromBody] VideoScriptRequest req,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        if (!ModelState.IsValid) return ValidationProblem(ModelState);
        if (string.IsNullOrWhiteSpace(req.SkuCode))
        {
            return BadRequest(new { message = "Vui lòng chọn mã SKU để tạo kịch bản video." });
        }

        var offer = await FindSupplierOfferBySkuAsync(req.SkuCode, ct);
        if (offer == null)
        {
            return NotFound(new { message = $"Không tìm thấy nguồn hàng với mã SKU '{req.SkuCode.Trim()}'." });
        }

        var cnyRate = req.CnyRate;
        if (!cnyRate.HasValue)
        {
            var fx = await _fxService.GetLiveFxAsync(false, ct);
            cnyRate = fx.CnyToVnd;
        }

        var options = _calc.NormalizeOptions(cnyRate, req.Mode, req.Channel, null);
        var evaluated = _calc.Evaluate(offer, options);
        var script = _videoScript.GenerateScript(req, offer, evaluated);
        return Ok(script);
    }

    private async Task<SupplierOffer?> FindSupplierOfferBySkuAsync(string rawSkuCode, CancellationToken ct)
    {
        var trimmed = rawSkuCode.Trim();
        var upper = trimmed.ToUpperInvariant();
        var exact = await _db.SupplierOffers.AsNoTracking().FirstOrDefaultAsync(x => x.SkuCode == upper, ct);
        if (exact != null) return exact;

        return _db.Database.IsNpgsql()
            ? await _db.SupplierOffers.AsNoTracking().FirstOrDefaultAsync(x => EF.Functions.ILike(x.SkuCode, trimmed), ct)
            : await _db.SupplierOffers.AsNoTracking().FirstOrDefaultAsync(x => EF.Functions.Like(x.SkuCode, trimmed), ct);
    }

    [HttpPost("sync-live")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> SyncLive(
        [FromQuery] string? mode = null,
        [FromQuery] string? channel = null,
        [FromQuery] decimal? returnRatePct = null,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var fx = await _fxService.GetLiveFxAsync(true, ct);
        var options = _calc.NormalizeOptions(fx.CnyToVnd, mode, channel, returnRatePct);

        var allRows = await _db.SupplierOffers.AsNoTracking().ToListAsync(ct);
        var evaluated = allRows.Select(r => _calc.Evaluate(r, options)).ToList();
        var summary = BuildSummaryResponse(evaluated);

        return Ok(new
        {
            fx,
            options,
            summary,
            syncedAtUtc = DateTime.UtcNow
        });
    }

    private SourcingSummaryResponse BuildSummaryResponse(List<SupplierOfferEvaluatedDto> evaluated)
    {
        var winners = evaluated.Where(x => x.Verdict == "NÊN LÀM").ToList();
        var combos = evaluated.Where(x => x.Verdict == "COMBO / GOM LÔ").ToList();
        var traps = evaluated.Where(x => x.Verdict == "LOẠI").ToList();

        var grouped = evaluated
            .GroupBy(x => x.Category)
            .Select(g =>
            {
                var list = g.ToList();
                var winCount = list.Count(x => x.Verdict == "NÊN LÀM");
                var comboCount = list.Count(x => x.Verdict == "COMBO / GOM LÔ");
                var trapCount = list.Count(x => x.Verdict == "LOẠI");
                var nonTrap = list.Where(x => !x.IsRedOceanTrap).ToList();
                var metricPool = nonTrap.Count > 0 ? nonTrap : list;

                var catDto = new SourcingCategorySummaryDto
                {
                    Category = g.Key,
                    TotalOffers = list.Count,
                    WinnerCount = winCount,
                    ComboOrBulkCount = comboCount,
                    TrapCount = trapCount,
                    WinnerRatePct = list.Count > 0
                        ? Math.Round((winCount * 100m) / list.Count, 1, MidpointRounding.AwayFromZero)
                        : 0m,
                    CheapestLandedCostVnd = list.Min(x => x.ActiveLandedCostVnd),
                    BestNetMarginPct = list.Max(x => x.NetMarginPct),
                    AvgNetMarginPct = Math.Round(metricPool.Average(x => x.NetMarginPct), 1, MidpointRounding.AwayFromZero),
                    AvgPriceMultiple = Math.Round(metricPool.Average(x => x.PriceMultiple), 2, MidpointRounding.AwayFromZero)
                };
                _intelligence.EnrichCategorySummary(catDto);
                return catDto;
            })
            .OrderBy(c =>
            {
                var idx = Array.IndexOf(CategoryOrder, c.Category);
                return idx >= 0 ? idx : 99;
            })
            .ThenBy(c => c.Category)
            .ToList();

        var topWinners = winners
            .OrderByDescending(x => x.NetMarginPct)
            .ThenByDescending(x => x.TrustScore)
            .Take(5)
            .ToList();

        return new SourcingSummaryResponse
        {
            TotalOffers = evaluated.Count,
            WinnerCount = winners.Count,
            ComboOrBulkCount = combos.Count,
            TrapCount = traps.Count,
            AvgWinnerMarginPct = winners.Count > 0
                ? Math.Round(winners.Average(x => x.NetMarginPct), 1, MidpointRounding.AwayFromZero)
                : 0m,
            CheapestWinnerLandedVnd = winners.Count > 0
                ? winners.Min(x => x.ActiveLandedCostVnd)
                : 0m,
            Categories = grouped,
            TopWinners = topWinners
        };
    }

    [HttpPost("suppliers")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateSupplier(
        [FromBody] UpsertSupplierOfferRequest req,
        [FromQuery] decimal? cnyRate = null,
        [FromQuery] string? mode = null,
        [FromQuery] string? channel = null,
        [FromQuery] decimal? returnRatePct = null,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var skuCode = req.SkuCode.Trim().ToUpperInvariant();
        if (await _db.SupplierOffers.AnyAsync(x => x.SkuCode == skuCode, ct))
        {
            return Conflict(new { message = $"Mã nguồn hàng '{skuCode}' đã tồn tại." });
        }

        var urlError = await ValidateOptionalHttpsUrlsAsync(req.SourceUrl, req.TikTokBenchmarkUrl, ct);
        if (urlError != null)
        {
            return BadRequest(new { message = urlError });
        }

        var entity = new SupplierOffer
        {
            SkuCode = skuCode,
            ProductName = req.ProductName.Trim(),
            Category = req.Category.Trim(),
            SubNiche = req.SubNiche.Trim(),
            SourcePlatform = req.SourcePlatform.Trim(),
            SupplierName = req.SupplierName.Trim(),
            SupplierRegion = req.SupplierRegion.Trim(),
            BadgeTier = req.BadgeTier.Trim(),
            TrustScore = req.TrustScore,
            YearsInBusiness = req.YearsInBusiness,
            RepeatBuyerRatePct = req.RepeatBuyerRatePct,
            Moq = req.Moq,
            FactoryPriceCny = req.FactoryPriceCny,
            DomesticCnShipCny = req.DomesticCnShipCny,
            LocalWholesaleVnd = req.LocalWholesaleVnd,
            WeightKg = req.WeightKg,
            MarketPriceTikTokVn = req.MarketPriceTikTokVn,
            TargetSalePriceVnd = req.TargetSalePriceVnd,
            SearchKeywordCn = req.SearchKeywordCn.Trim(),
            SourceUrl = req.SourceUrl.Trim(),
            TikTokBenchmarkUrl = req.TikTokBenchmarkUrl.Trim(),
            CostDownStrategy = req.CostDownStrategy.Trim(),
            ComboIdea = req.ComboIdea.Trim(),
            IsRedOceanTrap = req.IsRedOceanTrap,
            Notes = req.Notes.Trim(),
            UpdatedAt = DateTime.UtcNow
        };

        _db.SupplierOffers.Add(entity);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = $"Mã nguồn hàng '{skuCode}' đã tồn tại hoặc xung đột dữ liệu." });
        }

        var evaluated = _calc.Evaluate(entity, _calc.NormalizeOptions(cnyRate, mode, channel, returnRatePct));
        return CreatedAtAction(nameof(GetSuppliers), new { id = entity.Id }, evaluated);
    }

    [HttpPut("suppliers/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateSupplier(
        int id,
        [FromBody] UpsertSupplierOfferRequest req,
        [FromQuery] decimal? cnyRate = null,
        [FromQuery] string? mode = null,
        [FromQuery] string? channel = null,
        [FromQuery] decimal? returnRatePct = null,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var entity = await _db.SupplierOffers.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null) return NotFound(new { message = "Không tìm thấy hồ sơ nguồn hàng." });

        var skuCode = req.SkuCode.Trim().ToUpperInvariant();
        if (!string.Equals(entity.SkuCode, skuCode, StringComparison.OrdinalIgnoreCase) &&
            await _db.SupplierOffers.AnyAsync(x => x.SkuCode == skuCode && x.Id != id, ct))
        {
            return Conflict(new { message = $"Mã nguồn hàng '{skuCode}' đã tồn tại." });
        }

        var urlError = await ValidateOptionalHttpsUrlsAsync(req.SourceUrl, req.TikTokBenchmarkUrl, ct);
        if (urlError != null)
        {
            return BadRequest(new { message = urlError });
        }

        entity.SkuCode = skuCode;
        entity.ProductName = req.ProductName.Trim();
        entity.Category = req.Category.Trim();
        entity.SubNiche = req.SubNiche.Trim();
        entity.SourcePlatform = req.SourcePlatform.Trim();
        entity.SupplierName = req.SupplierName.Trim();
        entity.SupplierRegion = req.SupplierRegion.Trim();
        entity.BadgeTier = req.BadgeTier.Trim();
        entity.TrustScore = req.TrustScore;
        entity.YearsInBusiness = req.YearsInBusiness;
        entity.RepeatBuyerRatePct = req.RepeatBuyerRatePct;
        entity.Moq = req.Moq;
        entity.FactoryPriceCny = req.FactoryPriceCny;
        entity.DomesticCnShipCny = req.DomesticCnShipCny;
        entity.LocalWholesaleVnd = req.LocalWholesaleVnd;
        entity.WeightKg = req.WeightKg;
        entity.MarketPriceTikTokVn = req.MarketPriceTikTokVn;
        entity.TargetSalePriceVnd = req.TargetSalePriceVnd;
        entity.SearchKeywordCn = req.SearchKeywordCn.Trim();
        entity.SourceUrl = req.SourceUrl.Trim();
        entity.TikTokBenchmarkUrl = req.TikTokBenchmarkUrl.Trim();
        entity.CostDownStrategy = req.CostDownStrategy.Trim();
        entity.ComboIdea = req.ComboIdea.Trim();
        entity.IsRedOceanTrap = req.IsRedOceanTrap;
        entity.Notes = req.Notes.Trim();
        entity.UpdatedAt = DateTime.UtcNow;

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = $"Mã nguồn hàng '{skuCode}' đã tồn tại hoặc xung đột dữ liệu." });
        }

        var evaluated = _calc.Evaluate(entity, _calc.NormalizeOptions(cnyRate, mode, channel, returnRatePct));
        return Ok(evaluated);
    }

    [HttpDelete("suppliers/{id:int}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> DeleteSupplier(int id, CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var entity = await _db.SupplierOffers.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entity == null) return NotFound(new { message = "Không tìm thấy hồ sơ nguồn hàng." });

        _db.SupplierOffers.Remove(entity);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [HttpPost("suppliers/{id:int}/promote-sku")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> PromoteToEcommerceSku(
        int id,
        [FromBody] PromoteSupplierRequest? req,
        CancellationToken ct = default)
    {
        if (!_readyState.IsReady)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { message = "Cơ sở dữ liệu đang khởi tạo, vui lòng thử lại sau vài giây." });
        }

        var offer = await _db.SupplierOffers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (offer == null) return NotFound(new { message = "Không tìm thấy hồ sơ nguồn hàng để đẩy sang SKU." });

        var skuKey = offer.SkuCode.Trim().ToUpperInvariant();
        if (skuKey.Length > 60)
        {
            return BadRequest(new { message = "Mã SKU vượt quá giới hạn 60 ký tự của danh mục TMĐT." });
        }

        var options = _calc.NormalizeOptions(req?.CnyRate, req?.Mode, req?.Channel, req?.ReturnRatePct);
        var evaluated = _calc.Evaluate(offer, options);

        var salePrice = offer.TargetSalePriceVnd > 0 ? offer.TargetSalePriceVnd : offer.MarketPriceTikTokVn;
        var (ecomChannel, platformFeePct, shipFee, adsCost) = options.Channel switch
        {
            "ads_landing" => ("Website", evaluated.PlatformFeePctApplied, 26000m, Math.Round(salePrice * 0.26m, 0, MidpointRounding.AwayFromZero)),
            "shopee_search" => ("Shopee", evaluated.PlatformFeePctApplied, 14000m + evaluated.FixedOrderFeeVnd, Math.Round(salePrice * 0.06m, 0, MidpointRounding.AwayFromZero)),
            _ => ("TikTok Shop", evaluated.PlatformFeePctApplied, 18000m + evaluated.FixedOrderFeeVnd, Math.Round(salePrice * 0.08m, 0, MidpointRounding.AwayFromZero))
        };

        try
        {
            var (isNew, product) = await DbUtil.ExecuteInTransactionAsync(_db, async token =>
            {
                var existing = await _db.EcommerceProducts.FirstOrDefaultAsync(p => p.Sku == skuKey, token);
                var createdFlag = existing == null;

                if (existing == null)
                {
                    existing = new EcommerceProduct
                    {
                        Sku = skuKey,
                        StockQty = Math.Max(0, req?.InitialStockQty ?? Math.Max(15, offer.Moq * 5)),
                        ReorderPoint = 10
                    };
                    _db.EcommerceProducts.Add(existing);
                }

                existing.Name = offer.ProductName;
                existing.Channel = ecomChannel;
                existing.Category = offer.Category;
                existing.CostPrice = evaluated.ActiveLandedCostVnd;
                existing.SalePrice = Math.Max(1m, salePrice);
                existing.PlatformFeePercent = platformFeePct;
                existing.ShippingFee = shipFee;
                existing.AdsCostPerUnit = adsCost;

                _profitCalc.ApplyProductCalculations(existing);
                await _db.SaveChangesAsync(token);
                return (createdFlag, existing);
            }, ct);

            return Ok(new
            {
                created = isNew,
                message = isNew
                    ? $"Đã tạo mới SKU '{product.Sku}' trong Danh mục TMĐT ({ecomChannel})."
                    : $"Đã đồng bộ lại giá vốn SKU '{product.Sku}' trong Danh mục TMĐT ({ecomChannel}).",
                product,
                sourceOffer = evaluated
            });
        }
        catch (DbUpdateException)
        {
            return Conflict(new { message = $"Xung đột đồng bộ SKU '{skuKey}'. Vui lòng thử lại." });
        }
    }

    private async Task<string?> ValidateOptionalHttpsUrlsAsync(string? sourceUrl, string? tiktokUrl, CancellationToken ct)
    {
        foreach (var (label, raw) in new[] { ("SourceUrl", sourceUrl), ("TikTokBenchmarkUrl", tiktokUrl) })
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;

            if (!Uri.TryCreate(raw.Trim(), UriKind.Absolute, out var parsed) ||
                !string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return $"{label} phải là liên kết HTTPS hợp lệ (bắt đầu bằng https://).";
            }

            var (isSafe, reason) = await _urlSafety.ValidatePublicHttpUrlAsync(raw, ct);
            if (!isSafe)
            {
                return $"{label} không an toàn: {reason}";
            }
        }

        return null;
    }
}
