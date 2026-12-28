namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// When a greeting goes out and which year it is about. Pure functions so they can be unit-tested
/// without a clock.
/// </summary>
public static class GreetingSchedule
{
    /// <summary>
    /// A client who got a greeting this recently is not sent the same one again automatically (e.g. sent by
    /// hand on 31 December, due by itself on 1 January).
    /// </summary>
    public const int SameOccasionDays = 60;

    /// <summary>The next day the greeting falls on (today counts); null when it has no date or it has passed.</summary>
    public static DateOnly? NextDate(DateOnly? date, bool repeatsYearly, DateOnly today)
    {
        if (date is not { } first)
            return null;
        if (first >= today)
            return first;
        if (!repeatsYearly)
            return null;

        var thisYear = InYear(first, today.Year);
        return thisYear >= today ? thisYear : InYear(first, today.Year + 1);
    }

    /// <summary>
    /// True when the automatic send should start now: on the day itself, from the run time on, once.
    /// A server that was down all day does not catch up later: a late greeting is worse than none.
    /// </summary>
    public static bool IsDue(DateTime localNow, TimeOnly runTime, DateOnly? date, bool repeatsYearly, DateOnly? lastAutoSentOn)
    {
        var today = DateOnly.FromDateTime(localNow);
        return NextDate(date, repeatsYearly, today) == today
               && TimeOnly.FromDateTime(localNow) >= runTime
               && lastAutoSentOn != today;
    }

    /// <summary>
    /// The year shown for <c>{year}</c>: that of the occasion nearest to today, so a New Year greeting sent
    /// by hand on 30 December already says the coming year.
    /// </summary>
    public static int YearFor(DateOnly? date, bool repeatsYearly, DateOnly today)
    {
        if (date is not { } day)
            return today.Year;

        if (!repeatsYearly)
            return Distance(day) <= 183 ? day.Year : today.Year;

        return new[] { today.Year - 1, today.Year, today.Year + 1 }.MinBy(year => Distance(InYear(day, year)));

        int Distance(DateOnly other) => Math.Abs(other.DayNumber - today.DayNumber);
    }

    /// <summary>The same day in another year; 29 February becomes 28 February in a common year.</summary>
    private static DateOnly InYear(DateOnly date, int year) =>
        new(year, date.Month, Math.Min(date.Day, DateTime.DaysInMonth(year, date.Month)));
}
