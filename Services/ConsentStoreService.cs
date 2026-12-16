using System.Data.Common;
using Microsoft.Data.Sqlite;
using Npgsql;
using PersonalOpsHub.Data;

namespace PersonalOpsHub.Services;

public sealed record ConsentPolicyDto(
    string PolicyVersion = "2026.1",
    string Decree = "Nghị định 13/2023/NĐ-CP",
    string EffectiveDate = "2026-01-01",
    string Title = "Chính sách Bảo vệ & Lưu trữ Dữ liệu Cá nhân PersonalOpsHub",
    string Tier1Description = "Tôi đồng ý cho PersonalOpsHub lưu trữ và sử dụng thông tin cá nhân (Họ tên, Email, Số điện thoại, Vai trò vận hành và thông tin phiên đăng nhập) để xác thực và phục vụ vận hành nghiệp vụ theo Nghị định 13/2023/NĐ-CP.",
    string Tier2Description = "Cho phép ghi nhớ tùy chỉnh giao diện (bộ lọc 117 SKU, tỷ giá CNY, chế độ hiển thị) và lịch sử hội thoại / thao tác trợ lý vận hành theo tài khoản của tôi.",
    IReadOnlyList<string>? DataCollected = null,
    string RetentionPeriod = "Trong suốt thời gian tài khoản hoạt động và tối đa 12 tháng sau khi yêu cầu xóa/hủy theo quy định kế toán - thuế Việt Nam.",
    IReadOnlyList<string>? UserRights = null)
{
    public static ConsentPolicyDto Default { get; } = new(
        DataCollected:
        [
            "Họ và tên, Email, Số điện thoại liên hệ & Vai trò công việc",
            "Nhật ký đồng thuận & phiên đăng nhập (Thời điểm UTC, Địa chỉ IP, User-Agent)",
            "Tùy chỉnh giao diện, bộ lọc và lịch sử hội thoại trợ lý AI (chỉ lưu khi bật Mức 2)"
        ],
        UserRights:
        [
            "Quyền được biết và xem lại lịch sử đồng thuận",
            "Quyền tải xuống bản sao dữ liệu cá nhân (JSON)",
            "Quyền rút lại đồng thuận Mức 2 (tùy chọn) hoặc toàn bộ bất cứ lúc nào",
            "Quyền khiếu nại và yêu cầu chỉnh sửa/xóa dữ liệu theo NĐ 13/2023/NĐ-CP"
        ]);
}

public sealed record UserConsentRecord(
    string Id,
    string UserId,
    string Email,
    string FullName,
    string? Phone,
    string? Role,
    string SystemCode,
    bool ConsentProfileAndLogin,
    bool ConsentPreferencesAndAiHistory,
    string PolicyVersion,
    DateTimeOffset AcceptedAtUtc,
    string? IpAddress,
    string? UserAgent,
    DateTimeOffset? RevokedAtUtc);

public sealed record AcceptConsentRequest(
    string? UserId,
    string Email,
    string FullName,
    string? Phone = null,
    string? Role = null,
    string? SystemCode = null,
    bool ConsentProfileAndLogin = false,
    bool ConsentPreferencesAndAiHistory = false,
    string? PolicyVersion = null);

public sealed record RevokeConsentRequest(
    string? UserId = null,
    string? Email = null,
    bool RevokeTier2Only = false);

public sealed record ConsentStatusResponse(
    bool HasAcceptedTier1,
    bool HasAcceptedTier2,
    bool IsRevoked,
    string PolicyVersion,
    UserConsentRecord? LatestRecord);

public sealed record ConsentExportPackage(
    string PolicyVersion,
    DateTimeOffset ExportedAtUtc,
    string? UserId,
    string? Email,
    ConsentStatusResponse CurrentStatus,
    IReadOnlyList<UserConsentRecord> History);

public sealed record ConsentValidationResult(
    bool IsValid,
    string? ErrorCode = null,
    string? Message = null);

public sealed class ConsentStoreService
{
    public const string RequiredErrorMessage =
        "Bạn cần xác nhận đồng ý lưu trữ thông tin cá nhân bắt buộc (Mức 1 theo NĐ 13/2023/NĐ-CP) trước khi đăng ký hoặc xác thực lần đầu.";

    private readonly IConfiguration _config;
    private readonly SemaphoreSlim _schemaGate = new(1, 1);
    private string? _initializedKey;

    public ConsentStoreService(IConfiguration config)
    {
        _config = config;
    }

    public static ConsentValidationResult ValidateAcceptRequest(AcceptConsentRequest? request)
    {
        if (request is null)
        {
            return new ConsentValidationResult(false, "INVALID_REQUEST", "Dữ liệu xác nhận đồng thuận không hợp lệ.");
        }
        if (!request.ConsentProfileAndLogin)
        {
            return new ConsentValidationResult(false, "CONSENT_TIER1_REQUIRED", RequiredErrorMessage);
        }
        if (string.IsNullOrWhiteSpace(request.Email))
        {
            return new ConsentValidationResult(false, "EMAIL_REQUIRED", "Vui lòng cung cấp Email.");
        }
        if (string.IsNullOrWhiteSpace(request.FullName))
        {
            return new ConsentValidationResult(false, "FULLNAME_REQUIRED", "Vui lòng cung cấp Họ và tên.");
        }
        return new ConsentValidationResult(true);
    }

    public async Task EnsureSchemaAsync(CancellationToken ct = default)
    {
        var (usePostgres, connStr) = DbUtil.ResolveConnection(_config);
        var cacheKey = $"{usePostgres}:{connStr}";
        if (_initializedKey == cacheKey) return;

        await _schemaGate.WaitAsync(ct);
        try
        {
            if (_initializedKey == cacheKey) return;
            await using var conn = CreateConnection(usePostgres, connStr);
            await conn.OpenAsync(ct);

            var ddl = usePostgres
                ? """
                  CREATE TABLE IF NOT EXISTS "VinaCoreUserConsents" (
                      "Id" VARCHAR(64) PRIMARY KEY,
                      "UserId" VARCHAR(128) NOT NULL,
                      "Email" VARCHAR(256) NOT NULL,
                      "FullName" VARCHAR(256) NOT NULL,
                      "Phone" VARCHAR(64) NULL,
                      "Role" VARCHAR(128) NULL,
                      "SystemCode" VARCHAR(64) NOT NULL,
                      "ConsentProfileAndLogin" BOOLEAN NOT NULL,
                      "ConsentPreferencesAndAiHistory" BOOLEAN NOT NULL,
                      "PolicyVersion" VARCHAR(32) NOT NULL,
                      "AcceptedAtUtc" VARCHAR(64) NOT NULL,
                      "IpAddress" VARCHAR(128) NULL,
                      "UserAgent" VARCHAR(512) NULL,
                      "RevokedAtUtc" VARCHAR(64) NULL
                  );
                  CREATE INDEX IF NOT EXISTS "IX_VinaCoreUserConsents_UserId" ON "VinaCoreUserConsents" ("UserId");
                  CREATE INDEX IF NOT EXISTS "IX_VinaCoreUserConsents_Email" ON "VinaCoreUserConsents" ("Email");
                  """
                : """
                  CREATE TABLE IF NOT EXISTS "VinaCoreUserConsents" (
                      "Id" TEXT PRIMARY KEY,
                      "UserId" TEXT NOT NULL,
                      "Email" TEXT NOT NULL,
                      "FullName" TEXT NOT NULL,
                      "Phone" TEXT NULL,
                      "Role" TEXT NULL,
                      "SystemCode" TEXT NOT NULL,
                      "ConsentProfileAndLogin" INTEGER NOT NULL,
                      "ConsentPreferencesAndAiHistory" INTEGER NOT NULL,
                      "PolicyVersion" TEXT NOT NULL,
                      "AcceptedAtUtc" TEXT NOT NULL,
                      "IpAddress" TEXT NULL,
                      "UserAgent" TEXT NULL,
                      "RevokedAtUtc" TEXT NULL
                  );
                  CREATE INDEX IF NOT EXISTS "IX_VinaCoreUserConsents_UserId" ON "VinaCoreUserConsents" ("UserId");
                  CREATE INDEX IF NOT EXISTS "IX_VinaCoreUserConsents_Email" ON "VinaCoreUserConsents" ("Email");
                  """;

            await ExecuteDdlViaDbCommandAsync(conn, ddl, ct);
            _initializedKey = cacheKey;
        }
        finally
        {
            _schemaGate.Release();
        }
    }

    public async Task<UserConsentRecord> AcceptAsync(
        AcceptConsentRequest request,
        string? ipAddress = null,
        string? userAgent = null,
        CancellationToken ct = default)
    {
        await EnsureSchemaAsync(ct);
        var (usePostgres, connStr) = DbUtil.ResolveConnection(_config);

        var normalizedEmail = request.Email.Trim().ToLowerInvariant();
        var userId = string.IsNullOrWhiteSpace(request.UserId) ? normalizedEmail : request.UserId.Trim();
        var record = new UserConsentRecord(
            Id: Guid.NewGuid().ToString("N"),
            UserId: userId,
            Email: normalizedEmail,
            FullName: request.FullName.Trim(),
            Phone: string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim(),
            Role: string.IsNullOrWhiteSpace(request.Role) ? null : request.Role.Trim(),
            SystemCode: string.IsNullOrWhiteSpace(request.SystemCode) ? "PersonalOpsHub" : request.SystemCode.Trim(),
            ConsentProfileAndLogin: request.ConsentProfileAndLogin,
            ConsentPreferencesAndAiHistory: request.ConsentPreferencesAndAiHistory,
            PolicyVersion: string.IsNullOrWhiteSpace(request.PolicyVersion) ? ConsentPolicyDto.Default.PolicyVersion : request.PolicyVersion.Trim(),
            AcceptedAtUtc: DateTimeOffset.UtcNow,
            IpAddress: Truncate(ipAddress, 128),
            UserAgent: Truncate(userAgent, 512),
            RevokedAtUtc: null);

        await using var conn = CreateConnection(usePostgres, connStr);
        await conn.OpenAsync(ct);
        await InsertRecordAsync(conn, usePostgres, record, ct);
        return record;
    }

    public async Task<IReadOnlyList<UserConsentRecord>> GetHistoryAsync(
        string? userId,
        string? email,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(userId) && string.IsNullOrWhiteSpace(email))
        {
            return Array.Empty<UserConsentRecord>();
        }

        await EnsureSchemaAsync(ct);
        var (usePostgres, connStr) = DbUtil.ResolveConnection(_config);
        var table = "\"VinaCoreUserConsents\"";

        await using var conn = CreateConnection(usePostgres, connStr);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();

        var hasUid = !string.IsNullOrWhiteSpace(userId);
        var hasEmail = !string.IsNullOrWhiteSpace(email);
        if (hasUid) AddParam(cmd, "@uid", userId!.Trim());
        if (hasEmail) AddParam(cmd, "@email", email!.Trim());

        cmd.CommandText = (hasUid, hasEmail) switch
        {
            (true, true) => """
                SELECT "Id", "UserId", "Email", "FullName", "Phone", "Role", "SystemCode",
                       "ConsentProfileAndLogin", "ConsentPreferencesAndAiHistory",
                       "PolicyVersion", "AcceptedAtUtc", "IpAddress", "UserAgent", "RevokedAtUtc"
                FROM "VinaCoreUserConsents"
                WHERE "UserId" = @uid OR lower("Email") = lower(@email)
                ORDER BY "AcceptedAtUtc" DESC;
                """,
            (true, false) => """
                SELECT "Id", "UserId", "Email", "FullName", "Phone", "Role", "SystemCode",
                       "ConsentProfileAndLogin", "ConsentPreferencesAndAiHistory",
                       "PolicyVersion", "AcceptedAtUtc", "IpAddress", "UserAgent", "RevokedAtUtc"
                FROM "VinaCoreUserConsents"
                WHERE "UserId" = @uid
                ORDER BY "AcceptedAtUtc" DESC;
                """,
            _ => """
                SELECT "Id", "UserId", "Email", "FullName", "Phone", "Role", "SystemCode",
                       "ConsentProfileAndLogin", "ConsentPreferencesAndAiHistory",
                       "PolicyVersion", "AcceptedAtUtc", "IpAddress", "UserAgent", "RevokedAtUtc"
                FROM "VinaCoreUserConsents"
                WHERE lower("Email") = lower(@email)
                ORDER BY "AcceptedAtUtc" DESC;
                """
        };

        var list = new List<UserConsentRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            list.Add(ReadRecord(reader));
        }
        return list;
    }

    public async Task<ConsentStatusResponse> GetStatusAsync(string? userId, string? email, CancellationToken ct = default)
    {
        var history = await GetHistoryAsync(userId, email, ct);
        var latest = history.FirstOrDefault();
        if (latest is null)
        {
            return new ConsentStatusResponse(false, false, false, ConsentPolicyDto.Default.PolicyVersion, null);
        }

        var isRevoked = latest.RevokedAtUtc.HasValue;
        return new ConsentStatusResponse(
            HasAcceptedTier1: !isRevoked && latest.ConsentProfileAndLogin,
            HasAcceptedTier2: !isRevoked && latest.ConsentProfileAndLogin && latest.ConsentPreferencesAndAiHistory,
            IsRevoked: isRevoked,
            PolicyVersion: latest.PolicyVersion,
            LatestRecord: latest);
    }

    public async Task<UserConsentRecord?> RevokeAsync(
        RevokeConsentRequest request,
        string? ipAddress = null,
        string? userAgent = null,
        CancellationToken ct = default)
    {
        if (request is null || (string.IsNullOrWhiteSpace(request.UserId) && string.IsNullOrWhiteSpace(request.Email)))
        {
            return null;
        }

        await EnsureSchemaAsync(ct);
        var history = await GetHistoryAsync(request.UserId, request.Email, ct);
        var latest = history.FirstOrDefault();
        if (latest is null) return null;

        var (usePostgres, connStr) = DbUtil.ResolveConnection(_config);
        const string table = "\"VinaCoreUserConsents\"";
        var now = DateTimeOffset.UtcNow;

        await using var conn = CreateConnection(usePostgres, connStr);
        await conn.OpenAsync(ct);

        await using (var cmd = conn.CreateCommand())
        {
            var hasUid = !string.IsNullOrWhiteSpace(request.UserId);
            var hasEmail = !string.IsNullOrWhiteSpace(request.Email);
            if (hasUid) AddParam(cmd, "@uid", request.UserId!.Trim());
            if (hasEmail) AddParam(cmd, "@email", request.Email!.Trim());

            cmd.CommandText = (hasUid, hasEmail) switch
            {
                (true, true) => """
                    UPDATE "VinaCoreUserConsents"
                    SET "RevokedAtUtc" = @revoked
                    WHERE ("UserId" = @uid OR lower("Email") = lower(@email))
                      AND "RevokedAtUtc" IS NULL;
                    """,
                (true, false) => """
                    UPDATE "VinaCoreUserConsents"
                    SET "RevokedAtUtc" = @revoked
                    WHERE "UserId" = @uid
                      AND "RevokedAtUtc" IS NULL;
                    """,
                _ => """
                    UPDATE "VinaCoreUserConsents"
                    SET "RevokedAtUtc" = @revoked
                    WHERE lower("Email") = lower(@email)
                      AND "RevokedAtUtc" IS NULL;
                    """
            };
            AddParam(cmd, "@revoked", now.ToString("O"));
            await cmd.ExecuteNonQueryAsync(ct);
        }

        if (request.RevokeTier2Only)
        {
            var downgraded = latest with
            {
                Id = Guid.NewGuid().ToString("N"),
                ConsentProfileAndLogin = true,
                ConsentPreferencesAndAiHistory = false,
                AcceptedAtUtc = now.AddTicks(10),
                IpAddress = Truncate(ipAddress, 128) ?? latest.IpAddress,
                UserAgent = Truncate(userAgent, 512) ?? latest.UserAgent,
                RevokedAtUtc = null
            };
            await InsertRecordAsync(conn, usePostgres, downgraded, ct);
            return downgraded;
        }

        return latest with { RevokedAtUtc = now };
    }

    public async Task<ConsentExportPackage> ExportAsync(string? userId, string? email, CancellationToken ct = default)
    {
        var history = await GetHistoryAsync(userId, email, ct);
        var latest = history.FirstOrDefault();
        var isRevoked = latest?.RevokedAtUtc.HasValue == true;
        var status = latest is null
            ? new ConsentStatusResponse(false, false, false, ConsentPolicyDto.Default.PolicyVersion, null)
            : new ConsentStatusResponse(
                !isRevoked && latest.ConsentProfileAndLogin,
                !isRevoked && latest.ConsentProfileAndLogin && latest.ConsentPreferencesAndAiHistory,
                isRevoked,
                latest.PolicyVersion,
                latest);

        return new ConsentExportPackage(
            PolicyVersion: ConsentPolicyDto.Default.PolicyVersion,
            ExportedAtUtc: DateTimeOffset.UtcNow,
            UserId: userId,
            Email: email,
            CurrentStatus: status,
            History: history);
    }

    private static DbConnection CreateConnection(bool usePostgres, string connStr)
        => usePostgres ? new NpgsqlConnection(connStr) : new SqliteConnection(connStr);

    private static async Task ExecuteDdlViaDbCommandAsync(DbConnection conn, string ddl, CancellationToken ct)
    {
        var statements = ddl.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var stmt in statements)
        {
            if (string.IsNullOrWhiteSpace(stmt)) continue;
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = stmt + ";";
            await cmd.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task InsertRecordAsync(DbConnection conn, bool usePostgres, UserConsentRecord record, CancellationToken ct)
    {
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO "VinaCoreUserConsents" (
                "Id", "UserId", "Email", "FullName", "Phone", "Role", "SystemCode",
                "ConsentProfileAndLogin", "ConsentPreferencesAndAiHistory",
                "PolicyVersion", "AcceptedAtUtc", "IpAddress", "UserAgent", "RevokedAtUtc"
            ) VALUES (
                @id, @uid, @email, @fullName, @phone, @role, @sys,
                @c1, @c2,
                @ver, @acceptedAt, @ip, @ua, @revokedAt
            );
            """;

        AddParam(cmd, "@id", record.Id);
        AddParam(cmd, "@uid", record.UserId);
        AddParam(cmd, "@email", record.Email);
        AddParam(cmd, "@fullName", record.FullName);
        AddParam(cmd, "@phone", (object?)record.Phone ?? DBNull.Value);
        AddParam(cmd, "@role", (object?)record.Role ?? DBNull.Value);
        AddParam(cmd, "@sys", record.SystemCode);
        AddParam(cmd, "@c1", usePostgres ? record.ConsentProfileAndLogin : (record.ConsentProfileAndLogin ? 1 : 0));
        AddParam(cmd, "@c2", usePostgres ? record.ConsentPreferencesAndAiHistory : (record.ConsentPreferencesAndAiHistory ? 1 : 0));
        AddParam(cmd, "@ver", record.PolicyVersion);
        AddParam(cmd, "@acceptedAt", record.AcceptedAtUtc.ToString("O"));
        AddParam(cmd, "@ip", (object?)record.IpAddress ?? DBNull.Value);
        AddParam(cmd, "@ua", (object?)record.UserAgent ?? DBNull.Value);
        AddParam(cmd, "@revokedAt", record.RevokedAtUtc.HasValue ? record.RevokedAtUtc.Value.ToString("O") : DBNull.Value);

        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static UserConsentRecord ReadRecord(DbDataReader reader)
    {
        static bool ReadBool(DbDataReader r, int i)
        {
            var raw = r.GetValue(i);
            return raw is bool b ? b : Convert.ToInt32(raw) != 0;
        }

        static DateTimeOffset? ReadDto(DbDataReader r, int i)
        {
            if (r.IsDBNull(i)) return null;
            var s = Convert.ToString(r.GetValue(i));
            return DateTimeOffset.TryParse(s, out var parsed) ? parsed : null;
        }

        return new UserConsentRecord(
            Id: reader.GetString(0),
            UserId: reader.GetString(1),
            Email: reader.GetString(2),
            FullName: reader.GetString(3),
            Phone: reader.IsDBNull(4) ? null : reader.GetString(4),
            Role: reader.IsDBNull(5) ? null : reader.GetString(5),
            SystemCode: reader.GetString(6),
            ConsentProfileAndLogin: ReadBool(reader, 7),
            ConsentPreferencesAndAiHistory: ReadBool(reader, 8),
            PolicyVersion: reader.GetString(9),
            AcceptedAtUtc: ReadDto(reader, 10) ?? DateTimeOffset.UtcNow,
            IpAddress: reader.IsDBNull(11) ? null : reader.GetString(11),
            UserAgent: reader.IsDBNull(12) ? null : reader.GetString(12),
            RevokedAtUtc: ReadDto(reader, 13));
    }

    private static void AddParam(DbCommand cmd, string name, object value)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = name;
        p.Value = value;
        cmd.Parameters.Add(p);
    }

    private static string? Truncate(string? s, int max)
        => string.IsNullOrWhiteSpace(s) ? null : (s.Length <= max ? s : s[..max]);
}
