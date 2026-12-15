namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// When the weekly inquiry summary goes out: on the chosen day of the week, at the reminder run time
/// (business time zone). Pure functions so they can be unit-tested without a clock.
/// </summary>
public static class InquirySummarySchedule
{
    public const DayOfWeek DefaultDay = DayOfWeek.Monday;

    /// <summary>The most recent scheduled moment at or before <paramref name="localNow"/>.</summary>
    public static DateTime LastScheduledAt(DateTime localNow, DayOfWeek day, TimeOnly runTime)
    {
        var today = DateOnly.FromDateTime(localNow);
        var back = ((int)today.DayOfWeek - (int)day + 7) % 7;
        var candidate = today.AddDays(-back).ToDateTime(runTime);
        return candidate <= localNow ? candidate : candidate.AddDays(-7);
    }

    /// <summary>
    /// True when this week's summary should go out now. A server that was down at the scheduled time
    /// catches up later in the same week. The very first summary (nothing sent yet) only goes out on the
    /// scheduled day itself, so turning the feature on mid-week doesn't send one straight away.
    /// </summary>
    public static bool IsDue(DateTime localNow, DayOfWeek day, TimeOnly runTime, DateOnly? lastSentDate, bool enabled)
    {
        if (!enabled)
            return false;

        var scheduledDate = DateOnly.FromDateTime(LastScheduledAt(localNow, day, runTime));
        if (lastSentDate is null)
            return scheduledDate == DateOnly.FromDateTime(localNow);
        return lastSentDate < scheduledDate;
    }

    /// <summary>When the next summary will go out (business time zone); null when it is off.</summary>
    public static DateTime? NextAt(DateTime localNow, DayOfWeek day, TimeOnly runTime, DateOnly? lastSentDate, bool enabled)
    {
        if (!enabled)
            return null;
        if (IsDue(localNow, day, runTime, lastSentDate, enabled))
            return localNow; // goes out on the scheduler's next check

        return LastScheduledAt(localNow, day, runTime).AddDays(7);
    }

    /// <summary>Parses an English day name ("Monday"); falls back to <see cref="DefaultDay"/>.</summary>
    public static DayOfWeek ParseDay(string? value) =>
        Enum.TryParse<DayOfWeek>(value?.Trim(), ignoreCase: true, out var day) && Enum.IsDefined(day) ? day : DefaultDay;
}
