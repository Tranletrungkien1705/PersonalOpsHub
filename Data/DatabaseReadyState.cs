namespace PersonalOpsHub.Data;

/// <summary>
/// Theo dõi trạng thái sẵn sàng của lược đồ và dữ liệu mẫu khi khởi động (hữu ích cho Neon PostgreSQL cold-boot).
/// </summary>
public sealed class DatabaseReadyState
{
    private volatile bool _isReady;
    private volatile string? _lastError;

    public bool IsReady => _isReady;

    public string? LastError => _lastError;

    public void MarkReady()
    {
        _lastError = null;
        _isReady = true;
    }

    public void MarkError(string errorMessage)
    {
        _isReady = false;
        _lastError = errorMessage;
    }
}
