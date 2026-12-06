using System.Data;
using Microsoft.EntityFrameworkCore;

namespace PersonalOpsHub.Data;

/// <summary>
/// Tiện ích cấu hình kết nối, tìm kiếm không phân biệt hoa thường và nâng cấp lược đồ an toàn cho PostgreSQL (Neon) và SQLite.
/// </summary>
public static class DbUtil
{
    /// <summary>
    /// Kiểm tra chuỗi kết nối có phải PostgreSQL hay không.
    /// </summary>
    public static bool IsPostgres(string? rawConnection)
    {
        if (string.IsNullOrWhiteSpace(rawConnection)) return false;
        var raw = rawConnection.Trim();
        return raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase)
               || raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase)
               || (raw.Contains("Host=", StringComparison.OrdinalIgnoreCase)
                   && raw.Contains("Database=", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Xác định provider ưu tiên từ biến môi trường CONNECTION_STRING, DATABASE_URL hoặc appsettings.
    /// </summary>
    public static (bool UsePostgres, string ConnectionString) ResolveConnection(IConfiguration configuration)
    {
        var raw = Environment.GetEnvironmentVariable("CONNECTION_STRING")
                  ?? Environment.GetEnvironmentVariable("DATABASE_URL")
                  ?? configuration.GetConnectionString("DefaultConnection")
                  ?? "Data Source=personalopshub.db";

        raw = raw.Trim();
        if (raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            return (true, ConvertPostgresUriToNpgsql(raw));
        }

        if (IsPostgres(raw))
        {
            return (true, raw);
        }

        return (false, raw);
    }

    /// <summary>
    /// Đăng ký AppDbContext vào bộ DI theo PostgreSQL (Neon) hoặc SQLite.
    /// </summary>
    public static void ConfigureDatabase(IServiceCollection services, IConfiguration configuration)
    {
        var (usePostgres, connStr) = ResolveConnection(configuration);

        services.AddDbContext<AppDbContext>(options =>
        {
            if (usePostgres)
            {
                options.UseNpgsql(connStr, npgsql =>
                {
                    npgsql.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelay: TimeSpan.FromSeconds(5), errorCodesToAdd: null);
                    npgsql.CommandTimeout(30);
                });
            }
            else
            {
                options.UseSqlite(connStr);
            }
        });
    }

    /// <summary>
    /// Bảo đảm bảng và cột tồn tại an toàn (idempotent) trên cả PostgreSQL và SQLite, không nuốt lỗi im lặng.
    /// </summary>
    public static async Task EnsureDatabaseReadyAsync(AppDbContext db, ILogger logger)
    {
        await db.Database.EnsureCreatedAsync();

        if (db.Database.IsSqlite())
        {
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
            await db.Database.ExecuteSqlRawAsync("PRAGMA synchronous=NORMAL;");

            await EnsureSqliteColumnAsync(db, "ScheduledJobs", "IntervalMinutes",
                "ALTER TABLE \"ScheduledJobs\" ADD COLUMN \"IntervalMinutes\" INTEGER NOT NULL DEFAULT 0;", logger);
            await EnsureSqliteColumnAsync(db, "PartTimeJobLeads", "Notes",
                "ALTER TABLE \"PartTimeJobLeads\" ADD COLUMN \"Notes\" TEXT NOT NULL DEFAULT '';", logger);
            await EnsureSqliteColumnAsync(db, "EcommerceOrders", "Rating",
                "ALTER TABLE \"EcommerceOrders\" ADD COLUMN \"Rating\" INTEGER NULL;", logger);
        }
        else if (db.Database.IsNpgsql())
        {
            var alterStatements = new[]
            {
                "ALTER TABLE IF EXISTS \"ScheduledJobs\" ADD COLUMN IF NOT EXISTS \"IntervalMinutes\" integer NOT NULL DEFAULT 0;",
                "ALTER TABLE IF EXISTS \"PartTimeJobLeads\" ADD COLUMN IF NOT EXISTS \"Notes\" character varying(1000) NOT NULL DEFAULT '';",
                "ALTER TABLE IF EXISTS \"EcommerceOrders\" ADD COLUMN IF NOT EXISTS \"Rating\" integer NULL;"
            };

            foreach (var sql in alterStatements)
            {
                await db.Database.ExecuteSqlRawAsync(sql);
            }
        }
    }

    /// <summary>
    /// Thực thi giao dịch nguyên tử tương thích với ExecutionStrategy (NpgsqlRetryingExecutionStrategy &amp; SQLite).
    /// </summary>
    public static async Task<T> ExecuteInTransactionAsync<T>(
        AppDbContext db,
        Func<CancellationToken, Task<T>> operation,
        CancellationToken ct = default)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        var attempt = 0;
        return await strategy.ExecuteAsync(async () =>
        {
            if (attempt > 0)
            {
                db.ChangeTracker.Clear();
            }
            attempt++;

            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var result = await operation(ct);
            await tx.CommitAsync(ct);
            return result;
        });
    }

    /// <summary>
    /// So khớp chuỗi không phân biệt hoa thường tương thích cả PostgreSQL (ILIKE) và SQLite (LIKE).
    /// </summary>
    public static bool CaseInsensitiveMatch(AppDbContext db, string? value, string pattern)
    {
        if (value == null) return false;
        return db.Database.IsNpgsql()
            ? EF.Functions.ILike(value, pattern)
            : EF.Functions.Like(value, pattern);
    }

    private static async Task EnsureSqliteColumnAsync(AppDbContext db, string tableName, string columnName, string alterSql, ILogger logger)
    {
        var conn = db.Database.GetDbConnection();
        var shouldClose = conn.State != ConnectionState.Open;
        if (shouldClose)
        {
            await conn.OpenAsync();
        }

        try
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = tableName switch
            {
                "ScheduledJobs" => "PRAGMA table_info(\"ScheduledJobs\");",
                "PartTimeJobLeads" => "PRAGMA table_info(\"PartTimeJobLeads\");",
                "EcommerceOrders" => "PRAGMA table_info(\"EcommerceOrders\");",
                _ => throw new ArgumentException($"Bảng không hợp lệ: {tableName}", nameof(tableName))
            };
            using var reader = await cmd.ExecuteReaderAsync();
            var exists = false;
            while (await reader.ReadAsync())
            {
                if (string.Equals(reader["name"]?.ToString(), columnName, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
            {
                logger.LogInformation("Bổ sung cột SQLite {Table}.{Column}", tableName, columnName);
                using var alterCmd = conn.CreateCommand();
                alterCmd.CommandText = alterSql;
                await alterCmd.ExecuteNonQueryAsync();
            }
        }
        finally
        {
            if (shouldClose && conn.State == ConnectionState.Open)
            {
                await conn.CloseAsync();
            }
        }
    }

    private static string ConvertPostgresUriToNpgsql(string uriText)
    {
        var uri = new Uri(uriText);
        var userInfo = uri.UserInfo.Split(':', 2);
        var username = Uri.UnescapeDataString(userInfo[0]);
        var password = userInfo.Length > 1 ? Uri.UnescapeDataString(userInfo[1]) : string.Empty;
        var database = uri.AbsolutePath.TrimStart('/');
        var port = uri.Port > 0 ? uri.Port : 5432;

        var builder = new System.Text.StringBuilder();
        builder.Append($"Host={uri.Host};Port={port};Database={database};Username={username};Password={password};");
        if (uriText.Contains("sslmode=require", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.Contains("neon.tech", StringComparison.OrdinalIgnoreCase))
        {
            builder.Append("SSL Mode=Require;Trust Server Certificate=true;");
        }
        return builder.ToString();
    }
}
