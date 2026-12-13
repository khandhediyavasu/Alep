namespace ClientExpiryReminder.API.DTOs;

/// <summary>Diagnostic snapshot returned by <c>GET /api/system/status</c>.</summary>
public class SystemStatusDto
{
    public string Application { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public string Environment { get; init; } = string.Empty;
    public bool DatabaseConnected { get; init; }
    public string? DatabaseName { get; init; }
    public IReadOnlyList<string> AppliedMigrations { get; init; } = [];
    public IReadOnlyList<string> PendingMigrations { get; init; } = [];
    public string TimeZone { get; init; } = string.Empty;
    public DateTime ServerTimeUtc { get; init; }
    public DateTime LocalTime { get; init; }
    public DateOnly Today { get; init; }
    public int ActiveClients { get; init; }

    /// <summary>Rows in vw_ClientServices (one per active client service).</summary>
    public int ActiveServices { get; init; }

    public int Settings { get; init; }
}
