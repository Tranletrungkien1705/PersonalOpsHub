using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;
using Microsoft.EntityFrameworkCore;
using PersonalOpsHub.Data;
using PersonalOpsHub.Models;

namespace PersonalOpsHub.Services;

/// <summary>
/// Lưu trữ DataProtection XML keys vào bảng DataProtectionKeys (Neon PostgreSQL / SQLite)
/// giúp cookie phiên quản trị ops_admin_session bền vững qua các lần restart trên Render Free.
/// </summary>
public sealed class DbXmlKeyRepository : IXmlRepository
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DbXmlKeyRepository> _logger;
    private readonly object _writeLock = new();

    public DbXmlKeyRepository(IServiceScopeFactory scopeFactory, ILogger<DbXmlKeyRepository> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var records = db.DataProtectionKeys
                .AsNoTracking()
                .OrderBy(k => k.Id)
                .ToList();

            var list = new List<XElement>(records.Count);
            foreach (var rec in records)
            {
                if (string.IsNullOrWhiteSpace(rec.Xml)) continue;
                try
                {
                    list.Add(XElement.Parse(rec.Xml));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Bỏ qua DataProtection key XML không hợp lệ Id={KeyId}.", rec.Id);
                }
            }
            return list;
        }
        catch (Exception ex)
        {
            // Trường hợp DB chưa kịp khởi tạo (ví dụ Neon async warmup khi app mới boot)
            _logger.LogWarning(ex, "Chưa thể đọc DataProtectionKeys từ DB; trả về danh sách rỗng tạm thời.");
            return Array.Empty<XElement>();
        }
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        if (element == null) return;

        var safeName = string.IsNullOrWhiteSpace(friendlyName)
            ? $"key-{Guid.NewGuid():N}"
            : friendlyName.Trim();
        if (safeName.Length > 200)
        {
            safeName = safeName[..200];
        }

        var xmlText = element.ToString(SaveOptions.DisableFormatting);

        lock (_writeLock)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                db.DataProtectionKeys.Add(new DataProtectionKeyRecord
                {
                    FriendlyName = safeName,
                    Xml = xmlText,
                    CreatedAt = DateTime.UtcNow
                });
                db.SaveChanges();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Không thể lưu DataProtection key '{FriendlyName}' xuống DB.", safeName);
            }
        }
    }
}
