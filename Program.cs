using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using PersonalOpsHub.Data;
using PersonalOpsHub.Endpoints;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Services;
using VinaCore.Core;
using VinaCore.Core.Auth;
using VinaCore.Core.Copilot;
using VinaCore.Core.SavedViews;

PdfLayoutWriter.EnsureFontResolver();
JwtSecurityTokenHandler.DefaultMapInboundClaims = false;

var builder = WebApplication.CreateBuilder(args);

var portEnv = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(portEnv) && int.TryParse(portEnv, out int port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

DbUtil.ConfigureDatabase(builder.Services, builder.Configuration);
var (usePostgres, resolvedConn) = DbUtil.ResolveConnection(builder.Configuration);

// Đăng ký bộ nhớ đệm RAM (không đặt SizeLimit cứng để tránh làm lỗi caller không set Size; controller tự kiểm soát key count & TTL 60s)
builder.Services.AddMemoryCache();

// Đăng ký toàn bộ dịch vụ theo kiến trúc SOLID
builder.Services.AddSingleton<DatabaseReadyState>();
builder.Services.AddSingleton<IUrlSafetyValidator, UrlSafetyValidator>();
builder.Services.AddSingleton<IProfitCalculatorService, ProfitCalculatorService>();
builder.Services.AddSingleton<SourcingIntelligenceService>();
builder.Services.AddSingleton<ISourcingCalculatorService, SourcingCalculatorService>();
builder.Services.AddSingleton<IShipmentLedgerService, ShipmentLedgerService>();
builder.Services.AddSingleton<EcosystemBlueprintService>();
builder.Services.AddSingleton<SourcingScannerService>();
builder.Services.AddSingleton<VideoScriptService>();
builder.Services.AddSingleton<LiveFxRateService>();
builder.Services.AddSingleton<B2bLeadFinderService>();
builder.Services.AddScoped<OpsAuthService>();
builder.Services.AddScoped<IEmailCampaignService, EmailCampaignService>();
builder.Services.AddScoped<IJobRunnerService, JobRunnerService>();
builder.Services.AddScoped<IWorkflowEngineService, WorkflowEngineService>();
builder.Services.AddScoped<EcosystemBridgeService>();
builder.Services.AddScoped<OpsExportService>();
builder.Services.AddScoped<CashflowBiService>();
builder.Services.AddScoped<DeduplicateService>();
builder.Services.AddScoped<AutomationRuleService>();
builder.Services.AddScoped<BiPulseService>();
builder.Services.AddScoped<HrOpsService>();
builder.Services.AddSingleton<Tt78HiloXmlService>();
builder.Services.AddSingleton<AiFreeTokenRouterService>();

builder.Services.AddSingleton<IVinaCopilotTool, GetCashflowAndRunwaySummaryTool>();
builder.Services.AddSingleton<IVinaCopilotTool, CheckHkd1BillionTaxThresholdTool>();
builder.Services.AddSingleton<IVinaCopilotTool, ListFreelanceDealPipelineTool>();
builder.Services.AddSingleton<IVinaCopilotTool, CreateFreelanceDealDraftTool>();
builder.Services.AddSingleton<IVinaCopilotTool, GenerateAiVideoStudioTool>();
builder.Services.AddVinaCorePlatform(opts =>
{
    opts.ConnectionString = resolvedConn;
    opts.SystemCode = "PersonalOpsHub";
    opts.ResolveActor = PersonalOpsCopilotHelper.ResolveActor;
    opts.ReadOnlyPostPaths = ["/api/v1/ecommerce/products/simulate-margin", "/api/v1/ledger/simulate-tax-pnl", "/api/v1/ledger/compare-regimes", "/api/v1/automation-rules/{id}/dry-run", "/api/v1/sourcing/workflows/simulate"];
    opts.Persona = new VinaCopilotPersona(
        BotName: "PersonalOpsCopilot",
        SystemCode: "PersonalOpsHub",
        RoleTitle: "Chủ sở hữu cá nhân · Admin",
        WelcomeMessage: "Xin chào! Tôi là PersonalOpsCopilot — trợ lý AI Tài chính, Điều hành & AI Video Studio. Tôi có thể tổng hợp dòng tiền & Runway, kiểm tra ngưỡng thuế HKD 1 tỷ (NĐ 141/2026), xem/tạo hợp đồng Freelance, hoặc tạo & tự động render video AI 9:16 (.webm) có Người dẫn Live xinh đẹp theo chủ đề bạn yêu cầu!",
        SuggestedPrompts:
        [
            "Tạo & render video AI bán bao tay mùa lễ Giáng sinh có người dẫn live xinh đẹp",
            "Tổng hợp dòng tiền đa nguồn, tiết kiệm ròng và số tháng Runway",
            "Kiểm tra tiến độ doanh thu và ngưỡng thuế HKD 1 tỷ NĐ 141/2026",
            "Danh sách Pipeline hợp đồng Freelance đang theo dõi",
            "Tạo nháp hợp đồng Freelance dự án AI Dashboard khách hàng TechVN giá 1500 USD"
        ],
        SystemInstruction: "Bạn là PersonalOpsCopilot của PersonalOpsHub. Khi người dùng yêu cầu tạo hoặc render video/clip/livestream bán hàng, BẮT BUỘC gọi công cụ generate_ai_video_studio ngay lập tức để sinh Người dẫn Live AI, ảnh sản phẩm và mở Video Studio tự động render .webm. Với tài chính/hợp đồng, luôn đối chiếu số liệu từ CashflowBiService & FreelanceContractDeals và dùng Thẻ Xác Nhận trước khi tạo hợp đồng mới.");
});

// Lưu trữ DataProtection Keys bền vững trong Neon PostgreSQL / SQLite qua Render Free restarts
builder.Services.AddSingleton<IXmlRepository, DbXmlKeyRepository>();
builder.Services.AddDataProtection().SetApplicationName("PersonalOpsHub");
builder.Services.AddOptions<KeyManagementOptions>()
    .Configure<IXmlRepository>((opt, repo) => opt.XmlRepository = repo);

if (!builder.Environment.IsEnvironment("Testing") &&
    !string.Equals(Environment.GetEnvironmentVariable("ENABLE_AUTO_JOBS"), "false", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddHostedService<ScheduledJobBackgroundService>();
    builder.Services.AddHostedService<SlaBreachEscalationWorker>();
    builder.Services.AddHostedService<AlertEvaluationWorker>();
}

static SocketsHttpHandler CreateSsrfSafeHttpHandler() => new()
{
    AllowAutoRedirect = false,
    ConnectTimeout = TimeSpan.FromSeconds(5),
    PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    ConnectCallback = async (context, ct) =>
    {
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
        if (addresses.Length == 0 || addresses.Any(UrlSafetyValidator.IsPrivateOrReservedIp))
        {
            throw new HttpRequestException($"Từ chối kết nối SSRF tới địa chỉ nội bộ cho host {context.DnsEndPoint.Host}.");
        }

        var targetIp = addresses[0];
        var socket = new Socket(targetIp.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(targetIp, context.DnsEndPoint.Port, ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
};

builder.Services.AddHttpClient();

builder.Services.AddHttpClient("ExternalOps", client =>
{
    client.Timeout = TimeSpan.FromSeconds(12);
    client.DefaultRequestHeaders.Add("User-Agent", "PersonalOpsHub/1.0 (+https://personalopshub.onrender.com)");
}).ConfigurePrimaryHttpMessageHandler(CreateSsrfSafeHttpHandler);

builder.Services.AddHttpClient("MiniSso", client =>
{
    client.Timeout = TimeSpan.FromSeconds(15);
    client.DefaultRequestHeaders.Add("User-Agent", "PersonalOpsHub/2.3 (+https://personalopshub.onrender.com)");
}).ConfigurePrimaryHttpMessageHandler(CreateSsrfSafeHttpHandler);

builder.Services.AddHttpClient("EcosystemBridge", client =>
{
    client.Timeout = TimeSpan.FromSeconds(12);
    client.DefaultRequestHeaders.Add("User-Agent", "PersonalOpsHub/2.4 (+https://personalopshub.onrender.com)");
}).ConfigurePrimaryHttpMessageHandler(CreateSsrfSafeHttpHandler);

builder.Services.AddHttpClient("AiVideoEdge", client =>
{
    client.Timeout = TimeSpan.FromSeconds(45);
    client.DefaultRequestHeaders.Add("User-Agent", "PersonalOpsHub/2.5 (+https://personalopshub.onrender.com)");
}).ConfigurePrimaryHttpMessageHandler(CreateSsrfSafeHttpHandler);

builder.Services.AddHttpClient("GitHubRadar", client =>
{
    client.Timeout = TimeSpan.FromSeconds(12);
    client.DefaultRequestHeaders.Add("User-Agent", "PersonalOpsHub-Radar/2.5 (+https://personalopshub.onrender.com)");
    client.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");
    client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
    var ghToken = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
    if (!string.IsNullOrWhiteSpace(ghToken))
    {
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", ghToken.Trim());
    }
}).ConfigurePrimaryHttpMessageHandler(CreateSsrfSafeHttpHandler);

const string OpsPolicyScheme = "OpsAuth";
var ssoAuthority = Environment.GetEnvironmentVariable("SSO_AUTHORITY") ?? "https://minisso-pw2f.onrender.com";
var ssoClientSecret = Environment.GetEnvironmentVariable("SSO_CLIENT_SECRET") ?? string.Empty;

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = OpsPolicyScheme;
        options.DefaultAuthenticateScheme = OpsPolicyScheme;
        options.DefaultChallengeScheme = OpsPolicyScheme;
    })
    .AddPolicyScheme(OpsPolicyScheme, "Cookie or MiniSSO Bearer", options =>
    {
        options.ForwardDefaultSelector = ctx =>
        {
            var authHeader = ctx.Request.Headers.Authorization.FirstOrDefault();
            if (!string.IsNullOrEmpty(authHeader) && authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                return JwtBearerDefaults.AuthenticationScheme;
            if (ctx.Request.Cookies.ContainsKey("vc_access_token") && !ctx.Request.Cookies.ContainsKey("ops_admin_session"))
                return JwtBearerDefaults.AuthenticationScheme;
            return CookieAuthenticationDefaults.AuthenticationScheme;
        };
    })
    .AddCookie(options =>
    {
        options.Cookie.Name = "ops_admin_session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;
        options.Events.OnRedirectToLogin = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            return ctx.Response.WriteAsync("{\"message\":\"Vui lòng đăng nhập quản trị để truy cập mục này.\"}");
        };
        options.Events.OnRedirectToAccessDenied = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            ctx.Response.ContentType = "application/json; charset=utf-8";
            return ctx.Response.WriteAsync("{\"message\":\"Tài khoản không có quyền quản trị để thực hiện thao tác này.\"}");
        };
    })
    .AddJwtBearer(o =>
    {
        o.Authority = ssoAuthority;
        o.RequireHttpsMetadata = ssoAuthority.StartsWith("https");
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = ssoAuthority,
            ValidateAudience = false,
            ValidateLifetime = true,
            NameClaimType = "name",
            RoleClaimType = "role"
        };
        o.Events = new JwtBearerEvents
        {
            OnMessageReceived = ctx =>
            {
                if (string.IsNullOrEmpty(ctx.Token) && ctx.Request.Cookies.TryGetValue("vc_access_token", out var cookieToken))
                    ctx.Token = cookieToken;
                return Task.CompletedTask;
            },
            OnTokenValidated = ctx =>
            {
                if (ctx.Principal?.Identity is ClaimsIdentity id)
                {
                    var extraRoles = id.FindAll("roles")
                        .Concat(id.FindAll(ClaimTypes.Role))
                        .SelectMany(c => c.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                        .ToList();
                    foreach (var r in extraRoles)
                    {
                        if (!id.HasClaim("role", r)) id.AddClaim(new Claim("role", r));
                    }
                }
                return Task.CompletedTask;
            }
        };
    });
builder.Services.AddAuthorization();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("RENDER")) ||
        string.Equals(Environment.GetEnvironmentVariable("TRUST_PROXY_HEADERS"), "true", StringComparison.OrdinalIgnoreCase))
    {
        options.KnownNetworks.Clear();
        options.KnownProxies.Clear();
    }
});

var extraCorsOrigins = (Environment.GetEnvironmentVariable("CORS_ORIGINS") ?? string.Empty)
    .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Select(o => o.TrimEnd('/'))
    .ToHashSet(StringComparer.OrdinalIgnoreCase);

var allowLocalCors = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
var loginRateLimitPerMin = Math.Clamp(builder.Configuration.GetValue<int?>("Auth:LoginRateLimitPerMinute") ?? 10, 1, 500);

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        context.HttpContext.Response.ContentType = "application/json; charset=utf-8";
        var payload = JsonSerializer.Serialize(
            new { message = "Bạn gửi yêu cầu quá nhanh. Vui lòng chờ 1 phút rồi thử lại." },
            new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        await context.HttpContext.Response.WriteAsync(payload, token);
    };

    options.AddPolicy("auth-login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = loginRateLimitPerMin,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));

    options.AddPolicy("public-scan", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 4,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            }));
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddCors(opt =>
{
    opt.AddDefaultPolicy(policy => policy
        .SetIsOriginAllowed(origin =>
        {
            if (string.IsNullOrWhiteSpace(origin)) return false;
            var normalized = origin.Trim().TrimEnd('/');
            if (string.Equals(normalized, "https://personalopshub.onrender.com", StringComparison.OrdinalIgnoreCase))
                return true;
            if (extraCorsOrigins.Contains(normalized))
                return true;
            if (allowLocalCors &&
                Uri.TryCreate(normalized, UriKind.Absolute, out var uri) &&
                string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                (string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(uri.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
            return false;
        })
        .AllowAnyMethod()
        .AllowAnyHeader()
        .AllowCredentials());
});

var app = builder.Build();

app.UseForwardedHeaders();

static async Task InitializeDatabaseAsync(IServiceProvider services, ILogger logger, DatabaseReadyState readyState)
{
    using var scope = services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    // Hai tiến trình khởi động cùng lúc (rolling deploy) phải lần lượt tạo bảng và nạp dữ liệu
    await using var startupLock = await VinaCore.Core.Data.VinaSafeMigrator.LockStartupAsync(Microsoft.EntityFrameworkCore.RelationalDatabaseFacadeExtensions.GetConnectionString(db.Database) ?? "", "personalopshub");
    var calc = scope.ServiceProvider.GetRequiredService<IProfitCalculatorService>();
    await DbUtil.EnsureDatabaseReadyAsync(db, logger);
    await PersonalOpsSeeder.SeedAsync(db, calc);
    var aiRouter = scope.ServiceProvider.GetRequiredService<AiFreeTokenRouterService>();
    await aiRouter.EnsureHydratedAsync(db);
    readyState.MarkReady();
    logger.LogInformation("Khởi tạo cơ sở dữ liệu PersonalOpsHub hoàn tất.");
}

var readyState = app.Services.GetRequiredService<DatabaseReadyState>();

if (usePostgres)
{
    // Trên Render Free + Neon PostgreSQL: seed bất đồng bộ sau khi mở cổng HTTP để tránh timeout port-scan
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        _ = Task.Run(async () =>
        {
            for (var attempt = 1; attempt <= 2; attempt++)
            {
                try
                {
                    await InitializeDatabaseAsync(app.Services, app.Logger, readyState);
                    return;
                }
                catch (Exception ex)
                {
                    readyState.MarkError(ex.Message);
                    app.Logger.LogError(ex, "Lỗi khi seed dữ liệu PostgreSQL trên nền (lần {Attempt}/2).", attempt);
                    if (attempt < 2)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(3));
                    }
                }
            }
        });
    });
}
else
{
    await InitializeDatabaseAsync(app.Services, app.Logger, readyState);
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRouting();
app.UseCors();
app.UseRateLimiter();

app.UseDefaultFiles();
app.UseStaticFiles();

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/whoami", (ClaimsPrincipal u) => Results.Ok(new
{
    app = "personalopshub",
    sub = u.FindFirst("sub")?.Value,
    name = u.Identity?.Name ?? u.FindFirst("name")?.Value,
    email = u.FindFirst("email")?.Value ?? u.FindFirst(ClaimTypes.Email)?.Value,
    tenant = u.FindFirst("tenant")?.Value,
    roles = u.FindAll("role").Concat(u.FindAll(ClaimTypes.Role)).Select(c => c.Value).Distinct()
})).RequireAuthorization();

app.MapVinaSsoAuthEndpoints(o =>
{
    o.Authority = ssoAuthority;
    o.LegacyPasswordClientSecret = ssoClientSecret;
});

app.MapControllers();
app.MapB2bDripSequenceEndpoints();
app.MapVinaSavedViews();
app.MapVinaCopilotEndpoints("/api/v1/copilot", PersonalOpsCopilotHelper.ResolveActor);
app.MapGet("/healthz", async (AppDbContext db, DatabaseReadyState ready, ILogger<Program> logger, CancellationToken ct) =>
{
    var provider = db.Database.IsNpgsql() ? "PostgreSQL (Neon)" : "SQLite";
    var dbConnected = false;
    try
    {
        dbConnected = await db.Database.CanConnectAsync(ct);
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "/healthz kiểm tra DB tạm thời chưa sẵn sàng.");
    }

    return Results.Ok(new
    {
        status = "healthy",
        service = "PersonalOpsHub",
        provider,
        dbConnected,
        dbReady = ready.IsReady,
        lastError = ready.LastError,
        utcNow = DateTime.UtcNow
    });
}).AllowAnonymous();
app.MapFallbackToFile("index.html");

if (usePostgres)
{
    // Khóa phiên được đọc ngay khi host khởi động, trước lúc nạp dữ liệu nền: thiếu bảng thì khóa của lần đầu bị mất
    // và mọi người bị đăng xuất ở lần khởi động sau; hai tiến trình cùng khởi động phải dùng chung một khóa.
    try
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var keyLock = await VinaCore.Core.Data.VinaSafeMigrator.LockStartupAsync(db.Database.GetConnectionString() ?? "", "personalopshub:keys");
        await db.Database.OpenConnectionAsync();
        await VinaCore.Core.Data.VinaSafeMigrator.ExecuteDdlAsync(db.Database.GetDbConnection(), DbXmlKeyRepository.CreateTablePostgres);
        app.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("startup").Protect("khóa");
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "Chưa chuẩn bị được bảng khóa phiên; sẽ thử lại khi nạp dữ liệu nền.");
    }
}

app.Run();

/// <summary>Điểm khởi chạy ứng dụng PersonalOpsHub.</summary>
public partial class Program { }
