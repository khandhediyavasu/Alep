using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// The single definition of service status. "Valid upto 31-12-2026" means the service is still
/// valid on 31-12-2026 (0 days remaining, Expiring Soon) and Expired from 01-01-2027.
/// </summary>
public static class ServiceStatusCalculator
{
    /// <summary>Whole days from <paramref name="today"/> to <paramref name="expiryDate"/> (negative once expired).</summary>
    public static int DaysRemaining(DateOnly expiryDate, DateOnly today) => expiryDate.DayNumber - today.DayNumber;

    public static ServiceStatus GetStatus(int daysRemaining, int expiringSoonDays) =>
        daysRemaining < 0 ? ServiceStatus.Expired
        : daysRemaining <= expiringSoonDays ? ServiceStatus.ExpiringSoon
        : ServiceStatus.Active;

    public static ServiceStatus GetStatus(DateOnly expiryDate, DateOnly today, int expiringSoonDays) =>
        GetStatus(DaysRemaining(expiryDate, today), expiringSoonDays);

    /// <summary>
    /// The inclusive expiry-date range that produces <paramref name="status"/> today. Used to turn a
    /// status filter into a database query (null = unbounded).
    /// </summary>
    public static (DateOnly? From, DateOnly? To) GetExpiryRange(ServiceStatus status, DateOnly today, int expiringSoonDays) =>
        status switch
        {
            ServiceStatus.Expired => (null, today.AddDays(-1)),
            ServiceStatus.ExpiringSoon => (today, today.AddDays(expiringSoonDays)),
            ServiceStatus.Active => (today.AddDays(expiringSoonDays + 1), null),
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
        };

    /// <summary>The most urgent status of a set: Expired, then Expiring Soon, then Active.</summary>
    public static ServiceStatus MostUrgent(IEnumerable<ServiceStatus> statuses)
    {
        var result = ServiceStatus.Active;
        foreach (var status in statuses)
        {
            if (status == ServiceStatus.Expired)
                return ServiceStatus.Expired;
            if (status == ServiceStatus.ExpiringSoon)
                result = ServiceStatus.ExpiringSoon;
        }
        return result;
    }

    /// <summary>Display text used in the UI and Excel: "Active", "Expiring Soon", "Expired".</summary>
    public static string ToLabel(ServiceStatus status) => status switch
    {
        ServiceStatus.ExpiringSoon => "Expiring Soon",
        _ => status.ToString()
    };
}
