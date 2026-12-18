using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Data;

/// <summary>
/// Nạp dữ liệu khởi tạo đầy đủ, thực tế cho PersonalOps Hub (an toàn idempotent trên cả SQLite và PostgreSQL).
/// </summary>
public static class PersonalOpsSeeder
{
    public static async Task SeedAsync(AppDbContext db, IProfitCalculatorService profitCalc)
    {
        var now = DateTime.UtcNow;

        if (!await db.ScheduledJobs.AnyAsync())
        {
            var jobs = new List<ScheduledJob>
            {
                new()
                {
                    Code = "JOB_PARTTIME_DOTNET",
                    Name = "Tìm việc Part-time .NET / React Remote",
                    JobType = "PartTimeJobHunter",
                    Category = "Việc làm & Thu nhập",
                    ScheduleCron = "Mỗi 6 giờ",
                    IntervalMinutes = 360,
                    IsEnabled = true,
                    ConfigJson = JsonSerializer.Serialize(new { keywords = ".NET,C#,React,Fullstack,Remote,Backend,Frontend" }),
                    LastRunAt = now.AddHours(-2),
                    LastStatus = "Success",
                    LastSummary = "Đã quét 30 tin từ Remotive + Arbeitnow; chọn lọc 6 job phù hợp >= 75%.",
                    TotalRuns = 14,
                    CreatedAt = now.AddDays(-14)
                },
                new()
                {
                    Code = "JOB_FREELANCE_WEEKEND",
                    Name = "Tìm việc Freelance IT cuối tuần",
                    JobType = "PartTimeJobHunter",
                    Category = "Việc làm & Thu nhập",
                    ScheduleCron = "19:00 Thứ 6 hàng tuần",
                    IntervalMinutes = 1440,
                    IsEnabled = true,
                    ConfigJson = JsonSerializer.Serialize(new { keywords = "Freelance,Part-time,Automation,API,TypeScript,SQL" }),
                    LastRunAt = now.AddDays(-1),
                    LastStatus = "Success",
                    LastSummary = "Thu thập 4 job freelance tích hợp API & tự động hóa.",
                    TotalRuns = 6,
                    CreatedAt = now.AddDays(-20)
                },
                new()
                {
                    Code = "JOB_EMAIL_CSKH",
                    Name = "Gửi Email CSKH & Voucher khách hàng cũ",
                    JobType = "CustomerEmailCampaign",
                    Category = "Email & CSKH",
                    ScheduleCron = "09:00 Thứ 2 & Thứ 5",
                    IntervalMinutes = 0,
                    IsEnabled = true,
                    ConfigJson = JsonSerializer.Serialize(new
                    {
                        templateCode = "TPL_VOUCHER_RETURN",
                        campaignName = "Tri ân khách quay lại cuối tuần",
                        segmentFilter = "Khách quay lại",
                        offerCode = "OPSBACK5",
                        productName = "Bàn phím cơ Keychron K2 Pro",
                        provider = "DryRun"
                    }),
                    LastRunAt = now.AddHours(-18),
                    LastStatus = "Success",
                    LastSummary = "Chạy Dry-Run cá nhân hóa thành công cho 4 khách hàng phân khúc Quay lại.",
                    TotalRuns = 9,
                    CreatedAt = now.AddDays(-18)
                },
                new()
                {
                    Code = "JOB_MACRO_SCAN",
                    Name = "Quét Kinh tế Vĩ mô VN & Thế giới",
                    JobType = "MacroEconomyScan",
                    Category = "Kinh tế vĩ mô",
                    ScheduleCron = "08:00 hàng ngày",
                    IntervalMinutes = 720,
                    IsEnabled = true,
                    ConfigJson = JsonSerializer.Serialize(new { countries = "VNM,USA,CHN", indicator = "NY.GDP.MKTP.KD.ZG" }),
                    LastRunAt = now.AddHours(-5),
                    LastStatus = "Success",
                    LastSummary = "Đã đồng bộ chỉ số GDP từ World Bank & trạng thái MacroFlowAtlas.",
                    TotalRuns = 21,
                    CreatedAt = now.AddDays(-21)
                },
                new()
                {
                    Code = "JOB_WAKEUP_PORTAL",
                    Name = "Đánh thức Portal Render & Kiểm tra SLA",
                    JobType = "CustomHttpWebhook",
                    Category = "Hạ tầng Cloud",
                    ScheduleCron = "Mỗi 15 phút",
                    IntervalMinutes = 15,
                    IsEnabled = true,
                    ConfigJson = JsonSerializer.Serialize(new { url = "https://minisso-pw2f.onrender.com/portal", method = "GET" }),
                    LastRunAt = now.AddMinutes(-12),
                    LastStatus = "Success",
                    LastSummary = "HTTP GET https://minisso-pw2f.onrender.com/portal -> 200 (412 ms).",
                    TotalRuns = 88,
                    CreatedAt = now.AddDays(-10)
                },
                new()
                {
                    Code = "JOB_ECOM_RECONCILE",
                    Name = "Đối soát đơn TMĐT & Ping Webhook báo cáo",
                    JobType = "CustomHttpWebhook",
                    Category = "Kinh doanh TMĐT",
                    ScheduleCron = "22:30 hàng ngày",
                    IntervalMinutes = 0,
                    IsEnabled = false,
                    ConfigJson = JsonSerializer.Serialize(new { url = "https://macroflowatlas.onrender.com/api/v1/scanner/status", method = "GET" }),
                    LastRunAt = now.AddDays(-2),
                    LastStatus = "Success",
                    LastSummary = "Kiểm tra kết nối dịch vụ đối tác 200 OK.",
                    TotalRuns = 5,
                    CreatedAt = now.AddDays(-12)
                }
            };

            db.ScheduledJobs.AddRange(jobs);
            await db.SaveChangesAsync();

            db.JobExecutionLogs.AddRange(
                new JobExecutionLog { JobId = jobs[0].Id, JobName = jobs[0].Name, Trigger = "Tự động", StartedAt = now.AddHours(-2), DurationMs = 1240, Status = "Success", ItemsProcessed = 6, Summary = "Quét 30 tin từ Remotive + Arbeitnow; lưu mới 6 cơ hội." },
                new JobExecutionLog { JobId = jobs[3].Id, JobName = jobs[3].Name, Trigger = "Tự động", StartedAt = now.AddHours(-5), DurationMs = 980, Status = "Success", ItemsProcessed = 4, Summary = "Cập nhật 3 chỉ số GDP VNM/USA/CHN + trạng thái MacroFlowAtlas." },
                new JobExecutionLog { JobId = jobs[4].Id, JobName = jobs[4].Name, Trigger = "Tự động", StartedAt = now.AddMinutes(-12), DurationMs = 412, Status = "Success", ItemsProcessed = 1, Summary = "HTTP GET https://minisso-pw2f.onrender.com/portal -> 200 (412 ms)." },
                new JobExecutionLog { JobId = jobs[2].Id, JobName = jobs[2].Name, Trigger = "Thủ công", StartedAt = now.AddHours(-18), DurationMs = 195, Status = "Success", ItemsProcessed = 4, Summary = "Dry-Run Preview gửi 4 email mã OPSBACK5." },
                new JobExecutionLog { JobId = jobs[1].Id, JobName = jobs[1].Name, Trigger = "Thủ công", StartedAt = now.AddDays(-1), DurationMs = 1480, Status = "Success", ItemsProcessed = 4, Summary = "Tìm thấy 4 dự án freelance backend/automation cuối tuần." },
                new JobExecutionLog { JobId = jobs[5].Id, JobName = jobs[5].Name, Trigger = "Thủ công", StartedAt = now.AddDays(-2), DurationMs = 620, Status = "Success", ItemsProcessed = 1, Summary = "Ping đối tác MacroFlowAtlas HTTP 200 OK." }
            );
        }

        if (!await db.PartTimeJobLeads.AnyAsync())
        {
            db.PartTimeJobLeads.AddRange(
                new PartTimeJobLead { Title = "Senior .NET 8 & React Part-time Engineer (20h/wk)", Company = "Nordic SaaS Collective", Location = "Remote Worldwide", SalaryRate = "$35 - $48/giờ", Tags = ".NET 8, C#, React, PostgreSQL", MatchScore = 96, Source = "Remotive Live", ApplyUrl = "https://remotive.com/remote-jobs/software-dev/senior-dotnet-react-nordic", Status = "Quan tâm", Notes = "Phù hợp stack ASP.NET Core + React hiện tại.", DiscoveredAt = now.AddHours(-2) },
                new PartTimeJobLead { Title = "Freelance Fullstack C# / TypeScript Developer", Company = "FinEdge Solutions", Location = "Remote APAC", SalaryRate = "$30 - $42/giờ", Tags = "C#, ASP.NET Core, TypeScript, Docker", MatchScore = 93, Source = "Arbeitnow Live", ApplyUrl = "https://www.arbeitnow.com/jobs/freelance-fullstack-csharp-finedge", Status = "Đã ứng tuyển", Notes = "Đã gửi CV ngày hôm qua, chờ phản hồi lịch phỏng vấn.", DiscoveredAt = now.AddHours(-6) },
                new PartTimeJobLead { Title = "E-Commerce Automation Specialist (Shopee / Webhook)", Company = "Mekong Direct Retail", Location = "Remote Việt Nam", SalaryRate = "12 - 18 triệu/tháng (Part-time)", Tags = "E-Commerce, Webhook, .NET, REST API", MatchScore = 91, Source = "Curated Fallback", ApplyUrl = "https://remotive.com/remote-jobs/software-dev/ecommerce-automation-mekong", Status = "Phỏng vấn", Notes = "Lịch trao đổi kỹ thuật 20:00 thứ Năm.", DiscoveredAt = now.AddDays(-1) },
                new PartTimeJobLead { Title = "Part-time Frontend React 18 & Vite UI Engineer", Company = "Veloce Analytics", Location = "Remote EU/VN Overlap", SalaryRate = "$26 - $36/giờ", Tags = "React 18, Vite, Dashboard, SVG Charts", MatchScore = 88, Source = "Remotive Live", ApplyUrl = "https://remotive.com/remote-jobs/software-dev/parttime-react18-veloce", Status = "Mới", Notes = "Xây giao diện dashboard B2B.", DiscoveredAt = now.AddHours(-4) },
                new PartTimeJobLead { Title = "PostgreSQL & EF Core Performance Consultant", Company = "CloudScale Ops", Location = "Remote Worldwide", SalaryRate = "$45/giờ", Tags = "PostgreSQL, EF Core, Neon, Indexing", MatchScore = 89, Source = "Arbeitnow Live", ApplyUrl = "https://www.arbeitnow.com/jobs/postgresql-efcore-consultant-cloudscale", Status = "Mới", Notes = "Tối ưu truy vấn cho hệ thống đơn hàng.", DiscoveredAt = now.AddHours(-8) },
                new PartTimeJobLead { Title = "Weekend Backend API Developer (.NET Minimal API)", Company = "Kibo Logistics", Location = "Remote Singapore/VN", SalaryRate = "300.000đ/giờ", Tags = ".NET 8, Minimal API, SQLite, Render", MatchScore = 86, Source = "Curated Fallback", ApplyUrl = "https://www.arbeitnow.com/jobs/weekend-backend-dotnet-kibo", Status = "Mới", Notes = "Làm linh hoạt thứ 7 & Chủ nhật.", DiscoveredAt = now.AddDays(-2) },
                new PartTimeJobLead { Title = "Technical Writer - Vietnamese .NET & Cloud Guides", Company = "DevPortal Asia", Location = "Remote", SalaryRate = "$150/bài", Tags = ".NET, Docker, PostgreSQL, Writing", MatchScore = 82, Source = "Remotive Live", ApplyUrl = "https://remotive.com/remote-jobs/writing/tech-writer-dotnet-devportal", Status = "Quan tâm", Notes = "Viết 2 bài/tháng cuối tuần.", DiscoveredAt = now.AddDays(-3) },
                new PartTimeJobLead { Title = "QA Automation & Playwright E2E Freelancer", Company = "ShopSync Global", Location = "Remote", SalaryRate = "$24 - $32/giờ", Tags = "Playwright, Chrome, E2E, CI/CD", MatchScore = 84, Source = "Arbeitnow Live", ApplyUrl = "https://www.arbeitnow.com/jobs/qa-playwright-e2e-shopsync", Status = "Mới", Notes = "Thiết lập bộ test smoke checkout TMĐT.", DiscoveredAt = now.AddDays(-1) }
            );
        }

        if (!await db.MacroSnapshots.AnyAsync())
        {
            db.MacroSnapshots.AddRange(
                new MacroSnapshot { IndicatorCode = "NY.GDP.MKTP.KD.ZG", CountryCode = "VNM", PeriodLabel = "2024", Value = 7.09, Unit = "%/năm", Source = "World Bank Live", Summary = "Tăng trưởng GDP Việt Nam duy trì đà phục hồi xuất khẩu & tiêu dùng nội địa.", CapturedAt = now.AddHours(-5) },
                new MacroSnapshot { IndicatorCode = "NY.GDP.MKTP.KD.ZG", CountryCode = "USA", PeriodLabel = "2024", Value = 2.80, Unit = "%/năm", Source = "World Bank Live", Summary = "Kinh tế Mỹ giữ tăng trưởng ổn định, hỗ trợ nhu cầu IT Remote toàn cầu.", CapturedAt = now.AddHours(-5) },
                new MacroSnapshot { IndicatorCode = "NY.GDP.MKTP.KD.ZG", CountryCode = "CHN", PeriodLabel = "2024", Value = 5.00, Unit = "%/năm", Source = "World Bank Live", Summary = "Trung Quốc đạt mục tiêu 5%, nguồn cung hàng TMĐT ổn định giá vốn.", CapturedAt = now.AddHours(-5) },
                new MacroSnapshot { IndicatorCode = "MACROFLOW_SCANNER_HEALTH", CountryCode = "GLOBAL", PeriodLabel = now.ToString("yyyy-MM-dd"), Value = 100, Unit = "Online", Source = "MacroFlowAtlas Live", Summary = "Kết nối đồng bộ MacroFlowAtlas thông suốt.", CapturedAt = now.AddHours(-5) }
            );
        }

        if (!await db.EcommerceProducts.AnyAsync())
        {
            var products = new List<EcommerceProduct>
            {
                new() { Sku = "SKU-KB-K2PRO", Name = "Bàn phím cơ Keychron K2 Pro QMK", Channel = "Shopee", Category = "Phụ kiện Setup", CostPrice = 1480000, SalePrice = 2290000, PlatformFeePercent = 9.5m, ShippingFee = 32000, AdsCostPerUnit = 110000, StockQty = 28, ReorderPoint = 10 },
                new() { Sku = "SKU-MS-MX3S", Name = "Chuột không dây Logitech MX Master 3S", Channel = "Website", Category = "Phụ kiện Setup", CostPrice = 1650000, SalePrice = 2490000, PlatformFeePercent = 2.5m, ShippingFee = 28000, AdsCostPerUnit = 95000, StockQty = 19, ReorderPoint = 10 },
                new() { Sku = "SKU-HUB-UGREEN7", Name = "Hub Type-C Ugreen 7-in-1 4K60Hz", Channel = "TikTok Shop", Category = "Cáp & Hub", CostPrice = 390000, SalePrice = 699000, PlatformFeePercent = 10.0m, ShippingFee = 24000, AdsCostPerUnit = 68000, StockQty = 8, ReorderPoint = 15 },
                new() { Sku = "SKU-STAND-ALU", Name = "Giá đỡ Laptop Nhôm CNC Gập Gọn", Channel = "Shopee", Category = "Phụ kiện Setup", CostPrice = 135000, SalePrice = 289000, PlatformFeePercent = 9.5m, ShippingFee = 22000, AdsCostPerUnit = 35000, StockQty = 64, ReorderPoint = 20 },
                new() { Sku = "SKU-LED-SCREENBAR", Name = "Đèn treo màn hình Baseus i-Wok 2", Channel = "TikTok Shop", Category = "Đèn bàn", CostPrice = 420000, SalePrice = 749000, PlatformFeePercent = 10.5m, ShippingFee = 26000, AdsCostPerUnit = 85000, StockQty = 11, ReorderPoint = 15 },
                new() { Sku = "SKU-CHARGER-65W", Name = "Củ sạc nhanh GaN 65W 3 Cổng Anker", Channel = "Shopee", Category = "Sạc & Pin", CostPrice = 410000, SalePrice = 680000, PlatformFeePercent = 9.5m, ShippingFee = 20000, AdsCostPerUnit = 55000, StockQty = 42, ReorderPoint = 15 },
                new() { Sku = "SKU-MIC-FIFINE", Name = "Micro thu âm USB Fifine AM8 Dynamic", Channel = "TikTok Shop", Category = "Audio & Stream", CostPrice = 790000, SalePrice = 1350000, PlatformFeePercent = 10.0m, ShippingFee = 30000, AdsCostPerUnit = 120000, StockQty = 6, ReorderPoint = 12 },
                new() { Sku = "SKU-PAD-DESK90", Name = "Thảm trải bàn da PU 90x40cm 2 mặt", Channel = "Zalo", Category = "Phụ kiện Setup", CostPrice = 65000, SalePrice = 169000, PlatformFeePercent = 1.0m, ShippingFee = 22000, AdsCostPerUnit = 15000, StockQty = 85, ReorderPoint = 20 },
                new() { Sku = "SKU-ARM-NBH100", Name = "Arm màn hình đơn North Bayou F80", Channel = "Shopee", Category = "Phụ kiện Setup", CostPrice = 280000, SalePrice = 499000, PlatformFeePercent = 9.5m, ShippingFee = 35000, AdsCostPerUnit = 45000, StockQty = 31, ReorderPoint = 12 },
                new() { Sku = "SKU-SSD-BOX10G", Name = "Box SSD NVMe M.2 10Gbps Orico Nhôm", Channel = "Website", Category = "Lưu trữ", CostPrice = 215000, SalePrice = 429000, PlatformFeePercent = 2.5m, ShippingFee = 22000, AdsCostPerUnit = 38000, StockQty = 24, ReorderPoint = 10 },
                new() { Sku = "SKU-FAN-MAG", Name = "Quạt tản nhiệt sò lạnh MagSafe X12", Channel = "TikTok Shop", Category = "Phụ kiện Mobile", CostPrice = 175000, SalePrice = 299000, PlatformFeePercent = 11.0m, ShippingFee = 25000, AdsCostPerUnit = 58000, StockQty = 47, ReorderPoint = 15 },
                new() { Sku = "SKU-CLEAN-KIT", Name = "Bộ vệ sinh bàn phím & AirPods 7-in-1", Channel = "Shopee", Category = "Vệ sinh", CostPrice = 28000, SalePrice = 79000, PlatformFeePercent = 10.0m, ShippingFee = 18000, AdsCostPerUnit = 18000, StockQty = 120, ReorderPoint = 30 }
            };

            foreach (var p in products)
            {
                profitCalc.ApplyProductCalculations(p);
            }

            db.EcommerceProducts.AddRange(products);
            await db.SaveChangesAsync();

            var skuDict = products.ToDictionary(x => x.Sku);
            var orders = new List<EcommerceOrder>
            {
                CreateSeedOrder("SP-2612-001", "Shopee", "Nguyễn Minh Hoàng", "hoang.nguyen@gmail.com", skuDict["SKU-KB-K2PRO"], 1, "Hoàn tất", 5, "Giao hỏa tốc nội thành", now.AddDays(-4), profitCalc),
                CreateSeedOrder("TT-2612-002", "TikTok Shop", "Trần Thảo Vy", "vy.tran@yahoo.com", skuDict["SKU-HUB-UGREEN7"], 2, "Mới", null, "Chờ đóng gói ca sáng", now.AddHours(-3), profitCalc),
                CreateSeedOrder("WB-2612-003", "Website", "Lê Quốc Bảo", "bao.le@techmail.vn", skuDict["SKU-MS-MX3S"], 1, "Đang giao", null, "Đã chuyển GHTK", now.AddDays(-1), profitCalc),
                CreateSeedOrder("SP-2612-004", "Shopee", "Phạm Gia Huy", "huy.pham@gmail.com", skuDict["SKU-STAND-ALU"], 2, "Mới", null, "Khách đặt kèm mã freeship", now.AddHours(-2), profitCalc),
                CreateSeedOrder("TT-2612-005", "TikTok Shop", "Đỗ Khánh Linh", "linh.do@gmail.com", skuDict["SKU-LED-SCREENBAR"], 1, "Hoàn tất", 3, "Khách phản ánh hộp hơi móp ngoài", now.AddDays(-2), profitCalc),
                CreateSeedOrder("SP-2612-006", "Shopee", "Võ Tuấn Kiệt", "kiet.vo@outlook.com", skuDict["SKU-CHARGER-65W"], 1, "Hoàn tất", 5, "Đánh giá 5 sao kèm ảnh", now.AddDays(-3), profitCalc),
                CreateSeedOrder("ZL-2612-007", "Zalo", "Bùi Ngọc Ánh", "anh.bui@gmail.com", skuDict["SKU-PAD-DESK90"], 3, "Đang đóng gói", null, "Khách văn phòng đặt 3 tấm", now.AddHours(-7), profitCalc),
                CreateSeedOrder("TT-2612-008", "TikTok Shop", "Hoàng Đức Mạnh", "manh.hoang@gmail.com", skuDict["SKU-MIC-FIFINE"], 1, "Hoàn tất", 5, "Stream setup combo", now.AddDays(-5), profitCalc),
                CreateSeedOrder("SP-2612-009", "Shopee", "Ngô Thanh Tâm", "tam.ngo@gmail.com", skuDict["SKU-ARM-NBH100"], 1, "Đang giao", null, "SPX đang trung chuyển", now.AddDays(-1), profitCalc),
                CreateSeedOrder("WB-2612-010", "Website", "Đinh Quang Vinh", "vinh.dinh@devmail.io", skuDict["SKU-SSD-BOX10G"], 2, "Hoàn tất", 5, "Thanh toán VietQR", now.AddDays(-3), profitCalc),
                CreateSeedOrder("TT-2612-011", "TikTok Shop", "Mai Phương Anh", "phuonganh.mai@gmail.com", skuDict["SKU-FAN-MAG"], 2, "Mới", null, "Đơn livestream tối qua", now.AddHours(-4), profitCalc),
                CreateSeedOrder("SP-2612-012", "Shopee", "Lý Hải Đăng", "dang.ly@gmail.com", skuDict["SKU-CLEAN-KIT"], 4, "Hoàn tất", 4, "Combo phụ kiện văn phòng", now.AddDays(-6), profitCalc),
                CreateSeedOrder("SP-2612-013", "Shopee", "Phan Bảo Trâm", "tram.phan@gmail.com", skuDict["SKU-KB-K2PRO"], 1, "Hoàn/Hủy", null, "Khách đổi ý chọn bản switch khác", now.AddDays(-2), profitCalc),
                CreateSeedOrder("WB-2612-014", "Website", "Tạ Hữu Phước", "phuoc.ta@gmail.com", skuDict["SKU-MS-MX3S"], 1, "Hoàn tất", 5, "Khách VIP mua lần 3", now.AddDays(-7), profitCalc),
                CreateSeedOrder("ZL-2612-015", "Zalo", "Trương Mỹ Duyên", "duyen.truong@gmail.com", skuDict["SKU-CHARGER-65W"], 2, "Hoàn tất", 5, "Chuyển khoản trước 100%", now.AddDays(-2), profitCalc)
            };
            db.EcommerceOrders.AddRange(orders);
        }

        if (!await db.CustomerContacts.AnyAsync())
        {
            db.CustomerContacts.AddRange(
                new CustomerContact { FullName = "Nguyễn Minh Hoàng", Email = "hoang.nguyen@gmail.com", Segment = "VIP", SourceChannel = "Shopee", LastOrderCode = "SP-2612-001", TotalSpent = 6850000, Tags = "Setup,Keychron", IsSubscribed = true },
                new CustomerContact { FullName = "Tạ Hữu Phước", Email = "phuoc.ta@gmail.com", Segment = "VIP", SourceChannel = "Website", LastOrderCode = "WB-2612-014", TotalSpent = 8120000, Tags = "Logitech,VIP", IsSubscribed = true },
                new CustomerContact { FullName = "Võ Tuấn Kiệt", Email = "kiet.vo@outlook.com", Segment = "Khách quay lại", SourceChannel = "Shopee", LastOrderCode = "SP-2612-006", TotalSpent = 2150000, Tags = "GaN,Phụ kiện", IsSubscribed = true },
                new CustomerContact { FullName = "Đinh Quang Vinh", Email = "vinh.dinh@devmail.io", Segment = "Khách quay lại", SourceChannel = "Website", LastOrderCode = "WB-2612-010", TotalSpent = 3420000, Tags = "Developer,SSD", IsSubscribed = true },
                new CustomerContact { FullName = "Bùi Ngọc Ánh", Email = "anh.bui@gmail.com", Segment = "Khách quay lại", SourceChannel = "Zalo", LastOrderCode = "ZL-2612-007", TotalSpent = 1890000, Tags = "Office,Zalo", IsSubscribed = true },
                new CustomerContact { FullName = "Trương Mỹ Duyên", Email = "duyen.truong@gmail.com", Segment = "Khách quay lại", SourceChannel = "Zalo", LastOrderCode = "ZL-2612-015", TotalSpent = 2760000, Tags = "Anker,Zalo", IsSubscribed = true },
                new CustomerContact { FullName = "Lâm Gia Bảo", Email = "giabao.lam@gmail.com", Segment = "Giỏ hàng bỏ quên", SourceChannel = "Website", LastOrderCode = "CART-991", TotalSpent = 0, Tags = "CartAbandoned,Keychron", IsSubscribed = true },
                new CustomerContact { FullName = "Nguyễn Thảo Nhi", Email = "thaonhi.ng@gmail.com", Segment = "Giỏ hàng bỏ quên", SourceChannel = "TikTok Shop", LastOrderCode = "CART-992", TotalSpent = 699000, Tags = "CartAbandoned,Hub", IsSubscribed = true },
                new CustomerContact { FullName = "Trần Thảo Vy", Email = "vy.tran@yahoo.com", Segment = "Khách mới", SourceChannel = "TikTok Shop", LastOrderCode = "TT-2612-002", TotalSpent = 1398000, Tags = "Ugreen,Live", IsSubscribed = true },
                new CustomerContact { FullName = "Phạm Gia Huy", Email = "huy.pham@gmail.com", Segment = "Khách mới", SourceChannel = "Shopee", LastOrderCode = "SP-2612-004", TotalSpent = 578000, Tags = "Stand", IsSubscribed = true }
            );
        }

        if (!await db.EmailTemplates.AnyAsync())
        {
            db.EmailTemplates.AddRange(
                new EmailTemplate
                {
                    Code = "TPL_WELCOME",
                    Name = "Chào mừng khách hàng mới + Quà làm quen",
                    Category = "Chào mừng",
                    Subject = "Chào mừng {{CustomerName}} đến với PersonalOps Store — Tặng bạn mã {{OfferCode}}",
                    HtmlBody = "<div style='font-family:sans-serif;max-width:560px;margin:auto;padding:24px;border:1px solid #e2e8f0;border-radius:12px'><h2 style='color:#0f766e'>Xin chào {{CustomerName}},</h2><p>Cảm ơn bạn đã tin tưởng đặt mua <strong>{{ProductName}}</strong>.</p><p>Dành riêng cho đơn tiếp theo, hãy dùng mã <strong style='background:#f0fdfa;color:#0f766e;padding:4px 10px;border-radius:6px'>{{OfferCode}}</strong> để được giảm ngay 5%.</p><p style='color:#64748b;font-size:12px'>Trân trọng, Đội ngũ PersonalOps.</p></div>"
                },
                new EmailTemplate
                {
                    Code = "TPL_VOUCHER_RETURN",
                    Name = "Voucher tái mua tri ân khách hàng cũ",
                    Category = "Voucher",
                    Subject = "{{CustomerName}} ơi, ưu đãi {{OfferCode}} dành riêng cho khách hàng thân thiết",
                    HtmlBody = "<div style='font-family:sans-serif;max-width:560px;margin:auto;padding:24px;border:1px solid #99f6e4;border-radius:12px'><h2 style='color:#0f766e'>Ưu đãi tái mua cho {{CustomerName}}</h2><p>Đã đến lúc nâng cấp góc làm việc cùng <strong>{{ProductName}}</strong> với giá ưu đãi nội bộ.</p><p>Nhập mã <strong style='color:#0f766e'>{{OfferCode}}</strong> trước Chủ Nhật tuần này để nhận freeship + giảm 5%.</p></div>"
                },
                new EmailTemplate
                {
                    Code = "TPL_NEW_PRODUCT",
                    Name = "Giới thiệu sản phẩm công nghệ mới về kho",
                    Category = "Ra mắt",
                    Subject = "Mới về kho: {{ProductName}} — Đặt sớm nhận mã {{OfferCode}}",
                    HtmlBody = "<div style='font-family:sans-serif;max-width:560px;margin:auto;padding:24px;border:1px solid #e2e8f0;border-radius:12px'><h2 style='color:#0f766e'>Sản phẩm mới: {{ProductName}}</h2><p>Chào {{CustomerName}}, lô hàng <strong>{{ProductName}}</strong> vừa cập bến kho với số lượng giới hạn.</p><p>Sử dụng mã <strong>{{OfferCode}}</strong> để giữ suất ưu tiên giao hỏa tốc trong ngày.</p></div>"
                },
                new EmailTemplate
                {
                    Code = "TPL_CART_REMINDER",
                    Name = "Nhắc giỏ hàng bỏ quên + Tặng Voucher 5%",
                    Category = "Giỏ hàng",
                    Subject = "{{CustomerName}} quên hoàn tất đơn {{ProductName}}? Tặng bạn mã {{OfferCode}}",
                    HtmlBody = "<div style='font-family:sans-serif;max-width:560px;margin:auto;padding:24px;border:1px solid #fde68a;border-radius:12px'><h2 style='color:#0f766e'>Giỏ hàng của {{CustomerName}} vẫn đang chờ!</h2><p>Sản phẩm <strong>{{ProductName}}</strong> bạn quan tâm hiện vẫn còn hàng sẵn sàng giao.</p><p>Hoàn tất đơn hôm nay với mã <strong>{{OfferCode}}</strong> để được giảm ngay 5% phí đơn.</p></div>"
                }
            );
        }

        if (!await db.EcommerceWorkflows.AnyAsync())
        {
            var workflows = new List<EcommerceWorkflow>
            {
                new()
                {
                    Code = "WF_NEW_ORDER",
                    Name = "Xử lý đơn hàng mới đa kênh (Shopee / TikTok Shop / Web)",
                    Channel = "Đa kênh",
                    TriggerName = "Khi có đơn hàng trạng thái 'Mới'",
                    ConditionExpression = "Order.Status == 'Mới' && StockQty >= Quantity",
                    Description = "Tự động kiểm tra tồn kho, xuất phiếu đóng gói, cập nhật trạng thái 'Đang đóng gói' và gửi xác nhận.",
                    StepsJson = JsonSerializer.Serialize(new[]
                    {
                        new WorkflowStepDefinition { Order = 1, Title = "Kiểm tra tồn kho SKU", ActionType = "InventoryCheck", Detail = "Đối chiếu số lượng đặt với tồn khả dụng" },
                        new WorkflowStepDefinition { Order = 2, Title = "Tạo phiếu đóng gói & vận đơn", ActionType = "PackingSlip", Detail = "Sinh mã vận đơn nội bộ và ghi chú đóng gói" },
                        new WorkflowStepDefinition { Order = 3, Title = "Chuyển trạng thái 'Đang đóng gói'", ActionType = "StatusUpdate", Detail = "Cập nhật trạng thái đơn hàng trên hệ thống" },
                        new WorkflowStepDefinition { Order = 4, Title = "Thông báo xác nhận khách hàng", ActionType = "Notify", Detail = "Đưa email/tin nhắn xác nhận vào hàng đợi" }
                    }),
                    IsEnabled = true,
                    LastRunAt = now.AddHours(-3),
                    LastStatus = "Success",
                    TotalRuns = 18,
                    SuccessRuns = 18,
                    CreatedAt = now.AddDays(-15)
                },
                new()
                {
                    Code = "WF_CART_RECOVERY",
                    Name = "Thu hồi giỏ hàng bị bỏ quên (Cart Abandonment -> Voucher 5%)",
                    Channel = "Website & TikTok",
                    TriggerName = "Giỏ hàng bỏ quên > 2 giờ",
                    ConditionExpression = "Customer.Segment == 'Giỏ hàng bỏ quên' && IsSubscribed",
                    Description = "Lọc khách bỏ quên giỏ hàng, gán mã giảm giá 5% và sinh bản xem trước/gửi email nhắc tự động.",
                    StepsJson = JsonSerializer.Serialize(new[]
                    {
                        new WorkflowStepDefinition { Order = 1, Title = "Truy vấn khách bỏ quên giỏ hàng", ActionType = "SegmentQuery", Detail = "Lọc danh bạ phân khúc Giỏ hàng bỏ quên" },
                        new WorkflowStepDefinition { Order = 2, Title = "Cấp mã ưu đãi CART5", ActionType = "CouponIssue", Detail = "Gắn mã giảm 5% có hiệu lực 48 giờ" },
                        new WorkflowStepDefinition { Order = 3, Title = "Gửi Email nhắc kèm CTA", ActionType = "EmailDispatch", Detail = "Trộn mẫu TPL_CART_REMINDER và ghi DeliveryLog" }
                    }),
                    IsEnabled = true,
                    LastRunAt = now.AddHours(-9),
                    LastStatus = "Success",
                    TotalRuns = 11,
                    SuccessRuns = 11,
                    CreatedAt = now.AddDays(-14)
                },
                new()
                {
                    Code = "WF_LOW_STOCK_PO",
                    Name = "Cảnh báo tồn kho thấp & Tự tạo đơn nhập hàng (Auto-PO)",
                    Channel = "Kho tổng",
                    TriggerName = "StockQty <= ReorderPoint",
                    ConditionExpression = "Product.StockQty <= Product.ReorderPoint",
                    Description = "Quét toàn bộ SKU có tồn dưới ngưỡng an toàn và tự động tạo phiếu đề xuất nhập hàng (Auto-PO).",
                    StepsJson = JsonSerializer.Serialize(new[]
                    {
                        new WorkflowStepDefinition { Order = 1, Title = "Quét tồn kho toàn bộ SKU", ActionType = "StockAudit", Detail = "So sánh StockQty với ReorderPoint từng SKU" },
                        new WorkflowStepDefinition { Order = 2, Title = "Tính lượng nhập tối ưu", ActionType = "ReplenishCalc", Detail = "Đề xuất số lượng nhập bù 30 ngày bán" },
                        new WorkflowStepDefinition { Order = 3, Title = "Tạo ghi chú Auto-PO ưu tiên", ActionType = "CreatePO", Detail = "Ghi nhận danh sách SKU cần đặt nhà cung cấp" }
                    }),
                    IsEnabled = true,
                    LastRunAt = now.AddHours(-6),
                    LastStatus = "Success",
                    TotalRuns = 9,
                    SuccessRuns = 9,
                    CreatedAt = now.AddDays(-14)
                },
                new()
                {
                    Code = "WF_BAD_REVIEW_CSKH",
                    Name = "Chăm sóc đánh giá xấu 1–3 sao -> Tự tạo Ticket CSKH & Quà bù đắp",
                    Channel = "Shopee & TikTok",
                    TriggerName = "Khi đơn có Rating <= 3 sao",
                    ConditionExpression = "Order.Rating <= 3 && Order.Status != 'CSKH'",
                    Description = "Phát hiện ngay đơn hàng đánh giá thấp, chuyển sang hàng đợi CSKH và đính kèm mã quà bù đắp CARE10.",
                    StepsJson = JsonSerializer.Serialize(new[]
                    {
                        new WorkflowStepDefinition { Order = 1, Title = "Phát hiện đơn Rating 1-3★", ActionType = "ReviewMonitor", Detail = "Quét đơn vừa nhận đánh giá dưới 4 sao" },
                        new WorkflowStepDefinition { Order = 2, Title = "Mở Ticket CSKH khẩn", ActionType = "TicketCreate", Detail = "Chuyển trạng thái đơn sang 'CSKH' & gắn nhãn ưu tiên" },
                        new WorkflowStepDefinition { Order = 3, Title = "Cấp Voucher xin lỗi CARE10", ActionType = "Compensation", Detail = "Đính kèm mã bù đắp 10% gửi khách thiện chí" }
                    }),
                    IsEnabled = true,
                    LastRunAt = now.AddDays(-1),
                    LastStatus = "Success",
                    TotalRuns = 5,
                    SuccessRuns = 5,
                    CreatedAt = now.AddDays(-12)
                },
                new()
                {
                    Code = "WF_DAILY_SETTLEMENT",
                    Name = "Chốt sổ & Tính Lợi nhuận ròng SKU cuối ngày",
                    Channel = "Tài chính TMĐT",
                    TriggerName = "23:00 hàng ngày hoặc Thủ công",
                    ConditionExpression = "Order.Status != 'Hoàn/Hủy'",
                    Description = "Tính lại toàn bộ phí sàn %, phí vận chuyển, chi phí Ads, giá vốn và xuất tổng lãi ròng thực nhận cuối ngày.",
                    StepsJson = JsonSerializer.Serialize(new[]
                    {
                        new WorkflowStepDefinition { Order = 1, Title = "Cập nhật biên lợi nhuận 12 SKU", ActionType = "SkuMarginSync", Detail = "Tính lại NetProfit & MarginPercent mỗi SKU" },
                        new WorkflowStepDefinition { Order = 2, Title = "Đối soát đơn hợp lệ theo kênh", ActionType = "OrderReconcile", Detail = "Loại trừ đơn Hoàn/Hủy, trừ phí sàn & Ads" },
                        new WorkflowStepDefinition { Order = 3, Title = "Chốt tổng Lãi ròng thực nhận", ActionType = "DailyPnL", Detail = "Tổng hợp báo cáo P&L cuối ngày" }
                    }),
                    IsEnabled = true,
                    LastRunAt = now.AddHours(-12),
                    LastStatus = "Success",
                    TotalRuns = 16,
                    SuccessRuns = 16,
                    CreatedAt = now.AddDays(-16)
                }
            };

            db.EcommerceWorkflows.AddRange(workflows);
            await db.SaveChangesAsync();

            db.WorkflowRunLogs.AddRange(
                new WorkflowRunLog { WorkflowId = workflows[0].Id, WorkflowName = workflows[0].Name, Trigger = "Tự động", StartedAt = now.AddHours(-3), DurationMs = 45, Status = "Success", StepsTotal = 4, StepsSucceeded = 4, Summary = "Đã đóng gói 2 đơn mới đa kênh." },
                new WorkflowRunLog { WorkflowId = workflows[2].Id, WorkflowName = workflows[2].Name, Trigger = "Tự động", StartedAt = now.AddHours(-6), DurationMs = 38, Status = "Success", StepsTotal = 3, StepsSucceeded = 3, Summary = "Phát hiện 3 SKU dưới ngưỡng tồn tối thiểu." },
                new WorkflowRunLog { WorkflowId = workflows[4].Id, WorkflowName = workflows[4].Name, Trigger = "Tự động", StartedAt = now.AddHours(-12), DurationMs = 64, Status = "Success", StepsTotal = 3, StepsSucceeded = 3, Summary = "Đã đối soát 14 đơn hợp lệ cuối ngày." }
            );
        }

        if (!await db.FreeApiResources.AnyAsync())
        {
            db.FreeApiResources.AddRange(
                new FreeApiResource { Name = "OpenFreeMap", Category = "Bản đồ", FreeTierLimit = "Miễn phí 100% không giới hạn request & không cần API Key", EndpointUrl = "https://tiles.openfreemap.org/styles/liberty", DocsUrl = "https://openfreemap.org", AuthRequired = false, Notes = "Vector tiles OpenStreetMap mượt nhẹ cho MapLibre / Leaflet.", IsFavorite = true },
                new FreeApiResource { Name = "MapTiler Free", Category = "Bản đồ", FreeTierLimit = "100.000 map loads/tháng miễn phí ($0)", EndpointUrl = "https://api.maptiler.com/maps/streets-v2/style.json?key=YOUR_KEY", DocsUrl = "https://www.maptiler.com/cloud/", AuthRequired = true, Notes = "Hỗ trợ bản đồ vệ tinh, địa hình và geocoding đẹp.", IsFavorite = true },
                new FreeApiResource { Name = "Esri World Imagery", Category = "Bản đồ", FreeTierLimit = "Miễn phí sử dụng tile vệ tinh công khai cho app cá nhân/dev", EndpointUrl = "https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}", DocsUrl = "https://www.arcgis.com/home/item.html?id=10df2279f9684e4a9f6a7f08febac2a9", AuthRequired = false, Notes = "Ảnh vệ tinh độ phân giải cao toàn cầu.", IsFavorite = true },
                new FreeApiResource { Name = "Stadia Maps", Category = "Bản đồ", FreeTierLimit = "200.000 map credits/tháng miễn phí cho non-commercial/dev", EndpointUrl = "https://tiles.stadiamaps.com/styles/alidade_smooth.json", DocsUrl = "https://stadiamaps.com/", AuthRequired = true, Notes = "Style Alidade Smooth & Dark cực sạch cho dashboard.", IsFavorite = false },
                new FreeApiResource { Name = "Remotive Remote Jobs API", Category = "Việc làm", FreeTierLimit = "Miễn phí công khai, không cần key (rate hợp lý)", EndpointUrl = "https://remotive.com/api/remote-jobs?limit=30", DocsUrl = "https://remotive.com/api-documentation", AuthRequired = false, Notes = "Đang tích hợp trực tiếp vào Job PartTimeJobHunter.", IsFavorite = true },
                new FreeApiResource { Name = "Arbeitnow Job Board API", Category = "Việc làm", FreeTierLimit = "Miễn phí công khai không cần key", EndpointUrl = "https://www.arbeitnow.com/api/job-board-api", DocsUrl = "https://www.arbeitnow.com/blog/job-board-api", AuthRequired = false, Notes = "Nguồn job remote EU/Global đang chạy live trong Radar.", IsFavorite = true },
                new FreeApiResource { Name = "World Bank Indicators API", Category = "Vĩ mô", FreeTierLimit = "Miễn phí 100%, không cần API Key", EndpointUrl = "https://api.worldbank.org/v2/country/VNM;USA;CHN/indicator/NY.GDP.MKTP.KD.ZG?format=json&mrv=2", DocsUrl = "https://datahelpdesk.worldbank.org/knowledgebase/articles/889392", AuthRequired = false, Notes = "Nguồn GDP, lạm phát, FDI cho Job Quét Kinh tế Vĩ mô.", IsFavorite = true },
                new FreeApiResource { Name = "CloudAMQP (Little Lemur)", Category = "Hàng đợi & Edge", FreeTierLimit = "1 triệu message/tháng & tối đa 20 kết nối miễn phí", EndpointUrl = "amqps://chimpanzee.rmq.cloudamqp.com/your_vhost", DocsUrl = "https://www.cloudamqp.com/", AuthRequired = true, Notes = "RabbitMQ managed free cho xử lý hàng đợi đơn TMĐT.", IsFavorite = false },
                new FreeApiResource { Name = "Cloudflare Workers / R2 / STUN-TURN", Category = "Hàng đợi & Edge", FreeTierLimit = "100.000 req/ngày Workers, 10GB R2 Storage, Free STUN/TURN", EndpointUrl = "https://dash.cloudflare.com/", DocsUrl = "https://developers.cloudflare.com/", AuthRequired = true, Notes = "Lưu ảnh sản phẩm TMĐT miễn phí egress trên R2.", IsFavorite = true },
                new FreeApiResource { Name = "Neon Serverless Postgres", Category = "Hạ tầng & DB", FreeTierLimit = "0.5 GB storage, 190 compute hours/tháng miễn phí ($0)", EndpointUrl = "postgresql://user:pass@ep-host.aws.neon.tech/personalopshub?sslmode=require", DocsUrl = "https://neon.tech/", AuthRequired = true, Notes = "Đang dùng làm Database chính cho PersonalOps Hub trên Render.", IsFavorite = true },
                new FreeApiResource { Name = "Upstash Redis", Category = "Hạ tầng & DB", FreeTierLimit = "10.000 commands/ngày & 256MB miễn phí", EndpointUrl = "https://YOUR_ENDPOINT.upstash.io", DocsUrl = "https://upstash.com/", AuthRequired = true, Notes = "Cache phiên làm việc & chống spam webhook qua HTTP REST.", IsFavorite = false },
                new FreeApiResource { Name = "Brevo & Resend Email API", Category = "Email", FreeTierLimit = "Brevo: 300 email/ngày; Resend: 3.000 email/tháng (100/ngày)", EndpointUrl = "https://api.brevo.com/v3/smtp/email", DocsUrl = "https://www.brevo.com/ & https://resend.com/", AuthRequired = true, Notes = "Tích hợp sẵn trong Chiến dịch Email Khách hàng (hỗ trợ cả Dry-Run).", IsFavorite = true }
            );
        }

        if (!await db.QuickNotes.AnyAsync())
        {
            db.QuickNotes.AddRange(
                new QuickNote { Title = "Checklist vận hành sáng 08:30", Category = "Checklist", Content = "1. Kiểm tra đơn trạng thái 'Mới' Shopee/TikTok -> Bấm Workflow xử lý đơn.\n2. Xem Radar Part-time job điểm >= 85% để gửi CV.\n3. Kiểm tra SKU tồn kho thấp (Ugreen Hub, Đèn Baseus, Mic Fifine).", IsPinned = true, UpdatedAt = now.AddHours(-4) },
                new QuickNote { Title = "Công thức chuẩn tính lãi ròng Shopee/TikTok", Category = "TMĐT", Content = "Lãi ròng = Giá bán - Giá vốn - (Giá bán * Phí sàn 9.5~11%) - Phí đóng gói/Ship - Chi phí Ads/đơn. Luôn giữ biên LN >= 15% cho SKU chủ lực.", IsPinned = true, UpdatedAt = now.AddDays(-1) },
                new QuickNote { Title = "Mục tiêu thu nhập Part-time tháng này", Category = "Công việc", Content = "Nhận 1 dự án freelance .NET 8 / React 15h-20h/tuần (~15-20M/tháng) song song tối ưu cửa hàng phụ kiện Setup.", IsPinned = false, UpdatedAt = now.AddDays(-2) }
            );
        }

        await db.SaveChangesAsync();

        await SeedFinanceAndPipelineAsync(db, now);

        await SourcingSeeder.SeedAsync(db);
        await ShipmentLedgerSeeder.SeedAsync(db);
        await InfraRadarSeeder.SeedAsync(db);
    }

    private static async Task SeedFinanceAndPipelineAsync(AppDbContext db, DateTime now)
    {
        if (!await db.FreelanceContractDeals.AnyAsync())
        {
            db.FreelanceContractDeals.AddRange(
                new FreelanceContractDeal
                {
                    DealCode = "DEAL-2026-001",
                    ProjectTitle = "Tích hợp Cổng Thanh toán & XML TT78 (.NET 8)",
                    ClientName = "Saigon Cloud Studio",
                    PlatformSource = "Direct",
                    PipelineStage = "Paid",
                    BillingModel = "Fixed",
                    Currency = "VND",
                    HourlyOrFixedRate = 28000000m,
                    EstimatedHours = 65m,
                    FxRateToVnd = 1m,
                    ContractValueVnd = 28000000m,
                    InvoicedAmountVnd = 28000000m,
                    PaidAmountVnd = 28000000m,
                    InvoiceNumber = "INV-FL-2026-01",
                    TaxReserve7PctVnd = Math.Round(28000000m * 0.07m, 0),
                    StartDateUtc = now.AddMonths(-2),
                    DueDateUtc = now.AddMonths(-1),
                    PaidAtUtc = now.AddDays(-24),
                    Notes = "Đã bàn giao module ký XAdES-BES & thu đủ 100% qua VietQR.",
                    UpdatedAtUtc = now.AddDays(-24)
                },
                new FreelanceContractDeal
                {
                    DealCode = "DEAL-2026-002",
                    ProjectTitle = "Senior .NET 8 & React Part-time (20h/tuần)",
                    ClientName = "Nordic SaaS Collective",
                    PlatformSource = "Remotive Live",
                    PipelineStage = "ActiveContract",
                    BillingModel = "Hourly",
                    Currency = "USD",
                    HourlyOrFixedRate = 40m,
                    EstimatedHours = 80m,
                    FxRateToVnd = 25450m,
                    ContractValueVnd = Math.Round(40m * 80m * 25450m, 0),
                    InvoicedAmountVnd = Math.Round(40m * 40m * 25450m, 0),
                    PaidAmountVnd = Math.Round(40m * 40m * 25450m, 0),
                    InvoiceNumber = "INV-FL-2026-02",
                    TaxReserve7PctVnd = Math.Round(40m * 80m * 25450m * 0.07m, 0),
                    StartDateUtc = now.AddDays(-35),
                    DueDateUtc = now.AddDays(25),
                    PaidAtUtc = now.AddDays(-5),
                    Notes = "Hợp đồng retainer tháng 12, đã thanh toán đợt 1 (40h).",
                    UpdatedAtUtc = now.AddDays(-2)
                },
                new FreelanceContractDeal
                {
                    DealCode = "DEAL-2026-003",
                    ProjectTitle = "Tối ưu PostgreSQL Neon & EF Core Query",
                    ClientName = "CloudScale Ops",
                    PlatformSource = "Arbeitnow Live",
                    PipelineStage = "Invoiced",
                    BillingModel = "Fixed",
                    Currency = "USD",
                    HourlyOrFixedRate = 1150m,
                    EstimatedHours = 28m,
                    FxRateToVnd = 25450m,
                    ContractValueVnd = Math.Round(1150m * 25450m, 0),
                    InvoicedAmountVnd = Math.Round(1150m * 25450m, 0),
                    PaidAmountVnd = 0m,
                    InvoiceNumber = "INV-FL-2026-03",
                    TaxReserve7PctVnd = Math.Round(1150m * 25450m * 0.07m, 0),
                    StartDateUtc = now.AddDays(-21),
                    DueDateUtc = now.AddDays(5),
                    Notes = "Đã xuất invoice TT78/quốc tế, chờ Wise về tài khoản.",
                    UpdatedAtUtc = now.AddDays(-1)
                },
                new FreelanceContractDeal
                {
                    DealCode = "DEAL-2026-004",
                    ProjectTitle = "E-Commerce Automation Specialist (Shopee / Webhook)",
                    ClientName = "Mekong Direct Retail",
                    PlatformSource = "Curated Fallback",
                    PipelineStage = "Interview",
                    BillingModel = "Retainer",
                    Currency = "VND",
                    HourlyOrFixedRate = 16500000m,
                    EstimatedHours = 60m,
                    FxRateToVnd = 1m,
                    ContractValueVnd = 16500000m,
                    InvoicedAmountVnd = 0m,
                    PaidAmountVnd = 0m,
                    TaxReserve7PctVnd = Math.Round(16500000m * 0.07m, 0),
                    StartDateUtc = now.AddDays(-5),
                    DueDateUtc = now.AddDays(30),
                    Notes = "Phỏng vấn kỹ thuật vòng cuối 20:00 thứ Năm.",
                    UpdatedAtUtc = now.AddDays(-1)
                },
                new FreelanceContractDeal
                {
                    DealCode = "DEAL-2026-005",
                    ProjectTitle = "Freelance Fullstack C# / TypeScript Developer",
                    ClientName = "FinEdge Solutions",
                    PlatformSource = "Arbeitnow Live",
                    PipelineStage = "Applied",
                    BillingModel = "Hourly",
                    Currency = "USD",
                    HourlyOrFixedRate = 36m,
                    EstimatedHours = 60m,
                    FxRateToVnd = 25450m,
                    ContractValueVnd = Math.Round(36m * 60m * 25450m, 0),
                    TaxReserve7PctVnd = Math.Round(36m * 60m * 25450m * 0.07m, 0),
                    StartDateUtc = now.AddDays(-3),
                    DueDateUtc = now.AddDays(40),
                    Notes = "Đã gửi portfolio hệ thống SaaS .NET 8 + React.",
                    UpdatedAtUtc = now.AddHours(-12)
                },
                new FreelanceContractDeal
                {
                    DealCode = "DEAL-2026-006",
                    ProjectTitle = "React 18 + Vite BI Dashboard Engineer",
                    ClientName = "Veloce Analytics",
                    PlatformSource = "Remotive Live",
                    PipelineStage = "Lead",
                    BillingModel = "Hourly",
                    Currency = "USD",
                    HourlyOrFixedRate = 32m,
                    EstimatedHours = 50m,
                    FxRateToVnd = 25450m,
                    ContractValueVnd = Math.Round(32m * 50m * 25450m, 0),
                    TaxReserve7PctVnd = Math.Round(32m * 50m * 25450m * 0.07m, 0),
                    StartDateUtc = now.AddDays(-1),
                    DueDateUtc = now.AddDays(45),
                    Notes = "Mục tiêu match 88%, chuẩn bị gửi proposal tối nay.",
                    UpdatedAtUtc = now.AddHours(-4)
                }
            );
        }

        if (!await db.CashflowEntries.AnyAsync())
        {
            var baseMonth = new DateTime(now.Year, now.Month, 1, 8, 0, 0, DateTimeKind.Utc);
            var entries = new List<CashflowEntry>();
            decimal[] ptIncome = { 18500000m, 21000000m, 24500000m, 28000000m, 34200000m, 40720000m };
            decimal[] dsProfit = { 11200000m, 14600000m, 16800000m, 19400000m, 22900000m, 26500000m };
            decimal[] livingExp = { 13500000m, 14200000m, 14800000m, 15200000m, 15900000m, 16100000m };
            decimal[] opsExp = { 3200000m, 3800000m, 4100000m, 4500000m, 4900000m, 5200000m };
            decimal[] taxRes = { 2100000m, 2450000m, 2850000m, 3300000m, 3950000m, 4650000m };

            for (var i = 0; i < 6; i++)
            {
                var offset = i - 5;
                var d = baseMonth.AddMonths(offset);
                var ym = d.ToString("yyyyMM");
                var label = d.ToString("MM/yyyy");

                entries.Add(new CashflowEntry
                {
                    EntryCode = $"CF-PT-{ym}",
                    OccurredDate = d.AddDays(4),
                    EntryType = "Income",
                    SourceCategory = "PartTimeFreelance",
                    Title = $"Thu nhập Freelance & Part-time IT tháng {label}",
                    Counterparty = i >= 4 ? "Nordic SaaS / Saigon Cloud" : "Khách hàng Remote APAC",
                    Currency = "VND",
                    OriginalAmount = ptIncome[i],
                    FxRateToVnd = 1m,
                    AmountVnd = ptIncome[i],
                    TaxWithheldVnd = Math.Round(ptIncome[i] * 0.07m, 0),
                    LinkedReferenceCode = i == 5 ? "DEAL-2026-002" : i == 4 ? "DEAL-2026-001" : "",
                    Notes = "Quy đổi tỷ giá ngân hàng thực nhận.",
                    CreatedAtUtc = d.AddDays(4)
                });

                entries.Add(new CashflowEntry
                {
                    EntryCode = $"CF-DS-{ym}",
                    OccurredDate = d.AddDays(10),
                    EntryType = "Income",
                    SourceCategory = "DropshipNetProfit",
                    Title = $"Lãi ròng TMĐT & Dropship 1688 tháng {label}",
                    Counterparty = "Shopee / TikTok Shop / Website",
                    Currency = "VND",
                    OriginalAmount = dsProfit[i],
                    FxRateToVnd = 1m,
                    AmountVnd = dsProfit[i],
                    TaxWithheldVnd = Math.Round(dsProfit[i] * 0.015m, 0),
                    Notes = "Đã trừ giá vốn Landed Cost, phí sàn 2026 & Ads.",
                    CreatedAtUtc = d.AddDays(10)
                });

                entries.Add(new CashflowEntry
                {
                    EntryCode = $"CF-LIV-{ym}",
                    OccurredDate = d.AddDays(15),
                    EntryType = "Expense",
                    SourceCategory = "LivingExpense",
                    Title = $"Chi phí sinh hoạt & nhà ở tháng {label}",
                    Counterparty = "Chi tiêu cá nhân",
                    Currency = "VND",
                    OriginalAmount = livingExp[i],
                    FxRateToVnd = 1m,
                    AmountVnd = livingExp[i],
                    IsTaxDeductible = false,
                    Notes = "Tiền nhà, ăn uống, di chuyển.",
                    CreatedAtUtc = d.AddDays(15)
                });

                entries.Add(new CashflowEntry
                {
                    EntryCode = $"CF-OPS-{ym}",
                    OccurredDate = d.AddDays(18),
                    EntryType = "Expense",
                    SourceCategory = "AdsAndTools",
                    Title = $"Chi phí Cloud, AI Tools & Dự phòng Ads tháng {label}",
                    Counterparty = "Render / Neon / Meta / TikTok Ads",
                    Currency = "VND",
                    OriginalAmount = opsExp[i],
                    FxRateToVnd = 1m,
                    AmountVnd = opsExp[i],
                    IsTaxDeductible = true,
                    Notes = "Hóa đơn dịch vụ phục vụ vận hành & test sản phẩm.",
                    CreatedAtUtc = d.AddDays(18)
                });

                entries.Add(new CashflowEntry
                {
                    EntryCode = $"CF-TAX-{ym}",
                    OccurredDate = d.AddDays(22),
                    EntryType = "TaxReserve",
                    SourceCategory = "TaxReserve2026",
                    Title = $"Trích lập Quỹ Dự phòng Thuế 2026 tháng {label}",
                    Counterparty = "TK Dự phòng Thuế NĐ141/NĐ117",
                    Currency = "VND",
                    OriginalAmount = taxRes[i],
                    FxRateToVnd = 1m,
                    AmountVnd = taxRes[i],
                    TaxWithheldVnd = taxRes[i],
                    Notes = "Dự phòng 1.5% hàng hóa + 7% dịch vụ HKD 2026.",
                    CreatedAtUtc = d.AddDays(22)
                });
            }

            db.CashflowEntries.AddRange(entries);
        }

        if (!await db.OpsAlertRules.AnyAsync())
        {
            db.OpsAlertRules.AddRange(
                new OpsAlertRule
                {
                    RuleCode = "RULE_RUNWAY_MIN_6M",
                    RuleName = "Cảnh báo Runway Cá nhân dưới 6 tháng",
                    MetricScope = "CashflowRunway",
                    Comparator = "LT",
                    ThresholdValue = 6m,
                    Severity = "Critical",
                    Channel = "InApp",
                    IsEnabled = true,
                    Description = "Đảm bảo quỹ dự phòng đủ chi tiêu tối thiểu 6 tháng liên tục.",
                    CreatedAtUtc = now.AddDays(-10)
                },
                new OpsAlertRule
                {
                    RuleCode = "RULE_YTD_TAX_850M",
                    RuleName = "Ngưỡng doanh thu HKD 2026 chạm 85% mốc 1 tỷ (850tr)",
                    MetricScope = "TaxThresholdYtd2026",
                    Comparator = "GTE",
                    ThresholdValue = 850000000m,
                    Severity = "Warning",
                    Channel = "InApp",
                    IsEnabled = true,
                    Description = "Chuẩn bị hồ sơ chuyển chế độ kê khai hoặc tối ưu pháp nhân theo NĐ 141/2026.",
                    CreatedAtUtc = now.AddDays(-9)
                },
                new OpsAlertRule
                {
                    RuleCode = "RULE_MONTHLY_BURN_CAP",
                    RuleName = "Kiểm soát Chi tiêu & Vận hành Tháng vượt 25 triệu",
                    MetricScope = "MonthlyExpenseCap",
                    Comparator = "GT",
                    ThresholdValue = 25000000m,
                    Severity = "Warning",
                    Channel = "InApp",
                    IsEnabled = true,
                    Description = "Cảnh báo khi chi phí sinh hoạt + Ads/Tools trong tháng vượt trần 25.000.000đ.",
                    CreatedAtUtc = now.AddDays(-7)
                },
                new OpsAlertRule
                {
                    RuleCode = "RULE_JOB_FAIL_RATE",
                    RuleName = "Tỷ lệ lỗi Scheduled Jobs vượt 15%",
                    MetricScope = "JobFailureRate",
                    Comparator = "GT",
                    ThresholdValue = 15m,
                    Severity = "Critical",
                    Channel = "EmailDryRun",
                    IsEnabled = true,
                    Description = "Kiểm tra nhật ký thực thi Job tự động gần nhất để xử lý timeout hoặc API upstream.",
                    CreatedAtUtc = now.AddDays(-5)
                },
                new OpsAlertRule
                {
                    RuleCode = "RULE_PIPELINE_STALE",
                    RuleName = "Lead Freelance chất lượng cao (>=85%) chưa xử lý > 3 tin",
                    MetricScope = "PipelineStaleLeads",
                    Comparator = "GT",
                    ThresholdValue = 3m,
                    Severity = "Info",
                    Channel = "InApp",
                    IsEnabled = true,
                    Description = "Nhắc đẩy cơ hội Remote Match >= 85% sang Pipeline Hợp đồng để không bỏ lỡ deadline.",
                    CreatedAtUtc = now.AddDays(-3)
                }
            );
        }

        await db.SaveChangesAsync();
        await B2bLeadSeeder.SeedAsync(db);
        await B2bLeadSeeder.SeedDuplicatesAndAutomationAsync(db);
        await OpsBiAndHrSeeder.SeedAsync(db);
    }

    private static EcommerceOrder CreateSeedOrder(
        string code,
        string channel,
        string customer,
        string email,
        EcommerceProduct sku,
        int qty,
        string status,
        int? rating,
        string notes,
        DateTime createdAt,
        IProfitCalculatorService calc)
    {
        var order = new EcommerceOrder
        {
            OrderCode = code,
            Channel = channel,
            CustomerName = customer,
            CustomerEmail = email,
            ProductSku = sku.Sku,
            Quantity = qty,
            Status = status,
            Rating = rating,
            Notes = notes,
            CreatedAt = createdAt
        };
        calc.ApplyOrderFinancials(order, sku);
        return order;
    }
}
