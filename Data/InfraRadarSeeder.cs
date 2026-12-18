using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Data;

/// <summary>
/// Nạp dữ liệu khởi tạo idempotent cho Hạ tầng Cloud Free/Giá rẻ (&gt;= 26 nền tảng)
/// và Radar Web/App Hot (&gt;= 18 benchmark OSS/SaaS hàng đầu).
/// </summary>
public static class InfraRadarSeeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        var now = DateTime.UtcNow;

        var existingProviders = await db.CloudInfraProviders.ToListAsync();
        var canonicalNamesToSync = new HashSet<string>(StringComparer.Ordinal)
        {
            "Render", "Neon PostgreSQL", "Fly.io", "Koyeb", "Zeabur",
            "Turso LibSQL", "Upstash Redis", "Val Town", "Hugging Face Spaces"
        };

        var providers = new List<CloudInfraProvider>
        {
                new()
                {
                    Name = "Vercel",
                    Category = "Frontend/Edge",
                    WebsiteUrl = "https://vercel.com",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "100GB băng thông Edge CDN/tháng, build CI tự động từ GitHub, SSL wildcard & Preview URL không giới hạn",
                    RamCpuLimit = "Edge Network toàn cầu · Serverless 1024MB RAM / 10s",
                    SleepColdStart = "Serverless 0ms",
                    RequiresCard = false,
                    BestForStack = "React SPA, Vite, Next.js, Edge Proxy rewrite API",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = true,
                    IsNewLaunch = false,
                    Notes = "Xương sống Frontend cho 40 App VinaCore — bật Cache-Control s-maxage + stale-while-revalidate giúp phản hồi <50ms.",
                    CreatedAt = now.AddDays(-30),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Render",
                    Category = "Backend/Container",
                    WebsiteUrl = "https://render.com",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "750 giờ Web Service/tháng mỗi tài khoản, deploy Dockerfile/.NET 8 tự động từ Git, TLS miễn phí",
                    RamCpuLimit = "512MB RAM · 0.1 vCPU (Shared)",
                    SleepColdStart = "Ngủ sau 15 phút",
                    RequiresCard = false,
                    BestForStack = ".NET 8 Web API, Node.js, Go, Docker Container",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = true,
                    IsNewLaunch = false,
                    Notes = "Chia đều 4 tài khoản Render khả dụng (~750h/workspace/tháng; acc-1 gần chạm ngưỡng) + đẩy FE/Hot Auth lên Vercel & Cloudflare Workers.",
                    CreatedAt = now.AddDays(-30),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Cloudflare Pages & Workers",
                    Category = "Frontend/Edge",
                    WebsiteUrl = "https://pages.cloudflare.com",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "Băng thông Pages không giới hạn, 500 builds/tháng, 100.000 Workers requests/ngày tại 300+ PoP",
                    RamCpuLimit = "128MB Isolate RAM · 10ms CPU time/req (0ms cold start)",
                    SleepColdStart = "Serverless 0ms",
                    RequiresCard = false,
                    BestForStack = "React/Vite SPA, Edge Auth Gateway, API Cache Proxy",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = true,
                    IsNewLaunch = false,
                    Notes = "Phản hồi siêu nhanh tại Việt Nam (PoP Hà Nội/HCM/Singapore), không tính phí băng thông egress.",
                    CreatedAt = now.AddDays(-28),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Cloudflare R2",
                    Category = "Storage/CDN",
                    WebsiteUrl = "https://www.cloudflare.com/developer-platform/r2/",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "10GB lưu trữ S3-compatible miễn phí/tháng, 1 triệu Class A ops, 10 triệu Class B ops, 0đ phí egress",
                    RamCpuLimit = "Object Storage phân tán toàn cầu · S3 API",
                    SleepColdStart = "Không ngủ",
                    RequiresCard = true,
                    BestForStack = "Lưu ảnh sản phẩm, PDF HĐĐT TT78, file đính kèm, video 9:16",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = true,
                    IsNewLaunch = false,
                    Notes = "Cần liên kết thẻ xác minh nhưng $0 egress tuyệt đối — thay thế AWS S3 tiết kiệm 100% phí băng thông.",
                    CreatedAt = now.AddDays(-27),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "Cloudflare D1",
                    Category = "Database",
                    WebsiteUrl = "https://developers.cloudflare.com/d1/",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "5GB lưu trữ SQLite Edge, 5 triệu dòng đọc/ngày & 100.000 dòng ghi/ngày miễn phí",
                    RamCpuLimit = "SQLite phân tán sát Edge Workers",
                    SleepColdStart = "Serverless 0ms",
                    RequiresCard = false,
                    BestForStack = "Edge microservices, Config store, Feature flags, Audit log",
                    MonthlyCostUsd = 0m,
                    Rating = 4,
                    IsPinned = false,
                    IsNewLaunch = true,
                    Notes = "Kết hợp Cloudflare Workers cho độ trễ đọc cực thấp mà không tốn connection pool PostgreSQL.",
                    CreatedAt = now.AddDays(-20),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "Neon PostgreSQL",
                    Category = "Database",
                    WebsiteUrl = "https://neon.tech",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "1 GB/project (tối đa 20 GB / 100 project), 100 CU-hours/tháng mỗi project (~400h ở 0.25 CU), autoscale tới 2 CU & branching",
                    RamCpuLimit = "0.25–1 vCPU autoscale · 1GB RAM",
                    SleepColdStart = "Serverless 0ms",
                    RequiresCard = false,
                    BestForStack = ".NET 8 EF Core Npgsql, PostgreSQL 16/17, Multi-schema VinaCore",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = true,
                    IsNewLaunch = false,
                    Notes = "Luôn gắn Max Pool Size=5 trong connection string + IMemoryCache phía API để không cháy quota compute hours.",
                    CreatedAt = now.AddDays(-30),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Supabase",
                    Category = "Database",
                    WebsiteUrl = "https://supabase.com",
                    PricingTier = "Freemium",
                    FreeQuotaSummary = "2 dự án PostgreSQL miễn phí (500MB DB + 1GB Storage + 50.000 MAU Auth + Realtime WebSocket)",
                    RamCpuLimit = "500MB RAM · Shared ARM CPU",
                    SleepColdStart = "Ngủ sau 15 phút",
                    RequiresCard = false,
                    BestForStack = "PostgreSQL + Storage + Realtime + pgvector AI",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "Lưu ý: dự án free tạm dừng sau 7 ngày không có truy vấn — đặt cron ping nhẹ từ PersonalOpsHub để giữ sống.",
                    CreatedAt = now.AddDays(-25),
                    UpdatedAt = now.AddDays(-3)
                },
                new()
                {
                    Name = "Fly.io",
                    Category = "Backend/Container",
                    WebsiteUrl = "https://fly.io",
                    PricingTier = "Freemium",
                    FreeQuotaSummary = "Cần gắn thẻ Visa để nhận $5 credit miễn phí mỗi tháng (tối đa 3 Machine nhỏ tại Singapore `sin`; không thẻ chỉ được $1/7 ngày & tự tắt sau 5 phút)",
                    RamCpuLimit = "256MB–512MB RAM · Shared 1 vCPU · Anycast IP",
                    SleepColdStart = "Không ngủ",
                    RequiresCard = true,
                    BestForStack = "Docker .NET 8, SignalR/WebSocket, Go, Rust, SQLite + Litestream",
                    MonthlyCostUsd = 2.00m,
                    Rating = 5,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "Region Singapore (`sin`) ping về VN chỉ ~35ms, hỗ trợ auto-stop/auto-start nhanh (~300ms).",
                    CreatedAt = now.AddDays(-24),
                    UpdatedAt = now.AddDays(-3)
                },
                new()
                {
                    Name = "Railway",
                    Category = "Backend/Container",
                    WebsiteUrl = "https://railway.app",
                    PricingTier = "Freemium",
                    FreeQuotaSummary = "Trial $5 credit (30 ngày), gói Hobby $5/tháng tính theo tài nguyên dùng thật (RAM/CPU per second)",
                    RamCpuLimit = "Linh hoạt tối đa 8GB RAM / 8 vCPU theo mức dùng thực tế",
                    SleepColdStart = "Không ngủ",
                    RequiresCard = false,
                    BestForStack = "Monorepo nhiều microservice, Postgres + Redis + .NET 8",
                    MonthlyCostUsd = 5.00m,
                    Rating = 4,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "DX cực mượt, deploy nhiều service nội bộ qua private networking không tốn băng thông công khai.",
                    CreatedAt = now.AddDays(-24),
                    UpdatedAt = now.AddDays(-4)
                },
                new()
                {
                    Name = "Koyeb",
                    Category = "Backend/Container",
                    WebsiteUrl = "https://www.koyeb.com",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "1 Web Service Free vĩnh viễn (512MB RAM, 0.1 vCPU, 2GB SSD) deploy trực tiếp Docker/GitHub",
                    RamCpuLimit = "512MB RAM · 0.1 vCPU · Auto HTTPS",
                    SleepColdStart = "Ngủ sau 15 phút",
                    RequiresCard = true,
                    BestForStack = ".NET 8 Container, FastAPI, Node.js, Worker API",
                    MonthlyCostUsd = 0m,
                    Rating = 4,
                    IsPinned = false,
                    IsNewLaunch = true,
                    Notes = "Lưu ý kiểm chứng: bắt buộc gắn thẻ tín dụng chống lạm dụng (tạm giữ pre-auth $29 rồi hủy); bản Free dùng được region Frankfurt / Washington (0.1 vCPU, ngủ sau 1h).",
                    CreatedAt = now.AddDays(-18),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "Zeabur",
                    Category = "Backend/Container",
                    WebsiteUrl = "https://zeabur.com",
                    PricingTier = "Freemium",
                    FreeQuotaSummary = "CẢNH BÁO NGỪNG HOẠT ĐỘNG: Zeabur thông báo đóng cửa vĩnh viễn toàn bộ dịch vụ từ 31/12/2026 — chỉ dùng để tham khảo chuyển đổi sang Coolify / Zeabur OSS.",
                    RamCpuLimit = "Ngừng dịch vụ Cloud từ 31/12/2026",
                    SleepColdStart = "Sắp ngừng hoạt động",
                    RequiresCard = false,
                    BestForStack = "Không khuyến nghị mở dự án mới (migrate sang Coolify/Hetzner hoặc Render)",
                    MonthlyCostUsd = 0m,
                    Rating = 1,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "Đã kiểm chứng 12/2026: Zeabur công bố đóng cửa vĩnh viễn vào 31/12/2026. Người dùng cũ cần sao lưu dữ liệu ngay.",
                    CreatedAt = now.AddDays(-15),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Deno Deploy",
                    Category = "Frontend/Edge",
                    WebsiteUrl = "https://deno.com/deploy",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "1 triệu requests/tháng & 100GB băng thông miễn phí trên 35+ Edge regions toàn cầu",
                    RamCpuLimit = "512MB RAM · V8 Isolate 0ms cold start",
                    SleepColdStart = "Serverless 0ms",
                    RequiresCard = false,
                    BestForStack = "TypeScript Edge API, Webhook proxy, Deno KV, Cron jobs",
                    MonthlyCostUsd = 0m,
                    Rating = 4,
                    IsPinned = false,
                    IsNewLaunch = true,
                    Notes = "Tích hợp sẵn Deno Cron + Deno KV miễn phí, viết webhook trung gian cực gọn không cần Docker.",
                    CreatedAt = now.AddDays(-16),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "Netlify",
                    Category = "Frontend/Edge",
                    WebsiteUrl = "https://www.netlify.com",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "100GB băng thông/tháng, 300 phút build, 125.000 Serverless Functions & Forms miễn phí",
                    RamCpuLimit = "CDN toàn cầu · Edge Functions 50ms CPU",
                    SleepColdStart = "Serverless 0ms",
                    RequiresCard = false,
                    BestForStack = "Landing page bán hàng, Vite React SPA, Docs tĩnh",
                    MonthlyCostUsd = 0m,
                    Rating = 4,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "Rất ổn để chia tải Frontend hoặc host landing page giới thiệu từng nhóm phần mềm VinaCore.",
                    CreatedAt = now.AddDays(-26),
                    UpdatedAt = now.AddDays(-4)
                },
                new()
                {
                    Name = "GitHub Pages & GHCR",
                    Category = "Frontend/Edge",
                    WebsiteUrl = "https://pages.github.com",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "Host static site công khai miễn phí (100GB/tháng) + GitHub Container Registry không giới hạn public Docker image",
                    RamCpuLimit = "Fastly Global CDN · 2.000 phút GitHub Actions/tháng",
                    SleepColdStart = "Không ngủ",
                    RequiresCard = false,
                    BestForStack = "Static SPA, Docker image CI/CD, Docs & Status Page",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "Dùng GitHub Actions build sẵn image đẩy lên GHCR giúp Render/VPS pull về chạy trong 10 giây, tránh hết RAM lúc build.",
                    CreatedAt = now.AddDays(-29),
                    UpdatedAt = now.AddDays(-3)
                },
                new()
                {
                    Name = "Turso LibSQL",
                    Category = "Database",
                    WebsiteUrl = "https://turso.tech",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "100 database SQLite/LibSQL miễn phí, 5 GB lưu trữ tổng, 500 triệu dòng đọc & 10 triệu dòng ghi/tháng (bản 9GB thuộc gói Developer $4.99/tháng)",
                    RamCpuLimit = "Embedded Replica đọc ngay trong RAM/SSD app (0ms latency)",
                    SleepColdStart = "Serverless 0ms",
                    RequiresCard = false,
                    BestForStack = "Multi-tenant per-customer DB, Read-heavy catalogs, Edge API",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = false,
                    IsNewLaunch = true,
                    Notes = "Đột phá cho mô hình 1 DB riêng cho mỗi doanh nghiệp SME với chi phí $0 — đọc local replica siêu nhanh.",
                    CreatedAt = now.AddDays(-14),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Upstash Redis",
                    Category = "Database",
                    WebsiteUrl = "https://upstash.com",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "500.000 commands/tháng, 250 MB dung lượng lưu trữ & 10 GB băng thông/tháng miễn phí (không cần thẻ)",
                    RamCpuLimit = "250 MB Storage · HTTP REST & TLS Redis",
                    SleepColdStart = "Serverless 0ms",
                    RequiresCard = false,
                    BestForStack = "Distributed Cache, Rate Limiting, Session Token, Webhook Queue",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "Bổ sung hoàn hảo phía trên IMemoryCache khi chạy nhiều replica hoặc cần chia sẻ cache giữa nhiều App VinaCore.",
                    CreatedAt = now.AddDays(-25),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "CockroachDB Serverless",
                    Category = "Database",
                    WebsiteUrl = "https://www.cockroachlabs.com",
                    PricingTier = "Freemium",
                    FreeQuotaSummary = "10GB lưu trữ & 50 triệu Request Units/tháng miễn phí — PostgreSQL wire-compatible chịu lỗi cao",
                    RamCpuLimit = "Distributed SQL Serverless · Auto-scale",
                    SleepColdStart = "Serverless 0ms",
                    RequiresCard = false,
                    BestForStack = "Sổ cái tài chính, Dữ liệu quan trọng cần multi-region",
                    MonthlyCostUsd = 0m,
                    Rating = 4,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "Dung lượng free tới 10GB (gấp 20 lần Neon Free), tương thích driver Npgsql cho các bảng lưu trữ lớn.",
                    CreatedAt = now.AddDays(-22),
                    UpdatedAt = now.AddDays(-5)
                },
                new()
                {
                    Name = "MongoDB Atlas",
                    Category = "Database",
                    WebsiteUrl = "https://www.mongodb.com/atlas",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "Cluster M0 512MB miễn phí vĩnh viễn, chọn thẳng AWS Singapore (`ap-southeast-1`), Atlas Vector Search",
                    RamCpuLimit = "Shared RAM · 512MB Storage · 500 connections",
                    SleepColdStart = "Không ngủ",
                    RequiresCard = false,
                    BestForStack = "Log sự kiện JSON linh hoạt, AI Vector Search, Catalog động",
                    MonthlyCostUsd = 0m,
                    Rating = 4,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "Không bao giờ ngủ như Supabase Free, hợp lưu log crawl, snapshot thị trường và vector embedding.",
                    CreatedAt = now.AddDays(-27),
                    UpdatedAt = now.AddDays(-4)
                },
                new()
                {
                    Name = "Brevo Email",
                    Category = "Email/Notify",
                    WebsiteUrl = "https://www.brevo.com",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "300 email/ngày (~9.000 email/tháng) miễn phí vĩnh viễn qua REST API & SMTP, không cần thẻ",
                    RamCpuLimit = "Transactional & Marketing Email API · Webhook tracking",
                    SleepColdStart = "Không ngủ",
                    RequiresCard = false,
                    BestForStack = "Email OTP, Gửi HĐĐT, Chăm sóc B2B Lead Finder, CSKH",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = true,
                    IsNewLaunch = false,
                    Notes = "Đang tích hợp trực tiếp trong PersonalOpsHub Lead Finder & Email Studio với tỉ lệ vào Inbox cao.",
                    CreatedAt = now.AddDays(-30),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Resend",
                    Category = "Email/Notify",
                    WebsiteUrl = "https://resend.com",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "3.000 email/tháng (100 email/ngày) miễn phí, hỗ trợ React Email, DKIM/SPF cấu hình 1 phút",
                    RamCpuLimit = "Developer-first Email REST API · Latency thấp",
                    SleepColdStart = "Serverless 0ms",
                    RequiresCard = false,
                    BestForStack = "Email giao dịch SaaS, Xác thực MiniSSO, Báo giá tự động",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = false,
                    IsNewLaunch = true,
                    Notes = "API cực sạch, có thể dùng song song Brevo làm kênh dự phòng (failover) khi gửi vượt 300 mail/ngày.",
                    CreatedAt = now.AddDays(-17),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "Oracle Cloud Always Free",
                    Category = "VPS Giá Rẻ",
                    WebsiteUrl = "https://www.oracle.com/cloud/free/",
                    PricingTier = "Free 100%",
                    FreeQuotaSummary = "4 OCPU Ampere ARM + 24GB RAM + 200GB Block Storage + 10TB băng thông/tháng MIỄN PHÍ TRỌN ĐỜI",
                    RamCpuLimit = "24GB RAM · 4 ARM vCPU (hoặc 2 AMD Micro 1GB RAM)",
                    SleepColdStart = "Không ngủ",
                    RequiresCard = true,
                    BestForStack = "Chạy gọn toàn bộ 40 App VinaCore + PostgreSQL + Coolify trên 1 máy!",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = true,
                    IsNewLaunch = false,
                    Notes = "Vua Free-tier nếu đăng ký qua bước thẻ Visa: 24GB RAM đủ gánh Docker Compose cả hệ sinh thái không bao giờ ngủ.",
                    CreatedAt = now.AddDays(-25),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Hugging Face Spaces",
                    Category = "AI/GPU",
                    WebsiteUrl = "https://huggingface.co/spaces",
                    PricingTier = "Freemium",
                    FreeQuotaSummary = "Tài khoản Free chỉ chạy Static Space (HTML/SPA); muốn chạy Gradio hoặc Docker Space trên CPU Basic (2 vCPU + 16GB RAM) API hiện yêu cầu gói PRO ($9/tháng)",
                    RamCpuLimit = "Free: Static CDN · PRO ($9/mo): 16GB RAM Docker/Gradio + ZeroGPU",
                    SleepColdStart = "Static 0ms / PRO ngủ 48h",
                    RequiresCard = true,
                    BestForStack = "Static SPA miễn phí; hoặc gói PRO $9/tháng chạy Docker AI Inference/OCR",
                    MonthlyCostUsd = 9m,
                    Rating = 3,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "Đã kiểm chứng trực tiếp bằng API Hugging Face 12/2026: gọi tạo Docker Space cpu-basic trên tài khoản Free bị chặn HTTP 402 yêu cầu nâng PRO ($9/tháng).",
                    CreatedAt = now.AddDays(-21),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Coolify + Hetzner VPS",
                    Category = "VPS Giá Rẻ",
                    WebsiteUrl = "https://www.hetzner.com/cloud/",
                    PricingTier = "Giá rẻ < $5/tháng",
                    FreeQuotaSummary = "CX22/CAX11 chỉ €3.79–€4.35/tháng (~$4.50): 2–4 vCPU, 4GB RAM, 40GB NVMe, 20TB traffic + cài Coolify PaaS miễn phí",
                    RamCpuLimit = "4GB RAM · 2–4 vCPU · 40GB NVMe SSD",
                    SleepColdStart = "Không ngủ",
                    RequiresCard = true,
                    BestForStack = "Tự chủ PaaS giống Vercel/Render, chạy 10–15 app .NET 8 + Postgres",
                    MonthlyCostUsd = 4.50m,
                    Rating = 5,
                    IsPinned = true,
                    IsNewLaunch = true,
                    Notes = "Tỉ lệ hiệu năng/giá tốt nhất thị trường — kết hợp Coolify cho auto-deploy GitHub, SSL Let's Encrypt & Backup S3.",
                    CreatedAt = now.AddDays(-19),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Contabo VPS",
                    Category = "VPS Giá Rẻ",
                    WebsiteUrl = "https://contabo.com/en/vps/",
                    PricingTier = "Giá rẻ < $5/tháng",
                    FreeQuotaSummary = "Cloud VPS 1 giá ~$4.95/tháng: 4 vCPU, 6GB RAM, 100GB NVMe (có tùy chọn datacenter Singapore)",
                    RamCpuLimit = "6GB RAM · 4 vCPU · 100GB NVMe",
                    SleepColdStart = "Không ngủ",
                    RequiresCard = true,
                    BestForStack = "Nhiều container Docker, PostgreSQL self-host, Cron & Scraping",
                    MonthlyCostUsd = 4.95m,
                    Rating = 4,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "RAM lớn nhất phân khúc dưới $5/tháng, cực hợp chạy đồng thời nhiều backend .NET 8 + Redis + Postgres.",
                    CreatedAt = now.AddDays(-23),
                    UpdatedAt = now.AddDays(-3)
                },
                new()
                {
                    Name = "DigitalOcean App Platform",
                    Category = "Backend/Container",
                    WebsiteUrl = "https://www.digitalocean.com/products/app-platform",
                    PricingTier = "Freemium",
                    FreeQuotaSummary = "Miễn phí 3 Static Sites; Container nhỏ nhất từ $4–$5/tháng (512MB RAM) đặt tại Singapore `sgp1`",
                    RamCpuLimit = "512MB RAM · 1 Shared vCPU · Singapore `sgp1`",
                    SleepColdStart = "Không ngủ",
                    RequiresCard = true,
                    BestForStack = "Production API cần uptime ổn định ở Singapore không cold-start",
                    MonthlyCostUsd = 4.00m,
                    Rating = 4,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "Có thể tận dụng GitHub Student Pack ($200 credit) hoặc nâng cấp nhanh cho app trọng yếu như MiniSSO.",
                    CreatedAt = now.AddDays(-26),
                    UpdatedAt = now.AddDays(-5)
                },
                new()
                {
                    Name = "Val Town",
                    Category = "Frontend/Edge",
                    WebsiteUrl = "https://www.val.town",
                    PricingTier = "Freemium",
                    FreeQuotaSummary = "CẢNH BÁO NGỪNG HOẠT ĐỘNG: Val Town thông báo đóng cửa vĩnh viễn ngày 10/01/2027 — chuyển cron/webhook sang Cloudflare Workers hoặc Deno Deploy.",
                    RamCpuLimit = "Sắp ngừng hoạt động (10/01/2027)",
                    SleepColdStart = "Ngừng nhận mới",
                    RequiresCard = false,
                    BestForStack = "Chỉ bảo trì cũ — khuyến nghị dùng Deno Deploy / Cloudflare Workers Cron",
                    MonthlyCostUsd = 0m,
                    Rating = 2,
                    IsPinned = false,
                    IsNewLaunch = false,
                    Notes = "Đã kiểm chứng 12/2026: Val Town công bố wind-down & đóng cửa 10/01/2027. Dùng Deno Deploy hoặc Cloudflare Workers thay thế.",
                    CreatedAt = now.AddDays(-12),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Modal",
                    Category = "AI/GPU",
                    WebsiteUrl = "https://modal.com",
                    PricingTier = "Mới ra mắt",
                    FreeQuotaSummary = "$30/tháng GPU/CPU Serverless credit MIỄN PHÍ vĩnh viễn (trả theo giây thực chạy, không chạy = $0)",
                    RamCpuLimit = "T4 / L4 / A10G / A100 GPU on-demand · Cold start ~1–3s",
                    SleepColdStart = "Serverless 0ms",
                    RequiresCard = false,
                    BestForStack = "Render AI Video, Whisper Speech-to-Text, OCR hóa đơn tốc độ cao",
                    MonthlyCostUsd = 0m,
                    Rating = 5,
                    IsPinned = false,
                    IsNewLaunch = true,
                    Notes = "$30 credit mỗi tháng miễn phí mà không cần thẻ — quá đỉnh cho AI Video Studio & xử lý PDF/OCR bằng Python GPU.",
                    CreatedAt = now.AddDays(-10),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Coolify Cloud",
                    Category = "Backend/Container",
                    WebsiteUrl = "https://coolify.io/cloud/",
                    PricingTier = "Giá rẻ < $5/tháng",
                    FreeQuotaSummary = "$5/tháng quản lý tối đa 2 server (BYO VPS Hetzner/Oracle/Contabo) với Auto-deploy, SSL & Monitoring",
                    RamCpuLimit = "Control Plane quản trị PaaS tập trung (không tốn RAM trên VPS của bạn)",
                    SleepColdStart = "Không ngủ",
                    RequiresCard = true,
                    BestForStack = "Quản trị tập trung toàn bộ fleet Docker & DB của 40 App VinaCore",
                    MonthlyCostUsd = 5.00m,
                    Rating = 5,
                    IsPinned = false,
                    IsNewLaunch = true,
                    Notes = "Hoặc tự cài Coolify OSS hoàn toàn $0 trên chính VPS Hetzner/Oracle Cloud để tiết kiệm $5/tháng.",
                    CreatedAt = now.AddDays(-11),
                    UpdatedAt = now.AddDays(-1)
                }
            };

        if (existingProviders.Count == 0)
        {
            db.CloudInfraProviders.AddRange(providers);
            await db.SaveChangesAsync();
        }
        else
        {
            var byName = providers.ToDictionary(p => p.Name, StringComparer.OrdinalIgnoreCase);
            var changed = false;
            foreach (var cur in existingProviders)
            {
                if (canonicalNamesToSync.Contains(cur.Name) && byName.TryGetValue(cur.Name, out var target))
                {
                    if (cur.FreeQuotaSummary != target.FreeQuotaSummary ||
                        cur.Notes != target.Notes ||
                        cur.PricingTier != target.PricingTier ||
                        cur.RequiresCard != target.RequiresCard ||
                        cur.Rating != target.Rating)
                    {
                        cur.PricingTier = target.PricingTier;
                        cur.FreeQuotaSummary = target.FreeQuotaSummary;
                        cur.RamCpuLimit = target.RamCpuLimit;
                        cur.SleepColdStart = target.SleepColdStart;
                        cur.RequiresCard = target.RequiresCard;
                        cur.BestForStack = target.BestForStack;
                        cur.Rating = target.Rating;
                        cur.IsNewLaunch = target.IsNewLaunch;
                        cur.Notes = target.Notes;
                        cur.UpdatedAt = now;
                        changed = true;
                    }
                }
            }
            if (changed)
            {
                await db.SaveChangesAsync();
            }
        }

        if (!await db.HotWebAppItems.AnyAsync())
        {
            var webApps = new List<HotWebAppItem>
            {
                new()
                {
                    Name = "shadcn-admin",
                    RepoFullName = "satnaing/shadcn-admin",
                    LiveUrl = "https://shadcn-admin.netlify.app",
                    Category = "UI/UX Admin",
                    Stars = 9800,
                    TechStack = "React 19, Vite, Tailwind CSS, TanStack Router, Radix UI",
                    SmoothnessLogic = "Command Palette (Ctrl+K), Collapsible Sidebar mượt bằng CSS transition GPU, Skeleton table 0-CLS, Faceted Filters & Pagination chuẩn Enterprise.",
                    ApplyToVinaCoreApps = "VinaCore UI-Kit, PersonalOpsHub, MiniAccounting, MiniHR",
                    Source = "VinaCore Radar",
                    Status = "applied",
                    IsBookmarked = true,
                    Notes = "Đã học chuẩn VinaKpiStrip, VinaListToolbar và CommandPalette Ctrl+K.",
                    DiscoveredAt = now.AddDays(-25),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Twenty CRM",
                    RepoFullName = "twentyhq/twenty",
                    LiveUrl = "https://twenty.com",
                    Category = "CRM & SaaS",
                    Stars = 28500,
                    TechStack = "React, TypeScript, NestJS, GraphQL, PostgreSQL, Recoil",
                    SmoothnessLogic = "Saved Views Bar (ghim phân khúc bộ lọc), Inline Table Editing không cần mở modal, Optimistic UI cập nhật tức thì <16ms, Keyboard-first navigation.",
                    ApplyToVinaCoreApps = "MiniCSKH, MiniDMS, PersonalOpsHub Lead Finder",
                    Source = "VinaCore Radar",
                    Status = "applied",
                    IsBookmarked = true,
                    Notes = "Nguồn cảm hứng trực tiếp cho VinaSavedViewsBar & chế độ Kanban mượt không giật.",
                    DiscoveredAt = now.AddDays(-24),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Plane Project & Kanban",
                    RepoFullName = "makeplane/plane",
                    LiveUrl = "https://plane.so",
                    Category = "Workflow & Kanban",
                    Stars = 35200,
                    TechStack = "Next.js, React, MobX, Django, PostgreSQL, Redis",
                    SmoothnessLogic = "Optimistic Drag-and-Drop Kanban, Local State Store sync nền (zero spinner khi chuyển trạng thái), Virtualized Issue List & Quick-Peek Side Drawer.",
                    ApplyToVinaCoreApps = "MiniWork, MiniProject, PersonalOpsHub Pipeline",
                    Source = "VinaCore Radar",
                    Status = "analyzing",
                    IsBookmarked = true,
                    Notes = "Học kỹ cách kéo thả mượt 60fps + slide-over detail drawer không reload danh sách.",
                    DiscoveredAt = now.AddDays(-22),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "Cal.com Scheduling",
                    RepoFullName = "calcom/cal.diy",
                    LiveUrl = "https://cal.com",
                    Category = "CRM & SaaS",
                    Stars = 36400,
                    TechStack = "Next.js, TypeScript, tRPC, Prisma, PostgreSQL, Tailwind",
                    SmoothnessLogic = "Prefetch slot lịch theo tháng, Edge Caching trang đặt lịch công khai (s-maxage=60), Timezone auto-detect & Booking Flow 2 bước siêu gọn.",
                    ApplyToVinaCoreApps = "MiniBooking, MiniService, MiniClinic, MiniSalon",
                    Source = "VinaCore Radar",
                    Status = "analyzing",
                    IsBookmarked = true,
                    Notes = "Áp dụng luồng chọn khung giờ tức thì và Edge Cache trang công khai cho MiniBooking.",
                    DiscoveredAt = now.AddDays(-21),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "Chatwoot Omnichannel",
                    RepoFullName = "chatwoot/chatwoot",
                    LiveUrl = "https://www.chatwoot.com",
                    Category = "CRM & SaaS",
                    Stars = 23100,
                    TechStack = "Vue 3, Ruby on Rails, PostgreSQL, Redis, ActionCable WebSocket",
                    SmoothnessLogic = "3-Pane Inbox không reload trang, WebSocket đẩy tin nhắn realtime + Optimistic send message, Canned Responses gõ `/` và bộ lọc Saved Segment.",
                    ApplyToVinaCoreApps = "MiniCSKH, MiniChat, MiniSupport",
                    Source = "VinaCore Radar",
                    Status = "watching",
                    IsBookmarked = false,
                    Notes = "Rất hay ở cơ chế gõ phím tắt `/` chèn mẫu trả lời nhanh CSKH đa kênh.",
                    DiscoveredAt = now.AddDays(-20),
                    UpdatedAt = now.AddDays(-3)
                },
                new()
                {
                    Name = "Documenso E-Sign",
                    RepoFullName = "documenso/documenso",
                    LiveUrl = "https://documenso.com",
                    Category = "Workflow & Kanban",
                    Stars = 10900,
                    TechStack = "Next.js, TypeScript, tRPC, Prisma, PDF-lib, PostgreSQL",
                    SmoothnessLogic = "Kéo thả chữ ký trực tiếp trên PDF Canvas zoom mượt, Pre-render từng trang PDF theo viewport (Lazy page rendering) giảm 70% RAM trình duyệt.",
                    ApplyToVinaCoreApps = "MiniContract, QinvoiceLite, MiniSign",
                    Source = "VinaCore Radar",
                    Status = "analyzing",
                    IsBookmarked = true,
                    Notes = "Học kỹ thuật render PDF lazy-page và Nhật ký kiểm toán chi tiết cho ký số HĐĐT / Hợp đồng.",
                    DiscoveredAt = now.AddDays(-19),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "Refine Enterprise Framework",
                    RepoFullName = "refinedev/refine",
                    LiveUrl = "https://refine.dev",
                    Category = "UI/UX Admin",
                    Stars = 30400,
                    TechStack = "React, TypeScript, TanStack Query, Headless CRUD",
                    SmoothnessLogic = "Headless Data Provider tự động SWR caching, Auto-invalidation khi Create/Update/Delete, Undoable Optimistic Mutation (hoàn tác 5 giây trước khi gọi API).",
                    ApplyToVinaCoreApps = "Toàn bộ 40 App VinaCore (VinaCore Client Layer)",
                    Source = "VinaCore Radar",
                    Status = "applied",
                    IsBookmarked = true,
                    Notes = "Mẫu kiến trúc chuẩn cho Undoable Delete & tự động làm mới cache sau khi ghi.",
                    DiscoveredAt = now.AddDays(-18),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "TanStack Table v8",
                    RepoFullName = "TanStack/table",
                    LiveUrl = "https://tanstack.com/table",
                    Category = "UI/UX Admin",
                    Stars = 26300,
                    TechStack = "TypeScript, React, Headless Virtualized Grid",
                    SmoothnessLogic = "Headless 100%, Column Pinning/Resizing/Visibility, kết hợp Row Virtualization hiển thị 10.000+ dòng ở 60fps chỉ tốn <15MB RAM.",
                    ApplyToVinaCoreApps = "VinaDataGrid, MiniWMS, MiniAccounting, PersonalOpsHub",
                    Source = "VinaCore Radar",
                    Status = "applied",
                    IsBookmarked = true,
                    Notes = "Chuẩn vàng cho bảng nghiệp vụ lớn (Sổ cái, Tồn kho, Danh sách hóa đơn).",
                    DiscoveredAt = now.AddDays(-18),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "TanStack Query (SWR Cache)",
                    RepoFullName = "TanStack/query",
                    LiveUrl = "https://tanstack.com/query",
                    Category = "DevTools & Infra",
                    Stars = 44500,
                    TechStack = "TypeScript, React, In-Memory SWR Cache Engine",
                    SmoothnessLogic = "Stale-While-Revalidate ngay trong RAM trình duyệt, Request Deduplication (chống gọi trùng API), Background Refetch & Prefetch khi hover tab.",
                    ApplyToVinaCoreApps = "Toàn bộ 40 App VinaCore — giảm 80% request tới Render/Neon",
                    Source = "VinaCore Radar",
                    Status = "applied",
                    IsBookmarked = true,
                    Notes = "Bí quyết cốt lõi giúp chuyển tab 0ms ngay cả khi backend Render đang ngủ hoặc mạng chậm.",
                    DiscoveredAt = now.AddDays(-18),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "shadcn/ui",
                    RepoFullName = "shadcn-ui/ui",
                    LiveUrl = "https://ui.shadcn.com",
                    Category = "UI/UX Admin",
                    Stars = 84500,
                    TechStack = "React, Radix UI, Tailwind CSS, CSS Variables",
                    SmoothnessLogic = "Zero-runtime CSS tokens, Accessible Primitives (Focus trap, ESC close, Keyboard arrows), Copy-owned components không phình bundle vendor.",
                    ApplyToVinaCoreApps = "VinaCore UI-Kit (@vinacore/ui-kit)",
                    Source = "VinaCore Radar",
                    Status = "applied",
                    IsBookmarked = true,
                    Notes = "Giữ bundle frontend cực gọn (<350KB) và thống nhất thiết kế toàn hệ sinh thái.",
                    DiscoveredAt = now.AddDays(-25),
                    UpdatedAt = now.AddDays(-3)
                },
                new()
                {
                    Name = "MedusaJS Commerce",
                    RepoFullName = "medusajs/medusa",
                    LiveUrl = "https://medusajs.com",
                    Category = "E-Commerce",
                    Stars = 28100,
                    TechStack = "Node.js, TypeScript, React, PostgreSQL, Redis",
                    SmoothnessLogic = "Modular Commerce Engine tách biệt Inventory/Pricing/Cart, Optimistic Cart Drawer, Edge Cached Product Catalog & Event-driven Workflow.",
                    ApplyToVinaCoreApps = "MiniPOS, MiniShop, PersonalOpsHub TMĐT",
                    Source = "VinaCore Radar",
                    Status = "watching",
                    IsBookmarked = false,
                    Notes = "Tham khảo luồng xử lý biến thể SKU, giỏ hàng và đồng bộ tồn kho đa kênh.",
                    DiscoveredAt = now.AddDays(-16),
                    UpdatedAt = now.AddDays(-3)
                },
                new()
                {
                    Name = "Metabase Open BI",
                    RepoFullName = "metabase/metabase",
                    LiveUrl = "https://www.metabase.com",
                    Category = "BI & Analytics",
                    Stars = 40800,
                    TechStack = "Clojure, React, TypeScript, PostgreSQL",
                    SmoothnessLogic = "Query Result Caching theo TTL trên RAM, Drill-through 1 chạm từ biểu đồ xuống dòng dữ liệu gốc, Interactive Dashboard Filters không reload toàn trang.",
                    ApplyToVinaCoreApps = "MiniBI, MiniAccounting, PersonalOpsHub Cashflow BI",
                    Source = "VinaCore Radar",
                    Status = "analyzing",
                    IsBookmarked = true,
                    Notes = "Áp dụng mô hình Click KPI Card -> lọc trực tiếp bảng bên dưới (click-to-filter).",
                    DiscoveredAt = now.AddDays(-15),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "Tremor Dashboard Blocks",
                    RepoFullName = "tremorlabs/tremor",
                    LiveUrl = "https://tremor.so",
                    Category = "BI & Analytics",
                    Stars = 16200,
                    TechStack = "React, TypeScript, Tailwind CSS, Recharts, Radix",
                    SmoothnessLogic = "KPI Cards với `tabular-nums`, Micro-sparkline SVG nhẹ, Delta badge tăng/giảm rõ mắt và bố cục responsive grid không bao giờ tràn ngang trên mobile.",
                    ApplyToVinaCoreApps = "VinaKpiStrip, Dashboard toàn bộ 40 App VinaCore",
                    Source = "VinaCore Radar",
                    Status = "applied",
                    IsBookmarked = true,
                    Notes = "Đã chuẩn hóa trực tiếp vào VinaKpiStrip trong @vinacore/ui-kit.",
                    DiscoveredAt = now.AddDays(-15),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "Invoice Ninja",
                    RepoFullName = "invoiceninja/invoiceninja",
                    LiveUrl = "https://invoiceninja.com",
                    Category = "CRM & SaaS",
                    Stars = 8900,
                    TechStack = "Laravel, React/Flutter, MySQL/PostgreSQL, Live PDF Preview",
                    SmoothnessLogic = "Split-screen Editor + Live PDF Preview cập nhật debounce mượt, Tính tự động VAT/Chiết khấu ngay trên client không chờ roundtrip server.",
                    ApplyToVinaCoreApps = "QinvoiceLite, MiniAccounting, MiniContract",
                    Source = "VinaCore Radar",
                    Status = "analyzing",
                    IsBookmarked = false,
                    Notes = "Mẫu cực tốt cho màn hình tạo Hóa đơn điện tử TT78 xem trước tức thì.",
                    DiscoveredAt = now.AddDays(-14),
                    UpdatedAt = now.AddDays(-3)
                },
                new()
                {
                    Name = "n8n Workflow Automation",
                    RepoFullName = "n8n-io/n8n",
                    LiveUrl = "https://n8n.io",
                    Category = "Workflow & Kanban",
                    Stars = 72000,
                    TechStack = "TypeScript, Vue 3, Node.js, SQLite/PostgreSQL",
                    SmoothnessLogic = "Canvas Node Graph tăng tốc GPU transform, Chạy thử từng Node (Pin Data) để debug nhanh mà không phải gọi lại toàn bộ luồng.",
                    ApplyToVinaCoreApps = "PersonalOpsHub Workflows, VinaWorkflowMap",
                    Source = "VinaCore Radar",
                    Status = "watching",
                    IsBookmarked = true,
                    Notes = "Học cơ chế Pin Data test từng bước workflow và xem log JSON input/output từng node.",
                    DiscoveredAt = now.AddDays(-13),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "Dify AI App Platform",
                    RepoFullName = "langgenius/dify",
                    LiveUrl = "https://dify.ai",
                    Category = "AI & Copilot",
                    Stars = 88000,
                    TechStack = "Next.js, React, Python FastAPI, PostgreSQL, Redis, SSE Streaming",
                    SmoothnessLogic = "Token-by-token SSE Streaming mượt, Tool-call Confirmation Card hiển thị trực quan trạng thái gọi hàm AI, RAG Citation highlight nguồn.",
                    ApplyToVinaCoreApps = "VinaCopilotDrawer, PersonalOpsCopilot, AI Video Studio",
                    Source = "VinaCore Radar",
                    Status = "analyzing",
                    IsBookmarked = true,
                    Notes = "Nâng cấp trải nghiệm Copilot của VinaCore với thẻ xác nhận hành động & streaming.",
                    DiscoveredAt = now.AddDays(-12),
                    UpdatedAt = now.AddDays(-1)
                },
                new()
                {
                    Name = "Dub.co Link Analytics",
                    RepoFullName = "dubinc/dub",
                    LiveUrl = "https://dub.co",
                    Category = "BI & Analytics",
                    Stars = 20700,
                    TechStack = "Next.js, TypeScript, Edge Middleware, Upstash Redis, Tinybird",
                    SmoothnessLogic = "Edge Redirect <20ms nhờ cache Redis sát user, Optimistic Filter Pills, Command Search siêu tốc & Empty State định hướng hành động rõ ràng.",
                    ApplyToVinaCoreApps = "MiniTrace, MiniStamp QR, PersonalOpsHub Analytics",
                    Source = "VinaCore Radar",
                    Status = "watching",
                    IsBookmarked = false,
                    Notes = "Kiến trúc Edge Cache + RAM Lookup giúp truy xuất QR/Link ngắn gần như 0 CPU.",
                    DiscoveredAt = now.AddDays(-11),
                    UpdatedAt = now.AddDays(-2)
                },
                new()
                {
                    Name = "Coolify Self-Hosted PaaS",
                    RepoFullName = "coollabsio/coolify",
                    LiveUrl = "https://coolify.io",
                    Category = "DevTools & Infra",
                    Stars = 39600,
                    TechStack = "PHP Laravel, Livewire, Docker, Traefik, PostgreSQL",
                    SmoothnessLogic = "Realtime Build Log Streaming, Zero-downtime Rolling Deploy bằng Traefik healthcheck, Dashboard giám sát RAM/CPU từng container trực quan.",
                    ApplyToVinaCoreApps = "PersonalOpsHub Cloud Infra Radar, Hạ tầng tự chủ VinaCore",
                    Source = "VinaCore Radar",
                    Status = "watching",
                    IsBookmarked = true,
                    Notes = "Giải pháp tốt nhất khi muốn gom 40 app VinaCore từ Render Free về 1 VPS Hetzner/Oracle $0-$4.5/tháng.",
                    DiscoveredAt = now.AddDays(-10),
                    UpdatedAt = now.AddDays(-1)
                }
            };

            db.HotWebAppItems.AddRange(webApps);
            await db.SaveChangesAsync();
        }
        else
        {
            var brokenDify = await db.HotWebAppItems.FirstOrDefaultAsync(x => x.RepoFullName == "dify-ai/dify");
            if (brokenDify != null)
            {
                brokenDify.RepoFullName = "langgenius/dify";
                brokenDify.UpdatedAt = now;
                await db.SaveChangesAsync();
            }
        }
    }
}
