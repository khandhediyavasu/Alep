using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Services;

namespace ClientExpiryReminder.API.BackgroundJobs;

/// <summary>
/// Starts the daily reminder pass at the configured run time (Asia/Kolkata), catches up after downtime,
/// and retries failed notifications every 30 minutes (architecture Â§6.1). Every error is caught and
/// logged so the service keeps running.
/// </summary>
public sealed class ReminderBackgroundService(
    ReminderRunCoordinator coordinator,
    IServiceScopeFactory scopeFactory,
    IClock clock,
    TimeProvider timeProvider,
    ILogger<ReminderBackgroundService> logger) : BackgroundService
{
    private DateTime _nextRetrySweepUtc = DateTime.MinValue;
    private DateTime _noDailyRunBeforeUtc = DateTime.MinValue;
    private DateTime _noInquirySummaryBeforeUtc = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("Reminder scheduler started (checks every {Seconds}s, time zone {TimeZone})",
            ReminderSchedule.TickInterval.TotalSeconds, clock.TimeZone.Id);

        try
        {
            // Let start-up (migrations, first requests) settle before the first check.
            await Task.Delay(TimeSpan.FromSeconds(10), timeProvider, stoppingToken);

            using var timer = new PeriodicTimer(ReminderSchedule.TickInterval, timeProvider);
            do
            {
                await TickAsync(stoppingToken);
                await InquirySummaryTickAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown.
        }

        logger.LogInformation("Reminder scheduler stopped");
    }

    private async Task TickAsync(CancellationToken stoppingToken)
    {
        try
        {
            bool enabled;
            TimeOnly runTime;
            DateOnly? lastRunDate;

            await using (var scope = scopeFactory.CreateAsyncScope())
            {
                var settings = scope.ServiceProvider.GetRequiredService<ISettingsService>();
                enabled = await settings.GetBoolAsync(SettingKeys.ReminderEnabled, stoppingToken);
                runTime = ReminderSchedule.TryParseRunTime(
                    await settings.GetStringAsync(SettingKeys.ReminderRunTime, stoppingToken), out var parsed)
                    ? parsed
                    : ReminderSchedule.DefaultRunTime;
                lastRunDate = ReminderSchedule.ParseLastRunDate(
                    await settings.GetStringAsync(SettingKeys.ReminderLastRunDate, stoppingToken));
            }

            if (!enabled)
                return;

            var now = clock.UtcNow;
            var localNow = clock.LocalNow;

            if (now >= _noDailyRunBeforeUtc && ReminderSchedule.IsDailyRunDue(localNow, runTime, lastRunDate, enabled))
                await RunDailyAsync(DateOnly.FromDateTime(localNow), lastRunDate, stoppingToken);

            if (now >= _nextRetrySweepUtc)
            {
                _nextRetrySweepUtc = now + ReminderSchedule.RetrySweepInterval;
                await coordinator.RetryFailedAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Reminder scheduler tick failed; it will try again in {Minutes} minutes",
                ReminderSchedule.FailedRunBackoff.TotalMinutes);
            _noDailyRunBeforeUtc = clock.UtcNow + ReminderSchedule.FailedRunBackoff;
        }
    }

    /// <summary>
    /// Sends the weekly inquiry summary on the chosen day at the reminder run time. Independent of the
    /// reminder master switch: it has its own on/off in Settings.
    /// </summary>
    private async Task InquirySummaryTickAsync(CancellationToken stoppingToken)
    {
        if (clock.UtcNow < _noInquirySummaryBeforeUtc)
            return;

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var settings = scope.ServiceProvider.GetRequiredService<ISettingsService>();
            var enabled = await settings.GetBoolAsync(SettingKeys.InquirySummaryEnabled, stoppingToken);
            if (!enabled)
                return;

            var day = InquirySummarySchedule.ParseDay(await settings.GetStringAsync(SettingKeys.InquirySummaryDay, stoppingToken));
            var runTime = ReminderSchedule.TryParseRunTime(
                await settings.GetStringAsync(SettingKeys.ReminderRunTime, stoppingToken), out var parsed)
                ? parsed
                : ReminderSchedule.DefaultRunTime;
            var lastSent = ReminderSchedule.ParseLastRunDate(
                await settings.GetStringAsync(SettingKeys.InquirySummaryLastSentDate, stoppingToken));

            var localNow = clock.LocalNow;
            if (!InquirySummarySchedule.IsDue(localNow, day, runTime, lastSent, enabled))
                return;

            var result = await scope.ServiceProvider.GetRequiredService<IInquirySummaryService>()
                .SendAsync(manual: false, stoppingToken);

            // Mark the week done even if a channel failed: the failure is in Notification History,
            // and retrying every minute would only repeat it.
            await settings.SetAsync(SettingKeys.InquirySummaryLastSentDate,
                ReminderSchedule.FormatLastRunDate(DateOnly.FromDateTime(localNow)), stoppingToken);
            logger.LogInformation("Weekly inquiry summary: {Message}", result.Message);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Weekly inquiry summary failed; it will try again in {Minutes} minutes",
                ReminderSchedule.FailedRunBackoff.TotalMinutes);
            _noInquirySummaryBeforeUtc = clock.UtcNow + ReminderSchedule.FailedRunBackoff;
        }
    }

    private async Task RunDailyAsync(DateOnly today, DateOnly? lastRunDate, CancellationToken stoppingToken)
    {
        if (lastRunDate is { } last && last < today.AddDays(-1))
            logger.LogWarning("Daily reminder pass last ran on {LastRunDate}; catching up now", last);

        var result = await coordinator.RunAsync(ReminderTrigger.Scheduled, waitIfBusy: false, stoppingToken);
        if (result is null)
            return; // a manual run is in progress; try again on the next tick

        // Only a completed pass marks the day as done.
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ISettingsService>()
            .SetAsync(SettingKeys.ReminderLastRunDate, ReminderSchedule.FormatLastRunDate(today), stoppingToken);

        // Sweep shortly after, so failures from this pass get their first retry within 30 minutes.
        _nextRetrySweepUtc = clock.UtcNow + ReminderSchedule.RetrySweepInterval;
    }
}
