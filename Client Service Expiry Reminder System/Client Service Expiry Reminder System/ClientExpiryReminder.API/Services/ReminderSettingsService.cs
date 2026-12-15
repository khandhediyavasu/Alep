using System.Globalization;
using System.Text.RegularExpressions;
using ClientExpiryReminder.API.BackgroundJobs;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.API.Services;

/// <summary>The Settings page: reminder schedule, channels, and the scheduler's status.</summary>
public interface IReminderSettingsService
{
    Task<ReminderSettingsDto> GetAsync(CancellationToken cancellationToken = default);
    Task<ReminderSettingsDto> UpdateAsync(ReminderSettingsDto dto, CancellationToken cancellationToken = default);
    Task<ReminderStatusDto> GetStatusAsync(CancellationToken cancellationToken = default);
}

public partial class ReminderSettingsService(
    ISettingsService settings,
    IRepository<DeviceToken> devices,
    INotificationLogRepository logs,
    IEmailSender emailSender,
    IPushSender pushSender,
    ReminderRunCoordinator coordinator,
    IOptions<SmtpOptions> smtpOptions,
    IClock clock) : IReminderSettingsService
{
    private const int MaxIntervals = 10;
    private const int MaxRecipients = 20;

    public async Task<ReminderSettingsDto> GetAsync(CancellationToken cancellationToken = default)
    {
        var runTime = await settings.GetStringAsync(SettingKeys.ReminderRunTime, cancellationToken);
        return new ReminderSettingsDto
        {
            ReminderEnabled = await settings.GetBoolAsync(SettingKeys.ReminderEnabled, cancellationToken),
            RunTime = ReminderSchedule.TryParseRunTime(runTime, out var parsed)
                ? parsed.ToString("HH:mm", CultureInfo.InvariantCulture)
                : SettingKeys.DefaultFor(SettingKeys.ReminderRunTime),
            IntervalDays = (await settings.GetIntListAsync(SettingKeys.ReminderIntervalDays, cancellationToken)).ToList(),
            ExpiringSoonDays = await settings.GetIntAsync(SettingKeys.ReminderExpiringSoonDays, cancellationToken),
            MaxRetryAttempts = await settings.GetIntAsync(SettingKeys.ReminderMaxRetryAttempts, cancellationToken),
            PushEnabled = await settings.GetBoolAsync(SettingKeys.PushEnabled, cancellationToken),
            EmailEnabled = await settings.GetBoolAsync(SettingKeys.EmailEnabled, cancellationToken),
            AdminEmailRecipients = ReminderService.ParseEmailList(
                await settings.GetStringAsync(SettingKeys.AdminEmailRecipients, cancellationToken)),
            ClientEmailEnabled = await settings.GetBoolAsync(SettingKeys.ClientEmailEnabled, cancellationToken),
            ClientPushEnabled = await settings.GetBoolAsync(SettingKeys.ClientPushEnabled, cancellationToken),
            InquirySummaryEnabled = await settings.GetBoolAsync(SettingKeys.InquirySummaryEnabled, cancellationToken),
            InquirySummaryDay = InquirySummarySchedule.ParseDay(
                await settings.GetStringAsync(SettingKeys.InquirySummaryDay, cancellationToken)).ToString(),
            InquiryEmailEnabled = await settings.GetBoolAsync(SettingKeys.InquiryEmailEnabled, cancellationToken),
            InquiryPushEnabled = await settings.GetBoolAsync(SettingKeys.InquiryPushEnabled, cancellationToken)
        };
    }

    public async Task<ReminderSettingsDto> UpdateAsync(ReminderSettingsDto dto, CancellationToken cancellationToken = default)
    {
        var errors = new Dictionary<string, string[]>();

        var intervals = (dto.IntervalDays ?? []).Distinct().OrderDescending().ToList();
        if (intervals.Count == 0)
            errors["intervalDays"] = ["Enter at least one reminder day."];
        else if (intervals.Count > MaxIntervals)
            errors["intervalDays"] = [$"Enter at most {MaxIntervals} reminder days."];
        else if (intervals.Any(d => d is < 0 or > 365))
            errors["intervalDays"] = ["Reminder days must be between 0 and 365."];

        if (dto.ExpiringSoonDays is < 1 or > 365)
            errors["expiringSoonDays"] = ["Expiring-soon days must be between 1 and 365."];
        if (dto.MaxRetryAttempts is < 0 or > 10)
            errors["maxRetryAttempts"] = ["Retry attempts must be between 0 and 10."];

        var recipients = (dto.AdminEmailRecipients ?? [])
            .Select(e => e?.Trim() ?? string.Empty)
            .Where(e => e.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var invalid = recipients.Where(e => e.Length > 256 || !EmailRegex().IsMatch(e)).ToList();
        if (invalid.Count > 0)
            errors["adminEmailRecipients"] = [$"Not a valid email address: {string.Join(", ", invalid)}."];
        else if (recipients.Count > MaxRecipients)
            errors["adminEmailRecipients"] = [$"Enter at most {MaxRecipients} recipients."];
        else if (dto.EmailEnabled && recipients.Count == 0)
            errors["adminEmailRecipients"] = ["Add at least one recipient, or turn admin email off."];
        else if (dto.InquirySummaryEnabled && dto.InquiryEmailEnabled && recipients.Count == 0)
            errors["adminEmailRecipients"] = ["Add at least one recipient, or turn the inquiry summary email off."];

        if (!Enum.TryParse<DayOfWeek>(dto.InquirySummaryDay?.Trim(), ignoreCase: true, out var summaryDay)
            || !Enum.IsDefined(summaryDay) || int.TryParse(dto.InquirySummaryDay, out _))
            errors["inquirySummaryDay"] = ["Choose a day of the week, e.g. Monday."];

        if (!ReminderSchedule.TryParseRunTime(dto.RunTime, out var runTime))
            errors["runTime"] = ["Enter the run time as HH:mm (24-hour), e.g. 09:00."];

        if (errors.Count > 0)
            throw new BusinessValidationException("Validation failed.", errors);

        await settings.SetManyAsync(new Dictionary<string, string>
        {
            [SettingKeys.ReminderEnabled] = Bool(dto.ReminderEnabled),
            [SettingKeys.ReminderRunTime] = runTime.ToString("HH:mm", CultureInfo.InvariantCulture),
            [SettingKeys.ReminderIntervalDays] = string.Join(",", intervals),
            [SettingKeys.ReminderExpiringSoonDays] = dto.ExpiringSoonDays.ToString(CultureInfo.InvariantCulture),
            [SettingKeys.ReminderMaxRetryAttempts] = dto.MaxRetryAttempts.ToString(CultureInfo.InvariantCulture),
            [SettingKeys.PushEnabled] = Bool(dto.PushEnabled),
            [SettingKeys.EmailEnabled] = Bool(dto.EmailEnabled),
            [SettingKeys.AdminEmailRecipients] = string.Join(",", recipients),
            [SettingKeys.ClientEmailEnabled] = Bool(dto.ClientEmailEnabled),
            [SettingKeys.ClientPushEnabled] = Bool(dto.ClientPushEnabled),
            [SettingKeys.InquirySummaryEnabled] = Bool(dto.InquirySummaryEnabled),
            [SettingKeys.InquirySummaryDay] = summaryDay.ToString(),
            [SettingKeys.InquiryEmailEnabled] = Bool(dto.InquiryEmailEnabled),
            [SettingKeys.InquiryPushEnabled] = Bool(dto.InquiryPushEnabled)
        }, cancellationToken);

        return await GetAsync(cancellationToken);
    }

    public async Task<ReminderStatusDto> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var enabled = await settings.GetBoolAsync(SettingKeys.ReminderEnabled, cancellationToken);
        var runTime = ReminderSchedule.TryParseRunTime(
            await settings.GetStringAsync(SettingKeys.ReminderRunTime, cancellationToken), out var parsed)
            ? parsed
            : ReminderSchedule.DefaultRunTime;
        var lastRunDate = ReminderSchedule.ParseLastRunDate(
            await settings.GetStringAsync(SettingKeys.ReminderLastRunDate, cancellationToken));
        var maxAttempts = await settings.GetIntAsync(SettingKeys.ReminderMaxRetryAttempts, cancellationToken);

        var localNow = clock.LocalNow;
        var next = ReminderSchedule.NextRunAt(localNow, runTime, lastRunDate, enabled);
        var smtp = smtpOptions.Value;

        var summaryEnabled = await settings.GetBoolAsync(SettingKeys.InquirySummaryEnabled, cancellationToken);
        var summaryDay = InquirySummarySchedule.ParseDay(await settings.GetStringAsync(SettingKeys.InquirySummaryDay, cancellationToken));
        var summaryLastSent = ReminderSchedule.ParseLastRunDate(
            await settings.GetStringAsync(SettingKeys.InquirySummaryLastSentDate, cancellationToken));
        var summaryNext = InquirySummarySchedule.NextAt(localNow, summaryDay, runTime, summaryLastSent, summaryEnabled);

        return new ReminderStatusDto
        {
            ReminderEnabled = enabled,
            RunTime = runTime.ToString("HH:mm", CultureInfo.InvariantCulture),
            TimeZone = clock.TimeZone.Id,
            Today = clock.Today,
            LastRunDate = lastRunDate,
            NextRunAt = next is { } n ? new DateTimeOffset(n, clock.TimeZone.GetUtcOffset(n)) : null,
            LastRun = coordinator.LastRun,
            EmailConfigured = emailSender.IsConfigured,
            EmailDelivery = !emailSender.IsConfigured ? null
                : smtp.UsesPickupDirectory ? "Development mode: emails are saved as files in the server's mail-pickup folder, not delivered"
                : $"SMTP {smtp.Host}:{smtp.Port}",
            EmailSavedToFolder = emailSender.IsConfigured && emailSender.SavesToPickupFolder,
            PushConfigured = pushSender.IsConfigured,
            ActiveDevices = await devices.Query().CountAsync(d => d.IsActive && d.ClientId == null, cancellationToken),
            ClientsWithPush = await devices.Query().Where(d => d.IsActive && d.ClientId != null)
                .Select(d => d.ClientId).Distinct().CountAsync(cancellationToken),
            PendingRetries = await logs.CountRetryCandidatesAsync(clock.Today, maxAttempts,
                clock.UtcNow - ReminderSchedule.StalePendingAfter, cancellationToken),
            InquirySummaryEnabled = summaryEnabled,
            InquirySummaryNextAt = summaryNext is { } s ? new DateTimeOffset(s, clock.TimeZone.GetUtcOffset(s)) : null,
            InquirySummaryLastSentDate = summaryLastSent
        };
    }

    private static string Bool(bool value) => value ? "true" : "false";

    /// <summary>Same rule as client e-mail addresses (ClientDtos).</summary>
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]{2,}$")]
    private static partial Regex EmailRegex();
}
