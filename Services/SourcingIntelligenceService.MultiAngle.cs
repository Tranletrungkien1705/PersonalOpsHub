using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

public sealed partial class SourcingIntelligenceService
{
    private sealed record CategoryMultiAngleProfile(
        List<CompetitorBenchmarkDto> DefaultCompetitors,
        List<BuyerPainPointDto> PainPoints,
        ComplianceOpsDto ComplianceOps);

    private static readonly Dictionary<string, CategoryMultiAngleProfile> MultiAngleProfiles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Vật dụng văn phòng"] = new(
            new()
            {
                new() { CompetitorName = "Thiên Long Official Store", Channel = "Shopee Mall / LazMall / Tiki", PriceRangeLabel = "3.500đ–5.000đ/cây | Hộp 20 cây: 60.000đ–85.000đ", TypicalPackSize = "Hộp 20 cây / Lốc 10–20", MonthlyDemandSignal = "50.000+ hộp/tháng toàn sàn", EdgeOverUs = "Thương hiệu quốc dân, hệ thống phân phối Ba Nhất / Hồng Hà phủ 63 tỉnh", WeaknessToExploit = "Biên sỉ phân phối TL rất mỏng (3.000–3.800đ/cây), ít mẫu sáng tạo bàn làm việc tối giản" },
                new() { CompetitorName = "Deli Official Store", Channel = "Shopee Mall / TikTok Shop", PriceRangeLabel = "Bút hộp 12: 45.000đ–65.000đ | Kệ/giá đỡ: 45.000đ–350.000đ", TypicalPackSize = "Hộp 12 cây / Bộ combo VPP", MonthlyDemandSignal = "35.000+ đơn/tháng", EdgeOverUs = "Giá Flash Sale mega-day ép xuống 35.000đ–45.000đ/hộp 12", WeaknessToExploit = "Hàng tồn kho đại lý dễ tắc mực đầu ngòi hoặc thiếu gói quà/tem tiếng Việt" },
                new() { CompetitorName = "M&G Official Store", Channel = "Shopee / TikTok Shop", PriceRangeLabel = "3.000đ–15.000đ/cây | Hộp 12–20: 35.000đ–120.000đ", TypicalPackSize = "Hộp 12–20 cây + ruột thay", MonthlyDemandSignal = "20.000+ đơn/tháng", EdgeOverUs = "Đa dạng mẫu bút gel mực nhanh khô cho học sinh/văn phòng", WeaknessToExploit = "Nhiều hàng trôi nổi trộn lô cũ, thiếu combo kèm sổ tay 100–120gsm chống thấm" }
            },
            new()
            {
                new() { Complaint = "Bút tắc mực, cào giấy, đứt nét do ngòi khô hoặc lô tồn kho cũ", FrequencyLabel = "Rất phổ biến (lỗi #1 nhóm VPP)", WinningCounterMove = "Cam kết lô mới 2026 còn nguyên nút sáp bảo vệ ngòi; bán hộp 12–24 cây kèm 2–5 ruột dự phòng để kéo AOV > 79k" },
                new() { Complaint = "Giá đỡ laptop nhôm mỏng rung lắc khi gõ; kệ MDF sứt góc hoặc thiếu ốc vít", FrequencyLabel = "Cao trên hàng <120k", WinningCounterMove = "Đặt nhôm dày >= 3–4mm bản lề kép có đệm silicon toàn phần; chèn xốp góc + gói ốc dự phòng riêng cho kệ" },
                new() { Complaint = "Giấy sổ tay mỏng <70gsm bị thấm mực mặt sau, bung gáy khi mở phẳng", FrequencyLabel = "Trung bình-Cao", WinningCounterMove = "Chốt định lượng giấy 100–120gsm ivory may chỉ mở phẳng 180°, quay video test bút gel không thấm" }
            },
            new()
            {
                HsCodeHint = "9608.10 (Bút) / 4820.10 (Sổ tay) / 7616.99 (Giá đỡ nhôm)",
                ImportDutyMfnVsFormE = "MFN 10%–25% -> 0% với C/O Form E (ACFTA); VAT 8% theo NQ 204/2025 & NĐ 174/2025 đến 31/12/2026",
                SpecializedInspection = "Không kiểm tra chuyên ngành QCVN; BẮT BUỘC nhãn phụ tiếng Việt NĐ 43/2017/NĐ-CP & hóa đơn VAT đầu vào tránh quét IP hàng giả Thiên Long/Deli",
                ShopeeFee2026 = "11%–16% cố định + 6% xử lý giao dịch + 3.000đ hạ tầng + 2.000đ PiShip (~22%–24% + 5.000đ)",
                TikTokFee2026 = "12.5%–15% hoa hồng + 6% giao dịch + 3.000đ xử lý đơn (~20%–21% + 3.000đ)",
                LazadaFee2026 = "3.3%–4.4% cố định (0% 90 ngày shop mới) + ~9% thanh toán/xử lý + Freeship Max 5%–9%",
                TypicalCodReturnBand = "5%–10% (ổn định nếu đóng gói chắc chắn, tránh bán đơn <50k)",
                PackagingAndWarrantyNote = "Không bán lẻ 1 món <50k vì phí cố định 3.000đ–5.000đ ăn sạch lãi; đóng hộp carton 3 lớp + tem lô mới."
            }
        ),
        ["Công nghệ & Desk Setup"] = new(
            new()
            {
                new() { CompetitorName = "Baseus Official Store", Channel = "Shopee Mall / TikTok Mall / LazMall", PriceRangeLabel = "GaN 65W: 300.000đ–550.000đ | Cáp 100W: 60.000đ–150.000đ", TypicalPackSize = "Củ sạc lẻ hoặc kèm cáp 100W", MonthlyDemandSignal = "15.000+ đơn/tháng", EdgeOverUs = "Độ nhận diện phụ kiện 3C top đầu VN, bảo hành điện tử chính hãng 12 tháng", WeaknessToExploit = "Khách hay phàn nàn sụt công suất khi cắm nhiều cổng không giải thích rõ bảng chia Watt" },
                new() { CompetitorName = "Ugreen Official Store", Channel = "Shopee Mall / LazMall / Tiki", PriceRangeLabel = "GaN 65W: 330.000đ–610.000đ | Hub 8-in-1: 450.000đ–850.000đ", TypicalPackSize = "Đơn chiếc / Combo Hub + Cáp", MonthlyDemandSignal = "10.000+ đơn/tháng", EdgeOverUs = "Độ ổn định chip cao cho MacBook/Ultrabook, tệp dân dev/văn phòng trung thành", WeaknessToExploit = "Giá bán lẻ cao hơn hàng OEM cùng chip 35%–45%" },
                new() { CompetitorName = "Anker Official Store", Channel = "Shopee Mall / LazMall", PriceRangeLabel = "GaN 65W: 450.000đ–750.000đ | Sạc dự phòng: 550.000đ–1.500.000đ", TypicalPackSize = "Đơn chiếc cao cấp", MonthlyDemandSignal = "8.000+ đơn/tháng", EdgeOverUs = "Uy tín PowerIQ/GaNPrime cao cấp nhất phân khúc", WeaknessToExploit = "Biên đại lý mỏng, giá cao nên tệp phổ thông dễ chuyển sang OEM giá 299k–449k kèm bảo hành 1 đổi 1" },
                new() { CompetitorName = "Jisulife / Goojodoq Official", Channel = "TikTok Shop / Shopee Mall", PriceRangeLabel = "Goojodoq: 110.000đ–330.000đ | Jisulife: 350.000đ–650.000đ", TypicalPackSize = "Quạt + dây đeo + đế bàn", MonthlyDemandSignal = "30.000+ máy/tháng mùa nóng", EdgeOverUs = "Thống trị từ khóa quạt turbo LED trên TikTok Live", WeaknessToExploit = "Nhiều đánh giá tụt pin ảo 50%->0% hoặc cánh quạt cạ lồng kêu rè" }
            },
            new()
            {
                new() { Complaint = "Củ GaN / Pin dự phòng cắm nhiều cổng bị chậm, tự ngắt do quá nhiệt hoặc chân gập lỏng", FrequencyLabel = "Rất phổ biến (top phàn nàn 1-2★)", WinningCounterMove = "Đặt Sơ đồ chia công suất (1 cổng 65W; C1+C2 = 45W+20W) ngay ảnh #2; ghép combo GaN + cáp E-Marker 100W" },
                new() { Complaint = "Quạt mini / Pin sạc tụt % pin ảo, phồng pin khi sạc qua đêm, cánh cạ lồng", FrequencyLabel = "Cao trên dòng pin lithium", WinningCounterMove = "In cảnh báo chuẩn sạc <=18W lên hộp, chọn động cơ không chổi than + tặng túi nhung/đế bàn" },
                new() { Complaint = "Đèn bàn nhấp nháy tần số cao gây mỏi mắt; cáp USB-C đứt ngầm cổ cáp", FrequencyLabel = "Trung bình", WinningCounterMove = "Quay clip test slow-motion điện thoại chứng minh không nhấp nháy + CRI Ra>=90; dùng đầu bọc SR gia cường" }
            },
            new()
            {
                HsCodeHint = "8504.40 (Sạc/Adapter) / 8507.60 (Pin Lithium) / 8544.42 (Cáp)",
                ImportDutyMfnVsFormE = "MFN 0%–15% -> 0% với C/O Form E; VAT 8%–10% (kiểm tra danh mục loại trừ NQ 204/2025)",
                SpecializedInspection = "Pin Lithium & Sạc dự phòng/Quạt pin BẮT BUỘC Chứng nhận hợp quy & dấu CR theo QCVN 101:2016/BTTTT; Củ sạc AC & Đèn bàn cắm điện bắt buộc QCVN 4 & QCVN 9",
                ShopeeFee2026 = "11%–16% cố định + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip (~17%–22% + 5.000đ)",
                TikTokFee2026 = "8%–12.5% hoa hồng (rẻ hơn Shopee) + 6% giao dịch + 3.000đ xử lý đơn (~14.5%–18.5% + 3.000đ)",
                LazadaFee2026 = "3.3%–4.4% thường / 8%–12% LazMall + ~9% xử lý/thanh toán + Freeship Max",
                TypicalCodReturnBand = "8%–15% (thấp hơn nếu ghi rõ tương thích Type-C/MagSafe)",
                PackagingAndWarrantyNote = "Test QC 100% cổng sạc/chip trước khi xuất kho; dán tem QR bảo hành 1 đổi 1 30–90 ngày để khóa điểm shop >=4.8★."
            }
        ),
        ["Gia dụng thông minh"] = new(
            new()
            {
                new() { CompetitorName = "LocknLock Official Store", Channel = "Shopee Mall / LazMall / Tiki", PriceRangeLabel = "Máy xay tay: 90.000đ–130.000đ | Bình giữ nhiệt: 150.000đ–350.000đ", TypicalPackSize = "Đơn chiếc / Set 3–6 hộp", MonthlyDemandSignal = "40.000+ đơn/tháng", EdgeOverUs = "Thương hiệu gia dụng số 1 VN, flash sale ngày đôi cực mạnh", WeaknessToExploit = "Nhiều hàng nhái/trôi nổi làm khách dè chừng; giá chính hãng cao hơn OEM 2–3 lần" },
                new() { CompetitorName = "Elmich Official Store", Channel = "Shopee Mall / Lazada / Tiki", PriceRangeLabel = "Bình 304: 120.000đ–350.000đ | Máy xay/ép: 250.000đ–1.500.000đ", TypicalPackSize = "Đơn chiếc + bảo hành hãng", MonthlyDemandSignal = "15.000+ đơn/tháng", EdgeOverUs = "Chuẩn inox 304/316 Châu Âu, đại lý chiết khấu 20%–35%", WeaknessToExploit = "Ít sản phẩm tiện ích nhỏ giá 199k–349k chạy video TikTok ngẫu hứng" },
                new() { CompetitorName = "Inochi Official Store", Channel = "Shopee Mall / TikTok Shop", PriceRangeLabel = "Hộp thực phẩm: 30.000đ–150.000đ | Bình/kệ: 80.000đ–220.000đ", TypicalPackSize = "Set 3–6 hộp / Combo bếp", MonthlyDemandSignal = "25.000+ đơn/tháng", EdgeOverUs = "Nhựa nguyên sinh chuẩn Nhật sản xuất tại VN, nhẹ cước vận chuyển", WeaknessToExploit = "Thiếu các thiết bị gia dụng dùng pin/cảm biến thông minh" }
            },
            new()
            {
                new() { Complaint = "Máy xay tỏi ớt mini cháy mạch sạc, mô tơ quay nhưng trượt nhông nhựa lưỡi dao đứng im", FrequencyLabel = "Rất phổ biến (top 1 lỗi máy xay)", WinningCounterMove = "Chọn trục truyền động inox thay cho khớp nhựa mềm + kèm thẻ hướng dẫn căn khớp an toàn & đổi mới 30 ngày" },
                new() { Complaint = "Bình giữ nhiệt rỉ nước ron cao su, mất nhiệt sau 1–2h, bong sơn tĩnh điện hoặc nhựa hôi", FrequencyLabel = "Cao", WinningCounterMove = "Tặng kèm ron silicone dự phòng + cọ rửa bình + đế silicon chống móp (giá vốn <5k), quay rõ dập nổi SUS304/316" },
                new() { Complaint = "Hộp thủy tinh/nhựa vỡ góc, kệ gia vị móp méo và bị tính cước quy đổi cồng kềnh", FrequencyLabel = "Cao khi ship liên tỉnh", WinningCounterMove = "Đóng carton 5 lớp + túi khí cột góc; bán theo set 3–6 món hoặc kèm phụ kiện thay thế để nâng AOV >250k" }
            },
            new()
            {
                HsCodeHint = "3924.10 (Nhựa bếp) / 7323.93 (Inox 304) / 8509.40 (Máy xay)",
                ImportDutyMfnVsFormE = "MFN 15%–25% -> 0% với C/O Form E; VAT 8% theo NQ 204/2025",
                SpecializedInspection = "Tiếp xúc thực phẩm (bình, hộp, cối xay) BẮT BUỘC QCVN 12-1:2011/BYT (nhựa) & QCVN 12-3:2011/BYT (kim loại) + Tự công bố NĐ 15/2018; Đồ điện cắm/sạc kiểm tra QCVN 4 & QCVN 9",
                ShopeeFee2026 = "10%–10.5% (dụng cụ vệ sinh) / 13%–16% (bếp) + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip",
                TikTokFee2026 = "11%–18.1% hoa hồng + 6% giao dịch + 3.000đ xử lý đơn",
                LazadaFee2026 = "3.3%–4.4% thường / 6%–10% LazMall + ~9% thanh toán/xử lý + Freeship Max",
                TypicalCodReturnBand = "10%–18% (giảm mạnh nếu có video hướng dẫn tháo lắp trên QR hộp)",
                PackagingAndWarrantyNote = "Dán nhãn phụ NĐ 43 + hóa đơn VAT đầy đủ vì QLTT kiểm tra rất gắt nhóm gia dụng khu Kim Biên/Đồng Xuân."
            }
        ),
        ["Chăm sóc cá nhân"] = new(
            new()
            {
                new() { CompetitorName = "Halio Official (Lixibox / Hasaki)", Channel = "Shopee Mall / Hasaki / Lixibox", PriceRangeLabel = "Halio Mini/Sonic: 315.000đ–650.000đ | Halio Ion: 700.000đ–900.000đ", TypicalPackSize = "Máy + combo sữa rửa mặt/bông", MonthlyDemandSignal = "12.000+ máy/tháng", EdgeOverUs = "Độ phủ KOC làm đẹp cực dày, phân phối chuỗi Hasaki/Lixibox", WeaknessToExploit = "Lông silicone bản giá rẻ dễ bị phàn nàn rát da hoặc hỏng nút che cổng sạc" },
                new() { CompetitorName = "H2ofloss Official Store", Channel = "Shopee Mall / TikTok Shop", PriceRangeLabel = "HF-6/9P: 380.000đ–550.000đ | HF-P11 (2026): 500.000đ–650.000đ", TypicalPackSize = "Máy + 4–5 đầu tăm + túi đựng", MonthlyDemandSignal = "18.000+ máy/tháng", EdgeOverUs = "Thống trị phân khúc tăm nước 400k–600k (rẻ hơn Waterpik 1.7M–2.7M)", WeaknessToExploit = "Lỗi pin, kẹt van nước và hở nút cao su sạc gây chập IC sau 2–3 tháng" },
                new() { CompetitorName = "Koria / Havatek / Silcot", Channel = "Shopee / TikTok Shop", PriceRangeLabel = "Lược điện: 150.000đ–750.000đ | Silcot: 45.000đ–65.000đ/hộp", TypicalPackSize = "Combo 2–3 món / Set 3–4 hộp", MonthlyDemandSignal = "20.000+ đơn/tháng", EdgeOverUs = "Bông Silcot Nhật có tệp mua lại cực cao", WeaknessToExploit = "Lược điện phổ thông dễ bốc mùi khét nhựa, lỏng dây xoay 360° hoặc giao thiếu phụ kiện" }
            },
            new()
            {
                new() { Complaint = "Hở nút cao su cổng sạc khiến nước vào chập IC tăm nước / máy rửa mặt, nhanh chai pin", FrequencyLabel = "Rất phổ biến (top 1 lỗi thiết bị)", WinningCounterMove = "Tặng kèm 2 nút bịt silicon dự phòng + phiếu hướng dẫn sạc chuẩn 5V1A (cấm sạc nhanh PD) + tem QR bảo hành 1 đổi 1" },
                new() { Complaint = "Gương LED nứt vỡ mặt kính khi giao xa, liệt cảm ứng, chân đế gục", FrequencyLabel = "Cao trên dòng gương/đèn", WinningCounterMove = "Đóng khuôn xốp định hình 2 lớp + màng bọc chống trầy; test cảm ứng & bản lề trước khi xuất kho" },
                new() { Complaint = "Mùi nhựa nồng, nhiệt lược điện không đều làm xơ tóc hoặc lực rung gây rát da", FrequencyLabel = "Trung bình-Cao", WinningCounterMove = "Chọn bản phủ gốm ceramic ion âm có 3–5 nấc nhiệt rõ ràng, tặng kèm kẹp tóc + túi chống bụi" }
            },
            new()
            {
                HsCodeHint = "8509.80 (Tăm nước/Rửa mặt) / 8516.32 (Lược điện) / 7009.92 (Gương LED)",
                ImportDutyMfnVsFormE = "MFN 15%–25% -> 0% với C/O Form E; VAT 8%–10%",
                SpecializedInspection = "Nếu kèm mỹ phẩm/tinh dầu/bông tẩm dung dịch BẮT BUỘC Phiếu công bố mỹ phẩm Sở Y tế/Cục QLD & NĐ 93/2016/NĐ-CP; Thiết bị điện cắm nguồn tuân thủ QCVN 4/9 + Nhãn phụ NĐ 43",
                ShopeeFee2026 = "15.5%–17% cố định (Mall 16.5%–20.8%) + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip",
                TikTokFee2026 = "13%–16% hoa hồng + 6% giao dịch + 3.000đ xử lý đơn (+ KOC 15%–25% ngành đẹp)",
                LazadaFee2026 = "3.3%–4.4% thường / 8%–12% LazMall + ~9% xử lý/thanh toán",
                TypicalCodReturnBand = "10%–20% (khách nữ nhạy cảm bao bì móp méo hoặc mùi lạ)",
                PackagingAndWarrantyNote = "Ưu tiên dụng cụ cơ/điện nhẹ không hóa chất lỏng; kiểm chứng hộp quà chỉnh chu & tem bảo hành điện tử."
            }
        ),
        ["Phụ kiện Ô tô & Du lịch"] = new(
            new()
            {
                new() { CompetitorName = "70mai Official Store", Channel = "Shopee Mall / TikTok Mall / LazMall", PriceRangeLabel = "Bơm lốp TP03/07: 800.000đ–1.350.000đ | Cam M300/A500s: 900.000đ–3.500.000đ", TypicalPackSize = "Máy + thẻ nhớ / bộ kit dây", MonthlyDemandSignal = "10.000+ đơn/tháng", EdgeOverUs = "Hệ sinh thái Xiaomi uy tín cao nhất phân khúc bơm lốp & cam hành trình", WeaknessToExploit = "Giá từ 800k–3.5M; phân khúc bơm không dây OEM 350k–550k vẫn còn khoảng trống lớn" },
                new() { CompetitorName = "Vietmap Official Store", Channel = "Shopee Mall / Đại lý nội thất xe", PriceRangeLabel = "C61/KC01: 2.500.000đ–3.800.000đ | SpeedMap M1: 4.000.000đ–6.500.000đ", TypicalPackSize = "Cam + Vietmap Live + lắp đặt", MonthlyDemandSignal = "5.000+ đơn/tháng", EdgeOverUs = "Dữ liệu cảnh báo giao thông & tốc độ độc quyền tại Việt Nam", WeaknessToExploit = "Giá cao, không đánh vào nhóm phụ kiện tiện ích nhanh 150k–450k" },
                new() { CompetitorName = "Baseus / Areon Official", Channel = "Shopee Mall / TikTok Shop", PriceRangeLabel = "Bơm lốp: 600.000đ–950.000đ | Nước hoa/Giá đỡ: 120.000đ–500.000đ", TypicalPackSize = "Đơn chiếc / Combo nội thất xe", MonthlyDemandSignal = "15.000+ đơn/tháng", EdgeOverUs = "Thiết kế hợp kim đẹp, đồng bộ phụ kiện cabin xe", WeaknessToExploit = "Giá đỡ hút chân không / keo 3M thường dễ chảy dưới nắng mùa hè VN" }
            },
            new()
            {
                new() { Complaint = "Keo 3M / đế hút chảy dưới nắng cabin 60°C làm rơi cam & giá đỡ; pin cam phồng; tinh dầu rỉ làm chảy nhựa táp-lô", FrequencyLabel = "Rất phổ biến mùa hè", WinningCounterMove = "Dùng cam siêu tụ điện (không pin Li-ion) + phim tĩnh điện dán kính; nước hoa dạng sáp/gốm khô; giá đỡ móc kim loại khóa cửa gió" },
                new() { Complaint = "Lỗi thẻ nhớ làm cam báo lỗi/mất file; đứt cầu chì tẩu khi bơm lốp; nóng bỏng tay khi vặn van", FrequencyLabel = "Cao", WinningCounterMove = "Bắt buộc ghép Combo Cam + thẻ High-Endurance U3; bơm lốp tặng kèm cầu chì 15A dự phòng + đầu van kẹp đồng tháo nhanh" },
                new() { Complaint = "Bạt phủ xe mục lớp bạc sau 2–3 tháng, xước dăm sơn xe tối màu, đọng ẩm mốc gioăng", FrequencyLabel = "Cao trên bạt <250k", WinningCounterMove = "Dùng vải Oxford 3 lớp thoáng khí lót bông chống trầy + bảng size chuẩn từng dòng xe + dây đai chống bay" }
            },
            new()
            {
                HsCodeHint = "8525.89 (Dashcam) / 8414.80 (Bơm lốp) / 8708.99 (Phụ kiện ô tô)",
                ImportDutyMfnVsFormE = "MFN 5%–20% -> 0% với C/O Form E; VAT 8%–10%",
                SpecializedInspection = "Dashcam có Wi-Fi/BT/4G BẮT BUỘC Chứng nhận hợp quy ICT Bộ TT&TT (QCVN 54:2020/BTTTT); Bơm pin lithium tuân thủ quy định vận chuyển pin & nhãn phụ NĐ 43 (cảnh báo bề mặt nhựa cho nước hoa)",
                ShopeeFee2026 = "THẤP NHẤT SÀN: Ô tô ~3.5%, Xe máy ~1.5% + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip (~9.5%–11% tổng biến phí)",
                TikTokFee2026 = "8.5%–10% hoa hồng + 6% giao dịch + 3.000đ xử lý đơn",
                LazadaFee2026 = "3.3%–4.4% thường / 5%–8% LazMall + ~9% thanh toán/xử lý",
                TypicalCodReturnBand = "5%–10% (chủ xe ít bom hàng, dễ up-sell combo tiện ích cabin)",
                PackagingAndWarrantyNote = "Biên phí sàn Shopee thấp nhất giúp tối ưu lãi ròng; quay video test thực tế trong cabin xe nắng/tối."
            }
        ),
        ["Thú cưng & Học tập"] = new(
            new()
            {
                new() { CompetitorName = "Petkit Official Store", Channel = "Shopee Mall / petkitvietnam.com", PriceRangeLabel = "Máy ăn: 1.950.000đ–4.290.000đ | Cát 6L: 80.000đ–140.000đ/túi", TypicalPackSize = "Thùng 4 túi cát / Máy + gói hút ẩm", MonthlyDemandSignal = "12.000+ đơn/tháng", EdgeOverUs = "Hệ sinh thái Smart Petcare chuẩn App ổn định nhất thị trường", WeaknessToExploit = "Giá máy ăn 2–4.3 triệu quá cao với tệp nuôi thú cưng phổ thông cần máy OEM 490k–890k" },
                new() { CompetitorName = "Paddy Pet Shop / Helipet", Channel = "Shopee / TikTok Shop / Chuỗi Pet", PriceRangeLabel = "Lọc nước: 150.000đ–600.000đ | Lược hơi nước Petsin: 70.000đ–150.000đ", TypicalPackSize = "Máy + combo 3–6 lõi lọc thay thế", MonthlyDemandSignal = "15.000+ đơn/tháng", EdgeOverUs = "Tệp khách trung thành cao, bán chéo tốt cát/hạt/phụ kiện", WeaknessToExploit = "Cát nặng và nhà cây cồng kềnh tốn nhiều cước vận chuyển nếu không gom cont" },
                new() { CompetitorName = "Deli / Hồng Hà (Ngách Học tập)", Channel = "Shopee Mall / Nhà sách", PriceRangeLabel = "Đèn học / Hộp bút: 80.000đ–350.000đ", TypicalPackSize = "Bộ học tập 3–5 món", MonthlyDemandSignal = "25.000+ đơn/tháng mùa tựu trường", EdgeOverUs = "Thương hiệu phụ huynh tin cậy", WeaknessToExploit = "Thiếu combo bàn học công thái học & phụ kiện ánh sáng CRI cao" }
            },
            new()
            {
                new() { Complaint = "Cát đậu nành vón kém, dính đáy khay, bị ẩm mốc hoặc thiếu cân so với bao 6L", FrequencyLabel = "Rất phổ biến", WinningCounterMove = "Cam kết đủ ký, bao đổi trả nếu mất chân không/ẩm mốc; tặng xẻng xúc cát hoặc túi rác cuộn" },
                new() { Complaint = "Máy cho ăn OEM rớt Wi-Fi, kẹt hạt to/dẹt làm mèo đói; lược hơi nước rỉ bình ướt lông", FrequencyLabel = "Cao trên hàng điện tử pet", WinningCounterMove = "Ghi rõ đường kính hạt tương thích (mm) trên ảnh bìa + quay video test chống kẹt + bảo hành bo mạch 6 tháng" },
                new() { Complaint = "Nhà cây/trụ cào thực tế nhỏ lùn hơn ảnh, gỗ ép mỏng dễ lật, mùi keo nồng", FrequencyLabel = "Trung bình-Cao", WinningCounterMove = "Tặng tua-vít mini + hướng dẫn đánh số ốc tiếng Việt, chọn thảm không keo hắc & ảnh chụp thực tế cạnh mèo trưởng thành" }
            },
            new()
            {
                HsCodeHint = "8543.70 (Máy cho ăn/lọc) / 3924.90 (Phụ kiện pet) / 9405.20 (Đèn học)",
                ImportDutyMfnVsFormE = "MFN 10%–25% -> 0% với C/O Form E; VAT 8%",
                SpecializedInspection = "Thức ăn chó mèo nguồn gốc động vật BẮT BUỘC Kiểm dịch động vật Bộ NN&PTNT + Health Certificate; Máy điện tử & cát nhập khẩu bắt buộc Nhãn phụ NĐ 43 (NSX/HSD, điện áp)",
                ShopeeFee2026 = "10%–14% cố định + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip",
                TikTokFee2026 = "11%–14% hoa hồng + 6% giao dịch + 3.000đ xử lý đơn",
                LazadaFee2026 = "3.3%–4.4% thường / 7%–10% LazMall + ~9% thanh toán/xử lý",
                TypicalCodReturnBand = "8%–12% (tệp khách repeat rate >35% khi có combo lõi lọc/phụ kiện)",
                PackagingAndWarrantyNote = "Ưu tiên phụ kiện nhẹ <0.8kg & bán kèm lõi lọc thay thế định kỳ; tránh nhập lẻ cát nặng từ TQ."
            }
        ),
        ["Mẹ & Bé"] = new(
            new()
            {
                new() { CompetitorName = "Fatzbaby Official Store", Channel = "Shopee Mall / KidsPlaza / Con Cưng", PriceRangeLabel = "Đơn/đa năng: 350.000đ–600.000đ | Duo/Quick: 550.000đ–1.100.000đ", TypicalPackSize = "Máy + combo bình sữa PPSU", MonthlyDemandSignal = "25.000+ máy/tháng", EdgeOverUs = "Thị phần máy hâm/tiệt trùng số 1 hệ thống Mẹ & Bé VN", WeaknessToExploit = "Mâm nhiệt nhanh đóng cặn canxi, liệt cảm ứng nếu mẹ không biết vệ sinh định kỳ" },
                new() { CompetitorName = "Moaz BéBé Official", Channel = "Shopee Mall / Con Cưng / TikTok", PriceRangeLabel = "Siêu tốc: 460.000đ–850.000đ | Không dây/Đa năng: 930.000đ–2.500.000đ", TypicalPackSize = "Máy + bảo hành vàng 12 tháng", MonthlyDemandSignal = "12.000+ máy/tháng", EdgeOverUs = "Thiết kế hiện đại, mạnh ở phân khúc máy hâm không dây mang đi chơi", WeaknessToExploit = "Giá từ 930k–2.5 triệu cao hơn 2x so với máy hâm di động OEM Type-C 399k–499k" },
                new() { CompetitorName = "Moyuum / Hegen / Baobaohao", Channel = "Shopee Mall / KidsPlaza / Tiki Trading", PriceRangeLabel = "Moyuum: 320k–390k | Hegen: 380k–580k | Xe đẩy Baobaohao: 1.0M–2.6M", TypicalPackSize = "Set 2 bình / Combo đi sinh", MonthlyDemandSignal = "30.000+ bình/tháng", EdgeOverUs = "Nhựa PPSU chịu nhiệt cao, mẹ bỉm tin dùng tuyệt đối", WeaknessToExploit = "Hay bị bẹp núm ti do van Air-Free bít dính hoặc mẹ mua nhầm size núm gây sặc" }
            },
            new()
            {
                new() { Complaint = "Đóng cặn canxi đế nhiệt máy hâm, hỏng mạch cảm ứng; bình sữa bẹp núm van Air-Free", FrequencyLabel = "Rất phổ biến", WinningCounterMove = "Kèm tờ HDSD tiếng Việt trực quan: cách vệ sinh van chống bẹp núm, chọn size theo tháng & gói axit citric tẩy cặn (<1k)" },
                new() { Complaint = "Nỗi lo hàng giả/nhựa có mùi khét khi tiệt trùng nước sôi; balo bỉm sữa hắc mùi nilon/bung quai", FrequencyLabel = "Rất nhạy cảm với mẹ bỉm", WinningCounterMove = "Dán tem phụ NĐ 43 + tem chống giả QR cam kết chính hãng/BPA-Free; QC đường may khóa kéo 100% trước xuất kho" },
                new() { Complaint = "Xe đẩy giá rẻ kẹt khớp gấp 1 tay, bánh xoay 360° rít/rụng chốt, mái che ngắn", FrequencyLabel = "Cao ở xe đẩy <1.2M", WinningCounterMove = "Quay video test tải thực tế + gấp mở 1 tay trong 3 giây; chỉ nhập dòng khung hợp kim chịu tải chuẩn" }
            },
            new()
            {
                HsCodeHint = "3924.10 (Bình/đồ ăn dặm) / 8516.79 (Máy hâm) / 8715.00 (Xe đẩy)",
                ImportDutyMfnVsFormE = "MFN 10%–20% -> 0% với C/O Form E; VAT 8%",
                SpecializedInspection = "Đồ chơi cho trẻ <16 tuổi BẮT BUỘC Chứng nhận/Công bố hợp quy & Dấu CR theo QCVN 3:2019/BKHCN (TT 09/2019/TT-BKHCN); Tiếp xúc thực phẩm tuân thủ QCVN 12-1/12-3/BYT + Nhãn phụ NĐ 43 ghi rõ chất liệu PPSU BPA-Free",
                ShopeeFee2026 = "10%–10.5% thường (Mall 13.7%–14.7%) + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip",
                TikTokFee2026 = "11.5%–13.5% hoa hồng + 6% giao dịch + 3.000đ xử lý đơn",
                LazadaFee2026 = "3.3%–4.4% thường / 7%–10% LazMall + ~9% thanh toán/xử lý",
                TypicalCodReturnBand = "5%–10% (tỷ lệ hoàn thấp nhưng khiếu nại đánh giá 1★ rất gắt nếu có mùi nhựa)",
                PackagingAndWarrantyNote = "Đóng gói sạch sẽ, niêm phong màng co/túi zip tiệt trùng; bán combo giỏ 3–5 món sơ sinh."
            }
        ),
        ["Sức khỏe & Thể thao"] = new(
            new()
            {
                new() { CompetitorName = "Joola / Facolos / Selkirk (Pickleball)", Channel = "Shopee Mall / Pickleball VN / Đại lý", PriceRangeLabel = "OEM: 250k–450k | SLK: 1.9M–2.9M | Joola/Selkirk Pro: 1.8M–6M+", TypicalPackSize = "1 vợt hoặc Set vợt + bóng + túi", MonthlyDemandSignal = "20.000+ vợt/tháng (trend Pickleball bùng nổ)", EdgeOverUs = "Thương hiệu giải đấu chuyên nghiệp, bảo hành chính hãng", WeaknessToExploit = "Giá chính hãng quá cao cho người mới; vợt OEM 180k–350k dễ bung viền nếu không dùng bản ép nhiệt T700" },
                new() { CompetitorName = "Booster / Xiaomi Mijia (Súng Massage)", Channel = "Shopee Mall / TikTok Shop", PriceRangeLabel = "Xiaomi/Yunmai Mini: 600k–1.2M | Booster Pro 2/3: 1.4M–6.5M", TypicalPackSize = "Máy + 4–6 đầu + hộp đựng", MonthlyDemandSignal = "15.000+ máy/tháng", EdgeOverUs = "Motor lực đấm thật, pin trâu không bị đứng khi tì mạnh", WeaknessToExploit = "Phân khúc 299k–499k motor không chổi than có cảm biến lực tì vẫn bán cực chạy" },
                new() { CompetitorName = "Omron Official Store / Tanita / Aolikes", Channel = "Shopee Mall / Nhà thuốc / LazMall", PriceRangeLabel = "Omron huyết áp: 450k–2.5M | Cân Xiaomi: 250k–700k | Aolikes: 50k–120k", TypicalPackSize = "Đơn chiếc / Bộ 3–5 dây kháng lực", MonthlyDemandSignal = "35.000+ đơn/tháng", EdgeOverUs = "Omron là chuẩn y tế gia đình; Aolikes thống trị dây kháng lực & bảo hộ khớp", WeaknessToExploit = "Đồ y tế OEM trôi nổi sai số E1/E2/E3 bị đánh giá 1★ nặng nề" }
            },
            new()
            {
                new() { Complaint = "Súng massage OEM tì nhẹ đứng motor, pin tụt nhanh; cân rẻ lệch ký; máy đo huyết áp OEM sai số E1/E2/E3", FrequencyLabel = "Rất phổ biến trên hàng điện tử", WinningCounterMove = "Chỉ nhập súng motor không chổi than (brushless) bảo hành 1 đổi 1 30 ngày; với máy đo huyết áp ưu tiên phân phối hàng chính hãng có công bố TTBYT" },
                new() { Complaint = "Vợt Pickleball OEM bung viền sau 1–2 buổi, mòn mặt nhám; thảm TPE mỏng & hôi nhựa", FrequencyLabel = "Cao", WinningCounterMove = "Chọn vợt Carbon T700 ép nhiệt nguyên khối viền TPU + bán Combo Newbie (1 vợt + 3 bóng + 2 quấn cán + túi); thảm đo chuẩn mm bằng thước kẹp" },
                new() { Complaint = "Gối cao su non độn mút xốp xẹp lún; đai chống gù thô cứng hằn nách, mạch rung nhanh hỏng", FrequencyLabel = "Trung bình-Cao", WinningCounterMove = "Minh bạch tỷ trọng foam (kg/m³), vỏ Tencel tháo giặt; chọn đai vải thoáng có đệm vai rời" }
            },
            new()
            {
                HsCodeHint = "9506.91 (Thể thao) / 9018.90 (Máy đo huyết áp) / 8423.10 (Cân)",
                ImportDutyMfnVsFormE = "MFN 5%–20% -> 0% với C/O Form E; VAT 8% (5% với TTBYT đủ hồ sơ)",
                SpecializedInspection = "Máy đo huyết áp là TTBYT Loại B (NĐ 98/2021 & NĐ 07/2023, TT 05/2022/TT-BYT) BẮT BUỘC Công bố tiêu chuẩn áp dụng; Cân gia đình là hàng tiêu dùng thường; Súng massage pin lithium tuân thủ an toàn pin + Nhãn phụ NĐ 43",
                ShopeeFee2026 = "12%–15% cố định + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip",
                TikTokFee2026 = "12%–14% hoa hồng + 6% giao dịch + 3.000đ xử lý đơn",
                LazadaFee2026 = "3.3%–4.4% thường / 7%–10% LazMall + ~9% thanh toán/xử lý",
                TypicalCodReturnBand = "8%–14% (tăng nếu sản phẩm có size S/M/L không kèm bảng cân nặng)",
                PackagingAndWarrantyNote = "Ưu tiên hàng free-size dán Velcro hoặc hút chân không (gối cao su non) để giảm cước; tránh nhập nhái logo Joola/Selkirk."
            }
        ),
        ["Thời trang & Phụ kiện (Không size)"] = new(
            new()
            {
                new() { CompetitorName = "KDEAM / RockBros / Xiaomi TS", Channel = "Shopee / TikTok Shop", PriceRangeLabel = "Kính phổ thông: 35k–90k | TR90 KDEAM/RockBros: 120k–300k | Xiaomi TS: 350k–600k+", TypicalPackSize = "Kính + hộp cứng + khăn + thẻ test UV", MonthlyDemandSignal = "30.000+ kính/tháng", EdgeOverUs = "Thiết kế thể thao TR90 nhẹ, đánh đúng tệp chạy bộ/lái xe", WeaknessToExploit = "Nhiều shop giá rẻ giao kính xước tròng hoặc không qua được thẻ test phân cực Polarized" },
                new() { CompetitorName = "Coolmate / Goya / Redikick", Channel = "Shopee Mall / TikTok Shop / Website", PriceRangeLabel = "Tất/Đồ nén cơ: 70.000đ–250.000đ (Set 3–5 đôi) | Quần: 120k–450k", TypicalPackSize = "Combo 3–5 đôi tất / Set tập", MonthlyDemandSignal = "40.000+ đơn/tháng", EdgeOverUs = "Local brand uy tín, dịch vụ đổi trả 60 ngày không cần lý do", WeaknessToExploit = "Phân khúc combo tất nén cơ chuyên dụng 99k–169k vẫn còn biên tốt cho OEM dệt chuẩn lực nén" },
                new() { CompetitorName = "GenKleather / Bụi Leather / Royal / elago", Channel = "Shopee / TikTok Shop", PriceRangeLabel = "Ví da bò: 100k–300k | Dây Apple Watch: 25k–250k (elago 300k–800k) | Mũ Royal: 250k–700k", TypicalPackSize = "Ví + hộp quà khắc tên / Combo 2–3 dây", MonthlyDemandSignal = "25.000+ đơn/tháng", EdgeOverUs = "Dịch vụ cá nhân hóa khắc tên laser giữ khách & tăng giá trị quà tặng", WeaknessToExploit = "Tỷ lệ giao nhầm ngàm Apple Watch (38/40/41 vs 42/44/45/49mm) và ví da PU giả da bò gây hoàn hàng cao" }
            },
            new()
            {
                new() { Complaint = "Giao nhầm ngàm dây đồng hồ (38/40/41mm vs 42/44/45/49mm), thiếu đôi tất trong combo, form mũ chật", FrequencyLabel = "Rất phổ biến (lỗi #1 gây hoàn 15–35%)", WinningCounterMove = "Làm bảng quy đổi Series/mm cực rõ ngay ảnh chính + dán tem size bên ngoài túi zip; quay video đóng gói có mã vận đơn" },
                new() { Complaint = "Kính không phân cực như quảng cáo, tròng gợn sóng gây chóng mặt; ví PU giả da bò bốc mùi nhựa", FrequencyLabel = "Cao", WinningCounterMove = "Tặng kèm thẻ test phân cực Polarized trong mọi hộp kính; tặng miếng mẫu da cắt nhỏ để khách test cho ví da bò thật" },
                new() { Complaint = "Mũ bảo hiểm vỏ nhựa tái sinh ấn lõm, xốp mỏng không đạt chuẩn EPS, khóa bấm lỏng", FrequencyLabel = "Rủi ro an toàn & pháp lý cao", WinningCounterMove = "Chỉ bán mũ có tem hợp quy CR chụp rõ bên trong + thông số vòng đầu (cm)" }
            },
            new()
            {
                HsCodeHint = "9004.10 (Kính râm) / 4202.31 (Ví da) / 6115.95 (Tất) / 6506.10 (Mũ BH)",
                ImportDutyMfnVsFormE = "MFN 15%–25% -> 0% với C/O Form E; VAT 8%–10% (dệt may/da giày kiểm tra phụ lục)",
                SpecializedInspection = "Mũ bảo hiểm xe máy BẮT BUỘC QCVN 2:2021/BKHCN & dấu CR trước lưu thông; Các phụ kiện nhập khẩu khác tuân thủ nhãn phụ NĐ 43/2017/NĐ-CP ghi rõ thành phần chất liệu",
                ShopeeFee2026 = "12.5%–13.5% cố định (Mall 16%–19.1%) + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip (BẮT BUỘC bật PiShip)",
                TikTokFee2026 = "13.5%–15% hoa hồng + 6% giao dịch + 3.000đ xử lý đơn (Non-Mall chịu 100% ship hoàn)",
                LazadaFee2026 = "3.3%–4.4% thường / 8%–12% LazMall + ~9% thanh toán/xử lý",
                TypicalCodReturnBand = "15%–35% (cao nhất sàn, có thể chạm 40% ngày Mega Sale -> bắt buộc kiểm soát size/màu)",
                PackagingAndWarrantyNote = "Ưu tiên phụ kiện KHÔNG SIZE (kính, ví, túi, tất co giãn); quay video đóng gói chống tráo hàng hoàn."
            }
        ),
        ["Smart Home & Decor"] = new(
            new()
            {
                new() { CompetitorName = "Xiaomi Mijia / Baseus (i-Wok)", Channel = "Shopee Mall / TikTok Shop", PriceRangeLabel = "Baseus i-Wok: 350k–750k | Xiaomi Light Bar: 650k–950k", TypicalPackSize = "Đèn thanh + remote xoay 2.4GHz", MonthlyDemandSignal = "12.000+ đèn/tháng", EdgeOverUs = "CRI Ra95 và ánh sáng bất đối xứng chống chói chuẩn", WeaknessToExploit = "Đèn Xiaomi 750k–950k cao gấp đôi đèn OEM cùng thông số CRI>=90" },
                new() { CompetitorName = "Yeelight / Sidohome / Micofi", Channel = "Shopee / TikTok Shop", PriceRangeLabel = "LED RGB: 70k–200k | Ambilight đồng bộ màn hình: 250k–600k+", TypicalPackSize = "Cuộn LED + nguồn + bộ điều khiển", MonthlyDemandSignal = "20.000+ bộ/tháng", EdgeOverUs = "Video góc gaming/chill kéo view organic cực mạnh trên TikTok", WeaknessToExploit = "Nguồn adapter 220V rẻ dễ nóng/chết mắt LED hoặc lỗi kết nối App Wi-Fi" },
                new() { CompetitorName = "Sihoo / Epione / HyperWork / IKEA Skadis", Channel = "ThinkPro / CellphoneS / Shopee Mall", PriceRangeLabel = "Pegboard OEM: 80k–700k | Ghế Sihoo: 2.2M–3.3M | HyperWork: 3M–7M+", TypicalPackSize = "Pegboard + ngàm kẹp bàn + móc", MonthlyDemandSignal = "8.000+ đơn/tháng", EdgeOverUs = "Thương hiệu setup desk số 1 VN; bảo hành piston/lưới dài hạn", WeaknessToExploit = "IKEA không có đại lý chính thức tại VN; khách sợ khoan tường khi lắp pegboard" }
            },
            new()
            {
                new() { Complaint = "Đồng hồ LED mất điện là reset giờ (thiếu pin nhớ CR2032); đèn màn hình lọt sáng lóa mắt", FrequencyLabel = "Rất phổ biến", WinningCounterMove = "Tặng kèm sẵn pin CR2032 lắp sẵn + lót đệm silicon ngàm kẹp đèn + quay video test góc chiếu bất đối xứng ban đêm" },
                new() { Complaint = "Pegboard móp méo khi ship; ghế công thái học thiếu ốc vít hoặc lưới nhanh chùng", FrequencyLabel = "Cao", WinningCounterMove = "Bán Combo 'Desk Setup Không Khoan Tường' (Pegboard + ngàm kẹp bàn + móc treo) bọc xốp 4 góc; tách túi ốc dự phòng + video lắp 5 phút" },
                new() { Complaint = "LED RGB nóng adapter 220V, chết mắt LED giữa dây hoặc lỗi App", FrequencyLabel = "Trung bình-Cao", WinningCounterMove = "Ưu tiên nguồn USB 5V an toàn, test đốt sáng 48h lô mẫu trước khi gom hàng" }
            },
            new()
            {
                HsCodeHint = "9405.42 (Đèn LED) / 9401.30 (Ghế) / 7326.90 (Bảng thép Pegboard)",
                ImportDutyMfnVsFormE = "MFN 10%–25% -> 0% với C/O Form E; VAT 8% theo NQ 204/2025",
                SpecializedInspection = "Tránh dùng từ khóa thương hiệu 'IKEA Skadis' cho hàng OEM để né khóa shop; Thiết bị dùng adapter 220V cần kiểm tra an toàn điện/EMC QCVN 4 & QCVN 9 (ưu tiên nguồn USB 5V để thông quan nhanh)",
                ShopeeFee2026 = "11%–15% cố định + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip",
                TikTokFee2026 = "10.5%–14% hoa hồng + 6% giao dịch + 3.000đ xử lý đơn",
                LazadaFee2026 = "3.3%–4.4% thường / 7%–10% LazMall + ~9% thanh toán/xử lý",
                TypicalCodReturnBand = "8%–14% (tệp setup góc máy nghiên cứu kỹ trước khi đặt)",
                PackagingAndWarrantyNote = "Thủy tinh/bảng thép bắt buộc khuôn xốp 4 góc; ghi rõ dùng nguồn 5V USB hay phích cắm chuẩn VN."
            }
        ),
        ["Cắm trại & Outdoor"] = new(
            new()
            {
                new() { CompetitorName = "Naturehike Official Store", Channel = "Shopee Mall / LazMall / Cửa hàng Outdoor", PriceRangeLabel = "Lều 2–4 người: 1.100.000đ–3.500.000đ+ | Phụ kiện/Tarp: 300k–900k", TypicalPackSize = "Lều + cọc + dây chằng + túi đựng", MonthlyDemandSignal = "6.000+ đơn/tháng (tăng vọt mùa khô & lễ)", EdgeOverUs = "Chuẩn chống nước PU2000mm–3000mm+, độ tin cậy cao cho trekking/glamping", WeaknessToExploit = "Giá từ 1.1M–3.5M khó tiếp cận nhóm khách đi picnic cuối tuần cần combo 400k–800k" },
                new() { CompetitorName = "Blackdog / Camel Crown / OEM Glamping", Channel = "Shopee / TikTok Shop", PriceRangeLabel = "Ghế xếp/Bàn: 180k–650k | Đèn pin đội đầu/cắm trại: 45k–300k", TypicalPackSize = "Combo 2 ghế + bàn xếp / Đèn + dây sạc", MonthlyDemandSignal = "15.000+ đơn/tháng", EdgeOverUs = "Màu sắc đen/be glamping ăn ảnh trong video cắm trại", WeaknessToExploit = "Đèn pin OEM dễ pin ảo, lều 1 lớp thấm mưa lớn và khớp ghế nhôm rơ lỏng" }
            },
            new()
            {
                new() { Complaint = "Lều 1 lớp thấm nước khi mưa lớn, khung sợi thủy tinh dễ gãy hoặc sai kích thước thực tế", FrequencyLabel = "Rất phổ biến", WinningCounterMove = "Chỉ chọn lều phủ PU >= 2000mm kèm bạt lót/tarp, quay video xịt nước trực tiếp + ảnh đo thước thực tế" },
                new() { Complaint = "Đèn pin đội đầu / đèn bão sạc không vào, pin tụt nhanh chỉ sáng 30 phút", FrequencyLabel = "Cao", WinningCounterMove = "Chọn bản USB-C cell pin chuẩn (18650/21700), ghi rõ thời lượng sáng thực tế từng nấc & tặng dây sạc" },
                new() { Complaint = "Ghế xếp, bàn gấp nặng đội cước vận chuyển và cấn móp khớp nối", FrequencyLabel = "Cao ở nhóm cồng kềnh", WinningCounterMove = "Gom lô đường bộ/cont tính cước khối m³ (2.7M–3.7Mđ/m³), bọc chống sốc khớp nối hợp kim" }
            },
            new()
            {
                HsCodeHint = "6306.22 (Lều vải tổng hợp) / 8513.10 (Đèn pin) / 9401.79 (Ghế khung kim loại)",
                ImportDutyMfnVsFormE = "MFN 10%–20% -> 0% với C/O Form E; VAT 8% theo NQ 204/2025",
                SpecializedInspection = "Hàng cồng kềnh tính cước theo khối (2.7M–3.7Mđ/m³ tiểu ngạch hoặc 2.5M–3.5Mđ/m³ ghép cont LCL); Đèn pin có cell lithium tuân thủ an toàn pin & Nhãn phụ NĐ 43",
                ShopeeFee2026 = "12%–14% cố định + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip",
                TikTokFee2026 = "12%–14% hoa hồng + 6% giao dịch + 3.000đ xử lý đơn",
                LazadaFee2026 = "3.3%–4.4% thường / 7%–10% LazMall + ~9% thanh toán/xử lý",
                TypicalCodReturnBand = "8%–12% (nên bán theo Combo Đi Phượt Cuối Tuần để tối ưu cước)",
                PackagingAndWarrantyNote = "Quản lý tồn kho theo mùa khô/lễ 30/4–2/9; bắt đầu từ phụ kiện gọn nhẹ <0.8kg trước khi đánh lều lớn."
            }
        ),
        ["Dụng cụ DIY & Sửa chữa"] = new(
            new()
            {
                new() { CompetitorName = "Dekton Chính Hãng (Hệ sinh thái M21)", Channel = "Shopee Mall / TikTok Shop / Đại lý", PriceRangeLabel = "Thân máy: 900.000đ–1.300.000đ | Full kit Gen 3/4: 1.400.000đ–1.900.000đ", TypicalPackSize = "Thân máy hoặc Kit 2 pin + sạc", MonthlyDemandSignal = "12.000+ đơn/tháng", EdgeOverUs = "Chân pin phổ thông M21, động cơ không chổi than rất được thợ VN chuộng", WeaknessToExploit = "Chiến tranh giá sát sàn giữa các đại lý (lãi ròng chỉ 5%–12%), phải ăn lãi từ bán kèm phụ kiện" },
                new() { CompetitorName = "Hukan Official Store", Channel = "Shopee Mall / TikTok Shop", PriceRangeLabel = "Thân/cơ bản: 380.000đ–750.000đ | Full kit: 750.000đ–1.400.000đ", TypicalPackSize = "Máy + hộp nhựa + mũi khoan", MonthlyDemandSignal = "18.000+ đơn/tháng", EdgeOverUs = "Giá tiếp cận dễ cho DIY gia đình, phủ livestream thợ test máy dày đặc", WeaknessToExploit = "Tỷ lệ bảo hành vặt pin/cò bóp nếu chạy dòng phổ thông giá quá rẻ" },
                new() { CompetitorName = "Total / Ingco / OEM Bộ tua vít", Channel = "Shopee / TikTok Shop", PriceRangeLabel = "Khoan Total: 500k–1.2M | Tua vít đa năng: 80k–250k (điện 3.7V: 200k–600k)", TypicalPackSize = "Bộ 24–115 chi tiết", MonthlyDemandSignal = "25.000+ bộ/tháng", EdgeOverUs = "Tiêu hao phụ kiện (mũi vít, lưỡi cắt, đầu chuyển) cho biên gộp 40%–60%", WeaknessToExploit = "Mũi vít OEM thép mềm dễ toét đầu khi gặp ốc cứng" }
            },
            new()
            {
                new() { Complaint = "Mũi vít thép mềm nhanh toét đầu, cờ lê trượt ngàm hoặc sai lực siết quảng cáo", FrequencyLabel = "Rất phổ biến", WinningCounterMove = "Dùng thép S2 / Cr-V tôi cứng chuẩn HRC, quay clip test siết ốc/cắt sắt 100% không cắt ghép" },
                new() { Complaint = "Pin máy khoan/mỏ hàn dung lượng ảo, hết nhanh hoặc đầu hàn Type-C không đủ nhiệt nếu thiếu củ PD 65W", FrequencyLabel = "Cao trên đồ điện DIY", WinningCounterMove = "Ghi rõ yêu cầu nguồn PD 65W cho mỏ hàn USB-C hoặc bán kèm combo củ cáp/pin dự phòng + mũi vít tiêu hao (biên 40%–60%)" },
                new() { Complaint = "Vỏ hộp nhựa đựng dụng cụ nứt vỡ chốt khóa khi ship hàng kim loại nặng", FrequencyLabel = "Trung bình", WinningCounterMove = "Chèn xốp lót trong hộp dụng cụ + quấn 3 lớp xốp nổ ngoài tránh chốt nhựa bung khi rơi" }
            },
            new()
            {
                HsCodeHint = "8205.40 (Tua vít/Cờ lê) / 8467.21 (Khoan pin) / 9030.33 (Đồng hồ đo)",
                ImportDutyMfnVsFormE = "MFN 5%–20% -> 0% với C/O Form E; VAT 8% theo NQ 204/2025",
                SpecializedInspection = "Dụng cụ cầm tay cơ học thông quan thuận lợi; Máy điện cắm nguồn 220V kiểm tra QCVN 4 & QCVN 9; Máy móc đã qua sử dụng bị cấm hoặc phải <10 năm theo QĐ 18/2019/QĐ-TTg",
                ShopeeFee2026 = "10%–13% cố định + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip",
                TikTokFee2026 = "11%–13% hoa hồng + 6% giao dịch + 3.000đ xử lý đơn",
                LazadaFee2026 = "3.3%–4.4% thường / 6%–9% LazMall + ~9% thanh toán/xử lý",
                TypicalCodReturnBand = "<8% (NHÓM HOÀN THẤP NHẤT SÀN — khách nam mua dứt khoát theo công năng)",
                PackagingAndWarrantyNote = "Biên lợi nhuận thực sự nằm ở bán chéo vật tư tiêu hao (mũi khoan, đầu vít S2, túi đồ nghề) với biên 40%–60%."
            }
        ),
        ["Thiết bị Livestream & Creator"] = new(
            new()
            {
                new() { CompetitorName = "GoChek Official Store", Channel = "Shopee Mall / TikTok Mall", PriceRangeLabel = "Mic không dây A/C/Ultra: 450.000đ–1.100.000đ", TypicalPackSize = "2 TX + 1 RX + hộp sạc", MonthlyDemandSignal = "15.000+ bộ/tháng", EdgeOverUs = "Thương hiệu creator VN nổi bật, hậu mãi đổi mới dễ dàng", WeaknessToExploit = "Giá từ 600k–1.1M cao hơn gần gấp đôi mic OEM lọc ồn AI 299k–449k" },
                new() { CompetitorName = "Ulanzi / Boya / DJI Official", Channel = "Shopee Mall / TikTok Shop", PriceRangeLabel = "Đèn RGB Ulanzi: 220k–550k | Tripod 1.8m: 180k–420k | DJI Gimbal: 2.5M–4M", TypicalPackSize = "Đèn + ngàm cold-shoe / Combo quay", MonthlyDemandSignal = "12.000+ đơn/tháng", EdgeOverUs = "Độ chuẩn màu CRI95+ và hệ ngàm chuẩn 1/4 inch đồng bộ", WeaknessToExploit = "Khách mới làm KOC thường chọn combo mic + đèn + tripod dưới 700k thay vì mua lẻ DJI 3M" },
                new() { CompetitorName = "Xprinter / HPRT (Thiết bị in đơn Creator/Shop)", Channel = "Shopee / Tổng kho VN", PriceRangeLabel = "XP-420B: 1.45M–1.65M (Sỉ 1.15M–1.3M) | HPRT N41: 1.35M–1.55M", TypicalPackSize = "Máy in A6 + 1 cuộn giấy 500 tem", MonthlyDemandSignal = "8.000+ máy/tháng", EdgeOverUs = "Chuẩn in đơn TMĐT A6 kết nối USB/Bluetooth ổn định", WeaknessToExploit = "Seller mới cần hướng dẫn cài driver Mac/Windows và cuộn tem nhiệt chất lượng không mờ mực" }
            },
            new()
            {
                new() { Complaint = "Giao nhầm chân cắm Lightning (iPhone <=14) vs Type-C (iPhone 15/16 & Android), micro bị rè ngoài trời", FrequencyLabel = "Rất phổ biến", WinningCounterMove = "Làm ảnh phân loại chân cắm cực to trên ảnh #1 + tặng kèm bông lọc gió lông xù + đầu chuyển OTG" },
                new() { Complaint = "Gimbal yếu không cân nổi điện thoại Pro Max >230g kèm ốp; chân tripod nhẹ đổ ngã khi gắn đèn", FrequencyLabel = "Cao", WinningCounterMove = "Ghi rõ tải trọng tối đa (g) và test trực tiếp với iPhone Pro Max trong clip; dùng chân tripod ống hợp kim dày" },
                new() { Complaint = "Đèn LED CRI thấp làm sai màu sản phẩm khi livestream bán quần áo/mỹ phẩm", FrequencyLabel = "Trung bình", WinningCounterMove = "Test ánh sáng thực tế trên da/vải với CRI >= 95 và dải 2500K–9000K" }
            },
            new()
            {
                HsCodeHint = "8518.10 (Micro) / 8525.89 (Gimbal/Camera) / 9405.42 (Đèn RGB) / 8443.32 (Máy in nhiệt)",
                ImportDutyMfnVsFormE = "MFN 0%–15% -> 0% với C/O Form E (máy in nhiệt 0% NK + 10% VAT); VAT 8% cho đa số phụ kiện",
                SpecializedInspection = "Micro không dây RF 2.4GHz nhập chính ngạch lưu ý quy chuẩn vô tuyến QCVN 54/BTTTT; Thiết bị có pin lithium tuân thủ an toàn pin & Nhãn phụ NĐ 43",
                ShopeeFee2026 = "10%–13% cố định + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip",
                TikTokFee2026 = "8.5%–12.5% hoa hồng (lợi thế lớn cho đồ điện tử/creator) + 6% giao dịch + 3.000đ xử lý",
                LazadaFee2026 = "3.3%–4.4% thường / 7%–10% LazMall + ~9% thanh toán/xử lý",
                TypicalCodReturnBand = "8%–12% (giảm dưới 6% nếu có bảng tương thích iPhone/Android rõ ràng)",
                PackagingAndWarrantyNote = "Chính các seller/KOC là người mua — bán kèm video hướng dẫn quay 9:16 hoặc cuộn tem nhiệt để tăng giữ đơn."
            }
        ),
        ["Quà tặng Doanh nghiệp B2B"] = new(
            new()
            {
                new() { CompetitorName = "Quà Tặng 3A / Quà Tặng Cao Minh", Channel = "B2B Website / Zalo / Hợp đồng DN", PriceRangeLabel = "Bình khắc laser: 220k–450k | Set Sổ+Bút: 100k–250k | Giftset 3–4 món: 250k–700k+", TypicalPackSize = "MOQ 30–100+ set/hợp đồng", MonthlyDemandSignal = "Đơn hàng B2B 15–150 triệu/hợp đồng", EdgeOverUs = "Thâm niên làm hàng cho ngân hàng/tập đoàn, phân phối Lock&Lock chính hãng", WeaknessToExploit = "Leadtime duyệt mẫu và gia công chậm (10–21 ngày); đơn nhỏ 20–50 bộ thường bị báo giá cao hoặc từ chối" },
                new()
                { CompetitorName = "Hưng Việt Mỹ / iGift / SaigonGift", Channel = "B2B Direct / Google Ads", PriceRangeLabel = "Dù gấp ngược in logo: 80k–180k | Sạc dự phòng in UV: 120k–300k", TypicalPackSize = "MOQ 50–200 chiếc + hộp âm dương", MonthlyDemandSignal = "Cao điểm Q1 khai xuân, Q3–Q4 hội nghị/Tết", EdgeOverUs = "Xưởng in UV/ép nhũ trực tiếp tại TP.HCM & Hà Nội", WeaknessToExploit = "Ít chủ động gói mẫu Onboarding nhân viên mới 5 món sẵn kho giao gấp 3–5 ngày" }
            },
            new()
            {
                new() { Complaint = "Bình giữ nhiệt 'đổ mồ hôi' ngoài vỏ, rỉ nước ron nắp và bong sơn tróc chữ in lụa", FrequencyLabel = "Rất phổ biến (mất uy tín thương hiệu DN)", WinningCounterMove = "Dùng ruột Inox 304/316 + KHẮC LASER vĩnh cửu thay in lụa rẻ tiền; test giữ nhiệt mẫu trước khi giao lô" },
                new() { Complaint = "Sai mã màu Pantone logo, lệch vị trí ép nhũ và giao trễ deadline ngày khai mạc sự kiện", FrequencyLabel = "Chí mạng trong B2B", WinningCounterMove = "Quy trình Mockup 2D + Làm mẫu thật (Sample) ký duyệt; trữ sẵn phôi trơn tại kho HN/HCM rút ngắn giao gấp 3–5 ngày" },
                new() { Complaint = "Hộp quà âm dương móp góc khi ship tỉnh; pin dự phòng in logo bị phồng/dung lượng ảo", FrequencyLabel = "Cao", WinningCounterMove = "Lót khuôn mút EVA dày + màng co từng hộp; dùng phôi sạc dự phòng có chứng nhận hợp quy CR & bảo hành 12 tháng" }
            },
            new()
            {
                HsCodeHint = "9617.00 (Bình giữ nhiệt) / 4820.10 (Sổ da) / 6601.99 (Ô dù) / 8507.60 (Sạc DP)",
                ImportDutyMfnVsFormE = "MFN 10%–25% -> 0% với C/O Form E (BẮT BUỘC tick ô số 13 Third-Party Invoicing nếu qua công ty thương mại TQ); VAT 8% theo NQ 204/2025 – NĐ 174/2025",
                SpecializedInspection = "BẮT BUỘC nhập chính ngạch có Tờ khai hải quan để xuất Hóa đơn điện tử GTGT (HĐĐT) cho doanh nghiệp hạch toán; Sạc dự phòng bắt buộc CR QCVN 101:2020/BTTTT & Chỉ thị 3557/CT-CHK hàng không",
                ShopeeFee2026 = "Không nên bán B2B qua sàn lẻ; nếu bán mẫu lẻ trên Shopee: 11%–16% + 6% + 3.000đ",
                TikTokFee2026 = "Dùng TikTok/LinkedIn làm kênh phễu kéo lead về Zalo B2B (tránh mất 20% phí sàn trên đơn lớn)",
                LazadaFee2026 = "Tương tự Shopee — ưu tiên giao dịch B2B trực tiếp có hợp đồng & HĐĐT",
                TypicalCodReturnBand = "0%–2% (thu cọc 50% trước khi in/khắc logo nên gần như bằng 0 rủi ro bom hàng)",
                PackagingAndWarrantyNote = "Nếu in logo thương hiệu lớn phải có văn bản ủy quyền SHTT; giữ sẵn 5–10 bộ mẫu không logo tại kho VN."
            }
        ),
        ["Đồ chơi Giáo dục & STEM"] = new(
            new()
            {
                new() { CompetitorName = "KidsPlaza / Con Cưng / MyKingdom", Channel = "Shopee Mall / Chuỗi Mẹ & Bé", PriceRangeLabel = "Montessori gỗ: 50k–600k | STEM Robot/Kính hiển vi: 180k–550k", TypicalPackSize = "Bộ hộp giấy + sách hướng dẫn", MonthlyDemandSignal = "20.000+ bộ/tháng", EdgeOverUs = "Có sẵn tem hợp quy CR chuẩn QCVN 3:2019, phụ huynh tin tưởng tuyệt đối", WeaknessToExploit = "Giá tại chuỗi cao hơn 30%–60% so với bán D2C combo trên TikTok/Facebook" },
                new() { CompetitorName = "Mideer / Xiaomi Writing Tablet / OEM STEM", Channel = "Shopee Mall / TikTok Shop", PriceRangeLabel = "Bảng vẽ LCD 12\": 85k–180k | Khối nam châm 64ct: 220k–450k", TypicalPackSize = "Hộp màu + phụ kiện/pin dự phòng", MonthlyDemandSignal = "25.000+ bộ/tháng", EdgeOverUs = "Video cha mẹ chơi cùng con tránh màn hình điện thoại đạt CTR rất cao", WeaknessToExploit = "Hàng OEM hay thiếu mảnh ghép hoặc sách hướng dẫn toàn tiếng Trung khiến phụ huynh bực bội" }
            },
            new()
            {
                new() { Complaint = "Thiếu 1 mảnh ghép hoặc hướng dẫn lắp ráp toàn tiếng Trung không có bản tiếng Việt", FrequencyLabel = "Rất phổ biến (top 1 đánh giá 1★)", WinningCounterMove = "Kẹp tờ hướng dẫn tiếng Việt A5 + mã QR video lắp ráp từng bước; cân kiểm tra trọng lượng từng hộp trước khi đóng gói" },
                new() { Complaint = "Chi tiết nhựa sắc cạnh, khối nam châm bung vỏ gây nguy hiểm nuốt phải; mùi sơn gỗ nồng", FrequencyLabel = "Rất nhạy cảm (an toàn trẻ em)", WinningCounterMove = "Chỉ chọn nhựa ABS nguyên sinh bo tròn góc / nam châm hàn siêu âm kín + kiểm định không Phthalate/Formaldehyde" },
                new() { Complaint = "Bảng vẽ LCD mờ nét, không khóa được nút xóa hoặc bút gãy ngòi", FrequencyLabel = "Trung bình", WinningCounterMove = "Tặng kèm 1 pin CR2025 + 1 bút vẽ dự phòng + móc dây buộc bút chống thất lạc" }
            },
            new()
            {
                HsCodeHint = "9503.00 (Đồ chơi giáo dục, lắp ráp, mô hình, bảng vẽ trẻ em)",
                ImportDutyMfnVsFormE = "MFN 10%–20% -> 0% với C/O Form E; VAT 8% theo NQ 204/2025",
                SpecializedInspection = "BẮT BUỘC Chứng nhận hợp quy, Công bố hợp quy & Gắn dấu CR theo QCVN 3:2019/BKHCN (TT 09/2019/TT-BKHCN) cho đồ chơi trẻ <16 tuổi (kiểm cơ lý, tính cháy, kim loại nặng, Phthalate) + Nhãn phụ NĐ 43 cảnh báo độ tuổi (>=3+ / >=6+)",
                ShopeeFee2026 = "10.5%–13.5% cố định + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip",
                TikTokFee2026 = "11.5%–13.5% hoa hồng + 6% giao dịch + 3.000đ xử lý đơn",
                LazadaFee2026 = "3.3%–4.4% thường / 7%–10% LazMall + ~9% thanh toán/xử lý",
                TypicalCodReturnBand = "5%–10% (phụ huynh mua có chủ đích, rất ít hoàn nếu đủ chi tiết)",
                PackagingAndWarrantyNote = "Không ghi sai độ tuổi khuyến cáo; đóng gói chống bẹp hộp màu để giữ giá trị làm quà tặng cho bé."
            }
        )
    };

    private MultiAngleAnalysisDto BuildMultiAngleAnalysis(
        SupplierOffer offer,
        SupplierOfferEvaluatedDto dto,
        SourcingEvalOptions opt)
    {
        var profile = ResolveCategoryProfile(offer.Category);
        var competitors = GetCompetitorsForQuery($"{offer.ProductName} {offer.SubNiche} {offer.SkuCode}", offer.Category);
        var scenarios = BuildDynamicScenarios(offer, dto, opt);

        var salePrice = offer.TargetSalePriceVnd > 0
            ? offer.TargetSalePriceVnd
            : (offer.MarketPriceTikTokVn > 0 ? offer.MarketPriceTikTokVn : 1m);

        var bullCase = BuildBullCase(offer, dto, scenarios);
        var bearCase = BuildBearCase(offer, dto, opt, profile.ComplianceOps);

        var packSizeWarning = string.Empty;
        if (salePrice < 60000m || offer.IsRedOceanTrap)
        {
            packSizeWarning = $"Cảnh báo Pack-Size 2026: Đơn giá {salePrice:N0}đ quá thấp để bán lẻ 1 món vì phí cố định sàn {dto.FixedOrderFeeVnd:N0}đ/đơn + {dto.PlatformFeePctApplied:0.#}% hoa hồng & giao dịch chiếm >{(dto.FixedOrderFeeVnd / Math.Max(1m, salePrice) * 100m + dto.PlatformFeePctApplied):0.#}% doanh thu. Bắt buộc đóng Combo/Hộp 12–24 món để nâng AOV >= 99.000đ–149.000đ.";
        }
        else if (offer.WeightKg >= 0.85m && string.Equals(offer.SourcePlatform, "1688", StringComparison.OrdinalIgnoreCase))
        {
            packSizeWarning = $"Cảnh báo Cước nặng ({offer.WeightKg:0.##}kg): Nhập lẻ line nhanh 30k/kg làm đội {(offer.WeightKg * 30000m):N0}đ/đơn. Nên chuyển lô >200 món đi ghép cont (16–18k/kg) hoặc lấy đệm từ Tổng kho VN.";
        }

        var goCriteria = offer.IsRedOceanTrap
            ? $"KHÔNG chạy đơn lẻ mã {offer.SkuCode}. Chỉ mở bán khi đóng thành Combo AOV >= 149.000đ (lãi ròng >= 15%, hệ số giá >= 2.0x) hoặc chào hợp đồng B2B >= {Math.Max(50, offer.Moq)} bộ."
            : $"GO khi test 10–20 mẫu đạt CVR >= 2.2%, tỷ lệ hoàn thực tế <= {Math.Min(15m, opt.ReturnRatePct):0}%, biên ròng >= 15% ({dto.NetMarginPct:0.0}% hiện tại) và đánh giá sản phẩm >= 4.7★.";

        var stopLossCriteria = $"CẮT LỖ NGAY nếu sau 50–100 đơn test: tỷ lệ hoàn COD vượt {(opt.ReturnRatePct + 5m):0}%, CPA/Ads thực tế vượt {(salePrice * 0.25m):N0}đ/đơn, hoặc phát sinh >2 đánh giá 1–2★ về cùng 1 lỗi kỹ thuật.";

        var viKeyword = !string.IsNullOrWhiteSpace(offer.ProductName)
            ? offer.ProductName.Split('(')[0].Trim()
            : offer.Category;
        var cnKeyword = !string.IsNullOrWhiteSpace(offer.SearchKeywordCn)
            ? offer.SearchKeywordCn
            : viKeyword;

        return new MultiAngleAnalysisDto
        {
            Competitors = competitors,
            Scenarios = scenarios,
            BuyerPainPoints = profile.PainPoints.ToList(),
            BullCase = bullCase,
            BearCase = bearCase,
            GoCriteria = goCriteria,
            StopLossCriteria = stopLossCriteria,
            PackSizeWarning = packSizeWarning,
            ComplianceOps = profile.ComplianceOps,
            LiveSearchLinks = BuildLiveSearchLinks(viKeyword, cnKeyword)
        };
    }

    private static CategoryMultiAngleProfile ResolveCategoryProfile(string? category)
    {
        if (!string.IsNullOrWhiteSpace(category) && MultiAngleProfiles.TryGetValue(category.Trim(), out var exact))
        {
            return exact;
        }
        return MultiAngleProfiles["Vật dụng văn phòng"];
    }

    public string ResolveCategoryFromQuery(string? query, string? categoryHint)
    {
        if (!string.IsNullOrWhiteSpace(categoryHint) &&
            !string.Equals(categoryHint.Trim(), "Tất cả", StringComparison.OrdinalIgnoreCase) &&
            MultiAngleProfiles.ContainsKey(categoryHint.Trim()))
        {
            return categoryHint.Trim();
        }

        var q = (query ?? string.Empty).Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(q)) return "Vật dụng văn phòng";

        if (ContainsAny(q, "bút", "pen", "văn phòng", "sổ tay", "planner", "giá đỡ laptop", "kệ màn hình", "bàn phím", "pomodoro"))
            return ContainsAny(q, "hub", "gan", "sạc", "quạt mini", "qi2") ? "Công nghệ & Desk Setup" : "Vật dụng văn phòng";
        if (ContainsAny(q, "gan", "65w", "100w", "cáp", "quạt mini", "jisulife", "goojodoq", "baseus", "ugreen", "anker", "hub", "sạc dự phòng", "qi2"))
            return "Công nghệ & Desk Setup";
        if (ContainsAny(q, "tỏi ớt", "máy xay", "giữ nhiệt", "locknlock", "elmich", "inochi", "hộp thực phẩm", "kệ gia vị", "lau nhà", "ép chậm", "hút chân không", "gạo"))
            return "Gia dụng thông minh";
        if (ContainsAny(q, "tăm nước", "h2ofloss", "rửa mặt", "halio", "lược điện", "gương led", "bông tẩy trang", "triệt lông", "sấy tóc", "hút mụn"))
            return "Chăm sóc cá nhân";
        if (ContainsAny(q, "ô tô", "xe máy", "bơm lốp", "70mai", "vietmap", "cam hành trình", "dashcam", "bạt phủ", "nước hoa xe", "kích bình"))
            return "Phụ kiện Ô tô & Du lịch";
        if (ContainsAny(q, "thú cưng", "mèo", "chó", "petkit", "cát", "lọc nước mèo", "cho ăn", "trụ cào", "đèn học"))
            return "Thú cưng & Học tập";
        if (ContainsAny(q, "mẹ", "bé", "hâm sữa", "fatzbaby", "moaz", "bình sữa", "moyuum", "hegen", "xe đẩy", "baobaohao", "bỉm sữa", "hút mũi"))
            return "Mẹ & Bé";
        if (ContainsAny(q, "pickleball", "joola", "facolos", "yoga", "kháng lực", "aolikes", "huyết áp", "omron", "massage", "booster", "cân sức khỏe", "gối công thái học", "chống gù"))
            return "Sức khỏe & Thể thao";
        if (ContainsAny(q, "kính", "kdeam", "rockbros", "ví da", "tất", "coolmate", "mũ bảo hiểm", "royal", "apple watch", "elago", "dây đồng hồ", "găng tay"))
            return "Thời trang & Phụ kiện (Không size)";
        if (ContainsAny(q, "decor", "pegboard", "skadis", "led rgb", "ambilight", "ghế công thái học", "sihoo", "hyperwork", "epione", "đồng hồ led", "đèn thanh"))
            return "Smart Home & Decor";
        if (ContainsAny(q, "cắm trại", "lều", "naturehike", "outdoor", "dã ngoại", "ghế xếp", "đèn pin"))
            return "Cắm trại & Outdoor";
        if (ContainsAny(q, "diy", "dekton", "hukan", "total", "khoan", "tua vít", "mỏ hàn", "cờ lê", "thử điện", "kính lúp"))
            return "Dụng cụ DIY & Sửa chữa";
        if (ContainsAny(q, "livestream", "micro", "gochek", "gimbal", "tripod", "creator", "hộp chụp ảnh", "xprinter", "hprt", "in đơn"))
            return "Thiết bị Livestream & Creator";
        if (ContainsAny(q, "b2b", "quà tặng", "doanh nghiệp", "khắc laser", "in logo", "onboarding", "quà 3a", "cao minh"))
            return "Quà tặng Doanh nghiệp B2B";
        if (ContainsAny(q, "stem", "montessori", "giáo dục", "đồ chơi", "robot", "kính hiển vi", "bảng vẽ lcd", "nam châm"))
            return "Đồ chơi Giáo dục & STEM";

        return "Vật dụng văn phòng";
    }

    public List<CompetitorBenchmarkDto> GetCompetitorsForQuery(string query, string matchedCategory)
    {
        var q = (query ?? string.Empty).ToLowerInvariant();
        var specific = new List<CompetitorBenchmarkDto>();

        if (ContainsAny(q, "bút", "pen", "tl-027", "gel"))
        {
            specific.Add(new()
            {
                CompetitorName = "Thiên Long TL-027 / Deli G08 / M&G",
                Channel = "Shopee Mall / TikTok Shop / Tổng kho Đồng Xuân - Bình Tây",
                PriceRangeLabel = "Lẻ 3.500đ–10.000đ/cây | Hộp 12–20: 45.000đ–85.000đ",
                TypicalPackSize = "Hộp 12 hoặc 20 cây (KHÔNG bán lẻ 1 cây)",
                MonthlyDemandSignal = "100.000+ hộp/tháng toàn sàn",
                EdgeOverUs = "Sỉ tổng kho TL ~3.000–3.800đ/cây; bán hộp 20 cây để chia đều phí 3.000đ hạ tầng",
                WeaknessToExploit = "Hàng trôi nổi hay tắc mực; ghép Hộp 24 bút + Sổ tay + sticker giá 149k thắng tuyệt đối"
            });
        }
        if (ContainsAny(q, "đèn treo", "lightbar", "màn hình"))
        {
            specific.Add(new()
            {
                CompetitorName = "Baseus i-Wok 2/3 & Xiaomi Mijia Light Bar",
                Channel = "Shopee Mall / TikTok Shop",
                PriceRangeLabel = "Baseus: 350.000đ–750.000đ | Xiaomi Ra95: 650.000đ–950.000đ",
                TypicalPackSize = "1 đèn thanh + remote xoay 2.4GHz",
                MonthlyDemandSignal = "12.000+ bộ/tháng",
                EdgeOverUs = "Thương hiệu định vị sẵn cho góc làm việc tối giản",
                WeaknessToExploit = "Bán OEM nguồn bất đối xứng CRI>=90 ở mức 429k–469k kèm lót silicon kẹp chống xước viền"
            });
        }
        if (ContainsAny(q, "gan", "sạc nhanh", "65w", "cáp", "100w", "qi2"))
        {
            specific.Add(new()
            {
                CompetitorName = "Baseus GaN5 / Ugreen Nexode / Anker GaNPrime",
                Channel = "Shopee Mall / LazMall / TikTok Shop",
                PriceRangeLabel = "Baseus: 300k–550k | Ugreen: 330k–610k | Anker: 450k–750k",
                TypicalPackSize = "Củ 65W hoặc Combo Củ + Cáp 100W E-Marker",
                MonthlyDemandSignal = "30.000+ đơn/tháng",
                EdgeOverUs = "Thương hiệu 3C top đầu với bảo hành điện tử",
                WeaknessToExploit = "Gắn sơ đồ chia Watt ngay ảnh #2 và tặng kèm cáp 100W để giảm đánh giá 1★ vì chậm sạc"
            });
        }
        if (ContainsAny(q, "quạt", "jisulife", "goojodoq", "sò lạnh"))
        {
            specific.Add(new()
            {
                CompetitorName = "Jisulife Life 7/Ultra & Goojodoq GFS003",
                Channel = "TikTok Shop / Shopee Mall",
                PriceRangeLabel = "Goojodoq: 110k–330k | Jisulife: 350k–650k",
                TypicalPackSize = "Quạt + dây đeo + đế để bàn",
                MonthlyDemandSignal = "35.000+ chiếc/tháng cao điểm hè",
                EdgeOverUs = "Độ phủ video KOC TikTok dày đặc",
                WeaknessToExploit = "Lỗi tụt pin ảo và cánh cạ lồng; OEM brushless êm + tặng đế/túi thắng ở phân khúc 249k–329k"
            });
        }
        if (ContainsAny(q, "máy in", "tem nhãn", "xprinter", "hprt", "bluetooth"))
        {
            specific.Add(new()
            {
                CompetitorName = "Xprinter XP-420B / HPRT N41 / Niimbot",
                Channel = "Shopee / TikTok Shop / Tổng kho thiết bị",
                PriceRangeLabel = "Mini tem nhãn: 350k–550k | A6 XP-420B/N41: 1.35M–1.65M",
                TypicalPackSize = "Máy in + 2–5 cuộn tem nhiệt",
                MonthlyDemandSignal = "10.000+ máy/tháng",
                EdgeOverUs = "Thương hiệu chuẩn ngành kho vận TMĐT VN",
                WeaknessToExploit = "Khóa cuộn giấy RFID của hãng gây khó chịu; bản OEM mở cuộn + tặng 5 cuộn tem chống nước giữ LTV cao"
            });
        }
        if (ContainsAny(q, "bơm lốp", "dashcam", "hành trình", "70mai", "vietmap"))
        {
            specific.Add(new()
            {
                CompetitorName = "70mai (TP03/A500s) & Vietmap (C61/SpeedMap M1)",
                Channel = "Shopee Mall / Đại lý ô tô",
                PriceRangeLabel = "Bơm 70mai: 800k–1.35M | Cam 70mai/Vietmap: 900k–6.5M",
                TypicalPackSize = "Máy + thẻ nhớ Endurance / cầu chì dự phòng",
                MonthlyDemandSignal = "15.000+ đơn/tháng",
                EdgeOverUs = "70mai/Vietmap dẫn đầu niềm tin chủ xe VN",
                WeaknessToExploit = "Phí sàn Shopee Ô tô chỉ 3.5%; ghép Combo bơm không dây + van đồng tháo nhanh hoặc cam siêu tụ + thẻ U3"
            });
        }
        if (ContainsAny(q, "tăm nước", "h2ofloss", "rửa mặt", "halio"))
        {
            specific.Add(new()
            {
                CompetitorName = "H2ofloss (HF-6/P11), Halio & Lock&Lock ENR154WHT",
                Channel = "Shopee Mall / Hasaki / Lixibox",
                PriceRangeLabel = "H2ofloss: 380k–650k | Halio: 315k–650k | Lock&Lock: 750k–1.1M",
                TypicalPackSize = "Máy + 4–5 đầu tăm / sữa rửa mặt",
                MonthlyDemandSignal = "25.000+ máy/tháng",
                EdgeOverUs = "Hiện diện mạnh trên Hasaki/Lixibox và review nha khoa/skincare",
                WeaknessToExploit = "Hay vào nước cổng sạc do mất nút cao su; tặng 2 nút silicon + 1 đổi 1 tem QR là đòn chốt đơn mạnh"
            });
        }
        if (ContainsAny(q, "hâm sữa", "fatzbaby", "moaz", "bình sữa", "moyuum", "hegen", "xe đẩy", "baobaohao"))
        {
            specific.Add(new()
            {
                CompetitorName = "Fatzbaby / Moaz BéBé / Moyuum / Baobaohao",
                Channel = "Shopee Mall / KidsPlaza / Con Cưng",
                PriceRangeLabel = "Hâm sữa: 350k–1.15M | Bình Moyuum: 320k–390k | Xe đẩy: 1M–2.6M",
                TypicalPackSize = "Set 2 bình / Máy + quà tặng sơ sinh",
                MonthlyDemandSignal = "35.000+ đơn/tháng",
                EdgeOverUs = "Chuỗi KidsPlaza/Con Cưng tạo chuẩn niềm tin cho mẹ bỉm",
                WeaknessToExploit = "Mẹ hay gặp bẹp núm van Air-Free & đóng cặn đế nhiệt; kèm HDSD tiếng Việt trực quan giảm 50% khiếu nại"
            });
        }
        if (ContainsAny(q, "cho ăn", "lọc nước", "petkit", "thú cưng", "cát"))
        {
            specific.Add(new()
            {
                CompetitorName = "Petkit Official / Paddy Pet Shop / Helipet",
                Channel = "Shopee Mall / TikTok Shop",
                PriceRangeLabel = "Máy ăn Petkit: 1.95M–4.29M | Lọc nước: 150k–600k | Cát 6L: 80k–140k",
                TypicalPackSize = "Máy + gói hút ẩm / Set lõi lọc thay thế",
                MonthlyDemandSignal = "20.000+ đơn/tháng",
                EdgeOverUs = "Hệ sinh thái Smart Petcare Petkit dẫn đầu phân khúc cao cấp",
                WeaknessToExploit = "Máy ăn WiFi OEM khay inox 304 giá 590k–890k đánh đúng tệp nuôi thú cưng trẻ ngân sách dưới 1 triệu"
            });
        }
        if (ContainsAny(q, "pickleball", "joola", "facolos", "lều", "naturehike", "huyết áp", "omron", "massage", "booster"))
        {
            specific.Add(new()
            {
                CompetitorName = "Joola / Facolos / Naturehike / Omron / Booster",
                Channel = "Shopee Mall / Đại lý chuyên ngành",
                PriceRangeLabel = "Vợt OEM: 250k–450k (Hãng 1.8M+) | Naturehike: 1.1M–3.5M | Omron: 450k–2.5M",
                TypicalPackSize = "Combo Newbie / Bộ dã ngoại trọn gói",
                MonthlyDemandSignal = "20.000+ đơn/tháng",
                EdgeOverUs = "Thương hiệu đầu ngành được cộng đồng thể thao/y tế tin cậy",
                WeaknessToExploit = "Không nhái logo hãng; bán thương hiệu trắng/OEM kèm combo phụ kiện tiêu hao (bóng, quấn cán, tarp)"
            });
        }
        if (ContainsAny(q, "ghế", "sihoo", "hyperwork", "epione", "pegboard"))
        {
            specific.Add(new()
            {
                CompetitorName = "Sihoo (M18/M57) / HyperWork / Epione",
                Channel = "ThinkPro / GearVN / CellphoneS / Shopee Mall",
                PriceRangeLabel = "Sihoo: 2.2M–3.3M | HyperWork/Epione: 3M–7M+ | Pegboard: 80k–700k",
                TypicalPackSize = "Combo Desk Setup / Ghế + bảo hành piston",
                MonthlyDemandSignal = "8.000+ đơn/tháng",
                EdgeOverUs = "Bảo hành chính hãng tại VN và showroom trải nghiệm",
                WeaknessToExploit = "Ghế tầm 1.5M–2M hoặc combo Pegboard kẹp bàn không khoan tường lấp khoảng trống khách sinh viên/WFH"
            });
        }
        if (ContainsAny(q, "khoan", "dekton", "hukan", "total", "tua vít", "mỏ hàn"))
        {
            specific.Add(new()
            {
                CompetitorName = "Dekton M21 / Hukan / Total Tools",
                Channel = "Shopee Mall / TikTok Shop Live",
                PriceRangeLabel = "Hukan: 380k–1.4M | Dekton: 900k–1.9M | Tua vít: 80k–600k",
                TypicalPackSize = "Thân máy + hộp + combo mũi vít/lưỡi cắt",
                MonthlyDemandSignal = "25.000+ đơn/tháng",
                EdgeOverUs = "Hệ sinh thái pin M21 dùng chung, livestream test thực chiến",
                WeaknessToExploit = "Biên đại lý máy chính rất mỏng (5–12%); lợi nhuận thật đến từ phụ kiện tiêu hao & bộ vít thép S2 (biên 40–60%)"
            });
        }
        if (ContainsAny(q, "b2b", "quà tặng", "doanh nghiệp", "khắc", "logo", "onboarding"))
        {
            specific.Add(new()
            {
                CompetitorName = "Quà Tặng 3A / Quà Tặng Cao Minh / Hưng Việt Mỹ",
                Channel = "B2B Direct / Zalo / HĐĐT GTGT",
                PriceRangeLabel = "Bình khắc laser: 220k–450k | Giftset 3–4 món: 250k–700k+",
                TypicalPackSize = "Lô 30–500 bộ + hộp âm dương EVA",
                MonthlyDemandSignal = "Hợp đồng B2B 15–150 triệu/đơn",
                EdgeOverUs = "Khả năng xuất HĐĐT GTGT 8% và làm mẫu sự kiện lớn",
                WeaknessToExploit = "Trữ sẵn phôi bình/sổ tại kho HN & HCM để nhận đơn gấp 20–50 bộ giao trong 3–5 ngày"
            });
        }

        var profile = ResolveCategoryProfile(matchedCategory);
        foreach (var item in profile.DefaultCompetitors)
        {
            if (specific.Count >= 4) break;
            if (!specific.Any(s => string.Equals(s.CompetitorName, item.CompetitorName, StringComparison.OrdinalIgnoreCase)))
            {
                specific.Add(item);
            }
        }

        return specific.Take(4).ToList();
    }

    public ComplianceOpsDto GetComplianceOpsForCategory(string category)
        => ResolveCategoryProfile(category).ComplianceOps;

    public List<LiveSearchLinkDto> BuildLiveSearchLinks(string viKeyword, string cnKeyword)
    {
        var vi = string.IsNullOrWhiteSpace(viKeyword) ? "gia dụng thông minh" : viKeyword.Trim();
        var cn = string.IsNullOrWhiteSpace(cnKeyword) ? vi : cnKeyword.Trim();
        var encVi = Uri.EscapeDataString(vi);
        var encCn = Uri.EscapeDataString(cn);

        return new List<LiveSearchLinkDto>
        {
            new() { Platform = "1688", Label = $"Tìm xưởng sỉ 1688 ({cn})", Url = $"https://s.1688.com/selloffer/offer_search.htm?keywords={encCn}", Purpose = "Đối chiếu giá xuất xưởng, huy hiệu Đầu Trâu & MOQ" },
            new() { Platform = "Taobao", Label = $"Test mẫu lẻ Taobao ({cn})", Url = $"https://s.taobao.com/search?q={encCn}", Purpose = "Xem giá lẻ nội địa TQ & đánh giá thật từ người dùng" },
            new() { Platform = "Pinduoduo", Label = $"So giá đáy Pinduoduo ({cn})", Url = $"https://www.google.com/search?q=site:pinduoduo.com+{encCn}", Purpose = "Kiểm tra mức giá sàn thấp nhất tại Trung Quốc" },
            new() { Platform = "Shopee VN", Label = $"So giá sàn Shopee ({vi})", Url = $"https://shopee.vn/search?keyword={encVi}", Purpose = "Kiểm tra giá bán top shop, Mall & số lượng đã bán/tháng" },
            new() { Platform = "TikTok Shop VN", Label = $"Quét video TikTok ({vi})", Url = $"https://www.tiktok.com/search?q={encVi}", Purpose = "Xem hook video KOC 9:16 & mức giá bán chạy hiện tại" },
            new() { Platform = "Lazada VN", Label = $"Kiểm tra Lazada ({vi})", Url = $"https://www.lazada.vn/catalog/?q={encVi}", Purpose = "Đối chiếu mặt bằng LazMall & chương trình Freeship Max" },
            new() { Platform = "Tiki VN", Label = $"Kiểm tra Tiki ({vi})", Url = $"https://tiki.vn/search?q={encVi}", Purpose = "Tham chiếu giá bán lẻ chính hãng & phân khúc TikiNow" },
            new() { Platform = "Google News VN", Label = $"Tin tức & Phí sàn ({vi})", Url = $"https://news.google.com/search?q={encVi}&hl=vi&gl=VN&ceid=VN:vi", Purpose = "Theo dõi cảnh báo kiểm tra chuyên ngành, QCVN & xu hướng giá" }
        };
    }

    private static List<ScenarioComparisonDto> BuildDynamicScenarios(
        SupplierOffer offer,
        SupplierOfferEvaluatedDto dto,
        SourcingEvalOptions opt)
    {
        var salePrice = offer.TargetSalePriceVnd > 0
            ? offer.TargetSalePriceVnd
            : (offer.MarketPriceTikTokVn > 0 ? offer.MarketPriceTikTokVn : 1m);
        var feeProfile = SourcingCalculatorService.ResolveChannelCostProfile(offer.Category, opt.Channel);
        var returnRate = opt.ReturnRatePct / 100m;

        // 1. SC-RETAIL
        var scRetail = ComputeD2CScenario(
            "SC-RETAIL",
            "Bán lẻ 1 món (Nhập mẫu / Tiểu ngạch)",
            1,
            dto.LandedCostRetailVnd,
            salePrice,
            feeProfile,
            returnRate,
            offer.IsRedOceanTrap);

        // 2. SC-COMBO (Đóng hộp 24 cho hàng <10k, hộp 12 cho <25k, set 3 cho <120k, combo 2 cho >=120k)
        var comboPack = salePrice < 10000m ? 24 : (salePrice < 25000m ? 12 : (salePrice < 120000m ? 3 : 2));
        var comboSale = salePrice < 10000m
            ? Math.Max(129000m, Math.Round(salePrice * comboPack / 1000m, 0) * 1000m - 1000m)
            : (salePrice < 25000m
                ? Math.Max(119000m, Math.Round(salePrice * comboPack * 0.92m / 1000m, 0) * 1000m - 1000m)
                : Math.Round(salePrice * comboPack * 0.88m / 1000m, 0) * 1000m - 1000m);
        var unitForCombo = comboPack >= 10 ? dto.LandedCostBulkVnd : Math.Round(dto.LandedCostRetailVnd * 0.94m, 0, MidpointRounding.AwayFromZero);
        var comboLandedTotal = Math.Round(unitForCombo * comboPack, 0, MidpointRounding.AwayFromZero);
        var scCombo = ComputeD2CScenario(
            "SC-COMBO",
            comboPack >= 10 ? $"Đóng hộp {comboPack} món nâng AOV" : $"Combo {comboPack} món tăng AOV",
            comboPack,
            comboLandedTotal,
            comboSale,
            feeProfile,
            returnRate,
            isTrapOverride: false);

        // 3. SC-BULK-FORME (Gom lô >= 200 món C/O Form E -> giá vốn Bulk, bán từng đơn)
        var bulkLotQty = Math.Max(offer.Moq, 200);
        var scBulk = ComputeD2CScenario(
            "SC-BULK-FORME",
            $"Gom lô {bulkLotQty}+ (C/O Form E 0%, xuất đơn lẻ)",
            1,
            dto.LandedCostBulkVnd,
            salePrice,
            feeProfile,
            returnRate,
            offer.IsRedOceanTrap && salePrice < 30000m);

        // 4. SC-B2B (Đơn sỉ / Quà tặng Doanh nghiệp, thu cọc 50%, không mất phí sàn 20%)
        var b2bQty = Math.Max(50, offer.Moq);
        var b2bUnitPrice = Math.Round(Math.Max(salePrice * 0.80m, dto.LandedCostBulkVnd * 1.65m), 0, MidpointRounding.AwayFromZero);
        var b2bRevenue = b2bUnitPrice * b2bQty;
        var b2bCogs = dto.LandedCostBulkVnd * b2bQty;
        var b2bSalesAndPrintCost = Math.Round(b2bRevenue * 0.08m + b2bQty * 3500m, 0, MidpointRounding.AwayFromZero); // sale/commission + in/khắc + đóng gói B2B
        var b2bReturnBuffer = Math.Round(b2bRevenue * 0.015m, 0, MidpointRounding.AwayFromZero); // cọc 50%, dự phòng lỗi đổi 1.5%
        var b2bNetProfit = Math.Round(b2bRevenue - b2bCogs - b2bSalesAndPrintCost - b2bReturnBuffer, 0, MidpointRounding.AwayFromZero);
        var b2bNetMargin = b2bRevenue > 0 ? Math.Round((b2bNetProfit / b2bRevenue) * 100m, 1, MidpointRounding.AwayFromZero) : 0m;
        var scB2b = new ScenarioComparisonDto
        {
            ScenarioCode = "SC-B2B",
            Title = $"Chào sỉ / B2B ({b2bQty} món, HĐĐT VAT, cọc 50%)",
            PackSize = b2bQty,
            UnitLandedCostVnd = dto.LandedCostBulkVnd,
            SalePriceVnd = b2bRevenue,
            PlatformAndAdsCostVnd = b2bSalesAndPrintCost,
            ReturnLossVnd = b2bReturnBuffer,
            NetProfitPerOrderVnd = b2bNetProfit,
            NetMarginPct = b2bNetMargin,
            Verdict = b2bNetMargin >= 18m ? "NÊN LÀM" : (b2bNetMargin >= 10m ? "COMBO / GOM LÔ" : "LOẠI"),
            KeyInsight = $"Đơn giá sỉ {b2bUnitPrice:N0}đ/món × {b2bQty} -> thoát hoàn toàn phí sàn 20% & giảm hoàn COD về ~1.5%."
        };

        return new List<ScenarioComparisonDto> { scRetail, scCombo, scBulk, scB2b };
    }

    private static ScenarioComparisonDto ComputeD2CScenario(
        string code,
        string title,
        int packSize,
        decimal orderLandedCostVnd,
        decimal salePriceVnd,
        SourcingCalculatorService.ChannelCostProfile fee,
        decimal returnRate,
        bool isTrapOverride)
    {
        var platformPerDelivered = salePriceVnd * fee.PlatformFeePct + fee.FixedOrderFeeVnd;
        var adsPerOrder = salePriceVnd * fee.AdsPct;
        var returnShipLoss = fee.ReturnShipLossBaseVnd * returnRate;
        var wastedAds = adsPerOrder * returnRate;
        var totalReturnLoss = Math.Round(returnShipLoss + wastedAds, 0, MidpointRounding.AwayFromZero);

        var netProfit = Math.Round(
            (salePriceVnd - orderLandedCostVnd - platformPerDelivered - fee.LocalShipVnd) * (1m - returnRate)
            - adsPerOrder
            - returnShipLoss,
            0,
            MidpointRounding.AwayFromZero);
        var netMargin = salePriceVnd > 0 ? Math.Round((netProfit / salePriceVnd) * 100m, 1, MidpointRounding.AwayFromZero) : 0m;
        var platformAndAdsCost = Math.Round(platformPerDelivered * (1m - returnRate) + fee.LocalShipVnd * (1m - returnRate) + adsPerOrder, 0, MidpointRounding.AwayFromZero);

        string verdict;
        if (isTrapOverride || netProfit <= 0m || orderLandedCostVnd >= salePriceVnd)
        {
            verdict = "LOẠI";
        }
        else if (netMargin >= 15m && salePriceVnd >= orderLandedCostVnd * 1.90m)
        {
            verdict = "NÊN LÀM";
        }
        else
        {
            verdict = "COMBO / GOM LÔ";
        }

        var insight = verdict == "LOẠI"
            ? $"Lỗ {Math.Abs(netProfit):N0}đ/đơn do giá vốn + phí cố định {fee.FixedOrderFeeVnd:N0}đ + hoàn {(returnRate * 100m):0}%."
            : $"Biên ròng {netMargin:0.0}% ({netProfit:N0}đ/đơn) tại AOV {salePriceVnd:N0}đ.";

        return new ScenarioComparisonDto
        {
            ScenarioCode = code,
            Title = title,
            PackSize = packSize,
            UnitLandedCostVnd = Math.Round(orderLandedCostVnd / Math.Max(1, packSize), 0, MidpointRounding.AwayFromZero),
            SalePriceVnd = salePriceVnd,
            PlatformAndAdsCostVnd = platformAndAdsCost,
            ReturnLossVnd = totalReturnLoss,
            NetProfitPerOrderVnd = netProfit,
            NetMarginPct = netMargin,
            Verdict = verdict,
            KeyInsight = insight
        };
    }

    private static List<string> BuildBullCase(
        SupplierOffer offer,
        SupplierOfferEvaluatedDto dto,
        List<ScenarioComparisonDto> scenarios)
    {
        var comboScenario = scenarios.FirstOrDefault(s => s.ScenarioCode == "SC-COMBO");
        var bulkScenario = scenarios.FirstOrDefault(s => s.ScenarioCode == "SC-BULK-FORME");

        var bulls = new List<string>
        {
            $"Giá vốn lô >200 món chỉ còn {dto.LandedCostBulkVnd:N0}đ/sp (giảm {Math.Max(0m, dto.LandedCostRetailVnd - dto.LandedCostBulkVnd):N0}đ so với nhập mẫu lẻ) nhờ ghép cont & C/O Form E 0%.",
            $"NCC {offer.BadgeTier} đạt {offer.TrustScore:0.0}★ ({offer.YearsInBusiness} năm), tỷ lệ khách quay lại {offer.RepeatBuyerRatePct:0}% giúp ổn định chất lượng lô.",
        };

        if (comboScenario != null && comboScenario.NetProfitPerOrderVnd > dto.NetProfitVnd)
        {
            bulls.Add($"Đóng {comboScenario.Title} đẩy AOV lên {comboScenario.SalePriceVnd:N0}đ, nâng lãi ròng lên {comboScenario.NetProfitPerOrderVnd:N0}đ/đơn ({comboScenario.NetMarginPct:0.0}%).");
        }
        else if (bulkScenario != null)
        {
            bulls.Add($"Khi chuyển sang lô C/O Form E, lãi ròng đạt {bulkScenario.NetProfitPerOrderVnd:N0}đ/đơn ({bulkScenario.NetMarginPct:0.0}%), đủ sức gánh KOC Affiliate 15–20%.");
        }

        return bulls;
    }

    private static List<string> BuildBearCase(
        SupplierOffer offer,
        SupplierOfferEvaluatedDto dto,
        SourcingEvalOptions opt,
        ComplianceOpsDto compliance)
    {
        var bears = new List<string>
        {
            $"Tổng gánh nặng phí sàn 2026 ({dto.PlatformFeePctApplied:0.#}% + {dto.FixedOrderFeeVnd:N0}đ/đơn) + hoàn COD {opt.ReturnRatePct:0}% ({dto.ReturnLossPerOrderVnd:N0}đ/đơn) bào mòn biên nếu CPA Ads vượt 20%.",
            $"Rủi ro pháp lý/kiểm định: {compliance.SpecializedInspection}."
        };

        if (offer.IsRedOceanTrap || dto.NetMarginPct < 10m)
        {
            bears.Add("Cạnh tranh giá khốc liệt từ tổng kho cont lớn hoặc shop cross-border TQ bán sát giá vốn về tay.");
        }
        else
        {
            bears.Add($"Thời gian hàng 1688 về kho VN mất 5–10 ngày; nếu video viral đột ngột dễ đứt tồn kho nếu không có phương án Tổng kho VN.");
        }

        return bears;
    }

    private static bool ContainsAny(string haystack, params string[] needles)
        => needles.Any(n => haystack.Contains(n, StringComparison.OrdinalIgnoreCase));
}
