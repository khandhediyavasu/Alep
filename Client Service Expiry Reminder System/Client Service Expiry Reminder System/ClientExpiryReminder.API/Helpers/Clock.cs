using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// Single source of "now" and "today" for the application. Business dates (expiry status,
/// reminder schedule) always use the configured time zone (Asia/Kolkata), never the
/// server's local zone or UTC. Backed by <see cref="TimeProvider"/> so tests can fake time.
/// </summary>
public interface IClock
{
    DateTime UtcNow { get; }

    /// <summary>Current date and time in the configured time zone.</summary>
    DateTime LocalNow { get; }

    /// <summary>Today's date in the configured time zone.</summary>
    DateOnly Today { get; }

    TimeZoneInfo TimeZone { get; }
}

public sealed class AppClock : IClock
{
    private readonly TimeProvider _timeProvider;

    public AppClock(TimeProvider timeProvider, IOptions<AppOptions> options)
    {
        _timeProvider = timeProvider;
        TimeZone = TimeZoneResolver.Resolve(options.Value.TimeZone);
    }

    public TimeZoneInfo TimeZone { get; }

    public DateTime UtcNow => _timeProvider.GetUtcNow().UtcDateTime;

    public DateTime LocalNow => TimeZoneInfo.ConvertTimeFromUtc(UtcNow, TimeZone);

    public DateOnly Today => DateOnly.FromDateTime(LocalNow);
}

public static class TimeZoneResolver
{
    /// <summary>
    /// Resolves an IANA or Windows time zone ID. On Windows, .NET 6+ understands IANA IDs
    /// through ICU; the explicit conversion is a fallback for hosts where ICU is unavailable.
    /// </summary>
    public static TimeZoneInfo Resolve(string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
            throw new InvalidOperationException("App:TimeZone is not configured.");

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(timeZoneId, out var windowsId))
                return TimeZoneInfo.FindSystemTimeZoneById(windowsId);
            if (TimeZoneInfo.TryConvertWindowsIdToIanaId(timeZoneId, out var ianaId))
                return TimeZoneInfo.FindSystemTimeZoneById(ianaId);

            throw new InvalidOperationException(
                $"Time zone '{timeZoneId}' (App:TimeZone) was not found on this server.");
        }
    }
}
