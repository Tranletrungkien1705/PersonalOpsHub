using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Cung cấp phân tích Ưu/Nhược điểm dữ liệu thực cho từng SKU và 15 ngành hàng,
/// đối chiếu 6 nền tảng (1688, Taobao/Douyin, TikTok Shop VN, Shopee VN, Lazada VN, Tổng kho VN),
/// hệ thống phân tích đa chiều 360° (đối thủ thực tế VN, 4 kịch bản AOV, lỗi 1-2★, Bull/Bear, QCVN 2026 &amp; 8 link sống),
/// cùng bộ 4 quy trình vận hành chuẩn và mô phỏng từng bước theo SKU.
/// </summary>
public sealed partial class SourcingIntelligenceService
{
    private sealed record CategoryIntel(
        List<string> Strengths,
        List<string> Weaknesses,
        string BestChannels,
        string RecommendedPlaybook);

    private static readonly Dictionary<string, CategoryIntel> CategoryKnowledge = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Vật dụng văn phòng"] = new(
            new() { "Nhu cầu tái mua định kỳ quanh năm (Q1 khai xuân, Q3 tựu trường, cuối năm B2B).", "Ít lỗi kỹ thuật, gần như không phát sinh bảo hành hay đổi trả theo size.", "Dễ đóng combo bộ 3-5 món hoặc bán theo hộp quà nhân sự." },
            new() { "Đồ đại trà (bút lẻ, khay nhựa thường) bị tổng kho VN nhập cont phá giá cực mạnh.", "AOV đơn lẻ thấp nếu bán 1 món dưới 50.000đ -> dễ lỗ phí sàn & ship.", "Cần thiết kế set hoặc in logo/OEM tối thiểu mới tạo khác biệt." },
            "Shopee Search + Combo TikTok Shop + Zalo B2B văn phòng",
            "Tránh bán lẻ từng món dưới 60k; ghép Combo 149k–299k hoặc chào lô B2B văn phòng tối thiểu 20 bộ."
        ),
        ["Công nghệ & Desk Setup"] = new(
            new() { "AOV cao (200k–900k), hệ số giá x2.4–x3.3 và biên ròng vượt trội khi lấy xưởng Thâm Quyến.", "Tệp khách dân văn phòng/dev sẵn sàng chi tiền nâng cấp góc làm việc, tỷ lệ hoàn COD thấp.", "Hình ảnh/video trước-sau setup bàn làm việc cực dễ viral trên TikTok & Reels." },
            new() { "Yêu cầu test kỹ cổng sạc, bản lề CNC, đèn LED trước khi gửi để tránh đánh giá 1-2 sao.", "Một số mẫu nhôm/arm nặng (>0.7kg) dễ đội cước lẻ nếu không đi ghép lô.", "Vòng đời mẫu mã phụ kiện nhanh, cần xoay vòng tồn kho mỗi 45-60 ngày." },
            "TikTok Shop Video/Live + Shopee Mall/Search + Landing Page",
            "Test 10 mẫu qua line nhanh, quay video setup ban đêm ánh sáng thật; scale bằng lô >500kg và bảo hành 1 đổi 1 30 ngày."
        ),
        ["Gia dụng thông minh"] = new(
            new() { "Giải quyết nỗi đau tức thì (dọn dẹp, bảo quản bếp, tiết kiệm diện tích) -> chốt đơn ngẫu hứng rất nhanh.", "Video demo công năng 15 giây có tỷ lệ chuyển đổi (CVR) cao vượt trội.", "Phù hợp chạy cả TikTok Affiliate lẫn Ads chuyển đổi Landing Page." },
            new() { "Hàng cồng kềnh dễ bị tính cân nặng quy đổi (Dài x Rộng x Cao / 6000) làm đội giá vốn.", "Dễ xuất hiện shop bán phá giá hàng nhái mỏng nhẹ hơn trên Shopee.", "Cần đóng xốp chống sốc kỹ vì nhựa ABS dễ nứt vỡ khi vận chuyển liên tỉnh." },
            "TikTok Shop Video Demo + Shopee Search + Facebook Reels Ads",
            "Ưu tiên SKU gọn nhẹ <0.5kg có thể gấp gọn hộp; đóng kèm hướng dẫn tiếng Việt và video hướng dẫn quét QR."
        ),
        ["Chăm sóc cá nhân"] = new(
            new() { "Trọng lượng siêu nhẹ (0.08–0.3kg), chi phí vận chuyển quốc tế thấp nhất sàn.", "Nhu cầu lặp lại hàng tháng -> xây tệp khách quen mua lại rất tốt.", "Dễ kẹp KOC review trải nghiệm thực tế và bán combo 2-3 món." },
            new() { "Với sản phẩm tiếp xúc trực tiếp da/tóc cần chọn xưởng có chứng nhận QC rõ ràng, tránh hàng trôi nổi.", "Mỹ phẩm/tinh dầu lỏng bị hạn chế line vận chuyển và siết chặt giấy tờ công bố khi lên Mall.", "Khách nữ nhạy cảm với bao bì móp méo hoặc mùi hương lạ." },
            "TikTok Shop KOC Affiliate + Shopee Search + Zalo CSKH tái mua",
            "Tập trung vào dụng cụ chăm sóc cá nhân cơ học/điện nhẹ (máy tỉa, cọ, lược massage, khử mùi) thay vì hóa mỹ phẩm lỏng."
        ),
        ["Phụ kiện Ô tô & Du lịch"] = new(
            new() { "Chủ xe ô tô ít nhạy cảm giá, chấp nhận biên lợi nhuận cao và ít kỳ kèo so với hàng phổ thông.", "Tỷ lệ bom hàng COD thấp hơn mặt bằng chung TMĐT (~8–10%).", "Dễ up-sell combo tiện ích nội thất xe (giá đỡ + hút bụi + che nắng)." },
            new() { "Một số phụ kiện theo form xe cần mô tả rõ tương thích phổ thông để tránh hoàn nhầm đời xe.", "Phụ kiện pin/bơm hơi cần lưu ý chính sách vận chuyển pin lithium.", "Mùa cao điểm du lịch/lễ Tết biến động mạnh theo quý." },
            "TikTok Shop Video + Facebook Ads tệp chủ xe + Shopee",
            "Quay video test trực tiếp trong cabin xe ô tô lúc nắng/tối; cam kết đổi trả miễn phí nếu không vừa khe gió/hộc xe."
        ),
        ["Thú cưng & Học tập"] = new(
            new() { "Chủ nuôi thú cưng và phụ huynh chi tiêu rất mạnh tay theo cảm xúc (repeat rate >35%).", "Video thú cưng phản ứng với đồ chơi/lược chải tự nhiên thu hút view organic miễn phí cao.", "Dễ đóng gói combo tiêu hao (bát + lược + dây dắt / bộ đồ dùng học tập)." },
            new() { "Đồ ăn/hạt cho thú cưng cần kiểm dịch và hạn sử dụng -> nên tránh khi mới test.", "Lồng, khay cát kích thước lớn bất lợi cước lẻ nếu không đi cont.", "Học cụ đại trà mùa back-to-school cạnh tranh giá sát sàn." },
            "TikTok Shop Organic/Affiliate + Shopee Search",
            "Chọn phụ kiện vệ sinh, đồ chơi thông minh và học cụ STEM gọn nhẹ; quay clip thú cưng dùng thật làm hook 3 giây đầu."
        ),
        ["Mẹ & Bé"] = new(
            new() { "Khách hàng trung thành cực cao khi đã tin tưởng chất lượng an toàn của shop.", "Dễ bán chéo thành giỏ hàng 3-5 món mỗi đơn (yếm + thìa silicon + túi trữ + hộp chia sữa).", "Ít biến động theo trend ngắn ngày, nhu cầu sinh mới ổn định quanh năm." },
            new() { "Yêu cầu nghiêm ngặt về vật liệu an toàn (silicon thực phẩm, nhựa PP không BPA).", "Tỷ lệ hoàn hoặc khiếu nại cao nếu mùi nhựa nặng hoặc sai mô tả độ tuổi.", "Cần kiểm mẫu thực tế 100% trước khi nhập lô >50 cái." },
            "Shopee Search + TikTok Livestream Mẹ Bỉm + Nhóm Cộng đồng",
            "Chỉ chọn xưởng Đầu Trâu có báo cáo test BPA/Food-grade; đầu tư hộp đóng gói sạch sẽ và phiếu kiểm tra chất lượng."
        ),
        ["Sức khỏe & Thể thao"] = new(
            new() { "Xu hướng tập tại nhà, pickleball, chạy bộ bùng nổ giữ sức mua tăng trưởng đều.", "Dụng cụ cơ học (dây kháng lực, con lăn, đai hỗ trợ, bình nước) gần như không hỏng vặt.", "Dễ kết hợp KOL fitness/chạy bộ chạy hoa hồng Affiliate 15–20%." },
            new() { "Sản phẩm có size (đai gối, găng tay) có thể phát sinh đổi size nếu không làm bảng hướng dẫn cân nặng rõ.", "Tạ, thảm dày nặng >1.5kg mất lợi thế nếu nhập lẻ line nhanh.", "Cạnh tranh mạnh vào đầu hè và sau Tết." },
            "TikTok Shop Affiliate KOC Thể thao + Shopee",
            "Ưu tiên phụ kiện nhẹ <0.6kg, free-size điều chỉnh dán Velcro; tặng kèm PDF lịch tập 14 ngày để khóa đơn."
        ),
        ["Thời trang & Phụ kiện (Không size)"] = new(
            new() { "Loại bỏ hoàn toàn rủi ro tồn kho chết size S/M/L/XL và giảm hẳn tỷ lệ hoàn do mặc không vừa.", "Trọng lượng nhẹ (kính, mũ, thắt lưng, túi tote, tất), gom lô siêu rẻ.", "Biên lợi nhuận gộp rất rộng (x2.5–x4.0) nếu chụp ảnh lookbook chỉnh chu." },
            new() { "Phụ thuộc mạnh vào gu thẩm mỹ, màu sắc thực tế so với ảnh studio Trung Quốc.", "Khách dễ đổi ý hoàn COD nếu chất vải/khóa kéo kém hơn kỳ vọng trên video.", "Trend màu sắc đổi nhanh theo mùa." },
            "TikTok Shop Lookbook/Live + Shopee + Instagram",
            "Quay video ánh sáng tự nhiên không filter quá đà để tránh lệch màu; đóng túi zip riêng từng món nâng cảm giác cao cấp."
        ),
        ["Smart Home & Decor"] = new(
            new() { "Giá trị cảm nhận cao (perceived value), dễ bán giá 250k–600k với giá xưởng chỉ 20–45 tệ.", "Cực kỳ ăn ảnh trong video decor phòng ngủ, góc chill ban đêm (tỷ lệ lưu & share cao).", "Ít nhạy cảm giá hơn hàng tiêu dùng thiết yếu." },
            new() { "Đèn LED, cảm biến, loa decor dễ lỗi chip/pin nếu chọn xưởng giá quá rẻ.", "Sản phẩm thủy tinh/gốm dễ vỡ khi ship xa nếu không có khuôn xốp nguyên khối.", "Cần ghi rõ nguồn điện 5V USB hay phích cắm chuẩn VN." },
            "TikTok Shop Video Decor + Landing Page Ads + Shopee",
            "Ưu tiên dùng nguồn USB 5V/Type-C an toàn; test đốt sáng liên tục 48h với lô mẫu trước khi gom sỉ."
        ),
        ["Cắm trại & Outdoor"] = new(
            new() { "Tệp khách glamping/trekking có thu nhập tốt, thường mua trọn bộ nhiều món trong 1 đơn.", "Sản phẩm gấp gọn (ghế xếp mini, đèn bão LED, bếp cồn/mini, túi ngủ nhẹ) tối ưu chi phí kho.", "Hình ảnh outdoor thiên nhiên tạo nội dung quảng cáo khác biệt hẳn đối thủ." },
            new() { "Nhu cầu mang tính mùa vụ (mùa khô, lễ 30/4, cuối tuần nắng đẹp).", "Lều lớn hoặc bàn ghế nặng cần đi line chậm ghép cont mới giữ được biên lãi.", "Độ bền khung hợp kim và chống nước thực tế phải đúng thông số." },
            "TikTok Shop Video Trải nghiệm + Shopee + Cộng đồng Camping",
            "Bắt đầu từ phụ kiện đèn, quạt tích điện, bộ nấu ăn gọn <0.8kg; bán theo gói Combo Đi Phượt Cuối Tuần."
        ),
        ["Dụng cụ DIY & Sửa chữa"] = new(
            new() { "Tệp khách nam mua hàng dứt khoát, tỷ lệ hoàn COD thuộc nhóm thấp nhất (<8%).", "Ít lỗi thời, bán bền bỉ nhiều năm liên tục mà không phải đổi mẫu theo trend.", "Phù hợp bán kèm hộp tua vít, thước đo laser, keo vá đa năng với biên x2.5+." },
            new() { "Dụng cụ kim loại nặng dễ đội cước nếu không tính kỹ trọng lượng trước khi định giá.", "Máy khoan/cắt dùng pin lớn cần chú ý chất lượng cell pin và bảo hành mô-tơ.", "Video cần chứng minh lực siết/độ cứng thực tế để thuyết phục người mua." },
            "TikTok Shop Demo Cận cảnh + Facebook Ads + Shopee",
            "Quay video test cắt/vặn/đo thực tế 100% không cắt ghép; bảo hành đổi mới 30 ngày cho lỗi nhà sản xuất."
        ),
        ["Thiết bị Livestream & Creator"] = new(
            new() { "Làn sóng làm Affiliate & KOC tại VN giúp nhu cầu mic không dây, đèn ring, giá đỡ tăng vọt.", "Trọng lượng nhẹ, giá trị đơn cao (350k–900k), lãi ròng mỗi đơn từ 80k–180k.", "Chính các seller/creator là khách hàng mục tiêu sẵn sàng chốt đơn nhanh." },
            new() { "Độ tương thích đầu cắm Lightning / Type-C / máy ảnh cần phân loại SKU cực kỳ rõ ràng.", "Yêu cầu test âm thanh/ánh sáng 100% trước khi xuất kho để giữ điểm shop >= 4.8★.", "Cạnh tranh mạnh từ các thương hiệu OEM phổ thông." },
            "TikTok Shop + Shopee Mall/Search + Cộng đồng Creator",
            "Cung cấp bảng tương thích iPhone/Android rõ trên ảnh bìa; tặng kèm dây chuyển hoặc bông lọc gió để vượt đối thủ."
        ),
        ["Quà tặng Doanh nghiệp B2B"] = new(
            new() { "Đơn hàng số lượng lớn (50–500 set/đơn), dòng tiền thu cọc 50% trước nên hầu như không lo bom COD.", "Dễ đàm phán OEM in/khắc laser logo tại xưởng 1688 với chi phí chỉ 1–3 tệ/sp.", "Biên lợi nhuận tuyệt đối trên mỗi hợp đồng rất lớn." },
            new() { "Chu kỳ chốt đơn B2B dài hơn bán lẻ (7–21 ngày duyệt mẫu & báo giá).", "Bắt buộc xuất hóa đơn VAT / chứng từ đầu vào khi làm với công ty lớn.", "Rủi ro trễ tiến độ sự kiện nếu không trừ hao thời gian thông quan." },
            "Zalo B2B + Landing Page Doanh nghiệp + LinkedIn/Email",
            "Luôn giữ sẵn 5–10 bộ mẫu tại kho VN để gửi khách duyệt trong 24h; chốt cọc 50% và trừ hao 14 ngày vận chuyển."
        ),
        ["Đồ chơi Giáo dục & STEM"] = new(
            new() { "Phụ huynh ưu tiên đồ chơi tránh màn hình (Montessori, mạch điện STEM, kính hiển vi mini) -> sẵn sàng chi 180k–450k.", "Cạnh tranh ít khốc liệt hơn đồ chơi nhựa siêu nhân đại trà.", "Dễ làm video cha mẹ chơi cùng con để chạy Ads & Affiliate." },
            new() { "Các chi tiết nhỏ cần cảnh báo độ tuổi phù hợp (>=3+ hoặc >=6+) rõ ràng.", "Thiếu 1 mảnh ghép hoặc hướng dẫn tiếng Trung khó hiểu sẽ dẫn đến đánh giá 1 sao ngay.", "Cần dịch nhanh tờ hướng dẫn lắp ráp sang tiếng Việt A5." },
            "TikTok Shop Video Giáo dục + Facebook Ads Phụ huynh + Shopee",
            "Kẹp tờ hướng dẫn tiếng Việt + link QR video lắp ráp chi tiết; kiểm tra đủ chi tiết theo cân nặng từng hộp trước khi đóng gói."
        )
    };

    public void EnrichOffer(SupplierOffer offer, SupplierOfferEvaluatedDto dto, SourcingEvalOptions opt)
    {
        var strengths = new List<string>();
        var weaknesses = new List<string>();

        // Strengths (3-4 điểm dữ liệu thực)
        if (!offer.IsRedOceanTrap && dto.NetMarginPct >= 22m)
        {
            strengths.Add($"Biên lãi ròng cao ({dto.NetMarginPct:0.0}% ~ {dto.NetProfitVnd:N0}đ/đơn), dư địa scale Ads & Affiliate thoải mái.");
        }
        else if (!offer.IsRedOceanTrap && dto.NetMarginPct >= 15m)
        {
            strengths.Add($"Đạt chuẩn sống còn VN: biên ròng {dto.NetMarginPct:0.0}% với hệ số giá bán/giá vốn x{dto.PriceMultiple:0.00}.");
        }
        else if (!offer.IsRedOceanTrap)
        {
            strengths.Add($"Chênh lệch bán lẻ {dto.MarketGapVnd:N0}đ; chuyển lô >500kg giảm giá vốn từ {dto.LandedCostRetailVnd:N0}đ xuống {dto.LandedCostBulkVnd:N0}đ.");
        }

        if (offer.WeightKg <= 0.35m)
        {
            strengths.Add($"Trọng lượng gọn nhẹ ({offer.WeightKg:0.##}kg), cước quốc tế thấp và dễ đóng gói chống sốc.");
        }
        else
        {
            strengths.Add($"Định giá bán {dto.TargetSalePriceVnd:N0}đ đủ gánh cước cân nặng ({offer.WeightKg:0.##}kg) khi gom lô.");
        }

        if (offer.TrustScore >= 4.7m || offer.RepeatBuyerRatePct >= 30m)
        {
            strengths.Add($"Nguồn {offer.BadgeTier} uy tín {offer.TrustScore:0.0}★ ({offer.YearsInBusiness} năm), tỷ lệ khách quay lại {offer.RepeatBuyerRatePct:0}%.");
        }
        else
        {
            strengths.Add($"MOQ thấp ({offer.Moq} cái), thuận tiện nhập lô mẫu nhỏ kiểm định thị trường trong 7 ngày.");
        }

        if (!string.IsNullOrWhiteSpace(offer.ComboIdea))
        {
            strengths.Add($"Tiềm năng tăng AOV: {Truncate(offer.ComboIdea, 115)}");
        }

        // Weaknesses (2-4 điểm rủi ro trung thực)
        if (offer.IsRedOceanTrap)
        {
            weaknesses.Add("Cảnh báo Bẫy Đại Dương Đỏ: giá nhập lẻ về tay sát hoặc cao hơn giá sàn VN do tổng kho đánh nguyên cont.");
        }

        if (dto.NetMarginPct < 15m)
        {
            weaknesses.Add($"Biên ròng hiện tại ({dto.NetMarginPct:0.0}%) dưới ngưỡng an toàn 15%; rủi ro lỗ nếu chi phí Ads hoặc hoàn tăng nhẹ.");
        }

        weaknesses.Add($"Áp lực hoàn COD {opt.ReturnRatePct:0}% làm hao hụt bình quân {dto.ReturnLossPerOrderVnd:N0}đ/đơn (gồm ship hoàn 28k + Ads trôi).");

        if (offer.WeightKg >= 0.60m)
        {
            weaknesses.Add($"Khối lượng {offer.WeightKg:0.##}kg dễ bị tính cân quy đổi thể tích nếu đi đường hàng không/nhanh.");
        }

        if (offer.Category.Contains("Công nghệ", StringComparison.OrdinalIgnoreCase) ||
            offer.Category.Contains("Livestream", StringComparison.OrdinalIgnoreCase) ||
            offer.Category.Contains("Smart Home", StringComparison.OrdinalIgnoreCase))
        {
            weaknesses.Add("Sản phẩm có linh kiện điện tử/LED cần test QC 100% trước khi giao để tránh đánh giá 1-2 sao.");
        }
        else if (offer.Category.Contains("Mẹ & Bé", StringComparison.OrdinalIgnoreCase) ||
                 offer.Category.Contains("Chăm sóc cá nhân", StringComparison.OrdinalIgnoreCase))
        {
            weaknesses.Add("Nhóm tiếp xúc cơ thể đòi hỏi kiểm chứng vật liệu an toàn (BPA-free / không mùi nhựa) trước khi scale.");
        }
        else if (offer.Category.Contains("Thời trang", StringComparison.OrdinalIgnoreCase))
        {
            weaknesses.Add("Rủi ro lệch màu sắc thực tế so với ảnh xưởng, cần quay video ánh sáng tự nhiên để tránh khách đổi ý.");
        }
        else if (offer.Category.Contains("Cắm trại", StringComparison.OrdinalIgnoreCase) ||
                 offer.Category.Contains("Thể thao", StringComparison.OrdinalIgnoreCase))
        {
            weaknesses.Add("Nhu cầu mang tính mùa vụ/thời điểm, cần kiểm soát tồn kho cuối mùa và độ bền khớp nối.");
        }
        else if (offer.Category.Contains("B2B", StringComparison.OrdinalIgnoreCase) ||
                 offer.Category.Contains("văn phòng", StringComparison.OrdinalIgnoreCase))
        {
            weaknesses.Add("Đơn lẻ giá trị thấp dễ bị ăn mòn bởi phí sàn; cần bán theo combo hoặc hợp đồng lô B2B.");
        }
        else
        {
            weaknesses.Add("Đối thủ trên Shopee/TikTok dễ sao chép hình ảnh; cần đóng hộp riêng hoặc kèm QR hướng dẫn để giữ giá bán.");
        }

        if (offer.Moq >= 20)
        {
            weaknesses.Add($"MOQ từ {offer.Moq} cái đòi hỏi vốn test mẫu ban đầu cao hơn hàng MOQ 1-2 cái.");
        }
        else if (string.Equals(offer.SourcePlatform, "1688", StringComparison.OrdinalIgnoreCase))
        {
            weaknesses.Add("Thời gian nhập hàng từ 1688 mất 5–10 ngày; cần đặt gối đầu trước khi hết tồn kho 14 ngày.");
        }

        dto.Strengths = strengths.Take(4).ToList();
        dto.Weaknesses = weaknesses.Take(4).ToList();
        dto.BestPlatforms = DetermineBestPlatforms(offer, dto);
        dto.PlatformBenchmarks = BuildPlatformBenchmarks(offer, dto, opt);
        dto.MultiAngle = BuildMultiAngleAnalysis(offer, dto, opt);
    }

    public void EnrichCategorySummary(SourcingCategorySummaryDto cat)
    {
        if (CategoryKnowledge.TryGetValue(cat.Category, out var intel))
        {
            cat.Strengths = intel.Strengths.ToList();
            cat.Weaknesses = intel.Weaknesses.ToList();
            cat.BestChannels = intel.BestChannels;
            cat.RecommendedPlaybook = intel.RecommendedPlaybook;
            return;
        }

        cat.Strengths = new()
        {
            $"Tỷ lệ SKU đạt chuẩn biên ròng >=15% đạt {cat.WinnerRatePct:0.0}%.",
            $"Hệ số giá bình quân đạt x{cat.AvgPriceMultiple:0.00} so với giá vốn về tay."
        };
        cat.Weaknesses = new()
        {
            "Cần đối chiếu cân nặng quy đổi và tỷ lệ hoàn COD 15% trước khi chốt nhập lô lớn."
        };
        cat.BestChannels = "TikTok Shop Affiliate + Shopee Search";
        cat.RecommendedPlaybook = "Test 10 mẫu qua line nhanh trong 7 ngày, chỉ gom lô khi biên ròng >=15%.";
    }

    public List<SourcingWorkflowTemplateDto> GetWorkflowTemplates() => new()
    {
        new SourcingWorkflowTemplateDto
        {
            Code = "WF-SRC-01",
            Name = "Săn nguồn 1688 Uy tín ➔ Kiểm định Giá vốn ➔ Test 10 mẫu TikTok (7 ngày)",
            TargetGoal = "Loại bỏ hàng rác/bẫy đỏ trước khi xuống tiền ôm hàng, đo CVR thực tế trong 7 ngày với ngân sách tối thiểu.",
            DurationLabel = "7–10 ngày",
            BestForMode = "retail",
            BestForChannel = "tiktok_affiliate",
            KeyKpis = new() { "Biên ròng >= 15%", "Hệ số giá >= 1.95x", "Trust NCC >= 4.7★", "CVR video test >= 2.2%" },
            DefaultSteps = new()
            {
                new() { StepOrder = 1, Title = "Lọc Xưởng Đầu Trâu / Thực lực trên 1688", OwnerRole = "Sourcing", ActionSummary = "Tìm bằng từ khóa CN chuẩn, lọc shop >= 3 năm, Repeat >= 28%." },
                new() { StepOrder = 2, Title = "Tính Landed Cost & Trừ hao COD 15%", OwnerRole = "Tài chính", ActionSummary = "Kiểm tra cân nặng quy đổi, phí mua hộ 2% và ship hoàn 28.000đ." },
                new() { StepOrder = 3, Title = "Đặt 5–10 mẫu test (Line nhanh 5-7 ngày)", OwnerRole = "Vận hành", ActionSummary = "Kiểm ngoại quan, quay sẵn 3 video hook khác nhau ngay khi mở hộp." },
                new() { StepOrder = 4, Title = "Chạy test TikTok Affiliate / Ads nhỏ 7 ngày", OwnerRole = "Content/Ads", ActionSummary = "Đo CTR, CPA và phản hồi bình luận thực tế trước khi đặt lô." },
                new() { StepOrder = 5, Title = "Ra quyết định Scale Lô hay Cắt lỗ", OwnerRole = "Chủ shop", ActionSummary = "Chỉ gom lô >500kg nếu biên ròng >=15% và tỷ lệ hoàn thực tế <=15%." }
            }
        },
        new SourcingWorkflowTemplateDto
        {
            Code = "WF-SRC-02",
            Name = "Vận hành Đơn Đa kênh (TikTok / Shopee) & Chống bom COD 15%",
            TargetGoal = "Giảm tỷ lệ hoàn COD từ 15% xuống dưới 9%, bảo vệ lãi ròng khỏi ship hoàn 28k và chi phí Ads bị đốt.",
            DurationLabel = "Vận hành hàng ngày",
            BestForMode = "retail",
            BestForChannel = "ads_landing",
            KeyKpis = new() { "Tỷ lệ hoàn COD <= 9%", "Xử lý đơn < 4 giờ", "Tỷ lệ đánh giá >= 4.8★", "Tiết kiệm 10–18k/đơn" },
            DefaultSteps = new()
            {
                new() { StepOrder = 1, Title = "Xác thực đơn COD giá trị cao & lịch sử hoàn", OwnerRole = "CSKH", ActionSummary = "Gọi/nhắn Zalo xác nhận nhanh đơn lần đầu hoặc đơn >300k trong 2h." },
                new() { StepOrder = 2, Title = "QC ngoại quan + Chèn thiệp hướng dẫn/QR", OwnerRole = "Kho đóng gói", ActionSummary = "Test công năng 100%, dán QR video hướng dẫn dùng để giảm khiếu nại." },
                new() { StepOrder = 3, Title = "Đẩy đơn đồng bộ đa sàn & chọn Hãng vận chuyển", OwnerRole = "Vận hành", ActionSummary = "Phân tuyến SPX/GHN/GHTK theo khu vực giao nhanh nhất." },
                new() { StepOrder = 4, Title = "Theo dõi đơn giao thất bại lần 1", OwnerRole = "CSKH", ActionSummary = "Nhắc khách nhận lại hoặc chuyển thời gian giao ngay trong ngày." },
                new() { StepOrder = 5, Title = "Đối soát P&L thực nhận & Thu hồi đánh giá 5★", OwnerRole = "Tài chính", ActionSummary = "Khấu trừ phí sàn, Ads trôi và tự động gửi voucher tái mua." }
            }
        },
        new SourcingWorkflowTemplateDto
        {
            Code = "WF-SRC-03",
            Name = "Ép giá OEM Trắng 1688, Gom cont C/O Form E & Đóng Combo B2B",
            TargetGoal = "Hạ 12–18% giá xuất xưởng và giảm cước từ 30k/kg xuống 16–18k/kg để biến SKU mỏng thành Winner.",
            DurationLabel = "14–21 ngày/lô",
            BestForMode = "bulk",
            BestForChannel = "tiktok_affiliate",
            KeyKpis = new() { "Hạ giá xưởng >= 12%", "Cước <= 18.000đ/kg", "AOV Combo >= 220.000đ", "Biên gộp >= 60%" },
            DefaultSteps = new()
            {
                new() { StepOrder = 1, Title = "Đàm phán WeChat/WangWang bỏ hộp màu lẻ", OwnerRole = "Sourcing", ActionSummary = "Yêu cầu đóng gói bulk/túi OPP giảm thể tích và ép giá theo bậc MOQ." },
                new() { StepOrder = 2, Title = "Đặt in tem/thẻ thương hiệu trắng & Combo 2-3 món", OwnerRole = "Product", ActionSummary = "Biến sản phẩm phổ thông thành bộ giải pháp riêng tránh so giá 1-1." },
                new() { StepOrder = 3, Title = "Gom hàng kho Bằng Tường / Đông Hưng đi Line Cont", OwnerRole = "Logistics", ActionSummary = "Khai thác C/O Form E chính ngạch hoặc ghép lô >500kg." },
                new() { StepOrder = 4, Title = "Kiểm đếm tại kho VN & Chia bộ sẵn (Pre-kitting)", OwnerRole = "Kho tổng", ActionSummary = "Đóng sẵn 50–100 bộ Combo để xuất đơn trong 30 giây." },
                new() { StepOrder = 5, Title = "Chào bán lô B2B & Upsell đơn hàng cũ", OwnerRole = "Sales B2B", ActionSummary = "Chạy báo giá sỉ Zalo/Email cho khách doanh nghiệp hoặc đại lý tỉnh." }
            }
        },
        new SourcingWorkflowTemplateDto
        {
            Code = "WF-SRC-04",
            Name = "Sản xuất Video 9:16, Booking KOC Affiliate 15–25% & Scale Kho Fulfillment HN/HCM",
            TargetGoal = "Nhân bản traffic tự nhiên qua dàn KOC Affiliate & rút ngắn thời gian giao hàng xuống 24h tại 2 đầu cầu.",
            DurationLabel = "14 ngày scale",
            BestForMode = "vn_warehouse",
            BestForChannel = "tiktok_affiliate",
            KeyKpis = new() { "20+ KOC nhận mẫu", "Hoa hồng 15–20%", "Giao nội thành < 24h", "ROAS >= 3.2" },
            DefaultSteps = new()
            {
                new() { StepOrder = 1, Title = "Sinh bộ kịch bản 9:16 + Phụ đề SRT (3 góc Hook)", OwnerRole = "Creative", ActionSummary = "Chuẩn bị sẵn Review 30s, Before/After 20s và So sánh bẫy giá rẻ." },
                new() { StepOrder = 2, Title = "Gửi 20 gói mẫu cho KOC ngách phù hợp", OwnerRole = "Affiliate Lead", ActionSummary = "Lọc KOC có tỷ lệ chốt đơn thật, cài hoa hồng mở rộng 15-20%." },
                new() { StepOrder = 3, Title = "Gom bài video win chạy Spark Ads bồi traffic", OwnerRole = "Performance Ads", ActionSummary = "Chỉ đẩy ngân sách vào các video KOC đạt tỷ lệ giữ chân >25% ở giây thứ 3." },
                new() { StepOrder = 4, Title = "Chia tồn kho Fulfillment 2 miền HN & HCM", OwnerRole = "Supply Chain", ActionSummary = "Giảm thời gian giao xuống 1-2 ngày để hạ tỷ lệ hủy đơn ngang." },
                new() { StepOrder = 5, Title = "Tối ưu Livestream khung giờ vàng & Đẩy SKU vào Kho", OwnerRole = "Livestream", ActionSummary = "Ghim deal combo giờ vàng và chốt lịch tái nhập trước khi hết tồn 14 ngày." }
            }
        }
    };

    public WorkflowSimulateResponse SimulateWorkflow(
        WorkflowSimulateRequest req,
        SupplierOffer offer,
        SupplierOfferEvaluatedDto eval,
        SourcingEvalOptions options)
    {
        var templates = GetWorkflowTemplates();
        var template = templates.FirstOrDefault(t => string.Equals(t.Code, req.WorkflowCode?.Trim(), StringComparison.OrdinalIgnoreCase))
                       ?? templates[0];

        var orders = Math.Clamp(req.MonthlyOrders, 10, 50000);
        var salePrice = eval.TargetSalePriceVnd > 0 ? eval.TargetSalePriceVnd : eval.MarketPriceTikTokVn;
        var deliveredOrders = Math.Round(orders * (1m - options.ReturnRatePct / 100m), 0, MidpointRounding.AwayFromZero);
        var monthlyRevenue = Math.Round(deliveredOrders * salePrice, 0, MidpointRounding.AwayFromZero);
        var monthlyNetProfit = Math.Round(orders * eval.NetProfitVnd, 0, MidpointRounding.AwayFromZero);

        var sampleUnits = template.Code == "WF-SRC-03"
            ? Math.Clamp(Math.Max(offer.Moq, 20), 20, 100)
            : (template.Code == "WF-SRC-04" ? Math.Clamp(Math.Max(offer.Moq, 15), 10, 30) : Math.Clamp(Math.Max(offer.Moq, 10), 5, 20));

        var extraPrepCost = template.Code switch
        {
            "WF-SRC-03" => 1200000m,
            "WF-SRC-04" => 1500000m,
            "WF-SRC-02" => 400000m,
            _ => 500000m
        };
        var sampleBudget = Math.Round(eval.ActiveLandedCostVnd * sampleUnits + extraPrepCost, 0, MidpointRounding.AwayFromZero);

        var breakEvenOrders = eval.NetProfitVnd > 0
            ? Math.Max(1, SafeCeilToInt(sampleBudget / int.MaxValue >= eval.NetProfitVnd ? int.MaxValue : sampleBudget / eval.NetProfitVnd))
            : 0;

        var feeProfile = SourcingCalculatorService.ResolveChannelCostProfile(offer.Category, options.Channel);
        var savingIfReducedReturn = Math.Round(
            orders * (Math.Max(0m, options.ReturnRatePct - 8m) / 100m) * (28000m + salePrice * feeProfile.AdsPct),
            0,
            MidpointRounding.AwayFromZero);

        var bulkUnitSaving = Math.Max(0m, eval.LandedCostRetailVnd - eval.LandedCostBulkVnd);

        var steps = template.Code switch
        {
            "WF-SRC-02" => new List<WorkflowSimulatedStepDto>
            {
                new()
                {
                    StepOrder = 1,
                    Title = "Lọc & Xác nhận đơn COD rủi ro",
                    OwnerRole = "CSKH",
                    ActionSummary = $"Xác nhận qua Zalo/Call cho {Math.Ceiling(orders * 0.25m):0} đơn có dấu hiệu hoàn cao của {offer.SkuCode}.",
                    ComputedMetric = $"Tỷ lệ hoàn đầu vào: {options.ReturnRatePct:0}% (hao {eval.ReturnLossPerOrderVnd:N0}đ/đơn)",
                    StatusTag = options.ReturnRatePct <= 12m ? "Đạt chuẩn" : "Cần siết COD"
                },
                new()
                {
                    StepOrder = 2,
                    Title = "Kiểm tra QC & Đóng gói chống sốc",
                    OwnerRole = "Kho",
                    ActionSummary = $"Dán QR hướng dẫn dùng cho '{offer.ProductName}' ({offer.WeightKg:0.##}kg/đơn).",
                    ComputedMetric = $"Chi phí hoàn 1 đơn bom: 28.000đ ship + Ads trôi",
                    StatusTag = "Đạt chuẩn"
                },
                new()
                {
                    StepOrder = 3,
                    Title = "Phân tuyến vận chuyển đa sàn",
                    OwnerRole = "Vận hành",
                    ActionSummary = $"Đẩy {orders:N0} đơn/tháng qua kênh {FormatChannelLabel(options.Channel)}.",
                    ComputedMetric = $"Giao thành công dự kiến: {deliveredOrders:N0} đơn",
                    StatusTag = "Đạt chuẩn"
                },
                new()
                {
                    StepOrder = 4,
                    Title = "Kéo giảm hoàn về 8% tiết kiệm ngân sách",
                    OwnerRole = "CSKH",
                    ActionSummary = "Nhắn nhắc giao lần 1 + đổi lịch nhận linh hoạt thay vì hoàn hàng ngay.",
                    ComputedMetric = savingIfReducedReturn > 0 ? $"Cứu thêm +{savingIfReducedReturn:N0}đ/tháng" : "Đã ở ngưỡng tối ưu <=8%",
                    StatusTag = savingIfReducedReturn > 0 ? "Cơ hội tăng lãi" : "Đạt chuẩn"
                },
                new()
                {
                    StepOrder = 5,
                    Title = "Chốt P&L cuối tháng theo SKU",
                    OwnerRole = "Tài chính",
                    ActionSummary = "Đối soát doanh thu thực nhận, phí sàn, ship và chi phí Ads.",
                    ComputedMetric = $"Lãi ròng tháng: {monthlyNetProfit:N0}đ ({eval.NetMarginPct:0.0}%)",
                    StatusTag = eval.NetMarginPct >= 15m ? "Đạt chuẩn" : "Cảnh báo"
                }
            },
            "WF-SRC-03" => new List<WorkflowSimulatedStepDto>
            {
                new()
                {
                    StepOrder = 1,
                    Title = "Đàm phán ép giá OEM trắng tại xưởng",
                    OwnerRole = "Sourcing",
                    ActionSummary = $"Liên hệ {offer.SupplierName} ({offer.SupplierRegion}) bằng từ khóa '{offer.SearchKeywordCn}'.",
                    ComputedMetric = $"Giá xưởng: {offer.FactoryPriceCny:0.##}¥ | Giảm lô: -{bulkUnitSaving:N0}đ/sp",
                    StatusTag = bulkUnitSaving > 0 ? "Tiết kiệm lớn" : "Giữ nguyên"
                },
                new()
                {
                    StepOrder = 2,
                    Title = "Đóng gói Combo / In tem thương hiệu",
                    OwnerRole = "Product",
                    ActionSummary = string.IsNullOrWhiteSpace(offer.ComboIdea) ? "Ghép bộ 2-3 phụ kiện nâng AOV." : offer.ComboIdea,
                    ComputedMetric = $"Giá vốn lô dự kiến: {eval.LandedCostBulkVnd:N0}đ/sp",
                    StatusTag = "Đạt chuẩn"
                },
                new()
                {
                    StepOrder = 3,
                    Title = "Gom hàng ghép cont C/O Form E",
                    OwnerRole = "Logistics",
                    ActionSummary = $"Tính trọng lượng lô {sampleUnits}–{orders} sp ({offer.WeightKg * orders:0.#}kg/tháng).",
                    ComputedMetric = $"Vốn đặt lô khởi điểm ({sampleUnits} sp): {sampleBudget:N0}đ",
                    StatusTag = "Đạt chuẩn"
                },
                new()
                {
                    StepOrder = 4,
                    Title = "Khai thác chiến lược giảm giá vốn",
                    OwnerRole = "Supply Chain",
                    ActionSummary = string.IsNullOrWhiteSpace(offer.CostDownStrategy) ? "Bỏ hộp cồng kềnh, đi line chính ngạch." : offer.CostDownStrategy,
                    ComputedMetric = $"Hệ số giá: x{eval.PriceMultiple:0.00} | Hòa vốn: {(breakEvenOrders > 0 ? $"{breakEvenOrders} đơn" : "Không khả thi")}",
                    StatusTag = eval.PriceMultiple >= 1.95m ? "Đạt chuẩn" : "Cần tối ưu"
                },
                new()
                {
                    StepOrder = 5,
                    Title = "Dự phóng P&L quy mô lô hàng tháng",
                    OwnerRole = "Tài chính",
                    ActionSummary = $"Bán {orders:N0} đơn/tháng ở mức giá mục tiêu {salePrice:N0}đ.",
                    ComputedMetric = $"Doanh thu: {monthlyRevenue:N0}đ | Lãi ròng: {monthlyNetProfit:N0}đ",
                    StatusTag = monthlyNetProfit > 0 && eval.NetMarginPct >= 15m ? "Đạt chuẩn" : "Cảnh báo"
                }
            },
            "WF-SRC-04" => new List<WorkflowSimulatedStepDto>
            {
                new()
                {
                    StepOrder = 1,
                    Title = "Sản xuất kịch bản Video 9:16 + Phụ đề SRT",
                    OwnerRole = "Creative",
                    ActionSummary = $"Dựng 3 video review & trước-sau cho '{offer.ProductName}'.",
                    ComputedMetric = $"Giá bán mục tiêu: {salePrice:N0}đ (chênh sàn {eval.MarketGapVnd:N0}đ)",
                    StatusTag = "Đạt chuẩn"
                },
                new()
                {
                    StepOrder = 2,
                    Title = "Booking 15–20 KOC Affiliate",
                    OwnerRole = "Affiliate",
                    ActionSummary = $"Gửi {sampleUnits} mẫu thử tới KOC ngành '{offer.Category}'.",
                    ComputedMetric = $"Ngân sách mẫu + seeding: {sampleBudget:N0}đ",
                    StatusTag = "Đạt chuẩn"
                },
                new()
                {
                    StepOrder = 3,
                    Title = "Chạy Spark Ads khuếch đại video win",
                    OwnerRole = "Ads",
                    ActionSummary = "Bơm ngân sách vào các clip có tỷ lệ xem 3 giây đầu cao nhất.",
                    ComputedMetric = $"Biên ròng đơn vị: {eval.NetMarginPct:0.0}% ({eval.NetProfitVnd:N0}đ/đơn)",
                    StatusTag = eval.NetMarginPct >= 15m ? "Đạt chuẩn" : "Cần tăng giá/combo"
                },
                new()
                {
                    StepOrder = 4,
                    Title = "Đẩy tồn kho Fulfillment HN & HCM",
                    OwnerRole = "Logistics",
                    ActionSummary = "Rút ngắn giao hàng còn 24-48h để hạ hoàn ngang.",
                    ComputedMetric = $"Số đơn hòa vốn chi phí seeding: {(breakEvenOrders > 0 ? $"{breakEvenOrders} đơn" : "Không đạt")}",
                    StatusTag = breakEvenOrders > 0 && breakEvenOrders <= orders ? "Đạt chuẩn" : "Cảnh báo"
                },
                new()
                {
                    StepOrder = 5,
                    Title = "Tổng kết quy mô tháng",
                    OwnerRole = "Chủ shop",
                    ActionSummary = $"Chốt doanh số {orders:N0} đơn/tháng ({deliveredOrders:N0} đơn giao thành công).",
                    ComputedMetric = $"Doanh thu: {monthlyRevenue:N0}đ | Lãi ròng: {monthlyNetProfit:N0}đ",
                    StatusTag = eval.Verdict == "NÊN LÀM" ? "Đạt chuẩn" : "Cần kiểm soát"
                }
            },
            _ => new List<WorkflowSimulatedStepDto>
            {
                new()
                {
                    StepOrder = 1,
                    Title = "Kiểm định hồ sơ nhà cung cấp",
                    OwnerRole = "Sourcing",
                    ActionSummary = $"Xác minh {offer.SupplierName} ({offer.BadgeTier}, {offer.TrustScore:0.0}★, {offer.YearsInBusiness} năm).",
                    ComputedMetric = $"Tỷ lệ mua lại: {offer.RepeatBuyerRatePct:0}% | MOQ: {offer.Moq}",
                    StatusTag = offer.TrustScore >= 4.6m ? "Đạt chuẩn" : "Kiểm kỹ"
                },
                new()
                {
                    StepOrder = 2,
                    Title = "Tính Landed Cost & Trừ hao rủi ro",
                    OwnerRole = "Tài chính",
                    ActionSummary = $"Tỷ giá {options.CnyRate:N0}đ/CNY, chế độ {options.Mode}, hoàn COD {options.ReturnRatePct:0}%.",
                    ComputedMetric = $"Giá vốn: {eval.ActiveLandedCostVnd:N0}đ | Lỗ hoàn/đơn: {eval.ReturnLossPerOrderVnd:N0}đ",
                    StatusTag = eval.IsRedOceanTrap ? "Cảnh báo bẫy đỏ" : "Đạt chuẩn"
                },
                new()
                {
                    StepOrder = 3,
                    Title = "Nhập lô test mẫu 7 ngày",
                    OwnerRole = "Vận hành",
                    ActionSummary = $"Đặt {sampleUnits} mẫu để kiểm tra chất lượng thực tế và quay video test.",
                    ComputedMetric = $"Ngân sách test + quay dựng: {sampleBudget:N0}đ",
                    StatusTag = "Đạt chuẩn"
                },
                new()
                {
                    StepOrder = 4,
                    Title = "Đo điểm hòa vốn trước khi Scale",
                    OwnerRole = "Performance",
                    ActionSummary = $"Chạy test trên kênh {FormatChannelLabel(options.Channel)} ở giá {salePrice:N0}đ.",
                    ComputedMetric = breakEvenOrders > 0 ? $"Hòa vốn mẫu sau {breakEvenOrders} đơn ({eval.NetProfitVnd:N0}đ/đơn)" : "Lãi đơn vị <= 0 (Không hòa vốn)",
                    StatusTag = breakEvenOrders > 0 && breakEvenOrders <= 40 ? "Đạt chuẩn" : "Cảnh báo"
                },
                new()
                {
                    StepOrder = 5,
                    Title = "Dự phóng quy mô 30 ngày",
                    OwnerRole = "Chủ shop",
                    ActionSummary = $"Giả lập {orders:N0} đơn/tháng ({deliveredOrders:N0} đơn thành công sau hoàn).",
                    ComputedMetric = $"Doanh thu: {monthlyRevenue:N0}đ | Lãi ròng: {monthlyNetProfit:N0}đ ({eval.NetMarginPct:0.0}%)",
                    StatusTag = eval.Verdict == "NÊN LÀM" ? "Đạt chuẩn" : (eval.Verdict == "LOẠI" ? "Cảnh báo" : "Cần tối ưu")
                }
            }
        };

        var recommendedAction = eval.IsRedOceanTrap || eval.NetProfitVnd <= 0
            ? $"KHÔNG khuyến nghị chạy đơn lẻ SKU {offer.SkuCode} ở chế độ {options.Mode} (lãi ròng {eval.NetProfitVnd:N0}đ/đơn). Hãy bỏ qua hoặc chuyển sang đóng Combo/Gom cont nếu muốn cứu biên."
            : (eval.Verdict == "NÊN LÀM"
                ? $"Khuyến nghị TRIỂN KHAI NGAY theo {template.Code}: dự toán {sampleBudget:N0}đ cho {sampleUnits} mẫu, hòa vốn sau {breakEvenOrders} đơn; quy mô {orders:N0} đơn/tháng cho lãi ròng {monthlyNetProfit:N0}đ."
                : $"CẦN TỐI ƯU trước khi scale mạnh: hiện biên đạt {eval.NetMarginPct:0.0}%. Chuyển chế độ Lô >500kg (giá vốn {eval.LandedCostBulkVnd:N0}đ) hoặc đóng Combo theo gợi ý để đẩy biên >= 15%.");

        return new WorkflowSimulateResponse
        {
            WorkflowCode = template.Code,
            WorkflowName = template.Name,
            SkuCode = offer.SkuCode,
            ProductName = offer.ProductName,
            Category = offer.Category,
            MonthlyOrders = orders,
            Verdict = eval.Verdict,
            EstimatedSampleBudgetVnd = sampleBudget,
            MonthlyRevenueVnd = monthlyRevenue,
            MonthlyNetProfitVnd = monthlyNetProfit,
            BreakEvenOrders = breakEvenOrders,
            RecommendedAction = recommendedAction,
            OptionsUsed = options,
            Steps = steps
        };
    }

    private static List<string> DetermineBestPlatforms(SupplierOffer offer, SupplierOfferEvaluatedDto dto)
    {
        var list = new List<string>();
        if (dto.PriceMultiple >= 2.2m || offer.Category.Contains("Công nghệ") || offer.Category.Contains("Gia dụng") || offer.Category.Contains("Livestream") || offer.Category.Contains("Decor"))
        {
            list.Add("TikTok Shop Video/Live");
        }
        if (!offer.IsRedOceanTrap)
        {
            list.Add("Shopee Search");
        }
        if (dto.NetMarginPct >= 18m && dto.PriceMultiple >= 2.35m)
        {
            list.Add("Landing Page Ads");
        }
        if (offer.Category.Contains("B2B") || offer.Category.Contains("văn phòng", StringComparison.OrdinalIgnoreCase))
        {
            list.Add("B2B Doanh nghiệp");
        }
        if (list.Count == 0)
        {
            list.Add("Shopee Combo / Xả kho");
        }
        return list.Distinct().ToList();
    }

    private static List<PlatformBenchmarkDto> BuildPlatformBenchmarks(
        SupplierOffer offer,
        SupplierOfferEvaluatedDto dto,
        SourcingEvalOptions opt)
    {
        var base1688 = offer.FactoryPriceCny > 0
            ? Math.Round(offer.FactoryPriceCny * opt.CnyRate, 0, MidpointRounding.AwayFromZero)
            : Math.Round(dto.LandedCostBulkVnd * 0.72m, 0, MidpointRounding.AwayFromZero);

        var taobaoEst = Math.Round(base1688 * 1.28m + Math.Min(12000m, base1688 * 0.35m), 0, MidpointRounding.AwayFromZero);
        var tiktokRetail = offer.MarketPriceTikTokVn > 0 ? offer.MarketPriceTikTokVn : dto.TargetSalePriceVnd;
        var shopeeEst = Math.Round(tiktokRetail * 0.94m, 0, MidpointRounding.AwayFromZero);
        var lazadaEst = Math.Round(tiktokRetail * 0.96m, 0, MidpointRounding.AwayFromZero);
        var vnWholesaleEst = offer.LocalWholesaleVnd > 0
            ? offer.LocalWholesaleVnd
            : Math.Round(Math.Min(dto.LandedCostBulkVnd * 1.24m, Math.Max(dto.LandedCostBulkVnd + 500m, tiktokRetail * 0.78m)), 0, MidpointRounding.AwayFromZero);

        return new List<PlatformBenchmarkDto>
        {
            new()
            {
                PlatformName = "1688 (Xưởng gốc)",
                RoleLabel = "Nguồn nhập sỉ gốc",
                EstimatedPriceVnd = base1688,
                LeadTimeLabel = "5–10 ngày về kho VN",
                TrustLevel = $"{offer.BadgeTier} ({offer.TrustScore:0.0}★)",
                Note = $"MOQ {offer.Moq} cái · Giá về tay lẻ {dto.LandedCostRetailVnd:N0}đ / Lô {dto.LandedCostBulkVnd:N0}đ."
            },
            new()
            {
                PlatformName = "Taobao/Douyin (Bắt trend sớm)",
                RoleLabel = "Test mẫu lẻ & Bắt trend",
                EstimatedPriceVnd = taobaoEst,
                LeadTimeLabel = "4–7 ngày line nhanh",
                TrustLevel = "Kiểm định qua đánh giá thật",
                Note = "Phù hợp đặt 1-3 cái test chất lượng & lấy video tham khảo trước khi sang 1688 đặt sỉ."
            },
            new()
            {
                PlatformName = "TikTok Shop VN (Bán lẻ & Affiliate)",
                RoleLabel = "Kênh xả hàng & Viral Video",
                EstimatedPriceVnd = tiktokRetail,
                LeadTimeLabel = "Giao 1–3 ngày nội địa",
                TrustLevel = dto.PriceMultiple >= 1.95m ? "Dư địa Affiliate tốt" : "Biên mỏng cần combo",
                Note = $"Giá thị trường tham chiếu {tiktokRetail:N0}đ · Mục tiêu của bạn {dto.TargetSalePriceVnd:N0}đ."
            },
            new()
            {
                PlatformName = "Shopee VN (Tìm kiếm nhu cầu)",
                RoleLabel = "Đo giá sàn & Traffic tự nhiên",
                EstimatedPriceVnd = shopeeEst,
                LeadTimeLabel = "Giao 1–4 ngày nội địa",
                TrustLevel = offer.IsRedOceanTrap ? "Cạnh tranh giá khốc liệt" : "Ổn định tìm kiếm chủ động",
                Note = "Phí 2026 gồm hoa hồng ngành + 6% giao dịch + 3.000đ hạ tầng + 2.000đ PiShip; nên bán combo 2-3 món."
            },
            new()
            {
                PlatformName = "Lazada VN (LazMall / Freeship Max)",
                RoleLabel = "Kênh đa dạng hóa & LazMall",
                EstimatedPriceVnd = lazadaEst,
                LeadTimeLabel = "Giao 1–4 ngày nội địa",
                TrustLevel = "Phí cố định 3.3–4.4% (Shop thường)",
                Note = "Shop mới miễn 0% phí cố định 90 ngày đầu; tổng phí với Freeship Max ~18–27%."
            },
            new()
            {
                PlatformName = "Tổng kho VN (Giao 24h)",
                RoleLabel = "Đệm tồn kho & Chống đứt hàng",
                EstimatedPriceVnd = vnWholesaleEst,
                LeadTimeLabel = "Giao ngay 24–48 giờ",
                TrustLevel = offer.LocalWholesaleVnd > 0 ? "Có sẵn kho sỉ VN" : "Ước tính nhập sỉ nội địa",
                Note = "Dùng khi đơn tăng đột biến chờ hàng cont TQ về hoặc né rủi ro cước thể tích tiểu ngạch."
            }
        };
    }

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

    public SourcingSummaryResponse BuildSummary(IReadOnlyList<SupplierOfferEvaluatedDto> evaluated)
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
                EnrichCategorySummary(catDto);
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

    private static string FormatChannelLabel(string channel) => channel switch
    {
        "ads_landing" => "Landing Page Ads (Phí 2% + Ads 26%)",
        "shopee_search" => "Shopee Search 2026 (Ngành + 6% GD + 3k hạ tầng + 2k PiShip + 12% Ads/Voucher)",
        _ => "TikTok Shop Affiliate 2026 (Ngành + 6% GD + 3k xử lý + 18% KOC/Ads)"
    };

    private static string Truncate(string value, int maxLen)
        => value.Length <= maxLen ? value : $"{value[..maxLen].TrimEnd()}...";

    private static int SafeCeilToInt(decimal value)
    {
        if (value <= 0m) return 0;
        if (value >= int.MaxValue) return int.MaxValue;
        return (int)Math.Ceiling(value);
    }
}
