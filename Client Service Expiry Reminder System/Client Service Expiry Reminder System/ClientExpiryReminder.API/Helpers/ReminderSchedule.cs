using System.Globalization;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// The reminder rules from the architecture document (§6.1, §6.2), as pure functions so they can be
/// unit-tested without a database or a clock.
/// </summary>
public static class ReminderSchedule
{
    /// <summary>How often the background service wakes up.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(60);

    /// <summary>How often failed notifications are retried automatically.</summary>
    public static readonly TimeSpan RetrySweepInterval = TimeSpan.FromMinutes(30);

    /// <summary>A Pending row older than this means the process stopped mid-send; it is retried.</summary>
    public static readonly TimeSpan StalePendingAfter = TimeSpan.FromMinutes(15);

    /// <summary>After a daily run fails (e.g. database unavailable), wait this long before trying again.</summary>
    public static readonly TimeSpan FailedRunBackoff = TimeSpan.FromMinutes(5);

    public static readonly TimeOnly DefaultRunTime = new(9, 0);

    /// <summary>
    /// The reminder interval due for a service with <paramref name="daysRemaining"/> days left: the
    /// closest configured interval at or above it. Null when nothing is due (expired, or further
    /// away than the largest interval).
    /// <para>Examples with 30,15,7,3,1,0: 30→30, 20→30, 15→15, 6→7 (catch-up after a missed day), 0→0, −1→null.</para>
    /// </summary>
    public static int? GetDueInterval(int daysRemaining, IReadOnlyCollection<int> intervals)
    {
        if (daysRemaining < 0 || intervals.Count == 0)
            return null;

        int? due = null;
        foreach (var interval in intervals)
        {
            if (interval >= daysRemaining && (due is null || interval < due))
                due = interval;
        }
        return due;
    }

    /// <summary>
    /// True when the daily pass should run now: the job is enabled, the configured run time has
    /// passed today, and today's pass has not completed yet. Because it compares with the stored
    /// last-run date, a server that was down at 09:00 catches up as soon as it is back.
    /// </summary>
    public static bool IsDailyRunDue(DateTime localNow, TimeOnly runTime, DateOnly? lastRunDate, bool enabled) =>
        enabled
        && lastRunDate != DateOnly.FromDateTime(localNow)
        && TimeOnly.FromDateTime(localNow) >= runTime;

    /// <summary>When the next daily pass will start (in the business time zone); null when the job is off.</summary>
    public static DateTime? NextRunAt(DateTime localNow, TimeOnly runTime, DateOnly? lastRunDate, bool enabled)
    {
        if (!enabled)
            return null;

        var today = DateOnly.FromDateTime(localNow);
        if (lastRunDate == today)
            return today.AddDays(1).ToDateTime(runTime);

        // Run time already passed but today's pass hasn't happened: it starts on the next tick.
        return TimeOnly.FromDateTime(localNow) >= runTime ? localNow : today.ToDateTime(runTime);
    }

    /// <summary>Parses "HH:mm" (24-hour). Returns false for anything else.</summary>
    public static bool TryParseRunTime(string? value, out TimeOnly runTime) =>
        TimeOnly.TryParseExact(value?.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out runTime);

    public static DateOnly? ParseLastRunDate(string? value) =>
        DateOnly.TryParseExact(value?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    public static string FormatLastRunDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
