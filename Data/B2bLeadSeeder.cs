using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Data;

/// <summary>
/// Khởi tạo 32 doanh nghiệp B2B mẫu đa ngành (6 ngành trọng điểm × 8 tỉnh/thành) theo chuẩn danh bạ doanh nghiệp công khai (không chứa PII cá nhân, tuân thủ NĐ 13/2023).
/// </summary>
public static class B2bLeadSeeder
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static async Task SeedAsync(AppDbContext db)
    {
        if (await db.B2bLeads.AnyAsync())
        {
            return;
        }

        var now = DateTime.UtcNow;

        var leads = new List<B2bLead>
        {
            // ── 1. Ô tô & Đại lý (6 DN) ─────────────────────────────────────
            Make(
                "Công ty CP Ô tô Đại Việt Thủ Đô", "0108451209", "Ô tô & Đại lý", "Hà Nội",
                "Số 482 Phạm Văn Đồng, Bắc Từ Liêm, Hà Nội", "https://otodaiviet.vn", "sales@otodaiviet.vn", "1900 636 482",
                "Enterprise 200+", "Cổng MST Công khai", 92, "Hot",
                new[] { "Chưa đồng bộ DMS đại lý & tồn xe", "Chưa có đặt lịch xưởng dịch vụ online", "Chưa tích hợp HĐĐT TT78 tự động từ xưởng" },
                new[] { "MiniDMS", "MiniService", "MiniBooking", "QinvoiceLite", "MiniCSKH" },
                240_000_000m,
                "Đề xuất combo MiniDMS + MiniService + MiniBooking đồng bộ showroom 3S, nhắc lịch bảo dưỡng định kỳ tự động và xuất HĐĐT TT78 ngay tại quầy cố vấn dịch vụ.",
                "quoted", "Đã demo cho phòng CNTT & Giám đốc dịch vụ, chờ chốt gói 2 chi nhánh.", true, "MiniDMS",
                now.AddDays(-2), now.AddDays(-18), now.AddDays(-2)),

            Make(
                "Công ty TNHH Ô tô Sài Gòn Nam Phát", "0315289041", "Ô tô & Đại lý", "TP.HCM",
                "789 Nguyễn Văn Linh, Quận 7, TP.HCM", "https://saigonnamphat-auto.vn", "contact@saigonnamphat-auto.vn", "028 3775 8899",
                "Mid 50-200", "Google Maps Places", 86, "Hot",
                new[] { "Chưa có CSKH đa kênh (Zalo/Hotline/Email)", "Chưa có hợp đồng mua bán xe điện tử", "Theo dõi kho phụ tùng rời rạc bằng Excel" },
                new[] { "MiniCSKH", "MiniContract", "MiniWMS", "MiniService" },
                145_000_000m,
                "Giảm 40% thời gian xử lý khiếu nại và bảo dưỡng bằng MiniCSKH + MiniService, ký hợp đồng đặt cọc xe từ xa bằng MiniContract.",
                "consulting", "Đang chạy thử bản demo MiniCSKH và quy trình phiếu sửa chữa.", true, "MiniCSKH",
                now.AddDays(-3), now.AddDays(-15), now.AddDays(-3)),

            Make(
                "Công ty CP Xe Thương Mại Miền Trung", "0401928374", "Ô tô & Đại lý", "Đà Nẵng",
                "Lô 12 Quốc lộ 1A, Hòa Vang, Đà Nẵng", "https://xethuongmaimientrung.vn", "kinhdoanh@xethuongmaimientrung.vn", "0236 3682 118",
                "Mid 50-200", "Cổng MST Công khai", 79, "Hot",
                new[] { "Chưa quản lý bảo hành điện tử theo số khung VIN", "Chưa có HĐĐT TT78 tách phụ tùng & công thợ" },
                new[] { "MiniDMS", "MiniService", "QinvoiceLite" },
                115_000_000m,
                "Chuẩn hóa quản lý đại lý xe tải/xe ben theo số VIN và tự động xuất hóa đơn TT78 tách dịch vụ - phụ tùng.",
                "contacted", "Đã gửi hồ sơ năng lực VinaCore Auto Suite qua email công khai.", false, "",
                now.AddDays(-4), now.AddDays(-12), now.AddDays(-4)),

            Make(
                "Công ty TNHH Phụ tùng & Chăm sóc Xe Cảng Biển", "0201784512", "Ô tô & Đại lý", "Hải Phòng",
                "215 Lê Thánh Tông, Ngô Quyền, Hải Phòng", "https://phutungcangbien.vn", "info@phutungcangbien.vn", "0225 3854 220",
                "SME 10-50", "Google Maps Places", 71, "Warm",
                new[] { "Chưa có tem truy xuất phụ tùng chính hãng", "Chưa có quản lý kho mã vạch & lịch hẹn cầu nâng" },
                new[] { "MiniStamp", "MiniWMS", "MiniBooking" },
                62_000_000m,
                "Dán tem QR MiniStamp cho phụ tùng nhập khẩu, quản lý tồn kho mã vạch MiniWMS và đặt lịch bảo dưỡng nhanh.",
                "new", "Gara lớn có 12 cầu nâng, phản hồi tốt trên Google Maps.", false, "",
                null, now.AddDays(-9), now.AddDays(-9)),

            Make(
                "Công ty CP Dịch vụ Ô tô Bình Dương Xanh", "3702654198", "Ô tô & Đại lý", "Bình Dương",
                "Đại lộ Bình Dương, Thuận An, Bình Dương", "https://otobinhduongxanh.vn", "sales@otobinhduongxanh.vn", "0274 3789 555",
                "Mid 50-200", "Danh bạ DN B2B", 84, "Hot",
                new[] { "Chưa có hệ thống CSKH nhắc đăng kiểm/bảo hiểm", "Chưa tự động đồng bộ kế toán công nợ đại lý" },
                new[] { "MiniCSKH", "MiniDMS", "MiniAccounting" },
                132_000_000m,
                "Tăng 30% tỷ lệ khách quay lại bảo dưỡng định kỳ nhờ kịch bản nhắc lịch tự động trên MiniCSKH nối liền kế toán MiniAccounting.",
                "won", "Đã ký hợp đồng triển khai gói 12 tháng VinaCore Auto.", true, "MiniCSKH, MiniDMS",
                now.AddDays(-1), now.AddDays(-25), now.AddDays(-1)),

            Make(
                "Công ty TNHH Garage & Cứu hộ Đồng Nai 247", "3603419822", "Ô tô & Đại lý", "Đồng Nai",
                "Số 88 Xa lộ Hà Nội, Biên Hòa, Đồng Nai", "", "support@cuuhodongnai247.vn", "0251 3992 247",
                "SME 10-50", "Google Maps Places", 52, "Cold",
                new[] { "Chưa có đặt lịch & điều phối xe cứu hộ", "Chưa xuất HĐĐT TT78 nhanh cho khách doanh nghiệp" },
                new[] { "MiniBooking", "QinvoiceLite" },
                38_000_000m,
                "Gói gọn nhẹ khởi đầu gồm đặt lịch cứu hộ MiniBooking và hóa đơn điện tử QinvoiceLite giá SME.",
                "new", "Quy mô nhỏ, ưu tiên gửi email giới thiệu gói SME.", false, "",
                null, now.AddDays(-6), now.AddDays(-6)),

            // ── 2. Nội thất & VLXD (5 DN) ───────────────────────────────────
            Make(
                "Công ty CP Nội thất Gỗ Việt Trường Thịnh", "0107934125", "Nội thất & VLXD", "Hà Nội",
                "KCN Thạch Thất, Quốc Oai, Hà Nội", "https://goviettruongthinh.vn", "sales@goviettruongthinh.vn", "1900 558 839",
                "Enterprise 200+", "Cổng MST Công khai", 89, "Hot",
                new[] { "Chưa có quản lý hợp đồng thi công theo tiến độ", "Chưa có kho ván/phụ kiện & định mức BOM", "Chưa có bảo hành QR cho sản phẩm nội thất" },
                new[] { "MiniContract", "MiniWMS", "MiniStamp", "MiniAccounting", "QinvoiceLite" },
                210_000_000m,
                "Số hóa trọn quy trình từ báo giá - ký hợp đồng thi công MiniContract đến xuất kho định mức MiniWMS và bảo hành tem QR MiniStamp.",
                "quoted", "Đã gửi báo giá bản Enterprise, đang thương thảo lịch đào tạo xưởng.", true, "MiniCSKH",
                now.AddDays(-2), now.AddDays(-16), now.AddDays(-2)),

            Make(
                "Công ty TNHH Vật liệu Xây dựng Tân Á Châu", "0314118762", "Nội thất & VLXD", "TP.HCM",
                "1240 Quốc lộ 13, Thủ Đức, TP.HCM", "https://vlxdtanachau.vn", "contact@vlxdtanachau.vn", "028 3726 4411",
                "Mid 50-200", "Danh bạ DN B2B", 81, "Hot",
                new[] { "Chưa kiểm soát công nợ đại lý cấp 1-2", "Chưa tự động xuất HĐĐT TT78 cho đơn giao công trình" },
                new[] { "MiniDMS", "MiniAccounting", "QinvoiceLite", "MiniWMS" },
                155_000_000m,
                "Quản lý hệ thống 60+ đại lý gạch ốp lát & thiết bị vệ sinh bằng MiniDMS, chốt công nợ tự động và xuất HĐĐT TT78 ngay khi giao hàng.",
                "consulting", "Đang đối chiếu mẫu bảng giá chiết khấu đại lý.", false, "",
                now.AddDays(-5), now.AddDays(-14), now.AddDays(-5)),

            Make(
                "Công ty CP Đá Ốp Lát & Kiến trúc Sông Hàn", "0402045618", "Nội thất & VLXD", "Đà Nẵng",
                "KCN Hòa Khánh, Liên Chiểu, Đà Nẵng", "https://daoplatsonghan.vn", "kinhdoanh@daoplatsonghan.vn", "0236 3738 990",
                "Mid 50-200", "Cổng MST Công khai", 74, "Warm",
                new[] { "Chưa có truy xuất lô đá nhập khẩu & C/O", "Chưa có hợp đồng điện tử ký với nhà thầu" },
                new[] { "MiniTrace", "MiniContract", "MiniWMS" },
                98_000_000m,
                "Truy xuất mã lô đá tự nhiên theo container bằng MiniTrace và rút ngắn vòng ký hợp đồng nhà thầu bằng MiniContract.",
                "contacted", "Đã gọi tổng đài công ty và gửi brochure giải pháp VLXD.", false, "",
                now.AddDays(-6), now.AddDays(-11), now.AddDays(-6)),

            Make(
                "Công ty TNHH Thiết bị Vệ sinh & Đèn Nam Bộ", "1801592301", "Nội thất & VLXD", "Cần Thơ",
                "312 Cách Mạng Tháng 8, Bình Thủy, Cần Thơ", "https://thietbivesinhnambo.vn", "info@thietbivesinhnambo.vn", "0292 3881 772",
                "SME 10-50", "Google Maps Places", 66, "Warm",
                new[] { "Chưa có CSKH đa kênh cho khách công trình", "Chưa quản lý tồn kho đa showroom" },
                new[] { "MiniCSKH", "MiniWMS", "QinvoiceLite" },
                68_000_000m,
                "Đồng bộ tồn kho 3 showroom Cần Thơ - Long Xuyên bằng MiniWMS và chăm sóc khách thợ/chủ nhà qua MiniCSKH.",
                "new", "Chuỗi 3 showroom VLXD lớn tại Tây Nam Bộ.", false, "",
                null, now.AddDays(-8), now.AddDays(-8)),

            Make(
                "Công ty TNHH Sơn & Chống thấm Kinh Bắc", "2301128490", "Nội thất & VLXD", "Bắc Ninh",
                "CCN Võ Cường, TP. Bắc Ninh, Bắc Ninh", "https://sonkinhbac.vn", "sales@sonkinhbac.vn", "0222 3829 661",
                "SME 10-50", "Danh bạ DN B2B", 59, "Warm",
                new[] { "Chưa có tem chống giả & tích điểm thợ sơn", "Chưa có quản lý đại lý phân phối cấp tỉnh" },
                new[] { "MiniStamp", "MiniDMS" },
                58_000_000m,
                "Chống hàng nhái thùng sơn và tích điểm đại lý/thợ thi công bằng tem QR MiniStamp nối MiniDMS.",
                "new", "Có mạng lưới đại lý Bắc Ninh - Bắc Giang.", false, "",
                null, now.AddDays(-7), now.AddDays(-7)),

            // ── 3. Sản xuất & Kho vận (6 DN) ────────────────────────────────
            Make(
                "Công ty CP Bao bì & Nhựa Kỹ thuật VSIP", "3702198345", "Sản xuất & Kho vận", "Bình Dương",
                "Đường số 8, KCN VSIP 1, Thuận An, Bình Dương", "https://baobivsip.vn", "contact@baobivsip.vn", "0274 3765 228",
                "Enterprise 200+", "Cổng MST Công khai", 94, "Hot",
                new[] { "Chưa có quản lý kho nguyên liệu - thành phẩm theo lô FEFO", "Chưa có truy xuất nguồn gốc chuẩn xuất khẩu", "Chưa tự động chấm công & tính lương ca kíp 300 CN" },
                new[] { "MiniWMS", "MiniTrace", "MiniHR", "MiniAccounting", "QinvoiceLite" },
                285_000_000m,
                "Bộ tứ VinaCore Manufacturing (MiniWMS + MiniTrace + MiniHR + MiniAccounting) giải quyết triệt để kiểm kê lô, truy xuất khách hàng FDI và tính lương 3 ca.",
                "quoted", "Giám đốc vận hành đánh giá cao demo truy xuất QR lô hàng.", true, "MiniCSKH",
                now.AddDays(-1), now.AddDays(-20), now.AddDays(-1)),

            Make(
                "Công ty TNHH Cơ khí Chính xác Thăng Long Tech", "0109123764", "Sản xuất & Kho vận", "Hà Nội",
                "Lô B4 KCN Quang Minh, Mê Linh, Hà Nội", "https://cokhithanglongtech.vn", "sales@cokhithanglongtech.vn", "024 3886 5510",
                "Mid 50-200", "Cổng MST Công khai", 85, "Hot",
                new[] { "Chưa có quản lý kho linh kiện CNC & cấp phát vật tư", "Chưa có hợp đồng gia công điện tử & chấm công xưởng" },
                new[] { "MiniWMS", "MiniHR", "MiniContract", "QinvoiceLite" },
                148_000_000m,
                "Kiểm soát hao hụt phôi thép/dao cụ bằng MiniWMS và số hóa chấm công - tăng ca xưởng cơ khí trên MiniHR.",
                "consulting", "Đang khảo sát quy trình xuất kho linh kiện theo lệnh sản xuất.", false, "",
                now.AddDays(-3), now.AddDays(-13), now.AddDays(-3)),

            Make(
                "Công ty CP Linh kiện Điện tử Quế Võ", "2301049821", "Sản xuất & Kho vận", "Bắc Ninh",
                "KCN Quế Võ mở rộng, Bắc Ninh", "https://linhkienquevo.vn", "info@linhkienquevo.vn", "0222 3634 888",
                "Enterprise 200+", "Cổng MST Công khai", 90, "Hot",
                new[] { "Chưa có truy xuất serial linh kiện theo lot SMT", "Chưa có quản lý nhân sự & tuyển dụng thời vụ tập trung" },
                new[] { "MiniTrace", "MiniWMS", "MiniHR", "MiniStamp" },
                260_000_000m,
                "Đáp ứng audit nhà cung cấp cấp 2 cho đối tác Hàn/Nhật nhờ truy xuất serial MiniTrace và quản trị ca kíp MiniHR.",
                "contacted", "Đã kết nối phòng mua hàng & IT nhà máy.", false, "",
                now.AddDays(-4), now.AddDays(-10), now.AddDays(-4)),

            Make(
                "Công ty TNHH Chế biến Nông sản Mekong Export", "1801420987", "Sản xuất & Kho vận", "Cần Thơ",
                "KCN Trà Nóc 2, Ô Môn, Cần Thơ", "https://mekongexport.vn", "export@mekongexport.vn", "0292 3842 190",
                "Mid 50-200", "Danh bạ DN B2B", 82, "Hot",
                new[] { "Chưa có tem truy xuất vùng trồng & lô đóng gói", "Chưa đồng bộ kho lạnh & chứng từ C/O xuất khẩu" },
                new[] { "MiniTrace", "MiniStamp", "MiniWMS", "MiniOrigin" },
                162_000_000m,
                "Tích hợp MiniTrace + MiniOrigin + MiniStamp giúp truy xuất minh bạch từ vùng trồng đến thùng xuất khẩu EU/Nhật.",
                "won", "Đã chốt gói chuẩn hóa truy xuất cho 2 dây chuyền đóng gói.", true, "MiniCSKH",
                now.AddDays(-2), now.AddDays(-22), now.AddDays(-2)),

            Make(
                "Công ty CP Thép & Kết cấu Amata Biên Hòa", "3602987412", "Sản xuất & Kho vận", "Đồng Nai",
                "KCN Amata, TP. Biên Hòa, Đồng Nai", "https://thepamata.vn", "sales@thepamata.vn", "0251 3936 774",
                "Enterprise 200+", "Cổng MST Công khai", 87, "Hot",
                new[] { "Chưa có quản lý kho cuộn thép theo trọng lượng & chứng chỉ CO/CQ", "Chưa tự động hóa HĐĐT TT78 cho đơn hàng dự án" },
                new[] { "MiniWMS", "QinvoiceLite", "MiniAccounting", "MiniContract" },
                225_000_000m,
                "Quản lý kho thép 2 đơn vị tính (cuộn/tấn) trên MiniWMS, đính kèm CO/CQ và tự động xuất HĐĐT QinvoiceLite.",
                "new", "Doanh nghiệp thép quy mô lớn tại KCN Amata.", false, "",
                null, now.AddDays(-5), now.AddDays(-5)),

            Make(
                "Công ty TNHH Dệt may & Phụ liệu An Dương", "0201934510", "Sản xuất & Kho vận", "Hải Phòng",
                "KCN Nomura, An Dương, Hải Phòng", "https://detmayanduong.vn", "contact@detmayanduong.vn", "0225 3743 219",
                "Mid 50-200", "Danh bạ DN B2B", 68, "Warm",
                new[] { "Chưa có chấm công tổ chuyền & tính lương sản phẩm", "Chưa quản lý kho vải cây theo mã màu" },
                new[] { "MiniHR", "MiniWMS" },
                92_000_000m,
                "Giảm 70% sai sót tính lương sản phẩm tổ chuyền bằng MiniHR và quản lý tồn vải cây trên MiniWMS.",
                "new", "Phù hợp tư vấn gói MiniHR + MiniWMS.", false, "",
                null, now.AddDays(-11), now.AddDays(-11)),

            // ── 4. Bán lẻ & F&B (5 DN) ──────────────────────────────────────
            Make(
                "Công ty CP Chuỗi Cà phê & Bánh Phố Cổ", "0108843219", "Bán lẻ & F&B", "Hà Nội",
                "Số 68 Tràng Thi, Hoàn Kiếm, Hà Nội", "https://caphephoco.vn", "contact@caphephoco.vn", "1900 633 868",
                "Mid 50-200", "Google Maps Places", 84, "Hot",
                new[] { "Chưa có HĐĐT TT78 khởi tạo từ máy tính tiền", "Chưa có CSKH tích điểm đa chi nhánh", "Chưa đồng bộ kho bếp trung tâm & 14 cửa hàng" },
                new[] { "QinvoiceLite", "MiniCSKH", "MiniWMS", "MiniHR" },
                138_000_000m,
                "Đáp ứng ngay yêu cầu HĐĐT máy tính tiền theo NĐ 70/2025 với QinvoiceLite, nối liền kho bếp trung tâm MiniWMS và hội viên MiniCSKH.",
                "consulting", "Chuỗi 14 cửa hàng cần gấp giải pháp HĐĐT máy tính tiền.", true, "MiniCSKH",
                now.AddDays(-2), now.AddDays(-14), now.AddDays(-2)),

            Make(
                "Công ty TNHH Hệ thống Siêu thị Thực phẩm Sạch Xanh Mart", "0316094281", "Bán lẻ & F&B", "TP.HCM",
                "245 Phan Xích Long, Phú Nhuận, TP.HCM", "https://xanhmart.vn", "sales@xanhmart.vn", "1800 6628",
                "Enterprise 200+", "Google Maps Places", 91, "Hot",
                new[] { "Chưa có cảnh báo cận date theo lô tại 22 cửa hàng", "Chưa có tem truy xuất nông sản sạch QR", "Chưa hợp nhất báo cáo kế toán chuỗi" },
                new[] { "MiniWMS", "MiniTrace", "MiniStamp", "QinvoiceLite", "MiniAccounting" },
                245_000_000m,
                "Cắt giảm 35% hủy hàng cận date bằng MiniWMS FEFO, tăng niềm tin khách bằng tem QR MiniTrace và tự động hóa HĐĐT TT78.",
                "quoted", "Đang rà soát checklist tích hợp POS hiện hữu với QinvoiceLite & MiniWMS.", true, "MiniCSKH",
                now.AddDays(-1), now.AddDays(-19), now.AddDays(-1)),

            Make(
                "Công ty TNHH Chuỗi Nhà hàng Hải sản Biển Đông", "0401872341", "Bán lẻ & F&B", "Đà Nẵng",
                "Lô 5 Võ Nguyên Giáp, Sơn Trà, Đà Nẵng", "https://haisanbiendongdn.vn", "booking@haisanbiendongdn.vn", "0236 3941 668",
                "Mid 50-200", "Google Maps Places", 78, "Hot",
                new[] { "Chưa có đặt bàn đoàn du lịch & xác nhận tự động", "Chưa xuất HĐĐT nhanh cho khách đoàn công ty" },
                new[] { "MiniBooking", "QinvoiceLite", "MiniCSKH" },
                96_000_000m,
                "Tối ưu đặt bàn khách đoàn/tour bằng MiniBooking, xuất HĐĐT TT78 ngay tại bàn bằng QinvoiceLite và chăm sóc công ty lữ hành trên MiniCSKH.",
                "contacted", "Đã gửi kịch bản đặt bàn & xuất hóa đơn tự động.", false, "",
                now.AddDays(-5), now.AddDays(-12), now.AddDays(-5)),

            Make(
                "Công ty CP Dược mỹ phẩm & Chuỗi Cửa hàng Sức khỏe An Tâm", "0315829104", "Bán lẻ & F&B", "TP.HCM",
                "118 Cộng Hòa, Tân Bình, TP.HCM", "https://antamhealth.vn", "info@antamhealth.vn", "1900 2828",
                "Mid 50-200", "Danh bạ DN B2B", 76, "Warm",
                new[] { "Chưa có CSKH nhắc lịch mua lại thực phẩm chức năng", "Chưa có tem chống giả bảo vệ thương hiệu" },
                new[] { "MiniCSKH", "MiniStamp", "QinvoiceLite" },
                110_000_000m,
                "Tăng doanh thu mua lặp lại 25% nhờ MiniCSKH nhắc chu kỳ sử dụng và bảo vệ hàng chính hãng bằng MiniStamp.",
                "new", "Chuỗi 9 điểm bán tại TP.HCM & Bình Dương.", false, "",
                null, now.AddDays(-7), now.AddDays(-7)),

            Make(
                "Công ty TNHH Đồ uống & Trà sữa Miền Tây Fresh", "1801645092", "Bán lẻ & F&B", "Cần Thơ",
                "92 Đường 30/4, Ninh Kiều, Cần Thơ", "", "contact@mientayfresh.vn", "0292 3732 410",
                "SME 10-50", "Google Maps Places", 49, "Cold",
                new[] { "Chưa quản lý ca nhân viên part-time", "Chưa xuất HĐĐT máy tính tiền" },
                new[] { "MiniHR", "QinvoiceLite" },
                35_000_000m,
                "Gói F&B tinh gọn giúp xếp ca nhân viên bán thời gian trên MiniHR và xuất HĐĐT máy tính tiền QinvoiceLite.",
                "lost", "Tạm hoãn do đang sửa sang chi nhánh mới, hẹn liên hệ lại quý sau.", false, "",
                now.AddDays(-10), now.AddDays(-24), now.AddDays(-10)),

            // ── 5. Logistics & XNK (5 DN) ───────────────────────────────────
            Make(
                "Công ty CP Giao nhận & Kho vận Cảng Đình Vũ", "0201658923", "Logistics & XNK", "Hải Phòng",
                "Khu Kinh tế Đình Vũ, Hải An, Hải Phòng", "https://dinhvulogistics.vn", "sales@dinhvulogistics.vn", "0225 3979 555",
                "Enterprise 200+", "Cổng MST Công khai", 93, "Hot",
                new[] { "Chưa có cổng tra cứu lô hàng & chứng từ C/O khách hàng", "Chưa tự động hóa đối soát phí local charge & HĐĐT", "Chưa quản lý kho CFS theo vị trí pallet" },
                new[] { "MiniWMS", "MiniOrigin", "QinvoiceLite", "MiniAccounting", "MiniContract" },
                270_000_000m,
                "Số hóa kho CFS & hồ sơ C/O bằng MiniWMS + MiniOrigin, xuất HĐĐT TT78 hàng loạt theo bảng kê debit note qua QinvoiceLite.",
                "quoted", "Đang review hợp đồng SLA và phương án triển khai 2 kho Đình Vũ.", true, "MiniDMS",
                now.AddDays(-1), now.AddDays(-17), now.AddDays(-1)),

            Make(
                "Công ty TNHH Logistics Xuyên Á Tân Cảng", "0314782915", "Logistics & XNK", "TP.HCM",
                "450 Nguyễn Thị Định, TP. Thủ Đức, TP.HCM", "https://xuyenalogistics.vn", "contact@xuyenalogistics.vn", "028 3742 8866",
                "Mid 50-200", "Cổng MST Công khai", 86, "Hot",
                new[] { "Chưa có hợp đồng dịch vụ vận tải điện tử", "Chưa có CSKH xử lý ticket chậm tàu/thông quan" },
                new[] { "MiniContract", "MiniCSKH", "QinvoiceLite", "MiniOrigin" },
                158_000_000m,
                "Quản lý tập trung ticket khiếu nại lô hàng trên MiniCSKH, ký hợp đồng vận tải nhanh qua MiniContract và xuất hóa đơn cước TT78.",
                "consulting", "Đang kiểm thử luồng tạo ticket từ email khách hàng XNK.", true, "MiniCSKH",
                now.AddDays(-3), now.AddDays(-15), now.AddDays(-3)),

            Make(
                "Công ty CP Vận tải Đa phương thức Cửa Khẩu Việt", "0108192045", "Logistics & XNK", "Hà Nội",
                "Tòa nhà RiverSide, Long Biên, Hà Nội", "https://cuakhauviet-trans.vn", "info@cuakhauviet-trans.vn", "024 3675 9090",
                "Mid 50-200", "Danh bạ DN B2B", 80, "Hot",
                new[] { "Chưa đồng bộ chứng từ C/O Form E tuyến Trung - Việt", "Chưa có đối soát công nợ nhà xe & khách chủ hàng" },
                new[] { "MiniOrigin", "MiniAccounting", "MiniWMS" },
                135_000_000m,
                "Chuẩn hóa hồ sơ chính ngạch C/O Form E bằng MiniOrigin và khóa chặt công nợ nhà xe - chủ hàng trên MiniAccounting.",
                "contacted", "Đã gửi demo luồng đối soát C/O tuyến Hữu Nghị - Hà Nội.", false, "",
                now.AddDays(-4), now.AddDays(-11), now.AddDays(-4)),

            Make(
                "Công ty TNHH Kho lạnh & Phân phối Miền Đông", "3603129845", "Logistics & XNK", "Đồng Nai",
                "KCN Long Bình, Biên Hòa, Đồng Nai", "https://kholanhmiendong.vn", "sales@kholanhmiendong.vn", "0251 3891 440",
                "Mid 50-200", "Cổng MST Công khai", 75, "Warm",
                new[] { "Chưa quản lý kho lạnh theo nhiệt độ & thời gian lưu bãi", "Chưa có hóa đơn phí lưu kho định kỳ tự động" },
                new[] { "MiniWMS", "QinvoiceLite", "MiniContract" },
                118_000_000m,
                "Tự động tính phí lưu kho lạnh theo pallet/ngày trên MiniWMS và phát hành HĐĐT TT78 định kỳ cuối tháng qua QinvoiceLite.",
                "new", "Kho lạnh 8.000 pallet phục vụ khu vực Đồng Nai - Bình Dương.", false, "",
                null, now.AddDays(-6), now.AddDays(-6)),

            Make(
                "Công ty TNHH Xuất nhập khẩu Thủy sản Tây Đô", "1801518274", "Logistics & XNK", "Cần Thơ",
                "KCN Hưng Phú 1, Cái Răng, Cần Thơ", "https://xnkthuysantaydo.vn", "export@xnkthuysantaydo.vn", "0292 3918 332",
                "SME 10-50", "Danh bạ DN B2B", 64, "Warm",
                new[] { "Chưa có truy xuất lô hàng thủy sản theo mã QR", "Chưa có lưu trữ hợp đồng ngoại thương tập trung" },
                new[] { "MiniTrace", "MiniContract", "MiniOrigin" },
                76_000_000m,
                "Gói xuất khẩu gọn gồm MiniTrace + MiniOrigin giúp sẵn sàng hồ sơ truy xuất và quản lý Sales Contract tập trung.",
                "new", "Doanh nghiệp xuất khẩu thủy sản sang Hàn Quốc & ASEAN.", false, "",
                null, now.AddDays(-9), now.AddDays(-9)),

            // ── 6. Thương mại & Dịch vụ B2B (5 DN) ──────────────────────────
            Make(
                "Công ty CP Phân phối Thiết bị Công nghiệp An Phát", "0107625418", "Thương mại & Dịch vụ B2B", "Hà Nội",
                "KĐT Mỹ Đình 2, Nam Từ Liêm, Hà Nội", "https://thietbicongnghiepanphat.vn", "sales@thietbicongnghiepanphat.vn", "024 3787 6622",
                "Mid 50-200", "Cổng MST Công khai", 83, "Hot",
                new[] { "Chưa có quản lý bảo trì & bảo hành thiết bị sau bán", "Chưa có hợp đồng nguyên tắc B2B ký số", "Chưa đồng bộ đội sales B2B & chăm sóc khách hàng" },
                new[] { "MiniService", "MiniContract", "MiniCSKH", "QinvoiceLite" },
                142_000_000m,
                "Nâng cao trải nghiệm khách nhà máy bằng cổng tiếp nhận yêu cầu bảo trì MiniService, ký hợp đồng điện tử MiniContract và chăm sóc sau bán MiniCSKH.",
                "won", "Đã ký hợp đồng triển khai cho 45 nhân sự sales & kỹ thuật.", true, "MiniCSKH, MiniDMS",
                now.AddDays(-1), now.AddDays(-28), now.AddDays(-1)),

            Make(
                "Công ty TNHH Dịch vụ Kỹ thuật & Bảo trì Cao ốc Sài Gòn", "0315472890", "Thương mại & Dịch vụ B2B", "TP.HCM",
                "190 Điện Biên Phủ, Bình Thạnh, TP.HCM", "https://baotricaoocsg.vn", "contact@baotricaoocsg.vn", "028 3899 5412",
                "Enterprise 200+", "Danh bạ DN B2B", 88, "Hot",
                new[] { "Chưa có điều phối kỹ thuật viên bảo trì theo SLA", "Chưa có quản trị nhân sự hiện trường & ca trực", "Chưa tự động xuất hóa đơn phí dịch vụ hàng tháng" },
                new[] { "MiniService", "MiniHR", "MiniCSKH", "QinvoiceLite", "MiniContract" },
                215_000_000m,
                "Quản trị SLA bảo trì 30+ tòa nhà bằng MiniService + MiniCSKH, chấm công kỹ thuật viên hiện trường bằng MiniHR và phát hành HĐĐT tự động.",
                "consulting", "Đang chạy đánh giá thử nghiệm luồng ticket SLA trên 3 tòa nhà.", true, "MiniCSKH",
                now.AddDays(-2), now.AddDays(-13), now.AddDays(-2)),

            Make(
                "Công ty CP Cung ứng Văn phòng phẩm & Quà tặng DN Bắc Ninh", "2301094517", "Thương mại & Dịch vụ B2B", "Bắc Ninh",
                "Đường Lý Thái Tổ, TP. Bắc Ninh, Bắc Ninh", "https://vppdoanhnghiepbn.vn", "kinhdoanh@vppdoanhnghiepbn.vn", "0222 3855 490",
                "SME 10-50", "Google Maps Places", 72, "Warm",
                new[] { "Chưa có quản lý công nợ khách hàng KCN", "Chưa có tự động phát hành HĐĐT theo bảng kê cuối tháng" },
                new[] { "QinvoiceLite", "MiniAccounting", "MiniWMS" },
                64_000_000m,
                "Tự động gom đơn giao văn phòng phẩm KCN thành bảng kê & phát hành HĐĐT QinvoiceLite trong 1 click, khóa công nợ trên MiniAccounting.",
                "contacted", "Phản hồi quan tâm gói QinvoiceLite + MiniAccounting.", false, "",
                now.AddDays(-5), now.AddDays(-10), now.AddDays(-5)),

            Make(
                "Công ty TNHH Thương mại Thiết bị Y tế Miền Trung", "0401994521", "Thương mại & Dịch vụ B2B", "Đà Nẵng",
                "74 Nguyễn Văn Linh, Hải Châu, Đà Nẵng", "https://thietbiytemientrung.vn", "info@thietbiytemientrung.vn", "0236 3821 905",
                "Mid 50-200", "Cổng MST Công khai", 79, "Hot",
                new[] { "Chưa có quản lý lô hạn dùng & serial máy y tế", "Chưa có bảo hành điện tử & lịch hiệu chuẩn định kỳ" },
                new[] { "MiniTrace", "MiniService", "MiniWMS", "MiniContract" },
                150_000_000m,
                "Theo dõi chặt hạn dùng vật tư y tế bằng MiniWMS + MiniTrace và tự động nhắc lịch hiệu chuẩn/bảo trì máy trên MiniService.",
                "new", "Cung cấp thiết bị cho 18 bệnh viện & phòng khám khu vực Miền Trung.", false, "",
                null, now.AddDays(-4), now.AddDays(-4)),

            Make(
                "Công ty TNHH Giải pháp Năng lượng Mặt trời Bình Dương", "3702883104", "Thương mại & Dịch vụ B2B", "Bình Dương",
                "Đường Mỹ Phước - Tân Vạn, Thủ Dầu Một, Bình Dương", "https://solarbinhduong.vn", "sales@solarbinhduong.vn", "0274 3866 720",
                "SME 10-50", "Google Maps Places", 65, "Warm",
                new[] { "Chưa có quản lý hợp đồng EPC & bảo hành tấm pin 10 năm", "Chưa có lịch khảo sát & bảo dưỡng hệ thống" },
                new[] { "MiniContract", "MiniService", "MiniBooking" },
                78_000_000m,
                "Lưu trữ hợp đồng EPC & hồ sơ nghiệm thu trên MiniContract, quản lý lịch bảo trì vệ sinh pin mặt trời bằng MiniBooking + MiniService.",
                "new", "Thi công điện mặt trời áp mái cho nhà xưởng KCN.", false, "",
                null, now.AddDays(-8), now.AddDays(-8))
        };

        db.B2bLeads.AddRange(leads);
        await db.SaveChangesAsync();

        // Seed initial outreach & CRM sync history linked to real seeded leads
        var seededByTax = leads.ToDictionary(x => x.TaxCode, x => x.Id);
        var logs = new List<B2bOutreachLog>
        {
            new()
            {
                LeadId = seededByTax["0108451209"],
                Channel = "BrevoEmail",
                Subject = "[VinaCore Auto Suite] Giải pháp đồng bộ DMS 3S, Xưởng dịch vụ & HĐĐT TT78 cho Ô tô Đại Việt Thủ Đô",
                BodyPreview = "Kính gửi Quý Công ty CP Ô tô Đại Việt Thủ Đô, chúng tôi gửi bộ tài liệu triển khai MiniDMS + MiniService + QinvoiceLite giúp rút ngắn 40% thời gian làm phiếu xưởng...",
                Status = "Simulated",
                ExternalRef = "SIM-BRV-20261214-001",
                CreatedAt = now.AddDays(-2)
            },
            new()
            {
                LeadId = seededByTax["0108451209"],
                Channel = "SyncMiniDMS",
                Subject = "Đồng bộ hồ sơ đại lý tiềm năng sang MiniDMS",
                BodyPreview = "Payload đồng bộ DN MST 0108451209 · Quy mô Enterprise 200+ · Cơ hội 240.000.000đ -> MiniDMS Pipeline.",
                Status = "Synced",
                ExternalRef = "DMS-SYNC-0108451209",
                CreatedAt = now.AddDays(-2).AddMinutes(12)
            },
            new()
            {
                LeadId = seededByTax["3702198345"],
                Channel = "BrevoEmail",
                Subject = "[VinaCore Manufacturing] Chuẩn hóa kho FEFO, truy xuất lô QR & tính lương 3 ca cho Bao bì VSIP",
                BodyPreview = "Kính gửi Ban Giám đốc Công ty CP Bao bì & Nhựa Kỹ thuật VSIP, bộ giải pháp MiniWMS + MiniTrace + MiniHR đáp ứng đầy đủ audit khách hàng FDI...",
                Status = "Simulated",
                ExternalRef = "SIM-BRV-20261215-002",
                CreatedAt = now.AddDays(-1)
            },
            new()
            {
                LeadId = seededByTax["0316094281"],
                Channel = "SyncMiniCSKH",
                Subject = "Đồng bộ khách hàng doanh nghiệp sang MiniCSKH",
                BodyPreview = "Đã chuyển hồ sơ Xanh Mart (MST 0316094281) · 22 điểm bán · Gói đề xuất MiniWMS + MiniTrace + QinvoiceLite sang MiniCSKH.",
                Status = "Synced",
                ExternalRef = "CSKH-SYNC-0316094281",
                CreatedAt = now.AddDays(-1).AddMinutes(-35)
            },
            new()
            {
                LeadId = seededByTax["0201658923"],
                Channel = "BrevoEmail",
                Subject = "[VinaCore Logistics] Tự động hóa kho CFS, hồ sơ C/O & HĐĐT TT78 hàng loạt cho Cảng Đình Vũ",
                BodyPreview = "Kính gửi Quý Công ty CP Giao nhận & Kho vận Cảng Đình Vũ, đội ngũ VinaCore đề xuất lịch demo 25 phút giải pháp MiniWMS + MiniOrigin + QinvoiceLite...",
                Status = "Simulated",
                ExternalRef = "SIM-BRV-20261215-003",
                CreatedAt = now.AddDays(-1).AddHours(-3)
            },
            new()
            {
                LeadId = seededByTax["0107625418"],
                Channel = "SyncMiniCSKH",
                Subject = "Đồng bộ khách hàng chốt hợp đồng sang MiniCSKH",
                BodyPreview = "Chuyển giao khách hàng An Phát (MST 0107625418) trạng thái Chốt hợp đồng (142.000.000đ) sang đội triển khai MiniCSKH.",
                Status = "Synced",
                ExternalRef = "CSKH-SYNC-0107625418",
                CreatedAt = now.AddDays(-1).AddHours(-5)
            }
        };

        db.B2bOutreachLogs.AddRange(logs);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Nạp idempotent dữ liệu mẫu trùng lặp B2B (để test gộp hồ sơ &amp; làm giàu MST) và quy tắc tự động hóa SLA.
    /// </summary>
    public static async Task SeedDuplicatesAndAutomationAsync(AppDbContext db)
    {
        var now = DateTime.UtcNow;

        if (!await db.MergeAuditRecords.AnyAsync() &&
            !await db.B2bLeads.AnyAsync(x => x.Source == "Mẫu Trùng Lặp B2B"))
        {
            var dupLeads = new List<B2bLead>
            {
                Make(
                    "Cty CP O To Dai Viet Thu Do", "0108451209-001", "Ô tô & Đại lý", "Hà Nội",
                    "Phạm Văn Đồng, Bắc Từ Liêm, Hà Nội", "http://www.otodaiviet.vn/", "sales@otodaiviet.vn", "1900636482",
                    "Enterprise 200+", "Mẫu Trùng Lặp B2B", 84, "Hot",
                    new[] { "Chưa đồng bộ DMS đại lý & tồn xe", "Chưa tích hợp HĐĐT TT78" },
                    new[] { "MiniDMS", "QinvoiceLite" },
                    210_000_000m,
                    "Bản ghi thu thập từ triển lãm Ô tô Hà Nội — cần gộp với hồ sơ chính.",
                    "new", "Thu thập tại hội chợ triển lãm xe 2026.", false, "",
                    null, now.AddDays(-5), now.AddDays(-5)),

                Make(
                    "Công ty Bao bì Nhựa Kỹ thuật VSIP Bình Dương", "", "Sản xuất & Kho vận", "Bình Dương",
                    "KCN VSIP 1, Thuận An, Bình Dương", "https://baobivsip.vn/lien-he", "info@baobivsip.vn", "+84 274 376 5228",
                    "Enterprise 200+", "Mẫu Trùng Lặp B2B", 82, "Hot",
                    new[] { "Chưa có quản lý kho theo lô FEFO" },
                    new[] { "MiniWMS", "MiniTrace" },
                    250_000_000m,
                    "Lead bổ sung qua hotline phòng thu mua KCN VSIP 1.",
                    "contacted", "Khách gọi lại qua hotline cần báo giá module kho.", false, "",
                    now.AddDays(-3), now.AddDays(-7), now.AddDays(-3)),

                Make(
                    "Siêu thị Thực phẩm Sạch Xanh Mart", "0316094281", "Bán lẻ & F&B", "TP.HCM",
                    "245 Phan Xích Long, Phú Nhuận, TP.HCM", "", "sales@xanhmart.vn", "1800-6628",
                    "Enterprise 200+", "Mẫu Trùng Lặp B2B", 80, "Hot",
                    new[] { "Chưa có tem truy xuất nông sản sạch QR" },
                    new[] { "MiniWMS", "QinvoiceLite" },
                    230_000_000m,
                    "Hồ sơ trùng MST & email từ danh bạ bán lẻ TP.HCM.",
                    "new", "Nhập từ danh bạ bán lẻ TP.HCM.", false, "",
                    null, now.AddDays(-4), now.AddDays(-4))
            };

            db.B2bLeads.AddRange(dupLeads);
            await db.SaveChangesAsync();
        }

        if (!await db.AutomationRules.AnyAsync())
        {
            var rules = new List<AutomationRule>
            {
                new()
                {
                    Name = "Cảnh báo SLA Lead Nóng quá 24h chưa tiếp cận",
                    TriggerEvent = "LeadIdleSla",
                    ConditionsJson = "[{\"field\":\"tier\",\"op\":\"eq\",\"value\":\"Hot\"},{\"field\":\"stage\",\"op\":\"eq\",\"value\":\"new\"},{\"field\":\"idleHours\",\"op\":\"gte\",\"value\":\"24\"}]",
                    ActionsJson = "[{\"type\":\"escalate_sla\",\"target\":\"SalesLead\",\"value\":\"Vượt SLA 24h chưa liên hệ Lead Nóng\"},{\"type\":\"notify_in_app\",\"target\":\"SalesLead\",\"value\":\"Ưu tiên gọi hoặc gửi Email Brevo ngay\"}]",
                    Priority = 1,
                    IsActive = true,
                    ExecutionCount = 2,
                    LastRunUtc = now.AddHours(-4),
                    Description = "Tự động leo thang cảnh báo khi Lead hạng Hot nằm ở trạng thái Mới quét quá 24 giờ.",
                    CreatedAtUtc = now.AddDays(-7),
                    UpdatedAtUtc = now.AddHours(-4)
                },
                new()
                {
                    Name = "Tự động đẩy Lead điểm AI >= 85 sang MiniCSKH",
                    TriggerEvent = "LeadCreated",
                    ConditionsJson = "[{\"field\":\"aiScore\",\"op\":\"gte\",\"value\":\"85\"},{\"field\":\"syncedToCrm\",\"op\":\"eq\",\"value\":\"false\"}]",
                    ActionsJson = "[{\"type\":\"sync_crm\",\"target\":\"MiniCSKH\",\"value\":\"AutoSync\"},{\"type\":\"assign_tag\",\"target\":\"Tag\",\"value\":\"VIP-AI-85+\"}]",
                    Priority = 2,
                    IsActive = true,
                    ExecutionCount = 5,
                    LastRunUtc = now.AddDays(-1),
                    Description = "Đồng bộ ngay doanh nghiệp điểm AI cao (>= 85) chưa có trong MiniCSKH để chăm sóc ưu tiên.",
                    CreatedAtUtc = now.AddDays(-10),
                    UpdatedAtUtc = now.AddDays(-1)
                },
                new()
                {
                    Name = "Leo thang SLA Báo giá quá 72h chưa phản hồi",
                    TriggerEvent = "LeadIdleSla",
                    ConditionsJson = "[{\"field\":\"stage\",\"op\":\"eq\",\"value\":\"quoted\"},{\"field\":\"idleHours\",\"op\":\"gte\",\"value\":\"72\"}]",
                    ActionsJson = "[{\"type\":\"escalate_sla\",\"target\":\"Director\",\"value\":\"Báo giá quá 72h cần hỗ trợ chốt HĐ\"},{\"type\":\"create_note\",\"target\":\"Checklist\",\"value\":\"Theo dõi hợp đồng báo giá quá 72h\"}]",
                    Priority = 3,
                    IsActive = true,
                    ExecutionCount = 1,
                    LastRunUtc = now.AddHours(-12),
                    Description = "Nhắc nhở và leo thang lên cấp quản lý khi hồ sơ đã gửi báo giá quá 3 ngày chưa chuyển trạng thái.",
                    CreatedAtUtc = now.AddDays(-5),
                    UpdatedAtUtc = now.AddHours(-12)
                },
                new()
                {
                    Name = "Đề xuất chuỗi Drip cho Lead Ấm đã tiếp cận",
                    TriggerEvent = "DripNoReply",
                    ConditionsJson = "[{\"field\":\"tier\",\"op\":\"eq\",\"value\":\"Warm\"},{\"field\":\"stage\",\"op\":\"eq\",\"value\":\"contacted\"}]",
                    ActionsJson = "[{\"type\":\"enroll_drip\",\"target\":\"MiniCSKH\",\"value\":\"Chuỗi nuôi dưỡng 3 bước N0/+3/+7\"}]",
                    Priority = 4,
                    IsActive = true,
                    ExecutionCount = 0,
                    Description = "Tự động gợi ý đưa các Lead Warm đã tiếp cận nhưng chưa phản hồi vào chuỗi Drip 1-App.",
                    CreatedAtUtc = now.AddDays(-3),
                    UpdatedAtUtc = now.AddDays(-3)
                }
            };

            db.AutomationRules.AddRange(rules);
            await db.SaveChangesAsync();

            if (!await db.SlaEscalationPolicies.AnyAsync())
            {
                db.SlaEscalationPolicies.AddRange(
                    new SlaEscalationPolicy
                    {
                        RuleId = rules[0].Id,
                        PolicyName = "SLA Cấp 1 — Lead Nóng chưa liên hệ quá 24h",
                        EntityScope = "B2bLead",
                        ThresholdHours = 24,
                        EscalationLevel = 1,
                        EscalateToRole = "SalesLead",
                        NotifyChannel = "InApp",
                        TargetStage = "new",
                        IsActive = true,
                        CreatedAtUtc = now.AddDays(-7)
                    },
                    new SlaEscalationPolicy
                    {
                        RuleId = rules[2].Id,
                        PolicyName = "SLA Cấp 2 — Báo giá chờ duyệt quá 72h",
                        EntityScope = "B2bLead",
                        ThresholdHours = 72,
                        EscalationLevel = 2,
                        EscalateToRole = "Director",
                        NotifyChannel = "BrevoEmail",
                        TargetStage = "quoted",
                        IsActive = true,
                        CreatedAtUtc = now.AddDays(-5)
                    },
                    new SlaEscalationPolicy
                    {
                        RuleId = null,
                        PolicyName = "SLA Cấp 3 — Hồ sơ đang tư vấn quá 48h không cập nhật",
                        EntityScope = "B2bLead",
                        ThresholdHours = 48,
                        EscalationLevel = 2,
                        EscalateToRole = "AccountManager",
                        NotifyChannel = "InApp",
                        TargetStage = "consulting",
                        IsActive = true,
                        CreatedAtUtc = now.AddDays(-4)
                    }
                );
                await db.SaveChangesAsync();
            }
        }
    }

    private static B2bLead Make(
        string companyName,
        string taxCode,
        string industry,
        string province,
        string address,
        string website,
        string publicEmail,
        string publicHotline,
        string companySize,
        string source,
        int aiScore,
        string tier,
        string[] digitalGaps,
        string[] recommendedApps,
        decimal estimatedDealVnd,
        string pitchAngle,
        string stage,
        string notes,
        bool syncedToCrm,
        string syncedCrmTarget,
        DateTime? lastContactedAt,
        DateTime createdAt,
        DateTime updatedAt)
    {
        return new B2bLead
        {
            CompanyName = companyName,
            TaxCode = taxCode,
            Industry = industry,
            Province = province,
            Address = address,
            Website = website,
            PublicEmail = publicEmail,
            PublicHotline = publicHotline,
            CompanySize = companySize,
            Source = source,
            AiScore = aiScore,
            Tier = tier,
            DigitalGapsJson = JsonSerializer.Serialize(digitalGaps, JsonOpts),
            RecommendedAppsJson = JsonSerializer.Serialize(recommendedApps, JsonOpts),
            EstimatedDealVnd = estimatedDealVnd,
            PitchAngle = pitchAngle,
            Stage = stage,
            Notes = notes,
            SyncedToCrm = syncedToCrm,
            SyncedCrmTarget = syncedCrmTarget,
            LastContactedAt = lastContactedAt,
            CreatedAt = createdAt,
            UpdatedAt = updatedAt
        };
    }
}
