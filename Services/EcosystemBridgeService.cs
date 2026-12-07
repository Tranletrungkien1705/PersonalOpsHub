using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Cầu nối Hệ sinh thái Pha 2: Kiểm tra sức khỏe và đồng bộ dữ liệu lô hàng sang 8 ứng dụng đích nằm trong danh sách cho phép (allowlist).
/// </summary>
public sealed class EcosystemBridgeService
{
    public const string ClusterA = "A: Chính ngạch & Tài chính";
    public const string ClusterB = "B: Bán hàng & Sau bán";

    private const int MaxResponseBytes = 32 * 1024;
    private const int MaxSnippetChars = 600;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false
    };

    private static readonly EcosystemSyncTargetDto[] AllowlistedTargets =
    {
        new()
        {
            TargetKey = "origin",
            TargetName = "MiniOrigin",
            Cluster = ClusterA,
            LiveUrl = "https://miniorigin-huug.onrender.com",
            SyncPath = "/api/v1/lots",
            HealthPath = "/healthz",
            Title = "Đồng bộ Lô xuất xứ & C/O Form E (KDE/CTE)",
            Description = "Đẩy thông tin lô hàng, mã HS Code, chứng từ C/O Form E, tờ khai hải quan và tuyến vận chuyển từ PersonalOpsHub sang MiniOrigin."
        },
        new()
        {
            TargetKey = "stamp",
            TargetName = "MiniStamp",
            Cluster = ClusterA,
            LiveUrl = "https://ministamp.onrender.com",
            SyncPath = "/api/v1/batches",
            HealthPath = "/healthz",
            Title = "Đồng bộ Lô Tem QR Chống giả & Bảo hành",
            Description = "Khởi tạo lô tem QR xác thực nguồn gốc và kích hoạt bảo hành điện tử theo số lượng thực nhập của lô hàng."
        },
        new()
        {
            TargetKey = "wms",
            TargetName = "MiniWMS",
            Cluster = ClusterA,
            LiveUrl = "https://miniwms.onrender.com",
            SyncPath = "/api/v1/movements",
            HealthPath = "/healthz",
            Title = "Đồng bộ Phiếu Nhập/Xuất Kho (PNK/PXK)",
            Description = "Đẩy lịch sử biến động nhập kho, xuất bán, hoàn COD nhập lại và giá vốn Landed Cost sang MiniWMS."
        },
        new()
        {
            TargetKey = "qinvoice",
            TargetName = "QinvoiceLite",
            Cluster = ClusterA,
            LiveUrl = "https://qinvoicelite.onrender.com",
            SyncPath = "/api/v1/invoices/draft",
            HealthPath = "/healthz",
            Title = "Đồng bộ Dự thảo Hóa đơn Điện tử (TT 78 / NĐ 70/2025)",
            Description = "Tạo nháp hóa đơn điện tử đầu ra theo doanh thu thuần, thuế suất GTGT và số hóa đơn của lô hàng."
        },
        new()
        {
            TargetKey = "accounting",
            TargetName = "MiniAccounting",
            Cluster = ClusterA,
            LiveUrl = "https://miniaccounting.onrender.com",
            SyncPath = "/api/v1/entries",
            HealthPath = "/healthz",
            Title = "Đồng bộ 7 Bút toán Kế toán Kép (TT 200/133)",
            Description = "Đẩy đầy đủ 7 dòng định khoản Nợ/Có cân đối (TK 156, 1331, 3333, 511, 632, 641, 8211) sang MiniAccounting."
        },
        new()
        {
            TargetKey = "contract",
            TargetName = "MiniContract",
            Cluster = ClusterA,
            LiveUrl = "https://minicontract-512u.onrender.com",
            SyncPath = "/api/v1/contracts/draft",
            HealthPath = "/healthz",
            Title = "Đồng bộ Dự thảo Hợp đồng Ngoại thương / B2B",
            Description = "Khởi tạo hợp đồng Sales Contract hoặc hợp đồng phân phối kèm điều khoản C/O Form E và giá trị quy đổi VND."
        },
        new()
        {
            TargetKey = "htc",
            TargetName = "MiniHTC",
            Cluster = ClusterB,
            LiveUrl = "https://minihtc.onrender.com",
            SyncPath = "/api/v1/orders/sync",
            HealthPath = "/healthz",
            Title = "Đồng bộ Đơn hàng Lõi & Biên lãi Bán hàng",
            Description = "Chuyển dữ liệu SKU, giá vốn Landed Cost/đơn vị, giá bán mục tiêu và lợi nhuận ròng sang hệ thống bán hàng MiniHTC."
        },
        new()
        {
            TargetKey = "service",
            TargetName = "MiniService",
            Cluster = ClusterB,
            LiveUrl = "https://miniservice-hytf.onrender.com",
            SyncPath = "/api/v1/warranty-lots",
            HealthPath = "/healthz",
            Title = "Đồng bộ Lô Bảo hành & Dịch vụ Sau bán",
            Description = "Đăng ký dải sản phẩm bảo hành điện tử, số lượng lỗi hỏng thực tế và định mức dự phòng bảo hành sang MiniService."
        }
    };

    private static readonly Dictionary<string, EcosystemSyncTargetDto> TargetByKey =
        AllowlistedTargets.ToDictionary(t => t.TargetKey, StringComparer.OrdinalIgnoreCase);

    private readonly AppDbContext _db;
    private readonly IShipmentLedgerService _ledger;
    private readonly IHttpClientFactory _httpFactory;
    private readonly ILogger<EcosystemBridgeService> _logger;

    public EcosystemBridgeService(
        AppDbContext db,
        IShipmentLedgerService ledger,
        IHttpClientFactory httpFactory,
        ILogger<EcosystemBridgeService> logger)
    {
        _db = db;
        _ledger = ledger;
        _httpFactory = httpFactory;
        _logger = logger;
    }

    public EcosystemSyncTargetsResponse GetTargets() => new()
    {
        Total = AllowlistedTargets.Length,
        Targets = AllowlistedTargets.ToList()
    };

    public async Task<(bool BatchFound, bool TargetValid, EcosystemSyncDispatchResponse? Response)> DispatchAsync(
        EcosystemSyncDispatchRequest req,
        CancellationToken ct = default)
    {
        var normalizedKey = (req.TargetKey ?? string.Empty).Trim().ToLowerInvariant();
        if (!TargetByKey.TryGetValue(normalizedKey, out var target))
        {
            return (true, false, null);
        }

        var batch = await _ledger.GetBatchByIdAsync(_db, req.BatchId, ct);
        if (batch == null)
        {
            return (false, true, null);
        }

        var endpointUrl = $"{target.LiveUrl}{target.SyncPath}";
        var note = string.IsNullOrWhiteSpace(req.Note) ? null : req.Note.Trim();
        var payload = BuildDomainPayload(target.TargetKey, batch, note);

        if (req.DryRun)
        {
            return (true, true, new EcosystemSyncDispatchResponse
            {
                BatchId = batch.Id,
                BatchCode = batch.BatchCode,
                TargetKey = target.TargetKey,
                TargetName = target.TargetName,
                Cluster = target.Cluster,
                EndpointUrl = endpointUrl,
                DryRun = true,
                Dispatched = false,
                Success = true,
                StatusCode = null,
                LatencyMs = 0,
                Summary = $"[Dry-Run] Đã dựng thành công payload chuẩn {target.TargetName} cho lô {batch.BatchCode} (chưa gửi request ra ngoài).",
                UpstreamSnippet = null,
                PayloadPreview = payload
            });
        }

        var sw = Stopwatch.StartNew();
        try
        {
            var client = _httpFactory.CreateClient("EcosystemBridge");
            using var httpReq = new HttpRequestMessage(HttpMethod.Post, endpointUrl)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json")
            };

            if (!string.IsNullOrWhiteSpace(req.BearerToken))
            {
                httpReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", req.BearerToken.Trim());
            }

            using var resp = await client.SendAsync(httpReq, HttpCompletionOption.ResponseHeadersRead, ct);
            var rawBody = await HttpReadHelper.ReadBoundedStringAsync(resp, MaxResponseBytes, ct);
            sw.Stop();

            var statusCode = (int)resp.StatusCode;
            var snippet = TruncateSnippet(rawBody);
            var ok = resp.IsSuccessStatusCode;

            var summary = ok
                ? $"Đã đồng bộ thành công lô {batch.BatchCode} tới {target.TargetName} (HTTP {statusCode}, {sw.ElapsedMilliseconds} ms)."
                : statusCode is 401 or 403
                    ? $"{target.TargetName} yêu cầu xác thực (HTTP {statusCode}). Vui lòng cung cấp Bearer Token từ MiniSSO hoặc mở trực tiếp {target.LiveUrl} để đăng nhập."
                    : statusCode is 502 or 503 or 504
                        ? $"{target.TargetName} đang khởi động lại trên Render (HTTP {statusCode}). Vui lòng đợi 15–30 giây rồi bấm gửi lại."
                        : $"{target.TargetName} trả về HTTP {statusCode} ({sw.ElapsedMilliseconds} ms). Kiểm tra chi tiết phản hồi bên dưới.";

            return (true, true, new EcosystemSyncDispatchResponse
            {
                BatchId = batch.Id,
                BatchCode = batch.BatchCode,
                TargetKey = target.TargetKey,
                TargetName = target.TargetName,
                Cluster = target.Cluster,
                EndpointUrl = endpointUrl,
                DryRun = false,
                Dispatched = true,
                Success = ok,
                StatusCode = statusCode,
                LatencyMs = sw.ElapsedMilliseconds,
                Summary = summary,
                UpstreamSnippet = snippet,
                PayloadPreview = payload
            });
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            sw.Stop();
            return (true, true, new EcosystemSyncDispatchResponse
            {
                BatchId = batch.Id,
                BatchCode = batch.BatchCode,
                TargetKey = target.TargetKey,
                TargetName = target.TargetName,
                Cluster = target.Cluster,
                EndpointUrl = endpointUrl,
                DryRun = false,
                Dispatched = true,
                Success = false,
                StatusCode = 504,
                LatencyMs = sw.ElapsedMilliseconds,
                Summary = $"Hết thời gian chờ (timeout sau {sw.ElapsedMilliseconds} ms) khi kết nối {target.TargetName}. Có thể dịch vụ Render Free đang thức dậy (cold start).",
                UpstreamSnippet = null,
                PayloadPreview = payload
            });
        }
        catch (HttpRequestException ex)
        {
            sw.Stop();
            _logger.LogWarning(ex, "Lỗi HTTP khi đẩy lô {BatchCode} tới {TargetKey}.", batch.BatchCode, target.TargetKey);
            return (true, true, new EcosystemSyncDispatchResponse
            {
                BatchId = batch.Id,
                BatchCode = batch.BatchCode,
                TargetKey = target.TargetKey,
                TargetName = target.TargetName,
                Cluster = target.Cluster,
                EndpointUrl = endpointUrl,
                DryRun = false,
                Dispatched = true,
                Success = false,
                StatusCode = null,
                LatencyMs = sw.ElapsedMilliseconds,
                Summary = $"Không thể kết nối tới {target.TargetName} ({ex.Message}). Dịch vụ đích có thể đang khởi động trên Render.",
                UpstreamSnippet = null,
                PayloadPreview = payload
            });
        }
    }

    public async Task<EcosystemProbeResponse> ProbeAllTargetsAsync(CancellationToken ct = default)
    {
        var client = _httpFactory.CreateClient("EcosystemBridge");
        var tasks = AllowlistedTargets.Select(t => ProbeSingleTargetAsync(client, t, ct));
        var results = await Task.WhenAll(tasks);

        return new EcosystemProbeResponse
        {
            ProbedAtUtc = DateTime.UtcNow,
            Results = results.ToList()
        };
    }

    private async Task<EcosystemProbeTargetResultDto> ProbeSingleTargetAsync(
        HttpClient client,
        EcosystemSyncTargetDto target,
        CancellationToken outerCt)
    {
        var healthUrl = $"{target.LiveUrl}{target.HealthPath}";
        var sw = Stopwatch.StartNew();
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(outerCt);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(8));

        try
        {
            using var resp = await client.GetAsync(healthUrl, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
            _ = await HttpReadHelper.ReadBoundedStringAsync(resp, 4096, timeoutCts.Token);
            sw.Stop();

            var code = (int)resp.StatusCode;
            var ok = code is >= 200 and < 400;
            return new EcosystemProbeTargetResultDto
            {
                TargetKey = target.TargetKey,
                TargetName = target.TargetName,
                LiveUrl = target.LiveUrl,
                HealthUrl = healthUrl,
                Ok = ok,
                StatusCode = code,
                LatencyMs = sw.ElapsedMilliseconds,
                Note = ok
                    ? $"Hoạt động bình thường (HTTP {code}, {sw.ElapsedMilliseconds} ms)"
                    : $"Phản hồi HTTP {code} ({sw.ElapsedMilliseconds} ms)"
            };
        }
        catch (OperationCanceledException) when (!outerCt.IsCancellationRequested)
        {
            sw.Stop();
            return new EcosystemProbeTargetResultDto
            {
                TargetKey = target.TargetKey,
                TargetName = target.TargetName,
                LiveUrl = target.LiveUrl,
                HealthUrl = healthUrl,
                Ok = false,
                StatusCode = null,
                LatencyMs = sw.ElapsedMilliseconds,
                Note = "Timeout > 8s (Render instance có thể đang ngủ đông / cold start)"
            };
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogDebug(ex, "Probe target {TargetKey} thất bại.", target.TargetKey);
            return new EcosystemProbeTargetResultDto
            {
                TargetKey = target.TargetKey,
                TargetName = target.TargetName,
                LiveUrl = target.LiveUrl,
                HealthUrl = healthUrl,
                Ok = false,
                StatusCode = null,
                LatencyMs = sw.ElapsedMilliseconds,
                Note = $"Lỗi kết nối: {TruncateSnippet(ex.Message)}"
            };
        }
    }

    private static object BuildDomainPayload(string targetKey, ShipmentBatchEvaluatedDto batch, string? note)
    {
        var b = batch.Breakdown;
        return targetKey switch
        {
            "accounting" => new
            {
                sourceApp = "PersonalOpsHub",
                voucherBatch = batch.BatchCode,
                skuCode = batch.SkuCode,
                productName = batch.ProductName,
                taxEntityType = batch.TaxEntityType,
                taxRegimeLabel = b.TaxRegimeLabel,
                currency = "VND",
                balanced = true,
                totalAmountVnd = batch.AccountingEntries.Sum(e => e.AmountVnd),
                lineCount = batch.AccountingEntries.Count,
                lines = batch.AccountingEntries.Select(e => new
                {
                    lineNo = e.LineNo,
                    voucherCode = e.VoucherCode,
                    stageLabel = e.StageLabel,
                    debitAccount = e.DebitAccount,
                    creditAccount = e.CreditAccount,
                    amountVnd = e.AmountVnd,
                    description = e.Description
                }).ToList(),
                note = note ?? $"Đồng bộ 7 bút toán kép lô {batch.BatchCode} ({batch.SkuCode})"
            },
            "origin" => new
            {
                sourceApp = "PersonalOpsHub",
                lotCode = batch.BatchCode,
                skuCode = batch.SkuCode,
                productName = batch.ProductName,
                supplierName = batch.SupplierName,
                hsCode = batch.HsCode,
                importMode = batch.ImportMode,
                hasCoFormE = batch.HasCoFormE,
                coFormEDutySavingsVnd = b.CoFormEDutySavingsVnd,
                customsDeclarationNo = batch.CustomsDeclarationNo,
                quantityOrdered = batch.QuantityOrdered,
                cifValueVnd = b.CifValueVnd,
                kde = new
                {
                    originCountry = "CN",
                    originHub = batch.OriginHubName,
                    borderGate = batch.BorderGateName,
                    destinationWarehouse = batch.DestinationWarehouse,
                    carrierName = batch.CarrierName,
                    trackingCode = batch.TrackingCode
                },
                cteEvents = batch.WorkflowStages.Take(4).Select(s => new
                {
                    stage = s.Stage,
                    code = s.Code,
                    title = s.Title,
                    status = s.Status,
                    referenceCode = s.PartnerReferenceCode
                }).ToList(),
                note = note ?? $"Đồng bộ hồ sơ C/O Form E & KDE/CTE lô {batch.BatchCode}"
            },
            "stamp" => new
            {
                sourceApp = "PersonalOpsHub",
                batchCode = batch.BatchCode,
                miniStampBatchCode = string.IsNullOrWhiteSpace(batch.MiniStampBatchCode)
                    ? $"MS-{DateTime.UtcNow:yyyy}-{batch.Id:D4}"
                    : batch.MiniStampBatchCode,
                skuCode = batch.SkuCode,
                productName = batch.ProductName,
                quantity = batch.MiniStampQuantity > 0
                    ? batch.MiniStampQuantity
                    : Math.Max(1, batch.QuantityOrdered - batch.QuantityDamaged),
                verifyUrl = string.IsNullOrWhiteSpace(batch.MiniStampVerifyUrl)
                    ? $"https://ministamp.onrender.com/Verify?batch=MS-{DateTime.UtcNow:yyyy}-{batch.Id:D4}"
                    : batch.MiniStampVerifyUrl,
                warrantyMonths = 12,
                originLotCode = batch.BatchCode,
                note = note ?? $"Cấp phát & đồng bộ tem QR chống giả lô {batch.BatchCode}"
            },
            "wms" => new
            {
                sourceApp = "PersonalOpsHub",
                batchCode = batch.BatchCode,
                skuCode = batch.SkuCode,
                productName = batch.ProductName,
                warehouseName = batch.DestinationWarehouse,
                quantityOrdered = batch.QuantityOrdered,
                quantityReceived = batch.QuantityReceived,
                quantitySold = batch.QuantitySold,
                quantityDamaged = batch.QuantityDamaged,
                stockAvailable = batch.StockAvailable,
                landedCostPerUnitVnd = b.LandedCostPerUnitVnd,
                movements = batch.Movements.Select(m => new
                {
                    movementType = m.MovementType,
                    warehouseName = m.WarehouseName,
                    quantity = m.Quantity,
                    referenceCode = m.ReferenceCode,
                    note = m.Note,
                    movedAtUtc = m.MovedAtUtc
                }).ToList(),
                note = note ?? $"Đồng bộ tồn kho & phiếu PNK/PXK lô {batch.BatchCode}"
            },
            "htc" => new
            {
                sourceApp = "PersonalOpsHub",
                batchCode = batch.BatchCode,
                skuCode = batch.SkuCode,
                productName = batch.ProductName,
                category = batch.Category,
                quantitySellable = b.SellableUnits,
                stockAvailable = batch.StockAvailable,
                landedCostPerUnitVnd = b.LandedCostPerUnitVnd,
                expectedUnitSalePriceVnd = batch.ExpectedUnitSalePriceVnd,
                projectedRevenueVnd = b.ProjectedRevenueVnd,
                platformFeePct = batch.PlatformFeePct,
                returnRatePct = batch.ReturnRatePct,
                netProfitAfterTaxVnd = b.NetProfitAfterTaxVnd,
                roiPct = b.RoiPct,
                note = note ?? $"Đồng bộ cấu hình bán hàng & biên lãi SKU {batch.SkuCode}"
            },
            "service" => new
            {
                sourceApp = "PersonalOpsHub",
                batchCode = batch.BatchCode,
                skuCode = batch.SkuCode,
                productName = batch.ProductName,
                miniStampBatchCode = batch.MiniStampBatchCode,
                verifyUrl = batch.MiniStampVerifyUrl,
                warrantyMonths = 12,
                coveredUnits = Math.Max(0, batch.QuantityReceived - batch.QuantityDamaged),
                damagedUnits = batch.QuantityDamaged,
                warrantyReserveRatePct = 1.5m,
                warrantyReserveVnd = Math.Round(b.ProjectedRevenueVnd * 0.015m, 0, MidpointRounding.AwayFromZero),
                note = note ?? $"Đăng ký lô bảo hành điện tử & định mức dự phòng TK 352 cho {batch.BatchCode}"
            },
            "contract" => new
            {
                sourceApp = "PersonalOpsHub",
                contractCode = $"SC-{batch.BatchCode}",
                contractType = "SalesContractImport",
                batchCode = batch.BatchCode,
                supplierName = batch.SupplierName,
                skuCode = batch.SkuCode,
                productName = batch.ProductName,
                hsCode = batch.HsCode,
                quantity = batch.QuantityOrdered,
                unitPriceCny = batch.FactoryUnitPriceCny,
                cnyRate = batch.CnyRate,
                totalContractValueVnd = b.FactoryTotalVnd,
                cifValueVnd = b.CifValueVnd,
                incoterms = "CIF",
                requiresCoFormE = batch.HasCoFormE,
                note = note ?? $"Dự thảo Sales Contract nhập khẩu lô {batch.BatchCode} từ {batch.SupplierName}"
            },
            _ => new // qinvoice
            {
                sourceApp = "PersonalOpsHub",
                standard = "TT78/2021 & ND70/2025",
                invoiceNumber = string.IsNullOrWhiteSpace(batch.InvoiceNumber)
                    ? $"1C{DateTime.UtcNow:yy}TVC-{batch.Id:D8}"
                    : batch.InvoiceNumber,
                invoiceStatus = batch.InvoiceStatus,
                batchCode = batch.BatchCode,
                skuCode = batch.SkuCode,
                productName = batch.ProductName,
                taxEntityType = batch.TaxEntityType,
                quantity = b.SellableUnits,
                netRevenueExVatVnd = b.NetRevenueExVatVnd,
                vatRatePct = batch.ImportVatRatePct,
                domesticOutputVatVnd = b.DomesticOutputVatVnd,
                totalAmountInclVatVnd = b.ProjectedRevenueVnd,
                note = note ?? $"Dự thảo HĐĐT đầu ra lô {batch.BatchCode} ({batch.SkuCode})"
            }
        };
    }

    private static string? TruncateSnippet(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var trimmed = raw.Trim();
        return trimmed.Length <= MaxSnippetChars ? trimmed : $"{trimmed[..MaxSnippetChars]}...";
    }
}
