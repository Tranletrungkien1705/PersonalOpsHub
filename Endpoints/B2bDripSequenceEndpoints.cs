using System.Data;
using System.Data.Common;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PersonalOpsHub.Data;
using PersonalOpsHub.Services;

namespace PersonalOpsHub.Endpoints;

/// <summary>
/// Chuỗi Email Nhỏ giọt B2B theo từng Ứng dụng VinaCore chỉ định (Targeted Single-App Drip Sequence),
/// theo dõi Open/Click và Tự dừng ngay khi khách hàng phản hồi (Auto-Stop on Reply) hoặc Hủy theo NĐ 13/2023/NĐ-CP.
/// Tự khởi tạo bảng SQLite / PostgreSQL bằng ADO.NET thuần (idempotent).
/// </summary>
public static class B2bDripSequenceEndpoints
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    // 1x1 transparent GIF for Open Tracking Pixel
    private static readonly byte[] TransparentGif1x1 = Convert.FromBase64String(
        "R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");

    private static readonly SemaphoreSlim InitLock = new(1, 1);
    private static volatile bool _schemaReady;
    private static string? _initializedConnection;

    public static WebApplication MapB2bDripSequenceEndpoints(this WebApplication app)
    {
        var adminGroup = app.MapGroup("/api/v1/b2b-drip")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        adminGroup.MapGet("/summary", GetSummaryAsync);
        adminGroup.MapGet("/sequences", GetSequencesAsync);
        adminGroup.MapPost("/sequences", CreateSequenceAsync);
        adminGroup.MapPatch("/sequences/{id:int}/toggle", ToggleSequenceAsync);

        adminGroup.MapGet("/enrollments", GetEnrollmentsAsync);
        adminGroup.MapGet("/enrollments/{id:int}/events", GetEnrollmentEventsAsync);
        adminGroup.MapPost("/enrollments", EnrollLeadsAsync);
        adminGroup.MapPost("/enrollments/{id:int}/advance-step", AdvanceStepAsync);
        adminGroup.MapPost("/enrollments/{id:int}/mark-replied", MarkRepliedAsync);
        adminGroup.MapPost("/enrollments/{id:int}/unsubscribe", UnsubscribeAsync);
        adminGroup.MapPost("/enrollments/{id:int}/sync-crm", SyncEnrollmentToCrmAsync);
        adminGroup.MapPost("/enrollments/batch-advance", BatchAdvanceAsync);

        // Lightweight public tracking endpoints (pixel & safe redirect to assigned VinaCore live URL only)
        app.MapGet("/api/v1/b2b-drip/track/open/{enrollmentId:int}", TrackOpenAsync).AllowAnonymous();
        app.MapGet("/api/v1/b2b-drip/track/click/{enrollmentId:int}", TrackClickAsync).AllowAnonymous();

        return app;
    }

    private static async Task<(DbConnection Conn, bool IsPostgres)> OpenReadyConnectionAsync(
        IConfiguration config,
        ILogger logger,
        CancellationToken ct)
    {
        var (usePostgres, connStr) = DbUtil.ResolveConnection(config);
        DbConnection conn = usePostgres ? new NpgsqlConnection(connStr) : new SqliteConnection(connStr);
        await conn.OpenAsync(ct);

        if (!_schemaReady || !string.Equals(_initializedConnection, connStr, StringComparison.Ordinal))
        {
            await InitLock.WaitAsync(ct);
            try
            {
                if (!_schemaReady || !string.Equals(_initializedConnection, connStr, StringComparison.Ordinal))
                {
                    await EnsureTablesAndSeedAsync(conn, usePostgres, logger, ct);
                    _initializedConnection = connStr;
                    _schemaReady = true;
                }
            }
            finally
            {
                InitLock.Release();
            }
        }

        return (conn, usePostgres);
    }

    private static async Task EnsureTablesAndSeedAsync(
        DbConnection conn,
        bool isPostgres,
        ILogger logger,
        CancellationToken ct)
    {
        var ddl = isPostgres
            ? @"
CREATE TABLE IF NOT EXISTS ""B2bDripSequences"" (
    ""Id"" SERIAL PRIMARY KEY,
    ""Name"" VARCHAR(240) NOT NULL,
    ""AppCode"" VARCHAR(64) NOT NULL,
    ""AppDisplayName"" VARCHAR(200) NOT NULL,
    ""AppLiveUrl"" VARCHAR(300) NOT NULL,
    ""TargetIndustry"" VARCHAR(120) NOT NULL DEFAULT 'Thương mại & Dịch vụ B2B',
    ""IsActive"" BOOLEAN NOT NULL DEFAULT TRUE,
    ""Step1DelayDays"" INTEGER NOT NULL DEFAULT 0,
    ""Step1Subject"" VARCHAR(300) NOT NULL,
    ""Step1Body"" TEXT NOT NULL,
    ""Step2DelayDays"" INTEGER NOT NULL DEFAULT 3,
    ""Step2Subject"" VARCHAR(300) NOT NULL,
    ""Step2Body"" TEXT NOT NULL,
    ""Step3DelayDays"" INTEGER NOT NULL DEFAULT 7,
    ""Step3Subject"" VARCHAR(300) NOT NULL,
    ""Step3Body"" TEXT NOT NULL,
    ""CreatedAtUtc"" VARCHAR(40) NOT NULL,
    ""UpdatedAtUtc"" VARCHAR(40) NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_B2bDripSequences_AppCode"" ON ""B2bDripSequences"" (""AppCode"");

CREATE TABLE IF NOT EXISTS ""B2bDripEnrollments"" (
    ""Id"" SERIAL PRIMARY KEY,
    ""SequenceId"" INTEGER NOT NULL REFERENCES ""B2bDripSequences""(""Id"") ON DELETE CASCADE,
    ""LeadId"" INTEGER NULL,
    ""CompanyName"" VARCHAR(240) NOT NULL,
    ""TaxCode"" VARCHAR(32) NOT NULL DEFAULT '',
    ""ContactName"" VARCHAR(160) NOT NULL DEFAULT '',
    ""RecipientEmail"" VARCHAR(180) NOT NULL,
    ""Industry"" VARCHAR(120) NOT NULL DEFAULT 'Thương mại & Dịch vụ B2B',
    ""CurrentStep"" INTEGER NOT NULL DEFAULT 0,
    ""Status"" VARCHAR(32) NOT NULL DEFAULT 'active',
    ""Replied"" BOOLEAN NOT NULL DEFAULT FALSE,
    ""Unsubscribed"" BOOLEAN NOT NULL DEFAULT FALSE,
    ""OpenCount"" INTEGER NOT NULL DEFAULT 0,
    ""ClickCount"" INTEGER NOT NULL DEFAULT 0,
    ""LastDeliveryMode"" VARCHAR(32) NOT NULL DEFAULT 'Pending',
    ""LastSubject"" VARCHAR(300) NOT NULL DEFAULT '',
    ""ReplyNote"" TEXT NOT NULL DEFAULT '',
    ""EnrolledAtUtc"" VARCHAR(40) NOT NULL,
    ""LastSentAtUtc"" VARCHAR(40) NULL,
    ""NextSendAtUtc"" VARCHAR(40) NULL,
    ""LastOpenedAtUtc"" VARCHAR(40) NULL,
    ""LastClickedAtUtc"" VARCHAR(40) NULL,
    ""RepliedAtUtc"" VARCHAR(40) NULL,
    ""UpdatedAtUtc"" VARCHAR(40) NOT NULL,
    ""CustomerWebsite"" VARCHAR(300) NOT NULL DEFAULT '',
    ""NetworkCode"" VARCHAR(64) NOT NULL DEFAULT 'VC-ALL',
    ""NetworkName"" VARCHAR(180) NOT NULL DEFAULT 'Mạng lưới VinaCore Toàn quốc',
    ""SyncedCrmTarget"" VARCHAR(120) NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS ""IX_B2bDripEnrollments_SequenceId"" ON ""B2bDripEnrollments"" (""SequenceId"");
CREATE INDEX IF NOT EXISTS ""IX_B2bDripEnrollments_Status"" ON ""B2bDripEnrollments"" (""Status"");

CREATE TABLE IF NOT EXISTS ""B2bDripEvents"" (
    ""Id"" SERIAL PRIMARY KEY,
    ""EnrollmentId"" INTEGER NOT NULL REFERENCES ""B2bDripEnrollments""(""Id"") ON DELETE CASCADE,
    ""SequenceId"" INTEGER NOT NULL,
    ""EventType"" VARCHAR(40) NOT NULL,
    ""StepNumber"" INTEGER NOT NULL DEFAULT 0,
    ""DeliveryMode"" VARCHAR(32) NOT NULL DEFAULT '',
    ""Actor"" VARCHAR(160) NOT NULL DEFAULT 'Hệ thống',
    ""ActionLabel"" VARCHAR(160) NOT NULL DEFAULT '',
    ""Note"" TEXT NOT NULL DEFAULT '',
    ""BeforeJson"" TEXT NOT NULL DEFAULT '{}',
    ""AfterJson"" TEXT NOT NULL DEFAULT '{}',
    ""CreatedAtUtc"" VARCHAR(40) NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_B2bDripEvents_EnrollmentId"" ON ""B2bDripEvents"" (""EnrollmentId"");
"
            : @"
CREATE TABLE IF NOT EXISTS ""B2bDripSequences"" (
    ""Id"" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    ""Name"" TEXT NOT NULL,
    ""AppCode"" TEXT NOT NULL,
    ""AppDisplayName"" TEXT NOT NULL,
    ""AppLiveUrl"" TEXT NOT NULL,
    ""TargetIndustry"" TEXT NOT NULL DEFAULT 'Thương mại & Dịch vụ B2B',
    ""IsActive"" INTEGER NOT NULL DEFAULT 1,
    ""Step1DelayDays"" INTEGER NOT NULL DEFAULT 0,
    ""Step1Subject"" TEXT NOT NULL,
    ""Step1Body"" TEXT NOT NULL,
    ""Step2DelayDays"" INTEGER NOT NULL DEFAULT 3,
    ""Step2Subject"" TEXT NOT NULL,
    ""Step2Body"" TEXT NOT NULL,
    ""Step3DelayDays"" INTEGER NOT NULL DEFAULT 7,
    ""Step3Subject"" TEXT NOT NULL,
    ""Step3Body"" TEXT NOT NULL,
    ""CreatedAtUtc"" TEXT NOT NULL,
    ""UpdatedAtUtc"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_B2bDripSequences_AppCode"" ON ""B2bDripSequences"" (""AppCode"");

CREATE TABLE IF NOT EXISTS ""B2bDripEnrollments"" (
    ""Id"" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    ""SequenceId"" INTEGER NOT NULL,
    ""LeadId"" INTEGER NULL,
    ""CompanyName"" TEXT NOT NULL,
    ""TaxCode"" TEXT NOT NULL DEFAULT '',
    ""ContactName"" TEXT NOT NULL DEFAULT '',
    ""RecipientEmail"" TEXT NOT NULL,
    ""Industry"" TEXT NOT NULL DEFAULT 'Thương mại & Dịch vụ B2B',
    ""CurrentStep"" INTEGER NOT NULL DEFAULT 0,
    ""Status"" TEXT NOT NULL DEFAULT 'active',
    ""Replied"" INTEGER NOT NULL DEFAULT 0,
    ""Unsubscribed"" INTEGER NOT NULL DEFAULT 0,
    ""OpenCount"" INTEGER NOT NULL DEFAULT 0,
    ""ClickCount"" INTEGER NOT NULL DEFAULT 0,
    ""LastDeliveryMode"" TEXT NOT NULL DEFAULT 'Pending',
    ""LastSubject"" TEXT NOT NULL DEFAULT '',
    ""ReplyNote"" TEXT NOT NULL DEFAULT '',
    ""EnrolledAtUtc"" TEXT NOT NULL,
    ""LastSentAtUtc"" TEXT NULL,
    ""NextSendAtUtc"" TEXT NULL,
    ""LastOpenedAtUtc"" TEXT NULL,
    ""LastClickedAtUtc"" TEXT NULL,
    ""RepliedAtUtc"" TEXT NULL,
    ""UpdatedAtUtc"" TEXT NOT NULL,
    ""CustomerWebsite"" TEXT NOT NULL DEFAULT '',
    ""NetworkCode"" TEXT NOT NULL DEFAULT 'VC-ALL',
    ""NetworkName"" TEXT NOT NULL DEFAULT 'Mạng lưới VinaCore Toàn quốc',
    ""SyncedCrmTarget"" TEXT NOT NULL DEFAULT ''
);
CREATE INDEX IF NOT EXISTS ""IX_B2bDripEnrollments_SequenceId"" ON ""B2bDripEnrollments"" (""SequenceId"");
CREATE INDEX IF NOT EXISTS ""IX_B2bDripEnrollments_Status"" ON ""B2bDripEnrollments"" (""Status"");

CREATE TABLE IF NOT EXISTS ""B2bDripEvents"" (
    ""Id"" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT,
    ""EnrollmentId"" INTEGER NOT NULL,
    ""SequenceId"" INTEGER NOT NULL,
    ""EventType"" TEXT NOT NULL,
    ""StepNumber"" INTEGER NOT NULL DEFAULT 0,
    ""DeliveryMode"" TEXT NOT NULL DEFAULT '',
    ""Actor"" TEXT NOT NULL DEFAULT 'Hệ thống',
    ""ActionLabel"" TEXT NOT NULL DEFAULT '',
    ""Note"" TEXT NOT NULL DEFAULT '',
    ""BeforeJson"" TEXT NOT NULL DEFAULT '{}',
    ""AfterJson"" TEXT NOT NULL DEFAULT '{}',
    ""CreatedAtUtc"" TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ""IX_B2bDripEvents_EnrollmentId"" ON ""B2bDripEvents"" (""EnrollmentId"");
";

        await using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = ddl;
            await cmd.ExecuteNonQueryAsync(ct);
        }

        await EnsureEnrollmentNetworkColumnsAsync(conn, isPostgres, ct);

        long seqCount;
        await using (var countCmd = conn.CreateCommand())
        {
            countCmd.CommandText = "SELECT COUNT(*) FROM \"B2bDripSequences\"";
            seqCount = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct));
        }

        if (seqCount == 0)
        {
            await SeedInitialDataAsync(conn, isPostgres, ct);
            logger.LogInformation("Đã khởi tạo dữ liệu mẫu Chuỗi Email Nhỏ giọt B2B (5 chuỗi 1-App, 12 doanh nghiệp).");
        }
    }

    private static async Task SeedInitialDataAsync(DbConnection conn, bool isPostgres, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var seedSequences = new[]
        {
            new
            {
                Name = "Chuỗi bán MiniDMS cho Đại lý Ô tô",
                AppCode = "MiniDMS",
                AppDisplayName = "MiniDMS — Quản trị Đại lý & Phân phối",
                AppLiveUrl = "https://vinacore-minidms.vercel.app",
                TargetIndustry = "Ô tô & Đại lý",
                IsActive = true,
                S1Sub = "[MiniDMS] Đồng bộ tồn kho số khung & công nợ đại lý cho {{CompanyName}}",
                S1Body = "Kính gửi {{CompanyName}},\n\nVới đặc thù đại lý ô tô nhiều chi nhánh, VinaCore giới thiệu duy nhất giải pháp MiniDMS — quản trị đơn hàng đại lý, tồn kho theo số khung VIN và công nợ phân phối theo thời gian thực.\n\nTrải nghiệm ngay bản chạy thật (không cần cài đặt): https://vinacore-minidms.vercel.app\n\nTrân trọng,\nĐội ngũ VinaCore",
                S2Sub = "[Case Study MiniDMS] Đại lý Ô tô giảm 68% sai lệch số khung sau 2 tuần",
                S2Body = "Kính gửi {{CompanyName}},\n\nGửi nhanh ảnh chụp màn hình điều phối tồn kho VIN & bảng công nợ đại lý trên MiniDMS giúp một đại lý 3S tại Hà Nội cắt giảm 68% thao tác Excel đối soát cuối tháng.\n\nXem trực tiếp màn hình vận hành: https://vinacore-minidms.vercel.app\n\nNếu chưa phù hợp, Quý doanh nghiệp có thể bỏ qua email này.",
                S3Sub = "[Mời demo 10 phút] Trải nghiệm MiniDMS + Ưu đãi triển khai tháng này cho {{CompanyName}}",
                S3Body = "Kính gửi {{CompanyName}},\n\nĐội ngũ VinaCore xin mời anh/chị trải nghiệm nhanh 10 phút trực tiếp trên dữ liệu mẫu đại lý ô tô của MiniDMS, kèm ưu đãi miễn phí nhập danh mục xe/đại lý ban đầu.\n\nLink dùng thử trực tiếp: https://vinacore-minidms.vercel.app\n\nChỉ cần phản hồi 1 dòng khung giờ tiện nhất, chuỗi email tự động này sẽ dừng ngay lập tức."
            },
            new
            {
                Name = "Chuỗi bán QinvoiceLite NĐ 70/2025",
                AppCode = "QinvoiceLite",
                AppDisplayName = "QinvoiceLite — Hóa đơn điện tử TT78 & Máy tính tiền",
                AppLiveUrl = "https://vinacore-qinvoicelite.vercel.app",
                TargetIndustry = "Bán lẻ & F&B",
                IsActive = true,
                S1Sub = "[QinvoiceLite] Xuất HĐĐT máy tính tiền chuẩn NĐ 70/2025 trong 3 giây cho {{CompanyName}}",
                S1Body = "Kính gửi {{CompanyName}},\n\nĐáp ứng lộ trình NĐ 70/2025 & TT78 2.1.0, VinaCore xin giới thiệu riêng giải pháp QinvoiceLite — phát hành hóa đơn điện tử từ máy tính tiền, ký số XAdES-BES và truyền CQT tức thì.\n\nXem & xuất thử XML TT78 trực tiếp: https://vinacore-qinvoicelite.vercel.app\n\nTrân trọng,\nĐội ngũ VinaCore",
                S2Sub = "[Case Study QinvoiceLite] Chuỗi F&B xử lý 1.200 HĐ/ngày không nghẽn giờ cao điểm",
                S2Body = "Kính gửi {{CompanyName}},\n\nẢnh chụp màn hình đối soát 12 tiêu chí XML TT78 & phát hành hàng loạt trên QinvoiceLite giúp bộ phận kế toán chuỗi bán lẻ giảm 90% lỗi từ chối từ CQT.\n\nKiểm tra trực tiếp bản live: https://vinacore-qinvoicelite.vercel.app",
                S3Sub = "[Ưu đãi NĐ 70/2025] Demo 10 phút QinvoiceLite + Tặng gói khởi tạo mẫu hóa đơn",
                S3Body = "Kính gửi {{CompanyName}},\n\nNếu anh/chị đang rà soát giải pháp HĐĐT máy tính tiền chuẩn NĐ 70/2025, VinaCore sẵn sàng demo nhanh 10 phút và tặng gói cấu hình mẫu hóa đơn cho {{CompanyName}}.\n\nLink live: https://vinacore-qinvoicelite.vercel.app"
            },
            new
            {
                Name = "Chuỗi bán MiniWMS cho Kho vận",
                AppCode = "MiniWMS",
                AppDisplayName = "MiniWMS — Quản lý Kho thông minh & Lô FEFO",
                AppLiveUrl = "https://vinacore-miniwms.vercel.app",
                TargetIndustry = "Sản xuất & Kho vận",
                IsActive = true,
                S1Sub = "[MiniWMS] Kiểm soát tồn kho vị trí kệ & lô FEFO 99,9% cho {{CompanyName}}",
                S1Body = "Kính gửi {{CompanyName}},\n\nVinaCore xin giới thiệu tập trung giải pháp MiniWMS — quản lý nhập-xuất-tồn theo mã vị trí kệ, lô FEFO và cảnh báo cận date/tồn tối thiểu theo thời gian thực.\n\nTrải nghiệm trực tiếp trên trình duyệt: https://vinacore-miniwms.vercel.app\n\nTrân trọng,\nĐội ngũ VinaCore",
                S2Sub = "[Case Study MiniWMS] Kho Bình Dương giảm 45% thời gian soạn hàng nhờ sơ đồ kệ",
                S2Body = "Kính gửi {{CompanyName}},\n\nGửi anh/chị màn hình thực tế sơ đồ vị trí bin/kệ & phiếu xuất kho quét mã trên MiniWMS giúp kiểm kê cuối tháng từ 2 ngày xuống còn 3 giờ.\n\nXem trực tiếp: https://vinacore-miniwms.vercel.app",
                S3Sub = "[Mời trải nghiệm 10 phút] MiniWMS + Hỗ trợ import danh mục SKU miễn phí",
                S3Body = "Kính gửi {{CompanyName}},\n\nVinaCore mời anh/chị buổi demo ngắn 10 phút trên đúng quy trình kho của {{CompanyName}} kèm ưu đãi import toàn bộ danh mục SKU/kệ từ Excel.\n\nLink live: https://vinacore-miniwms.vercel.app"
            },
            new
            {
                Name = "Chuỗi bán MiniCSKH cho Chuỗi Bán lẻ",
                AppCode = "MiniCSKH",
                AppDisplayName = "MiniCSKH — Chăm sóc Khách hàng & eTicket",
                AppLiveUrl = "https://vinacore-minicskh.vercel.app",
                TargetIndustry = "Bán lẻ & F&B",
                IsActive = true,
                S1Sub = "[MiniCSKH] Hợp nhất eTicket & kiểm soát SLA phản hồi khách cho {{CompanyName}}",
                S1Body = "Kính gửi {{CompanyName}},\n\nVinaCore xin giới thiệu duy nhất giải pháp MiniCSKH — gom toàn bộ yêu cầu bảo hành, khiếu nại, hỏi hàng đa kênh về 1 bảng eTicket có đồng hồ SLA cảnh báo trễ hạn.\n\nTrải nghiệm trực tiếp: https://vinacore-minicskh.vercel.app\n\nTrân trọng,\nĐội ngũ VinaCore",
                S2Sub = "[Case Study MiniCSKH] Chuỗi 14 cửa hàng tăng 34% tỷ lệ khách quay lại nhờ nhắc chăm sóc",
                S2Body = "Kính gửi {{CompanyName}},\n\nMàn hình SLA & lịch nhắc chăm sóc định kỳ trên MiniCSKH giúp quản lý chuỗi nhìn rõ từng ticket quá hạn ngay trên điện thoại.\n\nXem bản chạy thật: https://vinacore-minicskh.vercel.app",
                S3Sub = "[Demo 10 phút] Kích hoạt MiniCSKH cho {{CompanyName}} trong 1 buổi chiều",
                S3Body = "Kính gửi {{CompanyName}},\n\nNếu đội CSKH cần gọn luồng eTicket mà không cồng kềnh, anh/chị chỉ cần phản hồi 1 tin ngắn để đặt lịch trải nghiệm 10 phút MiniCSKH.\n\nLink live: https://vinacore-minicskh.vercel.app"
            },
            new
            {
                Name = "Chuỗi bán MiniContract cho Nội thất & VLXD",
                AppCode = "MiniContract",
                AppDisplayName = "MiniContract — Quản lý Hợp đồng B2B & Công nợ",
                AppLiveUrl = "https://vinacore-minicontract.vercel.app",
                TargetIndustry = "Nội thất & VLXD",
                IsActive = false,
                S1Sub = "[MiniContract] Theo dõi tiến độ nghiệm thu & hạn thanh toán HĐ cho {{CompanyName}}",
                S1Body = "Kính gửi {{CompanyName}},\n\nVinaCore giới thiệu giải pháp MiniContract — quản trị hợp đồng dự án, phụ lục phát sinh và cảnh báo tự động các đợt thanh toán công nợ sắp đến hạn.\n\nXem bản live: https://vinacore-minicontract.vercel.app",
                S2Sub = "[Case Study MiniContract] Công ty VLXD thu hồi công nợ đúng hạn tăng 29%",
                S2Body = "Kính gửi {{CompanyName}},\n\nBảng cảnh báo công nợ theo từng giai đoạn nghiệm thu trên MiniContract giúp kế toán và kinh doanh không bỏ sót đợt thu tiền.\n\nLink demo: https://vinacore-minicontract.vercel.app",
                S3Sub = "[Mời demo 10 phút] Số hóa bộ hợp đồng mẫu của {{CompanyName}} trên MiniContract",
                S3Body = "Kính gửi {{CompanyName}},\n\nMời anh/chị xem nhanh 10 phút bản MiniContract và nhận gói cấu hình miễn phí 5 mẫu hợp đồng doanh nghiệp.\n\nLink live: https://vinacore-minicontract.vercel.app"
            }
        };

        var seqIds = new List<int>();
        for (int i = 0; i < seedSequences.Length; i++)
        {
            var s = seedSequences[i];
            var ts = now.AddDays(-(14 - i)).ToString("O");
            var id = await InsertAndGetIdAsync(conn, isPostgres, @"
INSERT INTO ""B2bDripSequences"" (
    ""Name"", ""AppCode"", ""AppDisplayName"", ""AppLiveUrl"", ""TargetIndustry"", ""IsActive"",
    ""Step1DelayDays"", ""Step1Subject"", ""Step1Body"",
    ""Step2DelayDays"", ""Step2Subject"", ""Step2Body"",
    ""Step3DelayDays"", ""Step3Subject"", ""Step3Body"",
    ""CreatedAtUtc"", ""UpdatedAtUtc""
) VALUES (
    @Name, @AppCode, @AppDisplayName, @AppLiveUrl, @TargetIndustry, @IsActive,
    0, @S1Sub, @S1Body,
    3, @S2Sub, @S2Body,
    7, @S3Sub, @S3Body,
    @CreatedAtUtc, @UpdatedAtUtc
)",
                new Dictionary<string, object?>
                {
                    ["@Name"] = s.Name,
                    ["@AppCode"] = s.AppCode,
                    ["@AppDisplayName"] = s.AppDisplayName,
                    ["@AppLiveUrl"] = s.AppLiveUrl,
                    ["@TargetIndustry"] = s.TargetIndustry,
                    ["@IsActive"] = BoolVal(isPostgres, s.IsActive),
                    ["@S1Sub"] = s.S1Sub,
                    ["@S1Body"] = s.S1Body,
                    ["@S2Sub"] = s.S2Sub,
                    ["@S2Body"] = s.S2Body,
                    ["@S3Sub"] = s.S3Sub,
                    ["@S3Body"] = s.S3Body,
                    ["@CreatedAtUtc"] = ts,
                    ["@UpdatedAtUtc"] = ts
                }, ct);
            seqIds.Add(id);
        }

        // Seed 12 realistic enrolled B2B leads across the sequences with realistic Open/Click/Reply metrics
        var seedEnrollments = new[]
        {
            new { SeqIdx = 0, Company = "Công ty CP Ô tô Thủ Đô 3S", Tax = "0106812345", Contact = "Anh Hoàng Minh Tuấn (GĐ Đại lý)", Email = "tuan.hm@otothudo3s.vn", Industry = "Ô tô & Đại lý", Step = 2, Status = "replied_stopped", Replied = true, Unsub = false, Opens = 4, Clicks = 2, Mode = "Simulated", ReplyNote = "Khách phản hồi qua Email: Quan tâm đồng bộ số khung VIN 3 chi nhánh, hẹn demo thứ 5 lúc 10h.", DaysAgo = 6 },
            new { SeqIdx = 0, Company = "Công ty TNHH Auto Sài Gòn Star", Tax = "0314908821", Contact = "Chị Nguyễn Thảo Vy (TP Kinh doanh)", Email = "vy.nt@saigonstarauto.vn", Industry = "Ô tô & Đại lý", Step = 2, Status = "active", Replied = false, Unsub = false, Opens = 3, Clicks = 1, Mode = "Simulated", ReplyNote = "", DaysAgo = 4 },
            new { SeqIdx = 0, Company = "Công ty CP Cơ khí & Đại lý Xe Miền Trung", Tax = "0401776542", Contact = "Anh Lê Đức Anh", Email = "sales@xemientrung.vn", Industry = "Ô tô & Đại lý", Step = 1, Status = "active", Replied = false, Unsub = false, Opens = 1, Clicks = 0, Mode = "Simulated", ReplyNote = "", DaysAgo = 2 },

            new { SeqIdx = 1, Company = "Công ty CP Chuỗi Cà phê Phố Cổ", Tax = "0108993412", Contact = "Chị Trần Thu Hà (Kế toán trưởng)", Email = "ketoan@phococoffee.vn", Industry = "Bán lẻ & F&B", Step = 1, Status = "replied_stopped", Replied = true, Unsub = false, Opens = 5, Clicks = 3, Mode = "Simulated", ReplyNote = "Đã phản hồi hỏi bảng giá gói 12 cửa hàng xuất HĐĐT máy tính tiền NĐ 70/2025.", DaysAgo = 5 },
            new { SeqIdx = 1, Company = "Công ty TNHH Thực phẩm Sạch Phương Nam", Tax = "0315229011", Contact = "Anh Phạm Quốc Huy", Email = "huy.pq@phuongnamfresh.vn", Industry = "Bán lẻ & F&B", Step = 2, Status = "active", Replied = false, Unsub = false, Opens = 2, Clicks = 1, Mode = "Simulated", ReplyNote = "", DaysAgo = 4 },
            new { SeqIdx = 1, Company = "Công ty CP Nhà hàng Hải sản Biển Đông", Tax = "0402019833", Contact = "Chị Đỗ Lan Anh", Email = "finance@biendongseafood.vn", Industry = "Bán lẻ & F&B", Step = 3, Status = "completed", Replied = false, Unsub = false, Opens = 2, Clicks = 0, Mode = "Simulated", ReplyNote = "", DaysAgo = 9 },

            new { SeqIdx = 2, Company = "Công ty TNHH Kho vận & Logistics Bình Dương", Tax = "3702445190", Contact = "Anh Vũ Mạnh Hùng (QL Kho)", Email = "hung.vm@bdlogistics.vn", Industry = "Sản xuất & Kho vận", Step = 2, Status = "replied_stopped", Replied = true, Unsub = false, Opens = 6, Clicks = 3, Mode = "Simulated", ReplyNote = "Gọi lại xác nhận cần quản lý lô FEFO kho 4.000 m2, yêu cầu gửi tài khoản dùng thử MiniWMS.", DaysAgo = 6 },
            new { SeqIdx = 2, Company = "Công ty CP Bao bì & Nhựa Công nghiệp Bắc Ninh", Tax = "2300987124", Contact = "Anh Ngô Quang Vinh", Email = "ops@bacninhpack.vn", Industry = "Sản xuất & Kho vận", Step = 1, Status = "active", Replied = false, Unsub = false, Opens = 2, Clicks = 1, Mode = "Simulated", ReplyNote = "", DaysAgo = 2 },
            new { SeqIdx = 2, Company = "Công ty TNHH Phân phối Linh kiện Đồng Nai", Tax = "3603456118", Contact = "Chị Bùi Ngọc Diệp", Email = "kho@dongnaiparts.vn", Industry = "Sản xuất & Kho vận", Step = 1, Status = "unsubscribed", Replied = false, Unsub = true, Opens = 1, Clicks = 0, Mode = "Simulated", ReplyNote = "Khách chọn hủy đăng ký nhận email theo NĐ 13/2023/NĐ-CP.", DaysAgo = 5 },

            new { SeqIdx = 3, Company = "Công ty CP Hệ thống Siêu thị Gia dụng Xanh", Tax = "0107665410", Contact = "Chị Mai Thanh Hương (TP CSKH)", Email = "cskh@giadungxanh.vn", Industry = "Bán lẻ & F&B", Step = 2, Status = "active", Replied = false, Unsub = false, Opens = 3, Clicks = 2, Mode = "Simulated", ReplyNote = "", DaysAgo = 4 },
            new { SeqIdx = 3, Company = "Công ty TNHH Thời trang & Phụ kiện K-Style", Tax = "0316772341", Contact = "Anh Đặng Tiến Đạt", Email = "care@kstylevn.vn", Industry = "Bán lẻ & F&B", Step = 1, Status = "active", Replied = false, Unsub = false, Opens = 0, Clicks = 0, Mode = "Simulated", ReplyNote = "", DaysAgo = 1 },
            new { SeqIdx = 3, Company = "Công ty CP Phân phối Thiết bị Điện Minh Long", Tax = "0201987442", Contact = "Anh Trịnh Văn Nam", Email = "support@minhlongtech.vn", Industry = "Thương mại & Dịch vụ B2B", Step = 0, Status = "active", Replied = false, Unsub = false, Opens = 0, Clicks = 0, Mode = "Pending", ReplyNote = "", DaysAgo = 0 }
        };

        foreach (var e in seedEnrollments)
        {
            var seqId = seqIds[e.SeqIdx];
            var seq = seedSequences[e.SeqIdx];
            var enrolledAt = now.AddDays(-e.DaysAgo);
            var lastSentAt = e.Step > 0 ? enrolledAt.AddHours(2).ToString("O") : null;
            string? nextSendAt = null;
            if (e.Status == "active")
            {
                nextSendAt = e.Step switch
                {
                    0 => now.ToString("O"),
                    1 => enrolledAt.AddDays(3).ToString("O"),
                    2 => enrolledAt.AddDays(7).ToString("O"),
                    _ => null
                };
            }

            var lastOpened = e.Opens > 0 ? enrolledAt.AddHours(6).ToString("O") : null;
            var lastClicked = e.Clicks > 0 ? enrolledAt.AddHours(7).ToString("O") : null;
            var repliedAt = e.Replied ? enrolledAt.AddDays(1).ToString("O") : null;
            var lastSub = e.Step switch
            {
                1 => seq.S1Sub.Replace("{{CompanyName}}", e.Company),
                2 => seq.S2Sub.Replace("{{CompanyName}}", e.Company),
                3 => seq.S3Sub.Replace("{{CompanyName}}", e.Company),
                _ => string.Empty
            };

            var (netCode, netName) = B2bLeadFinderService.ResolveNetwork(null, null, null, e.Tax);
            var customerWebsite = B2bLeadFinderService.NormalizeCustomerWebsite(null, e.Email);

            var enrollId = await InsertAndGetIdAsync(conn, isPostgres, @"
INSERT INTO ""B2bDripEnrollments"" (
    ""SequenceId"", ""LeadId"", ""CompanyName"", ""TaxCode"", ""ContactName"", ""RecipientEmail"",
    ""Industry"", ""CurrentStep"", ""Status"", ""Replied"", ""Unsubscribed"",
    ""OpenCount"", ""ClickCount"", ""LastDeliveryMode"", ""LastSubject"", ""ReplyNote"",
    ""EnrolledAtUtc"", ""LastSentAtUtc"", ""NextSendAtUtc"", ""LastOpenedAtUtc"", ""LastClickedAtUtc"", ""RepliedAtUtc"", ""UpdatedAtUtc"",
    ""CustomerWebsite"", ""NetworkCode"", ""NetworkName""
) VALUES (
    @SequenceId, NULL, @CompanyName, @TaxCode, @ContactName, @RecipientEmail,
    @Industry, @CurrentStep, @Status, @Replied, @Unsubscribed,
    @OpenCount, @ClickCount, @LastDeliveryMode, @LastSubject, @ReplyNote,
    @EnrolledAtUtc, @LastSentAtUtc, @NextSendAtUtc, @LastOpenedAtUtc, @LastClickedAtUtc, @RepliedAtUtc, @UpdatedAtUtc,
    @CustomerWebsite, @NetworkCode, @NetworkName
)",
                new Dictionary<string, object?>
                {
                    ["@SequenceId"] = seqId,
                    ["@CompanyName"] = e.Company,
                    ["@TaxCode"] = e.Tax,
                    ["@ContactName"] = e.Contact,
                    ["@RecipientEmail"] = e.Email,
                    ["@Industry"] = e.Industry,
                    ["@CurrentStep"] = e.Step,
                    ["@Status"] = e.Status,
                    ["@Replied"] = BoolVal(isPostgres, e.Replied),
                    ["@Unsubscribed"] = BoolVal(isPostgres, e.Unsub),
                    ["@OpenCount"] = e.Opens,
                    ["@ClickCount"] = e.Clicks,
                    ["@LastDeliveryMode"] = e.Mode,
                    ["@LastSubject"] = lastSub,
                    ["@ReplyNote"] = e.ReplyNote,
                    ["@EnrolledAtUtc"] = enrolledAt.ToString("O"),
                    ["@LastSentAtUtc"] = lastSentAt,
                    ["@NextSendAtUtc"] = nextSendAt,
                    ["@LastOpenedAtUtc"] = lastOpened,
                    ["@LastClickedAtUtc"] = lastClicked,
                    ["@RepliedAtUtc"] = repliedAt,
                    ["@UpdatedAtUtc"] = now.ToString("O"),
                    ["@CustomerWebsite"] = customerWebsite,
                    ["@NetworkCode"] = netCode,
                    ["@NetworkName"] = netName
                }, ct);

            // Seed initial audit events for rich AuditDiffDrawer timeline
            if (e.Step >= 1)
            {
                await InsertEventAsync(conn, isPostgres, new DripEventInsert(
                    EnrollmentId: enrollId,
                    SequenceId: seqId,
                    EventType: "step_sent",
                    StepNumber: 1,
                    DeliveryMode: e.Mode,
                    Actor: "Hệ thống Drip B2B",
                    ActionLabel: $"Gửi Bước 1 (Ngày 0 · {seq.AppCode})",
                    Note: $"Đã gửi giới thiệu duy nhất {seq.AppCode} kèm link {seq.AppLiveUrl}",
                    BeforeJson: JsonSerializer.Serialize(new { currentStep = 0, status = "active", replied = false }, JsonOpts),
                    AfterJson: JsonSerializer.Serialize(new { currentStep = 1, status = "active", replied = false, appCode = seq.AppCode }, JsonOpts),
                    CreatedAtUtc: enrolledAt.AddHours(1).ToString("O")
                ), ct);
            }

            if (e.Opens > 0)
            {
                await InsertEventAsync(conn, isPostgres, new DripEventInsert(
                    EnrollmentId: enrollId,
                    SequenceId: seqId,
                    EventType: "opened",
                    StepNumber: Math.Max(1, e.Step),
                    DeliveryMode: "TrackingPixel",
                    Actor: e.Email,
                    ActionLabel: $"Khách mở Email ({e.Opens} lần)",
                    Note: "Ghi nhận tải pixel theo dõi mở email.",
                    BeforeJson: JsonSerializer.Serialize(new { openCount = Math.Max(0, e.Opens - 1) }, JsonOpts),
                    AfterJson: JsonSerializer.Serialize(new { openCount = e.Opens }, JsonOpts),
                    CreatedAtUtc: (lastOpened ?? now.ToString("O"))
                ), ct);
            }

            if (e.Clicks > 0)
            {
                await InsertEventAsync(conn, isPostgres, new DripEventInsert(
                    EnrollmentId: enrollId,
                    SequenceId: seqId,
                    EventType: "clicked",
                    StepNumber: Math.Max(1, e.Step),
                    DeliveryMode: "ClickRedirect",
                    Actor: e.Email,
                    ActionLabel: $"Khách bấm link Live {seq.AppCode} ({e.Clicks} lần)",
                    Note: $"Chuyển hướng an toàn tới {seq.AppLiveUrl}",
                    BeforeJson: JsonSerializer.Serialize(new { clickCount = Math.Max(0, e.Clicks - 1) }, JsonOpts),
                    AfterJson: JsonSerializer.Serialize(new { clickCount = e.Clicks, liveUrl = seq.AppLiveUrl }, JsonOpts),
                    CreatedAtUtc: (lastClicked ?? now.ToString("O"))
                ), ct);
            }

            if (e.Replied)
            {
                await InsertEventAsync(conn, isPostgres, new DripEventInsert(
                    EnrollmentId: enrollId,
                    SequenceId: seqId,
                    EventType: "replied_auto_stop",
                    StepNumber: e.Step,
                    DeliveryMode: "AutoStop",
                    Actor: "Admin",
                    ActionLabel: "Khách phản hồi · Tự dừng chuỗi (Auto-Stop)",
                    Note: e.ReplyNote,
                    BeforeJson: JsonSerializer.Serialize(new { status = "active", replied = false, currentStep = e.Step, nextSendAtUtc = enrolledAt.AddDays(7).ToString("O") }, JsonOpts),
                    AfterJson: JsonSerializer.Serialize(new { status = "replied_stopped", replied = true, currentStep = e.Step, nextSendAtUtc = (string?)null, replyNote = e.ReplyNote }, JsonOpts),
                    CreatedAtUtc: (repliedAt ?? now.ToString("O"))
                ), ct);
            }
            else if (e.Unsub)
            {
                await InsertEventAsync(conn, isPostgres, new DripEventInsert(
                    EnrollmentId: enrollId,
                    SequenceId: seqId,
                    EventType: "unsubscribed",
                    StepNumber: e.Step,
                    DeliveryMode: "ND13OptOut",
                    Actor: e.Email,
                    ActionLabel: "Hủy nhận tin theo NĐ 13/2023/NĐ-CP",
                    Note: e.ReplyNote,
                    BeforeJson: JsonSerializer.Serialize(new { status = "active", unsubscribed = false }, JsonOpts),
                    AfterJson: JsonSerializer.Serialize(new { status = "unsubscribed", unsubscribed = true, nextSendAtUtc = (string?)null }, JsonOpts),
                    CreatedAtUtc: enrolledAt.AddHours(10).ToString("O")
                ), ct);
            }
        }
    }

    // ==================== ENDPOINT HANDLERS ====================

    private static async Task<IResult> GetSummaryAsync(
        IConfiguration config,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var (conn, _) = await OpenReadyConnectionAsync(config, logger, ct);
        await using var _c = conn;

        var sequences = await QuerySequencesInternalAsync(conn, ct);
        var enrollments = await QueryEnrollmentsInternalAsync(conn, null, null, null, null, ct);

        var activeSequences = sequences.Count(s => s.IsActive);
        var totalEnrollments = enrollments.Count;
        var nurturingCount = enrollments.Count(e => e.Status == "active" && !e.Replied && !e.Unsubscribed);
        var repliedCount = enrollments.Count(e => e.Replied || e.Status == "replied_stopped");
        var unsubscribedCount = enrollments.Count(e => e.Unsubscribed || e.Status == "unsubscribed");
        var completedCount = enrollments.Count(e => e.Status == "completed");

        var sentBase = enrollments.Count(e => e.CurrentStep > 0);
        var openedEnrollments = enrollments.Count(e => e.OpenCount > 0);
        var clickedEnrollments = enrollments.Count(e => e.ClickCount > 0);
        var totalOpens = enrollments.Sum(e => e.OpenCount);
        var totalClicks = enrollments.Sum(e => e.ClickCount);

        var openRatePct = sentBase > 0 ? Math.Round((double)openedEnrollments * 100.0 / sentBase, 1) : 0.0;
        var clickRatePct = sentBase > 0 ? Math.Round((double)clickedEnrollments * 100.0 / sentBase, 1) : 0.0;
        var replyRatePct = sentBase > 0 ? Math.Round((double)repliedCount * 100.0 / sentBase, 1) : 0.0;

        var (brevoKey, brevoSender, _) = EmailCampaignService.ResolveBrevoEnvConfig(null, null);

        var bySequence = sequences.Select(s =>
        {
            var list = enrollments.Where(e => e.SequenceId == s.Id).ToList();
            var sSent = list.Count(e => e.CurrentStep > 0);
            var sOpened = list.Count(e => e.OpenCount > 0);
            var sClicked = list.Count(e => e.ClickCount > 0);
            var sReplied = list.Count(e => e.Replied);
            return new
            {
                sequenceId = s.Id,
                name = s.Name,
                appCode = s.AppCode,
                appLiveUrl = s.AppLiveUrl,
                isActive = s.IsActive,
                enrolledCount = list.Count,
                nurturingCount = list.Count(e => e.Status == "active" && !e.Replied && !e.Unsubscribed),
                repliedCount = sReplied,
                openRatePct = sSent > 0 ? Math.Round((double)sOpened * 100.0 / sSent, 1) : 0.0,
                clickRatePct = sSent > 0 ? Math.Round((double)sClicked * 100.0 / sSent, 1) : 0.0,
                replyRatePct = sSent > 0 ? Math.Round((double)sReplied * 100.0 / sSent, 1) : 0.0
            };
        }).ToList();

        var byNetwork = enrollments
            .GroupBy(e => string.IsNullOrWhiteSpace(e.NetworkCode) ? "VC-ALL" : e.NetworkCode, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var list = g.ToList();
                var first = list[0];
                return new
                {
                    networkCode = first.NetworkCode,
                    networkName = first.NetworkName,
                    enrolledCount = list.Count,
                    nurturingCount = list.Count(e => e.Status == "active" && !e.Replied && !e.Unsubscribed),
                    totalOpens = list.Sum(e => e.OpenCount),
                    totalClicks = list.Sum(e => e.ClickCount),
                    repliedCount = list.Count(e => e.Replied)
                };
            })
            .OrderByDescending(x => x.enrolledCount)
            .ToList();

        return Results.Ok(new
        {
            activeSequences,
            totalSequences = sequences.Count,
            totalEnrollments,
            nurturingCount,
            repliedCount,
            unsubscribedCount,
            completedCount,
            sentEnrollmentsCount = sentBase,
            openedEnrollmentsCount = openedEnrollments,
            clickedEnrollmentsCount = clickedEnrollments,
            totalOpens,
            totalClicks,
            openRatePct,
            clickRatePct,
            replyRatePct,
            brevoConfigured = !string.IsNullOrWhiteSpace(brevoKey),
            brevoSenderEmail = brevoSender,
            nd13Footer = B2bLeadFinderService.Nd13OptOutFooter,
            networks = B2bLeadFinderService.GetNetworkCatalog(),
            byNetwork,
            bySequence
        });
    }

    private static async Task<IResult> GetSequencesAsync(
        IConfiguration config,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var (conn, _) = await OpenReadyConnectionAsync(config, logger, ct);
        await using var _c = conn;

        var sequences = await QuerySequencesInternalAsync(conn, ct);
        var enrollments = await QueryEnrollmentsInternalAsync(conn, null, null, null, null, ct);

        var items = sequences.Select(s =>
        {
            var list = enrollments.Where(e => e.SequenceId == s.Id).ToList();
            var sent = list.Count(e => e.CurrentStep > 0);
            var opened = list.Count(e => e.OpenCount > 0);
            var clicked = list.Count(e => e.ClickCount > 0);
            var replied = list.Count(e => e.Replied);
            return new
            {
                s.Id,
                s.Name,
                s.AppCode,
                s.AppDisplayName,
                s.AppLiveUrl,
                s.TargetIndustry,
                s.IsActive,
                s.Step1DelayDays,
                s.Step1Subject,
                s.Step1Body,
                s.Step2DelayDays,
                s.Step2Subject,
                s.Step2Body,
                s.Step3DelayDays,
                s.Step3Subject,
                s.Step3Body,
                s.CreatedAtUtc,
                s.UpdatedAtUtc,
                enrolledCount = list.Count,
                nurturingCount = list.Count(e => e.Status == "active" && !e.Replied && !e.Unsubscribed),
                repliedCount = replied,
                openRatePct = sent > 0 ? Math.Round((double)opened * 100.0 / sent, 1) : 0.0,
                clickRatePct = sent > 0 ? Math.Round((double)clicked * 100.0 / sent, 1) : 0.0,
                replyRatePct = sent > 0 ? Math.Round((double)replied * 100.0 / sent, 1) : 0.0
            };
        }).ToList();

        return Results.Ok(items);
    }

    private static async Task<IResult> CreateSequenceAsync(
        CreateDripSequenceRequest req,
        IConfiguration config,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Name) || string.IsNullOrWhiteSpace(req.AppCode))
        {
            return Results.BadRequest(new { message = "Vui lòng nhập tên chuỗi và chọn đúng 1 ứng dụng VinaCore chỉ định." });
        }

        var appCode = req.AppCode.Trim();
        var spec = B2bLeadFinderService.GetAppPitchCatalog()
            .FirstOrDefault(x => x.AppCode.Equals(appCode, StringComparison.OrdinalIgnoreCase));

        var slug = new string(appCode.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (string.IsNullOrWhiteSpace(slug)) slug = "minicskh";
        var displayName = !string.IsNullOrWhiteSpace(req.AppDisplayName)
            ? req.AppDisplayName.Trim()
            : (spec?.DisplayName ?? $"{appCode} — Giải pháp Quản trị VinaCore");
        var liveUrl = !string.IsNullOrWhiteSpace(req.AppLiveUrl) && req.AppLiveUrl.Trim().StartsWith("https://vinacore-", StringComparison.OrdinalIgnoreCase)
            ? req.AppLiveUrl.Trim()
            : (spec?.LiveUrl ?? $"https://vinacore-{slug}.vercel.app");
        var industry = B2bLeadFinderService.NormalizeIndustry(req.TargetIndustry);

        var step1Sub = string.IsNullOrWhiteSpace(req.Step1Subject)
            ? $"[{appCode}] Giới thiệu nhanh giải pháp {appCode} cho {{{{CompanyName}}}}"
            : req.Step1Subject.Trim();
        var step1Body = string.IsNullOrWhiteSpace(req.Step1Body)
            ? $"Kính gửi {{{{CompanyName}}}},\n\nVới đặc thù ngành {industry}, VinaCore xin giới thiệu duy nhất giải pháp {displayName}: {(spec?.OneLineValue ?? "Số hóa quy trình cốt lõi gọn nhẹ.")}\n\nTrải nghiệm trực tiếp bản live: {liveUrl}\n\nTrân trọng,\nĐội ngũ VinaCore"
            : req.Step1Body.Trim();

        var step2Sub = string.IsNullOrWhiteSpace(req.Step2Subject)
            ? $"[Case Study {appCode}] Màn hình thực tế xử lý điểm nghẽn ngành {industry}"
            : req.Step2Subject.Trim();
        var step2Body = string.IsNullOrWhiteSpace(req.Step2Body)
            ? $"Kính gửi {{{{CompanyName}}}},\n\nGửi anh/chị case study triển khai {appCode} giúp doanh nghiệp cùng ngành giảm mạnh thao tác thủ công ngay trong 2 tuần đầu.\n\nXem trực tiếp màn hình chạy thật: {liveUrl}"
            : req.Step2Body.Trim();

        var step3Sub = string.IsNullOrWhiteSpace(req.Step3Subject)
            ? $"[Mời demo 10 phút] Trải nghiệm {appCode} + Ưu đãi triển khai cho {{{{CompanyName}}}}"
            : req.Step3Subject.Trim();
        var step3Body = string.IsNullOrWhiteSpace(req.Step3Body)
            ? $"Kính gửi {{{{CompanyName}}}},\n\nVinaCore mời anh/chị trải nghiệm nhanh 10 phút {appCode} kèm ưu đãi khởi tạo dữ liệu mẫu miễn phí. Chỉ cần phản hồi 1 dòng, chuỗi tự động này sẽ dừng ngay.\n\nLink live: {liveUrl}"
            : req.Step3Body.Trim();

        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var (conn, isPostgres) = await OpenReadyConnectionAsync(config, logger, ct);
        await using var _c = conn;

        var now = DateTime.UtcNow.ToString("O");
        var newId = await InsertAndGetIdAsync(conn, isPostgres, @"
INSERT INTO ""B2bDripSequences"" (
    ""Name"", ""AppCode"", ""AppDisplayName"", ""AppLiveUrl"", ""TargetIndustry"", ""IsActive"",
    ""Step1DelayDays"", ""Step1Subject"", ""Step1Body"",
    ""Step2DelayDays"", ""Step2Subject"", ""Step2Body"",
    ""Step3DelayDays"", ""Step3Subject"", ""Step3Body"",
    ""CreatedAtUtc"", ""UpdatedAtUtc""
) VALUES (
    @Name, @AppCode, @AppDisplayName, @AppLiveUrl, @TargetIndustry, @IsActive,
    @S1Delay, @S1Sub, @S1Body,
    @S2Delay, @S2Sub, @S2Body,
    @S3Delay, @S3Sub, @S3Body,
    @CreatedAtUtc, @UpdatedAtUtc
)",
            new Dictionary<string, object?>
            {
                ["@Name"] = req.Name.Trim(),
                ["@AppCode"] = spec?.AppCode ?? appCode,
                ["@AppDisplayName"] = displayName,
                ["@AppLiveUrl"] = liveUrl,
                ["@TargetIndustry"] = industry,
                ["@IsActive"] = BoolVal(isPostgres, req.IsActive ?? true),
                ["@S1Delay"] = Math.Clamp(req.Step1DelayDays ?? 0, 0, 30),
                ["@S1Sub"] = step1Sub,
                ["@S1Body"] = step1Body,
                ["@S2Delay"] = Math.Clamp(req.Step2DelayDays ?? 3, 1, 30),
                ["@S2Sub"] = step2Sub,
                ["@S2Body"] = step2Body,
                ["@S3Delay"] = Math.Clamp(req.Step3DelayDays ?? 7, 2, 60),
                ["@S3Sub"] = step3Sub,
                ["@S3Body"] = step3Body,
                ["@CreatedAtUtc"] = now,
                ["@UpdatedAtUtc"] = now
            }, ct);

        var created = await GetSequenceByIdAsync(conn, newId, ct);
        return Results.Created($"/api/v1/b2b-drip/sequences/{newId}", new
        {
            sequence = created,
            message = $"Đã tạo chuỗi nhỏ giọt 1-App '{req.Name.Trim()}' ({spec?.AppCode ?? appCode})."
        });
    }

    private static async Task<IResult> ToggleSequenceAsync(
        int id,
        IConfiguration config,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var (conn, isPostgres) = await OpenReadyConnectionAsync(config, logger, ct);
        await using var _c = conn;

        var seq = await GetSequenceByIdAsync(conn, id, ct);
        if (seq == null) return Results.NotFound(new { message = "Không tìm thấy chuỗi email nhỏ giọt." });

        var nextActive = !seq.IsActive;
        var now = DateTime.UtcNow.ToString("O");
        await ExecuteNonQueryAsync(conn, @"
UPDATE ""B2bDripSequences""
SET ""IsActive"" = @IsActive, ""UpdatedAtUtc"" = @UpdatedAtUtc
WHERE ""Id"" = @Id",
            new Dictionary<string, object?>
            {
                ["@IsActive"] = BoolVal(isPostgres, nextActive),
                ["@UpdatedAtUtc"] = now,
                ["@Id"] = id
            }, ct);

        var updated = await GetSequenceByIdAsync(conn, id, ct);
        return Results.Ok(new
        {
            sequence = updated,
            message = nextActive
                ? $"Đã kích hoạt chuỗi '{seq.Name}' ({seq.AppCode})."
                : $"Đã tạm dừng chuỗi '{seq.Name}' ({seq.AppCode})."
        });
    }

    private static async Task<IResult> GetEnrollmentsAsync(
        string? q,
        int? sequenceId,
        string? status,
        string? network,
        IConfiguration config,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var (conn, _) = await OpenReadyConnectionAsync(config, logger, ct);
        await using var _c = conn;

        var items = await QueryEnrollmentsInternalAsync(conn, q, sequenceId, status, network, ct);
        return Results.Ok(items);
    }

    private static async Task<IResult> GetEnrollmentEventsAsync(
        int id,
        IConfiguration config,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var (conn, _) = await OpenReadyConnectionAsync(config, logger, ct);
        await using var _c = conn;

        var enrollment = await GetEnrollmentByIdAsync(conn, id, ct);
        if (enrollment == null) return Results.NotFound(new { message = "Không tìm thấy khách hàng trong chuỗi." });

        var events = new List<object>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT ""Id"", ""EnrollmentId"", ""SequenceId"", ""EventType"", ""StepNumber"", ""DeliveryMode"",
       ""Actor"", ""ActionLabel"", ""Note"", ""BeforeJson"", ""AfterJson"", ""CreatedAtUtc""
FROM ""B2bDripEvents""
WHERE ""EnrollmentId"" = @Id
ORDER BY ""Id"" DESC
LIMIT 50";
        AddParam(cmd, "@Id", id);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var beforeRaw = reader.IsDBNull(9) ? "{}" : reader.GetString(9);
            var afterRaw = reader.IsDBNull(10) ? "{}" : reader.GetString(10);
            events.Add(new
            {
                id = reader.GetInt32(0),
                enrollmentId = reader.GetInt32(1),
                sequenceId = reader.GetInt32(2),
                eventType = reader.GetString(3),
                stepNumber = reader.GetInt32(4),
                deliveryMode = reader.GetString(5),
                actor = reader.GetString(6),
                actionLabel = reader.GetString(7),
                note = reader.GetString(8),
                before = ParseJsonObject(beforeRaw),
                after = ParseJsonObject(afterRaw),
                timestamp = reader.GetString(11)
            });
        }

        return Results.Ok(new
        {
            enrollment,
            entries = events
        });
    }

    private static async Task<IResult> EnrollLeadsAsync(
        EnrollDripRequest req,
        AppDbContext db,
        IConfiguration config,
        ClaimsPrincipal user,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        if (req.SequenceId <= 0)
        {
            return Results.BadRequest(new { message = "Vui lòng chọn chuỗi email nhỏ giọt mục tiêu." });
        }

        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var (conn, isPostgres) = await OpenReadyConnectionAsync(config, logger, ct);
        await using var _c = conn;

        var seq = await GetSequenceByIdAsync(conn, req.SequenceId, ct);
        if (seq == null) return Results.NotFound(new { message = "Không tìm thấy chuỗi email nhỏ giọt." });

        var actor = ResolveActorName(user);
        var now = DateTime.UtcNow.ToString("O");
        var createdIds = new List<int>();
        var skipped = 0;

        var candidates = new List<(int? LeadId, string Company, string Tax, string Contact, string Email, string Industry, string CustomerWebsite, string NetworkCode, string NetworkName)>();

        if (req.LeadIds != null && req.LeadIds.Count > 0)
        {
            var distinctIds = req.LeadIds.Distinct().Take(50).ToList();
            var dbLeads = await db.B2bLeads.AsNoTracking()
                .Where(l => distinctIds.Contains(l.Id))
                .ToListAsync(ct);

            foreach (var l in dbLeads)
            {
                var email = string.IsNullOrWhiteSpace(l.PublicEmail)
                    ? $"contact@{BuildSlug(l.CompanyName)}.vn"
                    : l.PublicEmail.Trim();
                var site = B2bLeadFinderService.NormalizeCustomerWebsite(l.Website, email);
                var (netCode, netName) = B2bLeadFinderService.ResolveNetwork(req.NetworkCode, req.NetworkName, l.Province, l.TaxCode);
                candidates.Add((l.Id, l.CompanyName, l.TaxCode, string.Empty, email, l.Industry, site, netCode, netName));
            }
        }
        else if (!string.IsNullOrWhiteSpace(req.CompanyName) && !string.IsNullOrWhiteSpace(req.RecipientEmail))
        {
            var email = req.RecipientEmail.Trim();
            var tax = (req.TaxCode ?? string.Empty).Trim();
            var site = B2bLeadFinderService.NormalizeCustomerWebsite(req.CustomerWebsite, email);
            var (netCode, netName) = B2bLeadFinderService.ResolveNetwork(req.NetworkCode, req.NetworkName, null, tax);
            candidates.Add((
                null,
                req.CompanyName.Trim(),
                tax,
                (req.ContactName ?? string.Empty).Trim(),
                email,
                string.IsNullOrWhiteSpace(req.Industry) ? seq.TargetIndustry : B2bLeadFinderService.NormalizeIndustry(req.Industry),
                site,
                netCode,
                netName
            ));
        }

        if (candidates.Count == 0)
        {
            return Results.BadRequest(new { message = "Vui lòng chọn ít nhất 1 khách hàng B2B hoặc nhập Tên công ty và Email nhận." });
        }

        foreach (var cand in candidates)
        {
            // Prevent duplicate active enrollment of same email in same sequence
            await using var dupCmd = conn.CreateCommand();
            dupCmd.CommandText = @"
SELECT COUNT(*) FROM ""B2bDripEnrollments""
WHERE ""SequenceId"" = @SeqId AND LOWER(""RecipientEmail"") = LOWER(@Email)";
            AddParam(dupCmd, "@SeqId", seq.Id);
            AddParam(dupCmd, "@Email", cand.Email);
            var exists = Convert.ToInt64(await dupCmd.ExecuteScalarAsync(ct)) > 0;
            if (exists)
            {
                skipped++;
                continue;
            }

            var newId = await InsertAndGetIdAsync(conn, isPostgres, @"
INSERT INTO ""B2bDripEnrollments"" (
    ""SequenceId"", ""LeadId"", ""CompanyName"", ""TaxCode"", ""ContactName"", ""RecipientEmail"",
    ""Industry"", ""CurrentStep"", ""Status"", ""Replied"", ""Unsubscribed"",
    ""OpenCount"", ""ClickCount"", ""LastDeliveryMode"", ""LastSubject"", ""ReplyNote"",
    ""EnrolledAtUtc"", ""LastSentAtUtc"", ""NextSendAtUtc"", ""LastOpenedAtUtc"", ""LastClickedAtUtc"", ""RepliedAtUtc"", ""UpdatedAtUtc"",
    ""CustomerWebsite"", ""NetworkCode"", ""NetworkName""
) VALUES (
    @SequenceId, @LeadId, @CompanyName, @TaxCode, @ContactName, @RecipientEmail,
    @Industry, 0, 'active', @Replied, @Unsubscribed,
    0, 0, 'Pending', '', '',
    @Now, NULL, @Now, NULL, NULL, NULL, @Now,
    @CustomerWebsite, @NetworkCode, @NetworkName
)",
                new Dictionary<string, object?>
                {
                    ["@SequenceId"] = seq.Id,
                    ["@LeadId"] = cand.LeadId,
                    ["@CompanyName"] = cand.Company,
                    ["@TaxCode"] = cand.Tax,
                    ["@ContactName"] = cand.Contact,
                    ["@RecipientEmail"] = cand.Email,
                    ["@Industry"] = cand.Industry,
                    ["@Replied"] = BoolVal(isPostgres, false),
                    ["@Unsubscribed"] = BoolVal(isPostgres, false),
                    ["@Now"] = now,
                    ["@CustomerWebsite"] = cand.CustomerWebsite,
                    ["@NetworkCode"] = cand.NetworkCode,
                    ["@NetworkName"] = cand.NetworkName
                }, ct);

            await InsertEventAsync(conn, isPostgres, new DripEventInsert(
                EnrollmentId: newId,
                SequenceId: seq.Id,
                EventType: "enrolled",
                StepNumber: 0,
                DeliveryMode: "Queue",
                Actor: actor,
                ActionLabel: $"Đưa khách vào chuỗi {seq.AppCode} ({cand.NetworkCode})",
                Note: $"Gắn vào chuỗi '{seq.Name}' ({seq.AppLiveUrl}) · Mạng lưới: {cand.NetworkName}" + (string.IsNullOrWhiteSpace(cand.CustomerWebsite) ? "." : $" · Website KH: {cand.CustomerWebsite}."),
                BeforeJson: "{}",
                AfterJson: JsonSerializer.Serialize(new
                {
                    sequenceName = seq.Name,
                    appCode = seq.AppCode,
                    recipientEmail = cand.Email,
                    customerWebsite = cand.CustomerWebsite,
                    networkCode = cand.NetworkCode,
                    networkName = cand.NetworkName,
                    trackingClickUrl = $"/api/v1/b2b-drip/track/click/{newId}?net={Uri.EscapeDataString(cand.NetworkCode)}",
                    currentStep = 0,
                    status = "active"
                }, JsonOpts),
                CreatedAtUtc: now
            ), ct);

            createdIds.Add(newId);
        }

        var createdList = new List<DripEnrollmentDto>();
        foreach (var cid in createdIds)
        {
            var item = await GetEnrollmentByIdAsync(conn, cid, ct);
            if (item != null) createdList.Add(item);
        }

        return Results.Ok(new
        {
            enrolledCount = createdList.Count,
            skippedDuplicates = skipped,
            enrollments = createdList,
            message = createdList.Count > 0
                ? $"Đã đưa {createdList.Count} khách hàng vào chuỗi '{seq.Name}' ({seq.AppCode})" + (skipped > 0 ? $", bỏ qua {skipped} email trùng." : ".")
                : "Các email đã chọn đều đang nằm trong chuỗi này."
        });
    }

    private static async Task<IResult> AdvanceStepAsync(
        int id,
        HttpContext httpContext,
        IConfiguration config,
        IHttpClientFactory httpClientFactory,
        ClaimsPrincipal user,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var (conn, isPostgres) = await OpenReadyConnectionAsync(config, logger, ct);
        await using var _c = conn;

        var outcome = await AdvanceSingleEnrollmentAsync(conn, isPostgres, id, httpContext, httpClientFactory, ResolveActorName(user), logger, ct);
        if (outcome.NotFound)
        {
            return Results.NotFound(new { message = "Không tìm thấy khách hàng trong chuỗi nhỏ giọt." });
        }

        if (!outcome.Success)
        {
            return Results.Conflict(new
            {
                code = outcome.BlockCode,
                message = outcome.Message,
                enrollment = outcome.Enrollment
            });
        }

        return Results.Ok(new
        {
            enrollment = outcome.Enrollment,
            stepNumber = outcome.StepNumber,
            deliveryMode = outcome.DeliveryMode,
            subject = outcome.Subject,
            bodyPreview = outcome.BodyPreview,
            message = outcome.Message
        });
    }

    private static async Task<IResult> BatchAdvanceAsync(
        BatchAdvanceDripRequest req,
        HttpContext httpContext,
        IConfiguration config,
        IHttpClientFactory httpClientFactory,
        ClaimsPrincipal user,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        if (req.EnrollmentIds == null || req.EnrollmentIds.Count == 0)
        {
            return Results.BadRequest(new { message = "Vui lòng chọn ít nhất 1 khách hàng để chạy bước tiếp theo." });
        }

        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var (conn, isPostgres) = await OpenReadyConnectionAsync(config, logger, ct);
        await using var _c = conn;

        var actor = ResolveActorName(user);
        var ids = req.EnrollmentIds.Distinct().Take(50).ToList();
        var results = new List<object>();
        int advanced = 0, skippedReplied = 0, skippedUnsub = 0, skippedCompleted = 0, failed = 0;

        foreach (var id in ids)
        {
            var outcome = await AdvanceSingleEnrollmentAsync(conn, isPostgres, id, httpContext, httpClientFactory, actor, logger, ct);
            if (outcome.Success)
            {
                advanced++;
            }
            else if (outcome.BlockCode == "AUTO_STOP_REPLIED")
            {
                skippedReplied++;
            }
            else if (outcome.BlockCode == "UNSUBSCRIBED_ND13")
            {
                skippedUnsub++;
            }
            else if (outcome.BlockCode == "SEQUENCE_COMPLETED")
            {
                skippedCompleted++;
            }
            else
            {
                failed++;
            }

            results.Add(new
            {
                enrollmentId = id,
                companyName = outcome.Enrollment?.CompanyName ?? $"#{id}",
                success = outcome.Success,
                code = outcome.BlockCode ?? "ADVANCED",
                stepNumber = outcome.StepNumber,
                deliveryMode = outcome.DeliveryMode,
                message = outcome.Message
            });
        }

        return Results.Ok(new
        {
            total = ids.Count,
            advanced,
            skippedReplied,
            skippedUnsubscribed = skippedUnsub,
            skippedCompleted,
            failed,
            results,
            message = $"Đã chạy bước tiếp theo cho {advanced}/{ids.Count} khách hàng (Bỏ qua do Auto-Stop phản hồi: {skippedReplied} · Hủy NĐ 13: {skippedUnsub} · Đã đủ 3 bước: {skippedCompleted} · Chưa gửi hoặc lỗi: {failed})."
        });
    }

    private static async Task<IResult> MarkRepliedAsync(
        int id,
        MarkRepliedRequest? req,
        IConfiguration config,
        ClaimsPrincipal user,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var (conn, isPostgres) = await OpenReadyConnectionAsync(config, logger, ct);
        await using var _c = conn;

        var current = await GetEnrollmentByIdAsync(conn, id, ct);
        if (current == null) return Results.NotFound(new { message = "Không tìm thấy khách hàng trong chuỗi nhỏ giọt." });

        var actor = ResolveActorName(user);
        var now = DateTime.UtcNow.ToString("O");
        var replyNote = string.IsNullOrWhiteSpace(req?.ReplyNote)
            ? "Khách hàng đã phản hồi email — kích hoạt Auto-Stop on Reply tự động dừng toàn bộ các bước còn lại."
            : req.ReplyNote.Trim();
        var channel = string.IsNullOrWhiteSpace(req?.ReplyChannel) ? "Email" : req.ReplyChannel.Trim();

        var beforeSnapshot = new
        {
            status = current.Status,
            replied = current.Replied,
            currentStep = current.CurrentStep,
            nextSendAtUtc = current.NextSendAtUtc,
            replyNote = current.ReplyNote
        };

        var afterSnapshot = new
        {
            status = "replied_stopped",
            replied = true,
            currentStep = current.CurrentStep,
            nextSendAtUtc = (string?)null,
            replyNote = $"[{channel}] {replyNote}"
        };

        await ExecuteNonQueryAsync(conn, @"
UPDATE ""B2bDripEnrollments""
SET ""Replied"" = @Replied,
    ""Status"" = 'replied_stopped',
    ""NextSendAtUtc"" = NULL,
    ""ReplyNote"" = @ReplyNote,
    ""RepliedAtUtc"" = @Now,
    ""UpdatedAtUtc"" = @Now
WHERE ""Id"" = @Id",
            new Dictionary<string, object?>
            {
                ["@Replied"] = BoolVal(isPostgres, true),
                ["@ReplyNote"] = afterSnapshot.replyNote,
                ["@Now"] = now,
                ["@Id"] = id
            }, ct);

        await InsertEventAsync(conn, isPostgres, new DripEventInsert(
            EnrollmentId: id,
            SequenceId: current.SequenceId,
            EventType: "replied_auto_stop",
            StepNumber: current.CurrentStep,
            DeliveryMode: "AutoStop",
            Actor: actor,
            ActionLabel: "Khách phản hồi · Tự dừng chuỗi (Auto-Stop on Reply)",
            Note: afterSnapshot.replyNote,
            BeforeJson: JsonSerializer.Serialize(beforeSnapshot, JsonOpts),
            AfterJson: JsonSerializer.Serialize(afterSnapshot, JsonOpts),
            CreatedAtUtc: now
        ), ct);

        var updated = await GetEnrollmentByIdAsync(conn, id, ct);
        return Results.Ok(new
        {
            enrollment = updated,
            auditDiff = new
            {
                actionLabel = "Khách phản hồi · Tự dừng chuỗi (Auto-Stop on Reply)",
                actor,
                timestamp = now,
                note = afterSnapshot.replyNote,
                before = beforeSnapshot,
                after = afterSnapshot
            },
            message = $"Đã đánh dấu {current.CompanyName} phản hồi và TỰ ĐỘNG DỪNG chuỗi (Auto-Stop on Reply) — sẽ không gửi thêm bất kỳ bước nào."
        });
    }

    private static async Task<IResult> UnsubscribeAsync(
        int id,
        MarkRepliedRequest? req,
        IConfiguration config,
        ClaimsPrincipal user,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var (conn, isPostgres) = await OpenReadyConnectionAsync(config, logger, ct);
        await using var _c = conn;

        var current = await GetEnrollmentByIdAsync(conn, id, ct);
        if (current == null) return Results.NotFound(new { message = "Không tìm thấy khách hàng trong chuỗi nhỏ giọt." });

        var actor = ResolveActorName(user);
        var now = DateTime.UtcNow.ToString("O");
        var reason = string.IsNullOrWhiteSpace(req?.ReplyNote)
            ? "Khách hàng yêu cầu hủy đăng ký nhận email theo Nghị định 13/2023/NĐ-CP."
            : req.ReplyNote.Trim();

        var beforeSnapshot = new
        {
            status = current.Status,
            unsubscribed = current.Unsubscribed,
            nextSendAtUtc = current.NextSendAtUtc
        };
        var afterSnapshot = new
        {
            status = "unsubscribed",
            unsubscribed = true,
            nextSendAtUtc = (string?)null,
            replyNote = reason
        };

        await ExecuteNonQueryAsync(conn, @"
UPDATE ""B2bDripEnrollments""
SET ""Unsubscribed"" = @Unsubscribed,
    ""Status"" = 'unsubscribed',
    ""NextSendAtUtc"" = NULL,
    ""ReplyNote"" = @ReplyNote,
    ""UpdatedAtUtc"" = @Now
WHERE ""Id"" = @Id",
            new Dictionary<string, object?>
            {
                ["@Unsubscribed"] = BoolVal(isPostgres, true),
                ["@ReplyNote"] = reason,
                ["@Now"] = now,
                ["@Id"] = id
            }, ct);

        await InsertEventAsync(conn, isPostgres, new DripEventInsert(
            EnrollmentId: id,
            SequenceId: current.SequenceId,
            EventType: "unsubscribed",
            StepNumber: current.CurrentStep,
            DeliveryMode: "ND13OptOut",
            Actor: actor,
            ActionLabel: "Ngừng gửi theo NĐ 13/2023/NĐ-CP",
            Note: reason,
            BeforeJson: JsonSerializer.Serialize(beforeSnapshot, JsonOpts),
            AfterJson: JsonSerializer.Serialize(afterSnapshot, JsonOpts),
            CreatedAtUtc: now
        ), ct);

        var updated = await GetEnrollmentByIdAsync(conn, id, ct);
        return Results.Ok(new
        {
            enrollment = updated,
            auditDiff = new
            {
                actionLabel = "Ngừng gửi theo NĐ 13/2023/NĐ-CP",
                actor,
                timestamp = now,
                note = reason,
                before = beforeSnapshot,
                after = afterSnapshot
            },
            message = $"Đã ngừng gửi email tới {current.CompanyName} theo NĐ 13/2023/NĐ-CP."
        });
    }

    private static async Task<IResult> SyncEnrollmentToCrmAsync(
        int id,
        Models.B2bSyncCrmRequest? req,
        AppDbContext db,
        B2bLeadFinderService leadService,
        IConfiguration config,
        ClaimsPrincipal user,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var (conn, isPostgres) = await OpenReadyConnectionAsync(config, logger, ct);
        await using var _c = conn;

        var current = await GetEnrollmentByIdAsync(conn, id, ct);
        if (current == null) return Results.NotFound(new { message = "Không tìm thấy khách hàng trong chuỗi nhỏ giọt." });

        var target = string.Equals(req?.TargetCrm?.Trim(), "MiniDMS", StringComparison.OrdinalIgnoreCase)
            ? "MiniDMS"
            : "MiniCSKH";

        if (B2bLeadFinderService.CrmSyncEndpoint(target) == null)
        {
            return Results.Ok(new
            {
                enrollment = current,
                targetCrm = target,
                status = "Disabled",
                message = B2bLeadFinderService.CrmSyncMessage("Disabled", null, current.CompanyName, target)
            });
        }

        Models.B2bLead? lead = null;
        if (current.LeadId.HasValue)
        {
            lead = await db.B2bLeads.FirstOrDefaultAsync(x => x.Id == current.LeadId.Value, ct);
        }
        if (lead == null && !string.IsNullOrWhiteSpace(current.TaxCode))
        {
            lead = await db.B2bLeads.FirstOrDefaultAsync(x => x.TaxCode == current.TaxCode, ct);
        }
        if (lead == null)
        {
            lead = await db.B2bLeads.FirstOrDefaultAsync(
                x => x.CompanyName.ToLower() == current.CompanyName.ToLower() ||
                     x.PublicEmail.ToLower() == current.RecipientEmail.ToLower(),
                ct);
        }

        if (lead == null)
        {
            var eval = B2bLeadFinderService.EvaluateProspect(
                current.CompanyName,
                current.TaxCode,
                current.Industry,
                "Hà Nội",
                current.CustomerWebsite,
                current.RecipientEmail,
                string.Empty,
                "Mid 50-200",
                null,
                new List<string> { current.AppCode },
                current.AppCode);
            var nowLead = DateTime.UtcNow;
            lead = new Models.B2bLead
            {
                CompanyName = current.CompanyName,
                TaxCode = current.TaxCode,
                Industry = B2bLeadFinderService.NormalizeIndustry(current.Industry),
                Province = current.NetworkCode switch
                {
                    "VC-HCM" => "TP.HCM",
                    "VC-DN" => "Đà Nẵng",
                    "VC-BD" => "Bình Dương",
                    "VC-BN" => "Bắc Ninh",
                    "VC-CT" => "Cần Thơ",
                    _ => "Hà Nội"
                },
                Website = current.CustomerWebsite,
                PublicEmail = current.RecipientEmail,
                CompanySize = "Mid 50-200",
                Source = "Drip Sequence Auto-Sync",
                AiScore = eval.Score,
                Tier = eval.Tier,
                DigitalGapsJson = B2bLeadFinderService.SerializeStringList(eval.DigitalGaps),
                RecommendedAppsJson = B2bLeadFinderService.SerializeStringList(eval.RecommendedApps),
                EstimatedDealVnd = eval.EstimatedDealVnd,
                PitchAngle = eval.PitchAngle,
                Stage = current.Replied ? "consulting" : "contacted",
                Notes = string.IsNullOrWhiteSpace(current.ReplyNote)
                    ? $"Tạo từ Chuỗi Drip {current.AppCode} ({current.NetworkCode})."
                    : current.ReplyNote,
                CreatedAt = nowLead,
                UpdatedAt = nowLead
            };
            db.B2bLeads.Add(lead);
            await db.SaveChangesAsync(ct);
        }

        var (log, updatedLead, _, syncStatus, httpStatus) = await leadService.SyncToCrmAsync(
            db,
            lead,
            new Models.B2bSyncCrmRequest
            {
                TargetCrm = target,
                Note = string.IsNullOrWhiteSpace(req?.Note)
                    ? $"Đồng bộ từ Drip {current.AppCode} ({current.NetworkCode}): {current.ReplyNote}".Trim(' ', ':')
                    : req.Note.Trim()
            },
            ct);

        var actor = ResolveActorName(user);
        var now = DateTime.UtcNow.ToString("O");
        var mergedTarget = updatedLead.SyncedCrmTarget ?? string.Empty;

        await ExecuteNonQueryAsync(conn, @"
UPDATE ""B2bDripEnrollments""
SET ""LeadId"" = @LeadId,
    ""SyncedCrmTarget"" = @SyncedCrmTarget,
    ""UpdatedAtUtc"" = @Now
WHERE ""Id"" = @Id",
            new Dictionary<string, object?>
            {
                ["@LeadId"] = updatedLead.Id,
                ["@SyncedCrmTarget"] = mergedTarget,
                ["@Now"] = now,
                ["@Id"] = id
            }, ct);

        await InsertEventAsync(conn, isPostgres, new DripEventInsert(
            EnrollmentId: id,
            SequenceId: current.SequenceId,
            EventType: syncStatus switch { "Synced" => "crm_synced", "Pending" => "crm_sync_pending", _ => "crm_sync_failed" },
            StepNumber: current.CurrentStep,
            DeliveryMode: target,
            Actor: actor,
            ActionLabel: syncStatus switch { "Synced" => $"Đồng bộ hồ sơ sang {target} ({current.NetworkCode})", "Pending" => $"Đang chờ gửi hồ sơ sang {target} ({current.NetworkCode})", _ => $"Gửi hồ sơ sang {target} bị lỗi ({current.NetworkCode})" },
            Note: $"Lead #{updatedLead.Id} · Mã tham chiếu: {log?.ExternalRef}",
            BeforeJson: JsonSerializer.Serialize(new { leadId = current.LeadId, syncedCrmTarget = current.SyncedCrmTarget }, JsonOpts),
            AfterJson: JsonSerializer.Serialize(new { leadId = updatedLead.Id, syncedCrmTarget = mergedTarget, externalRef = log?.ExternalRef, networkCode = current.NetworkCode }, JsonOpts),
            CreatedAtUtc: now
        ), ct);

        var updated = await GetEnrollmentByIdAsync(conn, id, ct);
        return Results.Ok(new
        {
            enrollment = updated,
            leadId = updatedLead.Id,
            targetCrm = target,
            externalRef = log?.ExternalRef,
            status = syncStatus,
            httpStatus,
            message = B2bLeadFinderService.CrmSyncMessage(syncStatus, httpStatus, current.CompanyName, target)
        });
    }

    private static async Task<IResult> TrackOpenAsync(
        int enrollmentId,
        string? net,
        HttpContext httpContext,
        IConfiguration config,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        try
        {
            var (conn, isPostgres) = await OpenReadyConnectionAsync(config, logger, ct);
            await using var _c = conn;

            var current = await GetEnrollmentByIdAsync(conn, enrollmentId, ct);
            if (current != null)
            {
                var effectiveNet = !string.IsNullOrWhiteSpace(net)
                    ? B2bLeadFinderService.ResolveNetwork(net, null).NetworkCode
                    : current.NetworkCode;
                var now = DateTime.UtcNow.ToString("O");
                var nextOpens = current.OpenCount + 1;
                await ExecuteNonQueryAsync(conn, @"
UPDATE ""B2bDripEnrollments""
SET ""OpenCount"" = @OpenCount,
    ""LastOpenedAtUtc"" = @Now,
    ""UpdatedAtUtc"" = @Now
WHERE ""Id"" = @Id",
                    new Dictionary<string, object?>
                    {
                        ["@OpenCount"] = nextOpens,
                        ["@Now"] = now,
                        ["@Id"] = enrollmentId
                    }, ct);

                await InsertEventAsync(conn, isPostgres, new DripEventInsert(
                    EnrollmentId: enrollmentId,
                    SequenceId: current.SequenceId,
                    EventType: "opened",
                    StepNumber: Math.Max(1, current.CurrentStep),
                    DeliveryMode: "TrackingPixel",
                    Actor: current.RecipientEmail,
                    ActionLabel: $"Ghi nhận mở Email (lần #{nextOpens} · {effectiveNet})",
                    Note: $"Pixel 1x1 được tải từ hộp thư người nhận (Mạng lưới: {effectiveNet}).",
                    BeforeJson: JsonSerializer.Serialize(new { openCount = current.OpenCount }, JsonOpts),
                    AfterJson: JsonSerializer.Serialize(new { openCount = nextOpens, networkCode = effectiveNet }, JsonOpts),
                    CreatedAtUtc: now
                ), ct);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không thể ghi nhận open pixel cho enrollment #{Id}.", enrollmentId);
        }

        httpContext.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate, max-age=0";
        return Results.File(TransparentGif1x1, "image/gif");
    }

    private static async Task<IResult> TrackClickAsync(
        int enrollmentId,
        string? net,
        IConfiguration config,
        ILoggerFactory loggerFactory,
        CancellationToken ct)
    {
        var logger = loggerFactory.CreateLogger("B2bDripSequence");
        var redirectUrl = "https://vinacore-minicskh.vercel.app";

        try
        {
            var (conn, isPostgres) = await OpenReadyConnectionAsync(config, logger, ct);
            await using var _c = conn;

            var current = await GetEnrollmentByIdAsync(conn, enrollmentId, ct);
            if (current != null)
            {
                if (!string.IsNullOrWhiteSpace(current.AppLiveUrl) &&
                    current.AppLiveUrl.StartsWith("https://vinacore-", StringComparison.OrdinalIgnoreCase))
                {
                    redirectUrl = current.AppLiveUrl;
                }

                var effectiveNet = !string.IsNullOrWhiteSpace(net)
                    ? B2bLeadFinderService.ResolveNetwork(net, null).NetworkCode
                    : current.NetworkCode;
                var now = DateTime.UtcNow.ToString("O");
                var nextClicks = current.ClickCount + 1;
                var nextOpens = Math.Max(current.OpenCount, 1);

                await ExecuteNonQueryAsync(conn, @"
UPDATE ""B2bDripEnrollments""
SET ""ClickCount"" = @ClickCount,
    ""OpenCount"" = @OpenCount,
    ""LastClickedAtUtc"" = @Now,
    ""LastOpenedAtUtc"" = COALESCE(""LastOpenedAtUtc"", @Now),
    ""UpdatedAtUtc"" = @Now
WHERE ""Id"" = @Id",
                    new Dictionary<string, object?>
                    {
                        ["@ClickCount"] = nextClicks,
                        ["@OpenCount"] = nextOpens,
                        ["@Now"] = now,
                        ["@Id"] = enrollmentId
                    }, ct);

                await InsertEventAsync(conn, isPostgres, new DripEventInsert(
                    EnrollmentId: enrollmentId,
                    SequenceId: current.SequenceId,
                    EventType: "clicked",
                    StepNumber: Math.Max(1, current.CurrentStep),
                    DeliveryMode: "ClickRedirect",
                    Actor: current.RecipientEmail,
                    ActionLabel: $"Khách bấm link Live {current.AppCode} (lần #{nextClicks} · {effectiveNet})",
                    Note: $"Chuyển hướng an toàn tới {redirectUrl} (Mạng lưới: {effectiveNet})",
                    BeforeJson: JsonSerializer.Serialize(new { clickCount = current.ClickCount }, JsonOpts),
                    AfterJson: JsonSerializer.Serialize(new { clickCount = nextClicks, liveUrl = redirectUrl, networkCode = effectiveNet, customerWebsite = current.CustomerWebsite }, JsonOpts),
                    CreatedAtUtc: now
                ), ct);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Không thể ghi nhận click redirect cho enrollment #{Id}.", enrollmentId);
        }

        return Results.Redirect(redirectUrl, permanent: false);
    }

    // ==================== CORE ADVANCE ENGINE ====================

    private const int MaxSendFailuresPerDay = 3;

    private static async Task<AdvanceOutcome> AdvanceSingleEnrollmentAsync(
        DbConnection conn,
        bool isPostgres,
        int enrollmentId,
        HttpContext httpContext,
        IHttpClientFactory httpClientFactory,
        string actor,
        ILogger logger,
        CancellationToken ct)
    {
        var current = await GetEnrollmentByIdAsync(conn, enrollmentId, ct);
        if (current == null)
        {
            return new AdvanceOutcome(false, true, "NOT_FOUND", "Không tìm thấy khách hàng.", null, 0, "", "", "");
        }

        if (current.Replied || current.Status == "replied_stopped")
        {
            return new AdvanceOutcome(
                false, false, "AUTO_STOP_REPLIED",
                $"Đã chặn gửi cho {current.CompanyName}: Khách đã phản hồi — hệ thống Tự dừng chuỗi (Auto-Stop on Reply).",
                current, current.CurrentStep, "Blocked", "", "");
        }

        if (current.Unsubscribed || current.Status == "unsubscribed")
        {
            return new AdvanceOutcome(
                false, false, "UNSUBSCRIBED_ND13",
                $"Đã chặn gửi cho {current.CompanyName}: Khách đã hủy đăng ký theo Nghị định 13/2023/NĐ-CP.",
                current, current.CurrentStep, "Blocked", "", "");
        }

        if (current.CurrentStep >= 3 || current.Status == "completed")
        {
            return new AdvanceOutcome(
                false, false, "SEQUENCE_COMPLETED",
                $"{current.CompanyName} đã hoàn tất đủ 3 bước trong chuỗi nhỏ giọt.",
                current, current.CurrentStep, "Completed", "", "");
        }

        var seq = await GetSequenceByIdAsync(conn, current.SequenceId, ct);
        if (seq == null)
        {
            return new AdvanceOutcome(false, false, "SEQUENCE_MISSING", "Không tìm thấy kịch bản chuỗi.", current, current.CurrentStep, "Failed", "", "");
        }

        if (!seq.IsActive)
        {
            return new AdvanceOutcome(
                false, false, "SEQUENCE_PAUSED",
                $"Chuỗi '{seq.Name}' đang tạm dừng. Vui lòng bật lại chuỗi trước khi gửi bước tiếp theo.",
                current, current.CurrentStep, "Paused", "", "");
        }

        var nextStep = current.CurrentStep + 1;
        var (rawSubject, rawBody, stepLabel) = nextStep switch
        {
            1 => (seq.Step1Subject, seq.Step1Body, $"Bước 1 (Ngày +{seq.Step1DelayDays})"),
            2 => (seq.Step2Subject, seq.Step2Body, $"Bước 2 (Ngày +{seq.Step2DelayDays})"),
            _ => (seq.Step3Subject, seq.Step3Body, $"Bước 3 (Ngày +{seq.Step3DelayDays})")
        };

        var subject = rawSubject
            .Replace("{{CompanyName}}", current.CompanyName, StringComparison.OrdinalIgnoreCase)
            .Replace("{{AppCode}}", seq.AppCode, StringComparison.OrdinalIgnoreCase);

        var bodyText = rawBody
            .Replace("{{CompanyName}}", current.CompanyName, StringComparison.OrdinalIgnoreCase)
            .Replace("{{AppCode}}", seq.AppCode, StringComparison.OrdinalIgnoreCase)
            + "\n\n" + B2bLeadFinderService.Nd13OptOutFooter;

        var baseOrigin = $"{httpContext.Request.Scheme}://{httpContext.Request.Host}";
        var netParam = Uri.EscapeDataString(string.IsNullOrWhiteSpace(current.NetworkCode) ? "VC-ALL" : current.NetworkCode);
        var openPixelUrl = $"{baseOrigin}/api/v1/b2b-drip/track/open/{current.Id}?net={netParam}";
        var clickTrackUrl = $"{baseOrigin}/api/v1/b2b-drip/track/click/{current.Id}?net={netParam}";

        var htmlBody = BuildTrackedHtmlEmail(current.CompanyName, seq.AppDisplayName, seq.AppLiveUrl, clickTrackUrl, openPixelUrl, bodyText);

        // Chỉ sang bước sau khi Brevo đã nhận email; mọi trường hợp khác giữ nguyên bước và ghi lại lý do.
        async Task<AdvanceOutcome> StayAsync(string eventType, string code, string mode, string message)
        {
            await InsertEventAsync(conn, isPostgres, new DripEventInsert(
                EnrollmentId: current.Id,
                SequenceId: seq.Id,
                EventType: eventType,
                StepNumber: nextStep,
                DeliveryMode: mode,
                Actor: actor,
                ActionLabel: $"{(mode == "Failed" ? "Gửi lỗi" : "Chưa gửi")} {stepLabel} · {seq.AppCode}",
                Note: message,
                BeforeJson: "{}",
                AfterJson: "{}",
                CreatedAtUtc: DateTime.UtcNow.ToString("O")), CancellationToken.None);
            return new AdvanceOutcome(false, false, code, message, current, current.CurrentStep, mode, subject, bodyText);
        }

        var deliveryMode = "BrevoSent";
        var deliveryRef = string.Empty;

        var (brevoKey, senderEmail, senderName) = EmailCampaignService.ResolveBrevoEnvConfig(null, null);
        if (string.IsNullOrWhiteSpace(brevoKey) || !current.RecipientEmail.Contains('@'))
        {
            return await StayAsync("not_sent", "NOT_SENT", "NotSent",
                $"Chưa gửi cho {current.CompanyName}: {(string.IsNullOrWhiteSpace(brevoKey) ? "chưa cấu hình Brevo" : "email người nhận không hợp lệ")}. Chuỗi giữ nguyên bước {current.CurrentStep}.");
        }

        await using (var failCmd = conn.CreateCommand())
        {
            failCmd.CommandText = @"SELECT COUNT(*) FROM ""B2bDripEvents"" WHERE ""EnrollmentId"" = @Id AND ""StepNumber"" = @Step AND ""EventType"" = 'send_failed' AND ""CreatedAtUtc"" > @Since";
            foreach (var (name, value) in new (string, object)[] { ("@Id", current.Id), ("@Step", nextStep), ("@Since", DateTime.UtcNow.AddHours(-24).ToString("O")) })
            {
                var p = failCmd.CreateParameter();
                p.ParameterName = name;
                p.Value = value;
                failCmd.Parameters.Add(p);
            }
            if (Convert.ToInt64(await failCmd.ExecuteScalarAsync(ct)) >= MaxSendFailuresPerDay)
            {
                return new AdvanceOutcome(false, false, "SEND_RETRY_LIMIT",
                    $"Bước {nextStep} của {current.CompanyName} đã gửi lỗi {MaxSendFailuresPerDay} lần trong 24 giờ. Kiểm tra Brevo và email người nhận rồi thử lại sau.",
                    current, current.CurrentStep, "Failed", subject, bodyText);
            }
        }

        {
            string failReason;
            try
            {
                var client = httpClientFactory.CreateClient("ExternalOps");
                using var msg = new HttpRequestMessage(HttpMethod.Post, "https://api.brevo.com/v3/smtp/email");
                msg.Headers.Add("api-key", brevoKey);
                var payload = new
                {
                    sender = new { name = senderName, email = senderEmail },
                    to = new[] { new { email = current.RecipientEmail, name = string.IsNullOrWhiteSpace(current.ContactName) ? current.CompanyName : current.ContactName } },
                    subject,
                    htmlContent = htmlBody,
                    textContent = bodyText
                };
                msg.Content = new StringContent(JsonSerializer.Serialize(payload, JsonOpts), Encoding.UTF8, "application/json");
                using var resp = await client.SendAsync(msg, ct);
                if (resp.IsSuccessStatusCode)
                {
                    failReason = string.Empty;
                    deliveryRef = $"BREVO-S{nextStep}-{(int)resp.StatusCode}";
                }
                else
                {
                    failReason = $"HTTP {(int)resp.StatusCode}";
                    logger.LogWarning("Brevo trả về HTTP {Status} khi gửi drip #{Id}.", (int)resp.StatusCode, current.Id);
                }
            }
            catch (Exception ex)
            {
                failReason = "không kết nối được";
                logger.LogWarning(ex, "Lỗi kết nối Brevo khi gửi drip #{Id}.", current.Id);
            }

            if (failReason.Length > 0)
            {
                return await StayAsync("send_failed", "SEND_FAILED", "Failed",
                    $"Brevo chưa nhận email gửi {current.CompanyName} ({failReason}). Chuỗi giữ nguyên bước {current.CurrentStep}, bấm chạy lại để gửi lần nữa.");
            }
        }

        var nowDt = DateTime.UtcNow;
        var now = nowDt.ToString("O");
        var nextStatus = nextStep >= 3 ? "completed" : "active";
        string? nextSendAt = nextStep switch
        {
            1 => nowDt.AddDays(Math.Max(1, seq.Step2DelayDays - seq.Step1DelayDays)).ToString("O"),
            2 => nowDt.AddDays(Math.Max(1, seq.Step3DelayDays - seq.Step2DelayDays)).ToString("O"),
            _ => null
        };

        var beforeSnapshot = new
        {
            currentStep = current.CurrentStep,
            status = current.Status,
            lastDeliveryMode = current.LastDeliveryMode,
            nextSendAtUtc = current.NextSendAtUtc
        };
        var afterSnapshot = new
        {
            currentStep = nextStep,
            status = nextStatus,
            lastDeliveryMode = deliveryMode,
            lastSubject = subject,
            nextSendAtUtc = nextSendAt,
            appCode = seq.AppCode
        };

        await ExecuteNonQueryAsync(conn, @"
UPDATE ""B2bDripEnrollments""
SET ""CurrentStep"" = @Step,
    ""Status"" = @Status,
    ""LastDeliveryMode"" = @Mode,
    ""LastSubject"" = @Subject,
    ""LastSentAtUtc"" = @Now,
    ""NextSendAtUtc"" = @NextSendAt,
    ""UpdatedAtUtc"" = @Now
WHERE ""Id"" = @Id",
            new Dictionary<string, object?>
            {
                ["@Step"] = nextStep,
                ["@Status"] = nextStatus,
                ["@Mode"] = deliveryMode,
                ["@Subject"] = subject,
                ["@Now"] = now,
                ["@NextSendAt"] = nextSendAt,
                ["@Id"] = current.Id
            }, ct);

        await InsertEventAsync(conn, isPostgres, new DripEventInsert(
            EnrollmentId: current.Id,
            SequenceId: seq.Id,
            EventType: "step_sent",
            StepNumber: nextStep,
            DeliveryMode: deliveryMode,
            Actor: actor,
            ActionLabel: $"Gửi {stepLabel} · {seq.AppCode} ({deliveryMode})",
            Note: $"Tiêu đề: {subject} · Mã tham chiếu: {deliveryRef}",
            BeforeJson: JsonSerializer.Serialize(beforeSnapshot, JsonOpts),
            AfterJson: JsonSerializer.Serialize(afterSnapshot, JsonOpts),
            CreatedAtUtc: now
        ), ct);

        var updated = await GetEnrollmentByIdAsync(conn, current.Id, ct);
        var msgText = $"Đã gửi qua Brevo {stepLabel} ({seq.AppCode}) tới {current.CompanyName}.";

        return new AdvanceOutcome(true, false, null, msgText, updated, nextStep, deliveryMode, subject, bodyText);
    }

    private static string BuildTrackedHtmlEmail(
        string companyName,
        string appDisplayName,
        string appLiveUrl,
        string clickTrackUrl,
        string openPixelUrl,
        string bodyText)
    {
        var paragraphs = bodyText
            .Split('\n')
            .Select(line =>
            {
                var trimmed = line.Trim();
                if (string.IsNullOrEmpty(trimmed)) return "<div style=\"height:8px\"></div>";
                var encoded = WebUtility.HtmlEncode(trimmed)
                    .Replace(WebUtility.HtmlEncode(appLiveUrl), $"<a href=\"{WebUtility.HtmlEncode(clickTrackUrl)}\" style=\"color:#00703c;font-weight:700;text-decoration:underline\">{WebUtility.HtmlEncode(appLiveUrl)}</a>");
                return $"<p style=\"margin:0 0 8px\">{encoded}</p>";
            });

        return
            "<div style=\"font-family:Segoe UI,Arial,sans-serif;font-size:14px;line-height:1.6;color:#0f172a;max-width:600px\">" +
            $"<div style=\"font-size:12px;color:#00703c;font-weight:700;margin-bottom:8px\">VinaCore · {WebUtility.HtmlEncode(appDisplayName)} · {WebUtility.HtmlEncode(companyName)}</div>" +
            string.Join("", paragraphs) +
            $"<img src=\"{WebUtility.HtmlEncode(openPixelUrl)}\" width=\"1\" height=\"1\" alt=\"\" style=\"display:block;border:0\" />" +
            "</div>";
    }

    // ==================== ADO.NET HELPERS ====================

    private static async Task<List<DripSequenceRow>> QuerySequencesInternalAsync(DbConnection conn, CancellationToken ct)
    {
        var list = new List<DripSequenceRow>();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT ""Id"", ""Name"", ""AppCode"", ""AppDisplayName"", ""AppLiveUrl"", ""TargetIndustry"", ""IsActive"",
       ""Step1DelayDays"", ""Step1Subject"", ""Step1Body"",
       ""Step2DelayDays"", ""Step2Subject"", ""Step2Body"",
       ""Step3DelayDays"", ""Step3Subject"", ""Step3Body"",
       ""CreatedAtUtc"", ""UpdatedAtUtc""
FROM ""B2bDripSequences""
ORDER BY ""IsActive"" DESC, ""Id"" ASC";

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(ReadSequence(reader));
        }
        return list;
    }

    private static async Task<DripSequenceRow?> GetSequenceByIdAsync(DbConnection conn, int id, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT ""Id"", ""Name"", ""AppCode"", ""AppDisplayName"", ""AppLiveUrl"", ""TargetIndustry"", ""IsActive"",
       ""Step1DelayDays"", ""Step1Subject"", ""Step1Body"",
       ""Step2DelayDays"", ""Step2Subject"", ""Step2Body"",
       ""Step3DelayDays"", ""Step3Subject"", ""Step3Body"",
       ""CreatedAtUtc"", ""UpdatedAtUtc""
FROM ""B2bDripSequences""
WHERE ""Id"" = @Id";
        AddParam(cmd, "@Id", id);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadSequence(reader) : null;
    }

    private static DripSequenceRow ReadSequence(DbDataReader r) => new(
        Id: r.GetInt32(0),
        Name: r.GetString(1),
        AppCode: r.GetString(2),
        AppDisplayName: r.GetString(3),
        AppLiveUrl: r.GetString(4),
        TargetIndustry: r.GetString(5),
        IsActive: ReadBool(r, 6),
        Step1DelayDays: r.GetInt32(7),
        Step1Subject: r.GetString(8),
        Step1Body: r.GetString(9),
        Step2DelayDays: r.GetInt32(10),
        Step2Subject: r.GetString(11),
        Step2Body: r.GetString(12),
        Step3DelayDays: r.GetInt32(13),
        Step3Subject: r.GetString(14),
        Step3Body: r.GetString(15),
        CreatedAtUtc: r.GetString(16),
        UpdatedAtUtc: r.GetString(17)
    );

    private static async Task<List<DripEnrollmentDto>> QueryEnrollmentsInternalAsync(
        DbConnection conn,
        string? q,
        int? sequenceId,
        string? status,
        string? network,
        CancellationToken ct)
    {
        var sql = new StringBuilder(@"
SELECT e.""Id"", e.""SequenceId"", s.""Name"", s.""AppCode"", s.""AppDisplayName"", s.""AppLiveUrl"", s.""IsActive"",
       e.""LeadId"", e.""CompanyName"", e.""TaxCode"", e.""ContactName"", e.""RecipientEmail"", e.""Industry"",
       e.""CurrentStep"", e.""Status"", e.""Replied"", e.""Unsubscribed"", e.""OpenCount"", e.""ClickCount"",
       e.""LastDeliveryMode"", e.""LastSubject"", e.""ReplyNote"",
       e.""EnrolledAtUtc"", e.""LastSentAtUtc"", e.""NextSendAtUtc"", e.""LastOpenedAtUtc"", e.""LastClickedAtUtc"", e.""RepliedAtUtc"", e.""UpdatedAtUtc"",
       e.""CustomerWebsite"", e.""NetworkCode"", e.""NetworkName"", e.""SyncedCrmTarget""
FROM ""B2bDripEnrollments"" e
INNER JOIN ""B2bDripSequences"" s ON s.""Id"" = e.""SequenceId""
WHERE 1=1");

        await using var cmd = conn.CreateCommand();
        if (sequenceId.HasValue && sequenceId.Value > 0)
        {
            sql.Append(@" AND e.""SequenceId"" = @SeqId");
            AddParam(cmd, "@SeqId", sequenceId.Value);
        }

        if (!string.IsNullOrWhiteSpace(network) && !network.Equals("all", StringComparison.OrdinalIgnoreCase) && network != "Tất cả")
        {
            sql.Append(@" AND UPPER(e.""NetworkCode"") = UPPER(@Network)");
            AddParam(cmd, "@Network", network.Trim());
        }

        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase) && status != "Tất cả")
        {
            var st = status.Trim().ToLowerInvariant();
            if (st == "engaged")
            {
                sql.Append(@" AND (e.""OpenCount"" > 0 OR e.""ClickCount"" > 0)");
            }
            else if (st == "not_started")
            {
                sql.Append(@" AND e.""CurrentStep"" = 0 AND e.""Status"" = 'active'");
            }
            else
            {
                sql.Append(@" AND LOWER(e.""Status"") = @Status");
                AddParam(cmd, "@Status", st);
            }
        }

        if (!string.IsNullOrWhiteSpace(q))
        {
            sql.Append(@" AND (
                LOWER(e.""CompanyName"") LIKE @Q OR
                LOWER(e.""RecipientEmail"") LIKE @Q OR
                LOWER(e.""ContactName"") LIKE @Q OR
                LOWER(e.""TaxCode"") LIKE @Q OR
                LOWER(e.""CustomerWebsite"") LIKE @Q OR
                LOWER(e.""NetworkCode"") LIKE @Q OR
                LOWER(e.""NetworkName"") LIKE @Q OR
                LOWER(s.""AppCode"") LIKE @Q OR
                LOWER(s.""Name"") LIKE @Q
            )");
            AddParam(cmd, "@Q", $"%{q.Trim().ToLowerInvariant()}%");
        }

        sql.Append(@" ORDER BY e.""UpdatedAtUtc"" DESC, e.""Id"" DESC");
        cmd.CommandText = sql.ToString();

        var list = new List<DripEnrollmentDto>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(ReadEnrollment(reader));
        }
        return list;
    }

    private static async Task<DripEnrollmentDto?> GetEnrollmentByIdAsync(DbConnection conn, int id, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
SELECT e.""Id"", e.""SequenceId"", s.""Name"", s.""AppCode"", s.""AppDisplayName"", s.""AppLiveUrl"", s.""IsActive"",
       e.""LeadId"", e.""CompanyName"", e.""TaxCode"", e.""ContactName"", e.""RecipientEmail"", e.""Industry"",
       e.""CurrentStep"", e.""Status"", e.""Replied"", e.""Unsubscribed"", e.""OpenCount"", e.""ClickCount"",
       e.""LastDeliveryMode"", e.""LastSubject"", e.""ReplyNote"",
       e.""EnrolledAtUtc"", e.""LastSentAtUtc"", e.""NextSendAtUtc"", e.""LastOpenedAtUtc"", e.""LastClickedAtUtc"", e.""RepliedAtUtc"", e.""UpdatedAtUtc"",
       e.""CustomerWebsite"", e.""NetworkCode"", e.""NetworkName"", e.""SyncedCrmTarget""
FROM ""B2bDripEnrollments"" e
INNER JOIN ""B2bDripSequences"" s ON s.""Id"" = e.""SequenceId""
WHERE e.""Id"" = @Id";
        AddParam(cmd, "@Id", id);

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? ReadEnrollment(reader) : null;
    }

    private static DripEnrollmentDto ReadEnrollment(DbDataReader r)
    {
        var id = r.GetInt32(0);
        var customerWebsite = r.FieldCount > 29 && !r.IsDBNull(29) ? r.GetString(29) : string.Empty;
        var networkCode = r.FieldCount > 30 && !r.IsDBNull(30) ? r.GetString(30) : string.Empty;
        var networkName = r.FieldCount > 31 && !r.IsDBNull(31) ? r.GetString(31) : string.Empty;
        var syncedCrmTarget = r.FieldCount > 32 && !r.IsDBNull(32) ? r.GetString(32) : string.Empty;
        var taxCode = r.GetString(9);
        var email = r.GetString(11);

        if (string.IsNullOrWhiteSpace(networkCode))
        {
            (networkCode, networkName) = B2bLeadFinderService.ResolveNetwork(null, null, null, taxCode);
        }
        else if (string.IsNullOrWhiteSpace(networkName))
        {
            (_, networkName) = B2bLeadFinderService.ResolveNetwork(networkCode, null, null, taxCode);
        }

        if (string.IsNullOrWhiteSpace(customerWebsite))
        {
            customerWebsite = B2bLeadFinderService.NormalizeCustomerWebsite(null, email);
        }

        var netParam = Uri.EscapeDataString(networkCode);
        return new DripEnrollmentDto(
            Id: id,
            SequenceId: r.GetInt32(1),
            SequenceName: r.GetString(2),
            AppCode: r.GetString(3),
            AppDisplayName: r.GetString(4),
            AppLiveUrl: r.GetString(5),
            SequenceIsActive: ReadBool(r, 6),
            LeadId: r.IsDBNull(7) ? null : r.GetInt32(7),
            CompanyName: r.GetString(8),
            TaxCode: taxCode,
            ContactName: r.GetString(10),
            RecipientEmail: email,
            Industry: r.GetString(12),
            CurrentStep: r.GetInt32(13),
            Status: r.GetString(14),
            Replied: ReadBool(r, 15),
            Unsubscribed: ReadBool(r, 16),
            OpenCount: r.GetInt32(17),
            ClickCount: r.GetInt32(18),
            LastDeliveryMode: r.GetString(19),
            LastSubject: r.GetString(20),
            ReplyNote: r.GetString(21),
            EnrolledAtUtc: r.GetString(22),
            LastSentAtUtc: r.IsDBNull(23) ? null : r.GetString(23),
            NextSendAtUtc: r.IsDBNull(24) ? null : r.GetString(24),
            LastOpenedAtUtc: r.IsDBNull(25) ? null : r.GetString(25),
            LastClickedAtUtc: r.IsDBNull(26) ? null : r.GetString(26),
            RepliedAtUtc: r.IsDBNull(27) ? null : r.GetString(27),
            UpdatedAtUtc: r.GetString(28),
            CustomerWebsite: customerWebsite,
            NetworkCode: networkCode,
            NetworkName: networkName,
            SyncedCrmTarget: syncedCrmTarget,
            TrackingClickUrl: $"/api/v1/b2b-drip/track/click/{id}?net={netParam}",
            TrackingOpenUrl: $"/api/v1/b2b-drip/track/open/{id}?net={netParam}"
        );
    }

    private static async Task EnsureEnrollmentNetworkColumnsAsync(DbConnection conn, bool isPostgres, CancellationToken ct)
    {
        if (isPostgres)
        {
            await ExecuteNonQueryAsync(conn, @"
ALTER TABLE ""B2bDripEnrollments"" ADD COLUMN IF NOT EXISTS ""CustomerWebsite"" VARCHAR(300) NOT NULL DEFAULT '';
ALTER TABLE ""B2bDripEnrollments"" ADD COLUMN IF NOT EXISTS ""NetworkCode"" VARCHAR(64) NOT NULL DEFAULT 'VC-ALL';
ALTER TABLE ""B2bDripEnrollments"" ADD COLUMN IF NOT EXISTS ""NetworkName"" VARCHAR(180) NOT NULL DEFAULT 'Mạng lưới VinaCore Toàn quốc';
ALTER TABLE ""B2bDripEnrollments"" ADD COLUMN IF NOT EXISTS ""SyncedCrmTarget"" VARCHAR(120) NOT NULL DEFAULT '';
CREATE INDEX IF NOT EXISTS ""IX_B2bDripEnrollments_NetworkCode"" ON ""B2bDripEnrollments"" (""NetworkCode"");",
                new Dictionary<string, object?>(), ct);
        }
        else
        {
            var existingCols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            await using (var pragmaCmd = conn.CreateCommand())
            {
                pragmaCmd.CommandText = @"PRAGMA table_info(""B2bDripEnrollments"");";
                await using var reader = await pragmaCmd.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    if (!reader.IsDBNull(1))
                    {
                        existingCols.Add(reader.GetString(1));
                    }
                }
            }

            if (!existingCols.Contains("CustomerWebsite"))
            {
                await ExecuteNonQueryAsync(conn, @"ALTER TABLE ""B2bDripEnrollments"" ADD COLUMN ""CustomerWebsite"" TEXT NOT NULL DEFAULT '';", new(), ct);
            }
            if (!existingCols.Contains("NetworkCode"))
            {
                await ExecuteNonQueryAsync(conn, @"ALTER TABLE ""B2bDripEnrollments"" ADD COLUMN ""NetworkCode"" TEXT NOT NULL DEFAULT 'VC-ALL';", new(), ct);
            }
            if (!existingCols.Contains("NetworkName"))
            {
                await ExecuteNonQueryAsync(conn, @"ALTER TABLE ""B2bDripEnrollments"" ADD COLUMN ""NetworkName"" TEXT NOT NULL DEFAULT 'Mạng lưới VinaCore Toàn quốc';", new(), ct);
            }
            if (!existingCols.Contains("SyncedCrmTarget"))
            {
                await ExecuteNonQueryAsync(conn, @"ALTER TABLE ""B2bDripEnrollments"" ADD COLUMN ""SyncedCrmTarget"" TEXT NOT NULL DEFAULT '';", new(), ct);
            }

            await ExecuteNonQueryAsync(conn, @"CREATE INDEX IF NOT EXISTS ""IX_B2bDripEnrollments_NetworkCode"" ON ""B2bDripEnrollments"" (""NetworkCode"");", new(), ct);
        }

        // Backfill rows created before multi-network & customer website columns existed
        var rowsToBackfill = new List<(int Id, string TaxCode, string Email, string CustomerWebsite, string NetworkCode, string NetworkName)>();
        await using (var selCmd = conn.CreateCommand())
        {
            selCmd.CommandText = @"
SELECT ""Id"", ""TaxCode"", ""RecipientEmail"", COALESCE(""CustomerWebsite"", ''), COALESCE(""NetworkCode"", ''), COALESCE(""NetworkName"", '')
FROM ""B2bDripEnrollments""
WHERE TRIM(COALESCE(""CustomerWebsite"", '')) = ''
   OR TRIM(COALESCE(""NetworkCode"", '')) = ''
   OR ""NetworkCode"" = 'VC-ALL'";
            await using var r = await selCmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                rowsToBackfill.Add((r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5)));
            }
        }

        foreach (var row in rowsToBackfill)
        {
            var nextSite = string.IsNullOrWhiteSpace(row.CustomerWebsite)
                ? B2bLeadFinderService.NormalizeCustomerWebsite(null, row.Email)
                : row.CustomerWebsite;
            var (nextNetCode, nextNetName) = (string.IsNullOrWhiteSpace(row.NetworkCode) || row.NetworkCode == "VC-ALL")
                ? B2bLeadFinderService.ResolveNetwork(null, null, null, row.TaxCode)
                : B2bLeadFinderService.ResolveNetwork(row.NetworkCode, row.NetworkName, null, row.TaxCode);

            if (!string.Equals(nextSite, row.CustomerWebsite, StringComparison.Ordinal) ||
                !string.Equals(nextNetCode, row.NetworkCode, StringComparison.Ordinal) ||
                !string.Equals(nextNetName, row.NetworkName, StringComparison.Ordinal))
            {
                await ExecuteNonQueryAsync(conn, @"
UPDATE ""B2bDripEnrollments""
SET ""CustomerWebsite"" = @CustomerWebsite,
    ""NetworkCode"" = @NetworkCode,
    ""NetworkName"" = @NetworkName
WHERE ""Id"" = @Id",
                    new Dictionary<string, object?>
                    {
                        ["@CustomerWebsite"] = nextSite,
                        ["@NetworkCode"] = nextNetCode,
                        ["@NetworkName"] = nextNetName,
                        ["@Id"] = row.Id
                    }, ct);
            }
        }
    }

    private static async Task InsertEventAsync(DbConnection conn, bool isPostgres, DripEventInsert ev, CancellationToken ct)
    {
        await ExecuteNonQueryAsync(conn, @"
INSERT INTO ""B2bDripEvents"" (
    ""EnrollmentId"", ""SequenceId"", ""EventType"", ""StepNumber"", ""DeliveryMode"",
    ""Actor"", ""ActionLabel"", ""Note"", ""BeforeJson"", ""AfterJson"", ""CreatedAtUtc""
) VALUES (
    @EnrollmentId, @SequenceId, @EventType, @StepNumber, @DeliveryMode,
    @Actor, @ActionLabel, @Note, @BeforeJson, @AfterJson, @CreatedAtUtc
)",
            new Dictionary<string, object?>
            {
                ["@EnrollmentId"] = ev.EnrollmentId,
                ["@SequenceId"] = ev.SequenceId,
                ["@EventType"] = ev.EventType,
                ["@StepNumber"] = ev.StepNumber,
                ["@DeliveryMode"] = ev.DeliveryMode,
                ["@Actor"] = ev.Actor,
                ["@ActionLabel"] = ev.ActionLabel,
                ["@Note"] = ev.Note,
                ["@BeforeJson"] = ev.BeforeJson,
                ["@AfterJson"] = ev.AfterJson,
                ["@CreatedAtUtc"] = ev.CreatedAtUtc
            }, ct);
    }

    private static async Task<int> InsertAndGetIdAsync(
        DbConnection conn,
        bool isPostgres,
        string insertSql,
        Dictionary<string, object?> parameters,
        CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = isPostgres
            ? insertSql + " RETURNING \"Id\";"
            : insertSql + "; SELECT last_insert_rowid();";
        foreach (var kv in parameters)
        {
            AddParam(cmd, kv.Key, kv.Value);
        }
        var scalar = await cmd.ExecuteScalarAsync(ct);
        return Convert.ToInt32(scalar);
    }

    private static async Task ExecuteNonQueryAsync(
        DbConnection conn,
        string sql,
        Dictionary<string, object?> parameters,
        CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var kv in parameters)
        {
            AddParam(cmd, kv.Key, kv.Value);
        }
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static void AddParam(DbCommand cmd, string name, object? value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }

    private static object BoolVal(bool isPostgres, bool val) => isPostgres ? val : (val ? 1 : 0);

    private static bool ReadBool(DbDataReader r, int ordinal)
    {
        if (r.IsDBNull(ordinal)) return false;
        var val = r.GetValue(ordinal);
        return val switch
        {
            bool b => b,
            long l => l != 0,
            int i => i != 0,
            _ => Convert.ToInt32(val) != 0
        };
    }

    private static object ParseJsonObject(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new Dictionary<string, object?>();
        try
        {
            using var doc = JsonDocument.Parse(raw);
            return JsonSerializer.Deserialize<Dictionary<string, object?>>(raw) ?? new Dictionary<string, object?>();
        }
        catch
        {
            return new Dictionary<string, object?>();
        }
    }

    private static string ResolveActorName(ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.Email)
        ?? user.FindFirstValue("email")
        ?? user.Identity?.Name
        ?? "Admin";

    private static string BuildSlug(string input)
    {
        var chars = input.ToLowerInvariant().Where(c => (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')).Take(20).ToArray();
        return chars.Length > 0 ? new string(chars) : "company";
    }

    // ==================== DTOs & RECORDS ====================

    private sealed record DripSequenceRow(
        int Id,
        string Name,
        string AppCode,
        string AppDisplayName,
        string AppLiveUrl,
        string TargetIndustry,
        bool IsActive,
        int Step1DelayDays,
        string Step1Subject,
        string Step1Body,
        int Step2DelayDays,
        string Step2Subject,
        string Step2Body,
        int Step3DelayDays,
        string Step3Subject,
        string Step3Body,
        string CreatedAtUtc,
        string UpdatedAtUtc);

    private sealed record DripEnrollmentDto(
        int Id,
        int SequenceId,
        string SequenceName,
        string AppCode,
        string AppDisplayName,
        string AppLiveUrl,
        bool SequenceIsActive,
        int? LeadId,
        string CompanyName,
        string TaxCode,
        string ContactName,
        string RecipientEmail,
        string Industry,
        int CurrentStep,
        string Status,
        bool Replied,
        bool Unsubscribed,
        int OpenCount,
        int ClickCount,
        string LastDeliveryMode,
        string LastSubject,
        string ReplyNote,
        string EnrolledAtUtc,
        string? LastSentAtUtc,
        string? NextSendAtUtc,
        string? LastOpenedAtUtc,
        string? LastClickedAtUtc,
        string? RepliedAtUtc,
        string UpdatedAtUtc,
        string CustomerWebsite,
        string NetworkCode,
        string NetworkName,
        string SyncedCrmTarget,
        string TrackingClickUrl,
        string TrackingOpenUrl);

    private sealed record DripEventInsert(
        int EnrollmentId,
        int SequenceId,
        string EventType,
        int StepNumber,
        string DeliveryMode,
        string Actor,
        string ActionLabel,
        string Note,
        string BeforeJson,
        string AfterJson,
        string CreatedAtUtc);

    private sealed record AdvanceOutcome(
        bool Success,
        bool NotFound,
        string? BlockCode,
        string Message,
        DripEnrollmentDto? Enrollment,
        int StepNumber,
        string DeliveryMode,
        string Subject,
        string BodyPreview);

    public sealed record CreateDripSequenceRequest(
        string Name,
        string AppCode,
        string? AppDisplayName = null,
        string? AppLiveUrl = null,
        string? TargetIndustry = null,
        bool? IsActive = true,
        int? Step1DelayDays = 0,
        string? Step1Subject = null,
        string? Step1Body = null,
        int? Step2DelayDays = 3,
        string? Step2Subject = null,
        string? Step2Body = null,
        int? Step3DelayDays = 7,
        string? Step3Subject = null,
        string? Step3Body = null);

    public sealed record EnrollDripRequest(
        int SequenceId,
        List<int>? LeadIds = null,
        string? CompanyName = null,
        string? TaxCode = null,
        string? ContactName = null,
        string? RecipientEmail = null,
        string? Industry = null,
        string? CustomerWebsite = null,
        string? NetworkCode = null,
        string? NetworkName = null);

    public sealed record MarkRepliedRequest(
        string? ReplyNote = null,
        string? ReplyChannel = null);

    public sealed record BatchAdvanceDripRequest(
        List<int> EnrollmentIds);
}
