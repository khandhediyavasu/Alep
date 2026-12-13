using ClientExpiryReminder.API.Helpers;

namespace ClientExpiryReminder.Tests.Helpers;

public class ReminderScheduleTests
{
    private static readonly int[] Intervals = [30, 15, 7, 3, 1, 0];

    [Theory]
    [InlineData(30, 30)]
    [InlineData(29, 30)]   // already covered by the 30-day reminder; a client added with 29 days left gets it once
    [InlineData(16, 30)]
    [InlineData(15, 15)]
    [InlineData(7, 7)]
    [InlineData(6, 7)]     // the job missed day 7: the 7-day reminder goes out a day late instead of being lost
    [InlineData(3, 3)]
    [InlineData(1, 1)]
    [InlineData(0, 0)]     // expires today
    public void Due_interval_is_the_closest_interval_at_or_above_the_days_left(int daysRemaining, int expected) =>
        Assert.Equal(expected, ReminderSchedule.GetDueInterval(daysRemaining, Intervals));

    [Theory]
    [InlineData(-1)]   // expired: no more reminders
    [InlineData(31)]   // not yet in the reminder window
    [InlineData(365)]
    public void Nothing_is_due_outside_the_window(int daysRemaining) =>
        Assert.Null(ReminderSchedule.GetDueInterval(daysRemaining, Intervals));

    [Fact]
    public void Custom_intervals_in_any_order_are_supported() =>
        Assert.Equal(10, ReminderSchedule.GetDueInterval(8, [5, 60, 10]));

    private static readonly DateOnly Day = new(2026, 12, 11);
    private static readonly TimeOnly NineAm = new(9, 0);

    [Theory]
    [InlineData(8, 59, null, true, false)]          // before the run time
    [InlineData(9, 0, null, true, true)]            // at the run time
    [InlineData(11, 40, null, true, true)]          // server was down at 09:00: catches up
    [InlineData(11, 40, "2026-12-10", true, true)]  // last run yesterday
    [InlineData(11, 40, "2026-12-11", true, false)] // already ran today
    [InlineData(11, 40, null, false, false)]        // job turned off
    public void Daily_run_is_due_once_per_day_after_the_run_time(int hour, int minute, string? lastRun, bool enabled, bool expected)
    {
        var now = Day.ToDateTime(new TimeOnly(hour, minute));
        var last = lastRun is null ? (DateOnly?)null : DateOnly.Parse(lastRun);
        Assert.Equal(expected, ReminderSchedule.IsDailyRunDue(now, NineAm, last, enabled));
    }

    [Fact]
    public void Next_run_is_today_before_the_run_time_and_tomorrow_after_todays_run()
    {
        Assert.Equal(Day.ToDateTime(NineAm), ReminderSchedule.NextRunAt(Day.ToDateTime(new TimeOnly(8, 0)), NineAm, null, true));
        Assert.Equal(Day.AddDays(1).ToDateTime(NineAm), ReminderSchedule.NextRunAt(Day.ToDateTime(new TimeOnly(10, 0)), NineAm, Day, true));
        Assert.Null(ReminderSchedule.NextRunAt(Day.ToDateTime(new TimeOnly(10, 0)), NineAm, Day, false));
    }

    [Theory]
    [InlineData("09:00", true)]
    [InlineData("23:59", true)]
    [InlineData("9:00", false)]
    [InlineData("24:00", false)]
    [InlineData("", false)]
    public void Run_time_must_be_24_hour_HH_mm(string value, bool valid) =>
        Assert.Equal(valid, ReminderSchedule.TryParseRunTime(value, out _));

    [Theory]
    [InlineData(7, "expires in 7 days")]
    [InlineData(1, "expires tomorrow")]
    [InlineData(0, "expires today")]
    public void Messages_use_the_actual_days_left(int days, string expected) =>
        Assert.Equal(expected, NotificationTemplates.DescribeExpiry(days));
}
