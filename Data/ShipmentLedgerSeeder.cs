using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Data;

/// <summary>
/// Nạp dữ liệu khởi tạo 8 lô hàng xuyên biên giới &amp; chính ngạch C/O Form E (idempotent theo BatchCode).
/// </summary>
public static class ShipmentLedgerSeeder
{
    public static async Task SeedAsync(AppDbContext db, CancellationToken ct = default)
    {
        // Địa chỉ MiniStamp cũ không còn máy chủ: chỉ đổi tên máy chủ ở bản ghi còn giữ đúng địa chỉ đó.
        const string deadHost = "https://ministamp.onrender.com/", liveHost = "https://ministamp-adcz.onrender.com/";
        await db.ShipmentBatches.Where(x => x.MiniStampVerifyUrl.StartsWith(deadHost))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.MiniStampVerifyUrl, x => x.MiniStampVerifyUrl.Replace(deadHost, liveHost)), ct);

        var existingCodes = new HashSet<string>(
            await db.ShipmentBatches.AsNoTracking().Select(x => x.BatchCode).ToListAsync(ct),
            StringComparer.OrdinalIgnoreCase);

        var now = DateTime.UtcNow;

        var definitions = BuildSeedDefinitions(now);
        var batchesToAdd = definitions
            .Where(d => !existingCodes.Contains(d.Batch.BatchCode))
            .Select(d => d.Batch)
            .ToList();

        if (batchesToAdd.Count > 0)
        {
            db.ShipmentBatches.AddRange(batchesToAdd);
            await db.SaveChangesAsync(ct);
        }

        // Nạp chi phí phát sinh và nhật ký kho cho mọi lô đã tồn tại nhưng chưa có dữ liệu con (idempotent)
        var allBatches = await db.ShipmentBatches
            .AsNoTracking()
            .Where(x => definitions.Select(d => d.Batch.BatchCode).Contains(x.BatchCode))
            .ToListAsync(ct);

        var batchIds = allBatches.Select(x => x.Id).ToList();
        var batchIdsWithExpenses = (await db.ShipmentExpenseItems
                .AsNoTracking()
                .Where(x => batchIds.Contains(x.BatchId))
                .Select(x => x.BatchId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        var batchIdsWithMovements = (await db.WarehouseMovementLogs
                .AsNoTracking()
                .Where(x => batchIds.Contains(x.BatchId))
                .Select(x => x.BatchId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        var defByCode = definitions.ToDictionary(d => d.Batch.BatchCode, StringComparer.OrdinalIgnoreCase);
        var newExpenses = new List<ShipmentExpenseItem>();
        var newMovements = new List<WarehouseMovementLog>();

        foreach (var batch in allBatches)
        {
            if (!defByCode.TryGetValue(batch.BatchCode, out var def)) continue;

            if (!batchIdsWithExpenses.Contains(batch.Id))
            {
                foreach (var exp in def.Expenses)
                {
                    exp.BatchId = batch.Id;
                    newExpenses.Add(exp);
                }
            }

            if (batch.CurrentStage >= 4 && !batchIdsWithMovements.Contains(batch.Id))
            {
                foreach (var mov in def.Movements)
                {
                    mov.BatchId = batch.Id;
                    newMovements.Add(mov);
                }
            }
        }

        if (newExpenses.Count > 0)
        {
            db.ShipmentExpenseItems.AddRange(newExpenses);
        }

        if (newMovements.Count > 0)
        {
            db.WarehouseMovementLogs.AddRange(newMovements);
        }

        if (newExpenses.Count > 0 || newMovements.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    private sealed record BatchSeedDefinition(
        ShipmentBatch Batch,
        List<ShipmentExpenseItem> Expenses,
        List<WarehouseMovementLog> Movements);

    private static List<BatchSeedDefinition> BuildSeedDefinitions(DateTime now)
    {
        return new List<BatchSeedDefinition>
        {
            new(
                new ShipmentBatch
                {
                    BatchCode = "LOT-202612-001",
                    SkuCode = "OFF-LIGHTBAR-PRO",
                    ProductName = "Đèn treo màn hình cảm ứng chống chói + Remote xoay",
                    Category = "Vật dụng văn phòng",
                    SupplierName = "Shenzhen BaseLighting Tech Co., Ltd",
                    HsCode = "9405.42.90",
                    ImportMode = "Chính ngạch C/O Form E",
                    TaxEntityType = "CORP_MICRO_15",
                    HasCoFormE = true,
                    QuantityOrdered = 200,
                    QuantityReceived = 200,
                    QuantitySold = 186,
                    QuantityDamaged = 2,
                    FactoryUnitPriceCny = 31.5m,
                    CnyRate = 3550m,
                    DomesticCnFreightVnd = 820000m,
                    InternationalFreightVnd = 3650000m,
                    CustomsBrokerFeeVnd = 1500000m,
                    ImportDutyRatePct = 10m,
                    ImportVatRatePct = 8m,
                    ExpectedUnitSalePriceVnd = 449000m,
                    PlatformFeePct = 10.5m,
                    AdsBudgetVnd = 6800000m,
                    ReturnRatePct = 6m,
                    CurrentStage = 7,
                    OriginHubName = "Thâm Quyến (Quảng Đông)",
                    OriginLat = 22.5431,
                    OriginLng = 114.0579,
                    BorderGateName = "Cửa khẩu Hữu Nghị (Lạng Sơn)",
                    BorderLat = 21.9736,
                    BorderLng = 106.7126,
                    CurrentLocationName = "Kho Thủ Đức - TP.HCM",
                    CurrentLat = 10.8494,
                    CurrentLng = 106.7718,
                    DestinationWarehouse = "Kho Thủ Đức - TP.HCM",
                    DestLat = 10.8494,
                    DestLng = 106.7718,
                    CarrierName = "VietLog Chính Ngạch",
                    TrackingCode = "VL-CN-2612001",
                    CustomsDeclarationNo = "TK-106819044120",
                    MiniStampBatchCode = "MS-2026-LB01",
                    MiniStampQuantity = 200,
                    MiniStampVerifyUrl = "https://ministamp-adcz.onrender.com/Verify?batch=MS-2026-LB01",
                    InvoiceNumber = "",
                    InvoiceStatus = "Chờ phát hành hóa đơn",
                    OrderDateUtc = now.AddDays(-24),
                    CustomsDeadlineUtc = now.AddDays(-17),
                    WarehouseDeadlineUtc = now.AddDays(-14),
                    TargetSelloutDeadlineUtc = now.AddDays(12),
                    Notes = "Lô chủ lực Q4, đã hoàn tất thông quan C/O Form E 0%, dán tem MiniStamp và xuất hóa đơn QinvoiceLite.",
                    UpdatedAtUtc = now.AddHours(-3)
                },
                new List<ShipmentExpenseItem>
                {
                    new() { ExpenseType = "In tem MiniStamp & bao bì", Description = "In 200 tem QR chống giả MiniStamp + hộp phụ", AmountVnd = 950000m, HasVatInvoice = true, IncurredAtUtc = now.AddDays(-13) },
                    new() { ExpenseType = "Kiểm hóa & Hợp quy", Description = "Phí kiểm tra chuyên ngành & nâng hạ bãi cửa khẩu", AmountVnd = 1150000m, HasVatInvoice = true, IncurredAtUtc = now.AddDays(-17) },
                    new() { ExpenseType = "Phí ngân hàng TT", Description = "Phí chuyển tiền quốc tế L/C - TT qua Vietcombank", AmountVnd = 480000m, HasVatInvoice = false, IncurredAtUtc = now.AddDays(-24) },
                    new() { ExpenseType = "Chiết khấu KOC Affiliate", Description = "Thưởng booking 2 KOC review setup bàn làm việc", AmountVnd = 2200000m, HasVatInvoice = true, IncurredAtUtc = now.AddDays(-6) }
                },
                new List<WarehouseMovementLog>
                {
                    new() { MovementType = "NHẬP KHO", WarehouseName = "Kho Thủ Đức - TP.HCM", Quantity = 200, ReferenceCode = "PNK-2612-001", Note = "Nhập đủ 200 bộ sau thông quan Hữu Nghị", MovedAtUtc = now.AddDays(-14) },
                    new() { MovementType = "XUẤT BÁN", WarehouseName = "Kho Thủ Đức - TP.HCM", Quantity = 192, ReferenceCode = "PXB-2612-019", Note = "Xuất bán đơn Shopee Mall & TikTok Shop", MovedAtUtc = now.AddDays(-4) },
                    new() { MovementType = "HOÀN COD NHẬP LẠI", WarehouseName = "Kho Thủ Đức - TP.HCM", Quantity = 6, ReferenceCode = "PHT-2612-003", Note = "Hoàn COD nguyên seal nhập lại kệ A2", MovedAtUtc = now.AddDays(-2) },
                    new() { MovementType = "XUẤT HỦY / LỖI", WarehouseName = "Kho Thủ Đức - TP.HCM", Quantity = 2, ReferenceCode = "PXH-2612-001", Note = "Móp vỏ nhựa 2 bộ trong quá trình vận chuyển", MovedAtUtc = now.AddDays(-12) }
                }),

            new(
                new ShipmentBatch
                {
                    BatchCode = "LOT-202612-002",
                    SkuCode = "OFF-B2B-GIFTSET",
                    ProductName = "Set Quà Doanh Nghiệp B2B 4 món (Sổ da, Bút ký, Bình giữ nhiệt, Hộp nam châm)",
                    Category = "Quà tặng Doanh nghiệp B2B",
                    SupplierName = "Yiwu Zenith Corporate Gift Factory",
                    HsCode = "4820.10.00",
                    ImportMode = "Chính ngạch C/O Form E",
                    TaxEntityType = "CORP_MICRO_15",
                    HasCoFormE = true,
                    QuantityOrdered = 150,
                    QuantityReceived = 150,
                    QuantitySold = 120,
                    QuantityDamaged = 0,
                    FactoryUnitPriceCny = 42.0m,
                    CnyRate = 3550m,
                    DomesticCnFreightVnd = 950000m,
                    InternationalFreightVnd = 4100000m,
                    CustomsBrokerFeeVnd = 1650000m,
                    ImportDutyRatePct = 15m,
                    ImportVatRatePct = 8m,
                    ExpectedUnitSalePriceVnd = 485000m,
                    PlatformFeePct = 2.5m,
                    AdsBudgetVnd = 2800000m,
                    ReturnRatePct = 2m,
                    CurrentStage = 6,
                    OriginHubName = "Nghĩa Ô (Chiết Giang)",
                    OriginLat = 29.3069,
                    OriginLng = 120.0750,
                    BorderGateName = "Cửa khẩu Hữu Nghị (Lạng Sơn)",
                    BorderLat = 21.9736,
                    BorderLng = 106.7126,
                    CurrentLocationName = "Kho Long Biên - Hà Nội",
                    CurrentLat = 21.0454,
                    CurrentLng = 105.8926,
                    DestinationWarehouse = "Kho Long Biên - Hà Nội",
                    DestLat = 21.0454,
                    DestLng = 105.8926,
                    CarrierName = "Bắc Nam Linehaul Logistics",
                    TrackingCode = "BN-CN-2612002",
                    CustomsDeclarationNo = "TK-106820118902",
                    MiniStampBatchCode = "MS-2026-B2B2",
                    MiniStampQuantity = 150,
                    MiniStampVerifyUrl = "https://ministamp-adcz.onrender.com/Verify?batch=MS-2026-B2B2",
                    InvoiceNumber = "",
                    InvoiceStatus = "Chờ phát hành hóa đơn",
                    OrderDateUtc = now.AddDays(-20),
                    CustomsDeadlineUtc = now.AddDays(-13),
                    WarehouseDeadlineUtc = now.AddDays(-10),
                    TargetSelloutDeadlineUtc = now.AddDays(18),
                    Notes = "Đơn B2B xuất hóa đơn VAT QinvoiceLite 8% cho khách doanh nghiệp, đang chờ tất toán công nợ 30 bộ cuối.",
                    UpdatedAtUtc = now.AddHours(-5)
                },
                new List<ShipmentExpenseItem>
                {
                    new() { ExpenseType = "Đóng kiện gỗ", Description = "Đóng pallet & kiện gỗ chống ẩm tại kho Bằng Tường", AmountVnd = 1100000m, HasVatInvoice = true, IncurredAtUtc = now.AddDays(-15) },
                    new() { ExpenseType = "In tem MiniStamp & bao bì", Description = "Tem QR + khắc laser logo doanh nghiệp", AmountVnd = 1450000m, HasVatInvoice = true, IncurredAtUtc = now.AddDays(-9) },
                    new() { ExpenseType = "Lưu kho bãi", Description = "Phí lưu bãi container ghép tại Lạng Sơn 1 ngày", AmountVnd = 650000m, HasVatInvoice = true, IncurredAtUtc = now.AddDays(-13) }
                },
                new List<WarehouseMovementLog>
                {
                    new() { MovementType = "NHẬP KHO", WarehouseName = "Kho Long Biên - Hà Nội", Quantity = 150, ReferenceCode = "PNK-2612-002", Note = "Kiểm đếm đủ 150 set quà không móp méo", MovedAtUtc = now.AddDays(-10) },
                    new() { MovementType = "XUẤT BÁN", WarehouseName = "Kho Long Biên - Hà Nội", Quantity = 120, ReferenceCode = "PXB-2612-024", Note = "Giao 2 hợp đồng B2B kèm hóa đơn QinvoiceLite", MovedAtUtc = now.AddDays(-3) }
                }),

            new(
                new ShipmentBatch
                {
                    BatchCode = "LOT-202612-003",
                    SkuCode = "TECH-QI2-3IN1",
                    ProductName = "Đế sạc không dây Qi2 3-in-1 gập gọn từ tính 15W",
                    Category = "Công nghệ & Desk Setup",
                    SupplierName = "Dongguan MagPower Electronics",
                    HsCode = "8504.40.90",
                    ImportMode = "Chính ngạch C/O Form E",
                    TaxEntityType = "CORP_MICRO_15",
                    HasCoFormE = true,
                    QuantityOrdered = 300,
                    QuantityReceived = 300,
                    QuantitySold = 84,
                    QuantityDamaged = 3,
                    FactoryUnitPriceCny = 38.0m,
                    CnyRate = 3550m,
                    DomesticCnFreightVnd = 1050000m,
                    InternationalFreightVnd = 4500000m,
                    CustomsBrokerFeeVnd = 1600000m,
                    ImportDutyRatePct = 10m,
                    ImportVatRatePct = 8m,
                    ExpectedUnitSalePriceVnd = 549000m,
                    PlatformFeePct = 11m,
                    AdsBudgetVnd = 9200000m,
                    ReturnRatePct = 7m,
                    CurrentStage = 5,
                    OriginHubName = "Đông Quản (Quảng Đông)",
                    OriginLat = 23.0207,
                    OriginLng = 113.7518,
                    BorderGateName = "Cửa khẩu Móng Cái (Quảng Ninh)",
                    BorderLat = 21.5247,
                    BorderLng = 107.9662,
                    CurrentLocationName = "Kho Thủ Đức - TP.HCM",
                    CurrentLat = 10.8494,
                    CurrentLng = 106.7718,
                    DestinationWarehouse = "Kho Thủ Đức - TP.HCM",
                    DestLat = 10.8494,
                    DestLng = 106.7718,
                    CarrierName = "VietLog Chính Ngạch",
                    TrackingCode = "VL-CN-2612003",
                    CustomsDeclarationNo = "TK-106825991204",
                    MiniStampBatchCode = "MS-2026-QI03",
                    MiniStampQuantity = 297,
                    MiniStampVerifyUrl = "https://ministamp-adcz.onrender.com/Verify?batch=MS-2026-QI03",
                    InvoiceNumber = "",
                    InvoiceStatus = "Chờ xuất hóa đơn B2C",
                    OrderDateUtc = now.AddDays(-15),
                    CustomsDeadlineUtc = now.AddDays(-8),
                    WarehouseDeadlineUtc = now.AddDays(-5),
                    TargetSelloutDeadlineUtc = now.AddDays(25),
                    Notes = "Đã cấp 297 tem MiniStamp truy xuất Qi2, sẵn sàng xuất hóa đơn điện tử tổng hợp trên QinvoiceLite.",
                    UpdatedAtUtc = now.AddHours(-6)
                },
                new List<ShipmentExpenseItem>
                {
                    new() { ExpenseType = "In tem MiniStamp & bao bì", Description = "Cấp mới lô 300 tem QR MiniStamp chống giả", AmountVnd = 1120000m, HasVatInvoice = true, IncurredAtUtc = now.AddDays(-4) },
                    new() { ExpenseType = "Kiểm hóa & Hợp quy", Description = "Test mẫu sạc không dây chuẩn an toàn", AmountVnd = 1850000m, HasVatInvoice = true, IncurredAtUtc = now.AddDays(-8) },
                    new() { ExpenseType = "Chiết khấu KOC Affiliate", Description = "Phí mẫu gửi 6 creator công nghệ", AmountVnd = 1500000m, HasVatInvoice = false, IncurredAtUtc = now.AddDays(-3) }
                },
                new List<WarehouseMovementLog>
                {
                    new() { MovementType = "NHẬP KHO", WarehouseName = "Kho Thủ Đức - TP.HCM", Quantity = 300, ReferenceCode = "PNK-2612-003", Note = "Nhập kho Thủ Đức kèm C/O Form E", MovedAtUtc = now.AddDays(-5) },
                    new() { MovementType = "XUẤT BÁN", WarehouseName = "Kho Thủ Đức - TP.HCM", Quantity = 88, ReferenceCode = "PXB-2612-031", Note = "Xuất đơn TikTok Live tối thứ 7", MovedAtUtc = now.AddDays(-2) },
                    new() { MovementType = "HOÀN COD NHẬP LẠI", WarehouseName = "Kho Thủ Đức - TP.HCM", Quantity = 4, ReferenceCode = "PHT-2612-008", Note = "Khách đổi ý khi giao hàng", MovedAtUtc = now.AddDays(-1) },
                    new() { MovementType = "XUẤT HỦY / LỖI", WarehouseName = "Kho Thủ Đức - TP.HCM", Quantity = 3, ReferenceCode = "PXH-2612-002", Note = "Lỗi mạch sạc khi QC đầu vào", MovedAtUtc = now.AddDays(-4) }
                }),

            new(
                new ShipmentBatch
                {
                    BatchCode = "LOT-202612-004",
                    SkuCode = "OFF-LABEL-BT",
                    ProductName = "Máy in tem nhãn Mini Bluetooth không mực 203DPI",
                    Category = "Vật dụng văn phòng",
                    SupplierName = "Zhuhai PrintEasy Automation",
                    HsCode = "8443.32.90",
                    ImportMode = "Chính ngạch C/O Form E",
                    TaxEntityType = "HKD_1_5",
                    HasCoFormE = true,
                    QuantityOrdered = 250,
                    QuantityReceived = 250,
                    QuantitySold = 40,
                    QuantityDamaged = 1,
                    FactoryUnitPriceCny = 34.5m,
                    CnyRate = 3550m,
                    DomesticCnFreightVnd = 780000m,
                    InternationalFreightVnd = 3200000m,
                    CustomsBrokerFeeVnd = 1350000m,
                    ImportDutyRatePct = 10m,
                    ImportVatRatePct = 8m,
                    ExpectedUnitSalePriceVnd = 399000m,
                    PlatformFeePct = 9.5m,
                    AdsBudgetVnd = 4500000m,
                    ReturnRatePct = 7m,
                    CurrentStage = 4,
                    OriginHubName = "Chu Hải (Quảng Đông)",
                    OriginLat = 22.2710,
                    OriginLng = 113.5767,
                    BorderGateName = "Cửa khẩu Hữu Nghị (Lạng Sơn)",
                    BorderLat = 21.9736,
                    BorderLng = 106.7126,
                    CurrentLocationName = "Kho Long Biên - Hà Nội",
                    CurrentLat = 21.0454,
                    CurrentLng = 105.8926,
                    DestinationWarehouse = "Kho Long Biên - Hà Nội",
                    DestLat = 21.0454,
                    DestLng = 105.8926,
                    CarrierName = "Bắc Nam Linehaul Logistics",
                    TrackingCode = "BN-CN-2612004",
                    CustomsDeclarationNo = "TK-106828773415",
                    MiniStampBatchCode = "",
                    MiniStampQuantity = 0,
                    MiniStampVerifyUrl = "",
                    InvoiceNumber = "",
                    InvoiceStatus = "Chưa phát hành",
                    OrderDateUtc = now.AddDays(-12),
                    CustomsDeadlineUtc = now.AddDays(-5),
                    WarehouseDeadlineUtc = now.AddDays(-2),
                    TargetSelloutDeadlineUtc = now.AddDays(30),
                    Notes = "Đã nhập Kho Long Biên HN theo chế độ Hộ kinh doanh 1.5%, đang chờ kích hoạt cấp tem MiniStamp.",
                    UpdatedAtUtc = now.AddHours(-8)
                },
                new List<ShipmentExpenseItem>
                {
                    new() { ExpenseType = "Lưu kho bãi", Description = "Phí lưu kho tạm trung chuyển Hà Nội", AmountVnd = 620000m, HasVatInvoice = false, IncurredAtUtc = now.AddDays(-3) },
                    new() { ExpenseType = "Đóng kiện gỗ", Description = "Gia cố thùng carton chống ẩm", AmountVnd = 480000m, HasVatInvoice = false, IncurredAtUtc = now.AddDays(-8) }
                },
                new List<WarehouseMovementLog>
                {
                    new() { MovementType = "NHẬP KHO", WarehouseName = "Kho Long Biên - Hà Nội", Quantity = 250, ReferenceCode = "PNK-2612-004", Note = "Nhập đủ 250 máy in nhiệt vào kệ B1", MovedAtUtc = now.AddDays(-2) },
                    new() { MovementType = "XUẤT BÁN", WarehouseName = "Kho Long Biên - Hà Nội", Quantity = 40, ReferenceCode = "PXB-2612-041", Note = "Xuất thử nghiệm đơn Shopee Hà Nội", MovedAtUtc = now.AddDays(-1) },
                    new() { MovementType = "XUẤT HỦY / LỖI", WarehouseName = "Kho Long Biên - Hà Nội", Quantity = 1, ReferenceCode = "PXH-2612-004", Note = "Lỗi pin 1 máy khi test nguồn", MovedAtUtc = now.AddDays(-1) }
                }),

            new(
                new ShipmentBatch
                {
                    BatchCode = "LOT-202612-005",
                    SkuCode = "CARE-EMS-NECK",
                    ProductName = "Máy massage cổ vai gáy xung điện EMS sưởi ấm",
                    Category = "Chăm sóc cá nhân",
                    SupplierName = "Shenzhen CareWell Medical Devices",
                    HsCode = "9019.10.10",
                    ImportMode = "Chính ngạch C/O Form E",
                    TaxEntityType = "CORP_MICRO_15",
                    HasCoFormE = true,
                    QuantityOrdered = 180,
                    QuantityReceived = 0,
                    QuantitySold = 0,
                    QuantityDamaged = 0,
                    FactoryUnitPriceCny = 45.0m,
                    CnyRate = 3550m,
                    DomesticCnFreightVnd = 890000m,
                    InternationalFreightVnd = 3900000m,
                    CustomsBrokerFeeVnd = 1750000m,
                    ImportDutyRatePct = 10m,
                    ImportVatRatePct = 8m,
                    ExpectedUnitSalePriceVnd = 590000m,
                    PlatformFeePct = 10.5m,
                    AdsBudgetVnd = 7500000m,
                    ReturnRatePct = 9m,
                    CurrentStage = 3,
                    OriginHubName = "Thâm Quyến (Quảng Đông)",
                    OriginLat = 22.5431,
                    OriginLng = 114.0579,
                    BorderGateName = "Cửa khẩu Hữu Nghị (Lạng Sơn)",
                    BorderLat = 21.9736,
                    BorderLng = 106.7126,
                    CurrentLocationName = "Cửa khẩu Hữu Nghị - Lạng Sơn (Đang thông quan)",
                    CurrentLat = 21.9736,
                    CurrentLng = 106.7126,
                    DestinationWarehouse = "Kho Thủ Đức - TP.HCM",
                    DestLat = 10.8494,
                    DestLng = 106.7718,
                    CarrierName = "VietLog Chính Ngạch",
                    TrackingCode = "VL-CN-2612005",
                    CustomsDeclarationNo = "TK-106831092440",
                    MiniStampBatchCode = "",
                    MiniStampQuantity = 0,
                    MiniStampVerifyUrl = "",
                    InvoiceNumber = "",
                    InvoiceStatus = "Chưa phát hành",
                    OrderDateUtc = now.AddDays(-7),
                    CustomsDeadlineUtc = now.AddHours(16),
                    WarehouseDeadlineUtc = now.AddDays(3),
                    TargetSelloutDeadlineUtc = now.AddDays(35),
                    Notes = "Đang kiểm hóa luồng vàng tại Cửa khẩu Hữu Nghị Lạng Sơn (tờ khai TK-106831092440), sắp đến hạn thông quan.",
                    UpdatedAtUtc = now.AddHours(-1)
                },
                new List<ShipmentExpenseItem>
                {
                    new() { ExpenseType = "Kiểm hóa & Hợp quy", Description = "Phí soi chiếu & kiểm tra hồ sơ C/O Form E bản gốc", AmountVnd = 1350000m, HasVatInvoice = true, IncurredAtUtc = now.AddDays(-1) },
                    new() { ExpenseType = "Phí ngân hàng TT", Description = "Phí điện chuyển tiền đặt cọc 100% xưởng", AmountVnd = 450000m, HasVatInvoice = false, IncurredAtUtc = now.AddDays(-7) }
                },
                new List<WarehouseMovementLog>()),

            new(
                new ShipmentBatch
                {
                    BatchCode = "LOT-202612-006",
                    SkuCode = "HOME-VAC-MINI",
                    ProductName = "Máy hút chân không thực phẩm mini USB-C kèm 20 túi",
                    Category = "Gia dụng thông minh",
                    SupplierName = "Ningbo SmartKitchen Appliance Co.",
                    HsCode = "8422.30.00",
                    ImportMode = "Chính ngạch C/O Form E",
                    TaxEntityType = "HKD_1B_3B_PROFIT",
                    HasCoFormE = true,
                    QuantityOrdered = 400,
                    QuantityReceived = 0,
                    QuantitySold = 0,
                    QuantityDamaged = 0,
                    FactoryUnitPriceCny = 19.5m,
                    CnyRate = 3550m,
                    DomesticCnFreightVnd = 1100000m,
                    InternationalFreightVnd = 4800000m,
                    CustomsBrokerFeeVnd = 1400000m,
                    ImportDutyRatePct = 12m,
                    ImportVatRatePct = 8m,
                    ExpectedUnitSalePriceVnd = 269000m,
                    PlatformFeePct = 10m,
                    AdsBudgetVnd = 6400000m,
                    ReturnRatePct = 10m,
                    CurrentStage = 2,
                    OriginHubName = "Thâm Quyến (Quảng Đông)",
                    OriginLat = 22.5431,
                    OriginLng = 114.0579,
                    BorderGateName = "Cửa khẩu Hữu Nghị (Lạng Sơn)",
                    BorderLat = 21.9736,
                    BorderLng = 106.7126,
                    CurrentLocationName = "Bằng Tường - Quảng Tây (Đang trung chuyển tới Hữu Nghị)",
                    CurrentLat = 22.1055,
                    CurrentLng = 106.7586,
                    DestinationWarehouse = "Kho Long Biên - Hà Nội",
                    DestLat = 21.0454,
                    DestLng = 105.8926,
                    CarrierName = "Bắc Nam Linehaul Logistics",
                    TrackingCode = "BN-CN-2612006",
                    CustomsDeclarationNo = "",
                    MiniStampBatchCode = "",
                    MiniStampQuantity = 0,
                    MiniStampVerifyUrl = "",
                    InvoiceNumber = "",
                    InvoiceStatus = "Chưa phát hành",
                    OrderDateUtc = now.AddDays(-4),
                    CustomsDeadlineUtc = now.AddDays(3),
                    WarehouseDeadlineUtc = now.AddDays(6),
                    TargetSelloutDeadlineUtc = now.AddDays(40),
                    Notes = "Xe tải container đang di chuyển từ kho tập kết Bằng Tường về Cửa khẩu Hữu Nghị, tín hiệu GPS hoạt động ổn định.",
                    UpdatedAtUtc = now.AddMinutes(-30)
                },
                new List<ShipmentExpenseItem>
                {
                    new() { ExpenseType = "Đóng kiện gỗ", Description = "Đóng gói pallet 20 thùng carton chuẩn xuất khẩu", AmountVnd = 780000m, HasVatInvoice = false, IncurredAtUtc = now.AddDays(-3) },
                    new() { ExpenseType = "Phí ngân hàng TT", Description = "Phí chuyển khoản qua đối tác ủy thác", AmountVnd = 350000m, HasVatInvoice = false, IncurredAtUtc = now.AddDays(-4) }
                },
                new List<WarehouseMovementLog>()),

            new(
                new ShipmentBatch
                {
                    BatchCode = "LOT-202612-007",
                    SkuCode = "AUTO-VAC-12KPA",
                    ProductName = "Máy hút bụi ô tô không dây lực hút 12000Pa lõi lọc HEPA",
                    Category = "Phụ kiện Ô tô & Du lịch",
                    SupplierName = "Yongkang AutoCare Manufacturing",
                    HsCode = "8508.11.00",
                    ImportMode = "Chính ngạch Không C/O",
                    TaxEntityType = "CORP_VAT_CIT",
                    HasCoFormE = false,
                    QuantityOrdered = 160,
                    QuantityReceived = 160,
                    QuantitySold = 55,
                    QuantityDamaged = 2,
                    FactoryUnitPriceCny = 52.0m,
                    CnyRate = 3550m,
                    DomesticCnFreightVnd = 980000m,
                    InternationalFreightVnd = 4400000m,
                    CustomsBrokerFeeVnd = 1800000m,
                    ImportDutyRatePct = 10m,
                    ImportVatRatePct = 8m,
                    ExpectedUnitSalePriceVnd = 599000m,
                    PlatformFeePct = 10m,
                    AdsBudgetVnd = 6200000m,
                    ReturnRatePct = 9m,
                    CurrentStage = 4,
                    OriginHubName = "Ninh Ba (Chiết Giang)",
                    OriginLat = 29.8683,
                    OriginLng = 121.5440,
                    BorderGateName = "Cảng Lạch Huyện (Hải Phòng)",
                    BorderLat = 20.8122,
                    BorderLng = 106.8906,
                    CurrentLocationName = "Kho Long Biên - Hà Nội",
                    CurrentLat = 21.0454,
                    CurrentLng = 105.8926,
                    DestinationWarehouse = "Kho Long Biên - Hà Nội",
                    DestLat = 21.0454,
                    DestLng = 105.8926,
                    CarrierName = "HaiPhong Sea-Land Express",
                    TrackingCode = "HP-SEA-2612007",
                    CustomsDeclarationNo = "TK-106814550881",
                    MiniStampBatchCode = "",
                    MiniStampQuantity = 0,
                    MiniStampVerifyUrl = "",
                    InvoiceNumber = "",
                    InvoiceStatus = "Chưa phát hành",
                    OrderDateUtc = now.AddDays(-32),
                    CustomsDeadlineUtc = now.AddDays(-20),
                    WarehouseDeadlineUtc = now.AddDays(-16),
                    TargetSelloutDeadlineUtc = now.AddDays(-1),
                    Notes = "Lô đi đường biển Cảng Lạch Huyện không có C/O Form E (chịu thuế NK 10%), quá hạn mục tiêu xả hàng 1 ngày - cần đẩy Ads.",
                    UpdatedAtUtc = now.AddHours(-2)
                },
                new List<ShipmentExpenseItem>
                {
                    new() { ExpenseType = "Lưu kho bãi", Description = "Phí lưu container & nâng hạ cảng Lạch Huyện", AmountVnd = 1650000m, HasVatInvoice = true, IncurredAtUtc = now.AddDays(-18) },
                    new() { ExpenseType = "Kiểm hóa & Hợp quy", Description = "Phí kiểm tra thông số pin lithium hàng đường biển", AmountVnd = 1200000m, HasVatInvoice = true, IncurredAtUtc = now.AddDays(-19) }
                },
                new List<WarehouseMovementLog>
                {
                    new() { MovementType = "NHẬP KHO", WarehouseName = "Kho Long Biên - Hà Nội", Quantity = 160, ReferenceCode = "PNK-2612-007", Note = "Nhập kho từ cảng Lạch Huyện", MovedAtUtc = now.AddDays(-16) },
                    new() { MovementType = "XUẤT BÁN", WarehouseName = "Kho Long Biên - Hà Nội", Quantity = 55, ReferenceCode = "PXB-2612-052", Note = "Xuất bán đơn Shopee & Gara ô tô", MovedAtUtc = now.AddDays(-5) },
                    new() { MovementType = "XUẤT HỦY / LỖI", WarehouseName = "Kho Long Biên - Hà Nội", Quantity = 2, ReferenceCode = "PXH-2612-007", Note = "Vỡ đầu hút nhựa 2 bộ", MovedAtUtc = now.AddDays(-15) }
                }),

            new(
                new ShipmentBatch
                {
                    BatchCode = "LOT-202612-008",
                    SkuCode = "PET-STEAM-BRUSH",
                    ProductName = "Lược chải lông thú cưng phun sương hơi nước 3-in-1",
                    Category = "Thú cưng & Học tập",
                    SupplierName = "Jinhua PetJoy Supplies Factory",
                    HsCode = "9603.90.90",
                    ImportMode = "Chính ngạch C/O Form E",
                    TaxEntityType = "HKD_1_5",
                    HasCoFormE = true,
                    QuantityOrdered = 500,
                    QuantityReceived = 500,
                    QuantitySold = 478,
                    QuantityDamaged = 4,
                    FactoryUnitPriceCny = 11.2m,
                    CnyRate = 3550m,
                    DomesticCnFreightVnd = 920000m,
                    InternationalFreightVnd = 3600000m,
                    CustomsBrokerFeeVnd = 1300000m,
                    ImportDutyRatePct = 15m,
                    ImportVatRatePct = 8m,
                    ExpectedUnitSalePriceVnd = 169000m,
                    PlatformFeePct = 9.5m,
                    AdsBudgetVnd = 7800000m,
                    ReturnRatePct = 6m,
                    CurrentStage = 7,
                    OriginHubName = "Kim Hoa (Chiết Giang)",
                    OriginLat = 29.0792,
                    OriginLng = 119.6474,
                    BorderGateName = "Cửa khẩu Hữu Nghị (Lạng Sơn)",
                    BorderLat = 21.9736,
                    BorderLng = 106.7126,
                    CurrentLocationName = "Kho Thủ Đức - TP.HCM",
                    CurrentLat = 10.8494,
                    CurrentLng = 106.7718,
                    DestinationWarehouse = "Kho Thủ Đức - TP.HCM",
                    DestLat = 10.8494,
                    DestLng = 106.7718,
                    CarrierName = "VietLog Chính Ngạch",
                    TrackingCode = "VL-CN-2612008",
                    CustomsDeclarationNo = "TK-106811209874",
                    MiniStampBatchCode = "MS-2026-PET8",
                    MiniStampQuantity = 496,
                    MiniStampVerifyUrl = "https://ministamp-adcz.onrender.com/Verify?batch=MS-2026-PET8",
                    InvoiceNumber = "",
                    InvoiceStatus = "Chờ phát hành hóa đơn",
                    OrderDateUtc = now.AddDays(-28),
                    CustomsDeadlineUtc = now.AddDays(-21),
                    WarehouseDeadlineUtc = now.AddDays(-18),
                    TargetSelloutDeadlineUtc = now.AddDays(5),
                    Notes = "Lô winner biên lãi ròng cao theo mô hình HKD 1.5%, đã xả 96% hàng và chốt sổ P&L thành công.",
                    UpdatedAtUtc = now.AddHours(-4)
                },
                new List<ShipmentExpenseItem>
                {
                    new() { ExpenseType = "In tem MiniStamp & bao bì", Description = "500 tem phụ tiếng Việt + QR MiniStamp", AmountVnd = 850000m, HasVatInvoice = false, IncurredAtUtc = now.AddDays(-17) },
                    new() { ExpenseType = "Chiết khấu KOC Affiliate", Description = "Thưởng doanh số video viral TikTok Pet", AmountVnd = 3100000m, HasVatInvoice = false, IncurredAtUtc = now.AddDays(-9) }
                },
                new List<WarehouseMovementLog>
                {
                    new() { MovementType = "NHẬP KHO", WarehouseName = "Kho Thủ Đức - TP.HCM", Quantity = 500, ReferenceCode = "PNK-2612-008", Note = "Nhập kho đủ 500 chiếc", MovedAtUtc = now.AddDays(-18) },
                    new() { MovementType = "XUẤT BÁN", WarehouseName = "Kho Thủ Đức - TP.HCM", Quantity = 490, ReferenceCode = "PXB-2612-061", Note = "Xuất bán TikTok Shop & Shopee", MovedAtUtc = now.AddDays(-3) },
                    new() { MovementType = "HOÀN COD NHẬP LẠI", WarehouseName = "Kho Thủ Đức - TP.HCM", Quantity = 12, ReferenceCode = "PHT-2612-015", Note = "Hoàn COD nguyên hộp nhập lại kệ C1", MovedAtUtc = now.AddDays(-2) },
                    new() { MovementType = "XUẤT HỦY / LỖI", WarehouseName = "Kho Thủ Đức - TP.HCM", Quantity = 4, ReferenceCode = "PXH-2612-008", Note = "Lỗi vòi phun 4 chiếc", MovedAtUtc = now.AddDays(-14) }
                })
        };
    }
}
