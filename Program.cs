using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.HttpOverrides;
using PersonalOpsHub.Data;
using PersonalOpsHub.Interfaces;
using PersonalOpsHub.Services;

var builder = WebApplication.CreateBuilder(args);

var portEnv = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(portEnv) && int.TryParse(portEnv, out int port))
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

DbUtil.ConfigureDatabase(builder.Services, builder.Configuration);
var (usePostgres, _) = DbUtil.ResolveConnection(builder.Configuration);

// Đăng ký toàn bộ dịch vụ theo kiến trúc SOLID
builder.Services.AddSingleton<DatabaseReadyState>();
builder.Services.AddSingleton<IUrlSafetyValidator, UrlSafetyValidator>();
builder.Services.AddSingleton<IProfitCalculatorService, ProfitCalculatorService>();
builder.Services.AddSingleton<ISourcingCalculatorService, SourcingCalculatorService>();
builder.Services.AddScoped<IEmailCampaignService, EmailCampaignService>();
builder.Services.AddScoped<IJobRunnerService, JobRunnerService>();
builder.Services.AddScoped<IWorkflowEngineService, WorkflowEngineService>();

if (!builder.Environment.IsEnvironment("Testing") &&
    !string.Equals(Environment.GetEnvironmentVariable("ENABLE_AUTO_JOBS"), "false", StringComparison.OrdinalIgnoreCase))
{
    builder.Services.AddHostedService<ScheduledJobBackgroundService>();
}

builder.Services.AddHttpClient("ExternalOps", client =>
{
    client.Timeout = TimeSpan.FromSeconds(12);
    client.DefaultRequestHeaders.Add("User-Agent", "PersonalOpsHub/1.0 (+https://personalopshub.onrender.com)");
}).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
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
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddCors(opt =>
{
    opt.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader());
});

var app = builder.Build();

app.UseForwardedHeaders();

static async Task InitializeDatabaseAsync(IServiceProvider services, ILogger logger, DatabaseReadyState readyState)
{
    using var scope = services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var calc = scope.ServiceProvider.GetRequiredService<IProfitCalculatorService>();
    await DbUtil.EnsureDatabaseReadyAsync(db, logger);
    await PersonalOpsSeeder.SeedAsync(db, calc);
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

app.UseSwagger();
app.UseSwaggerUI();
app.UseCors();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapControllers();
app.MapFallbackToFile("index.html");

app.Run();

/// <summary>Điểm khởi chạy ứng dụng PersonalOpsHub.</summary>
public partial class Program { }
