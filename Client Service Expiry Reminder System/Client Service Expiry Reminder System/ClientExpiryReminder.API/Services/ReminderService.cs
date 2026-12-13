using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.API.Services;

public enum ReminderTrigger
{
    Scheduled,
    Manual
}

/// <summary>Outcome of a retry sweep.</summary>
public sealed record RetrySweepResult(int Attempted, int Sent, int Failed, int Skipped);

/// <summary>
/// The automated reminder engine (architecture §6). Decides which reminders are due, writes a
/// Pending log row as a claim, sends, and records Sent or Failed on the same row.
/// It never sends the same reminder (client, service, expiry date, interval, channel) twice.
/// </summary>
public interface IReminderService
{
    /// <summary>One reminder pass for today. Safe to run any number of times a day.</summary>
    Task<ReminderRunResultDto> RunAsync(ReminderTrigger trigger, CancellationToken cancellationToken = default);

    /// <summary>Resends failed (and stuck Pending) reminders that still have attempts left.</summary>
    Task<RetrySweepResult> RetryFailedAsync(CancellationToken cancellationToken = default);

    /// <summary>Manual retry from the Notification History page, regardless of the attempt count.</summary>
    Task<NotificationLog> RetryAsync(long notificationId, CancellationToken cancellationToken = default);
}

public class ReminderService(
    IClientServiceRepository clientServices,
    INotificationLogRepository logs,
    IRepository<DeviceToken> devices,
    IRepository<Client> clients,
    ISettingsService settings,
    IEmailSender emailSender,
    IPushSender pushSender,
    IClock clock,
    IOptions<AppOptions> appOptions,
    ILogger<ReminderService> logger) : IReminderService
{
    private static readonly NotificationChannel[] AllChannels =
    [
        NotificationChannel.Push, NotificationChannel.Email,
        NotificationChannel.ClientEmail, NotificationChannel.ClientPush
    ];

    public async Task<ReminderRunResultDto> RunAsync(ReminderTrigger trigger, CancellationToken cancellationToken = default)
    {
        var startedAt = clock.UtcNow;
        var today = clock.Today;
        var intervals = await settings.GetIntListAsync(SettingKeys.ReminderIntervalDays, cancellationToken);
        var maxInterval = intervals.Max();

        var channels = await GetChannelsAsync(cancellationToken);
        var usable = channels.Where(c => c.Usable).ToList();

        var services = await clientServices.ListByExpiryAsync(today, today.AddDays(maxInterval), cancellationToken);
        var alreadyLogged = await logs.GetReminderKeysAsync(today, cancellationToken);
        var clientInfo = await GetClientInfoAsync(services.Select(s => s.ClientId).Distinct().ToList(), cancellationToken);
        var offerPushLink = await ClientPushOfferedAsync(cancellationToken);

        int due = 0, sent = 0, failed = 0, alreadySent = 0, notActive = 0;

        foreach (var service in services)
        {
            var daysRemaining = ServiceStatusCalculator.DaysRemaining(service.ExpiryDate, today);
            if (ReminderSchedule.GetDueInterval(daysRemaining, intervals) is not { } interval)
                continue;

            var (linkToken, accountStatus) = clientInfo.GetValueOrDefault(service.ClientId);
            if (accountStatus != ClientAccountStatus.Active)
            {
                notActive++; // On hold / Inactive: no automatic reminders
                continue;
            }

            due++;
            var facts = ToFacts(service, daysRemaining);

            foreach (var channel in usable)
            {
                var recipients = RecipientsFor(channel, service.ClientId, service.EmailAddress);
                if (recipients.Count == 0)
                    continue; // e.g. a client without an e-mail address or devices: nothing to log

                var key = new ReminderKey(service.ClientId, service.ServiceType, service.ExpiryDate, interval, channel.Channel,
                    service.OtherServiceId);
                if (alreadyLogged.Contains(key))
                {
                    alreadySent++;
                    continue;
                }

                var content = BuildContent(channel.Channel, facts, offerPushLink ? linkToken : null);
                var log = new NotificationLog
                {
                    NotificationType = NotificationType.Reminder,
                    ClientId = service.ClientId,
                    ServiceType = service.ServiceType,
                    OtherServiceId = service.OtherServiceId,
                    ExpiryDate = service.ExpiryDate,
                    ReminderDays = (short)interval,
                    NotificationChannel = channel.Channel,
                    Recipient = DescribeRecipients(channel.Channel, recipients),
                    Title = Truncate(content.Title, 200),
                    Message = Truncate(content.Message, 1000),
                    DeliveryStatus = DeliveryStatus.Pending,
                    LastAttemptAt = clock.UtcNow
                };

                // Claim first: if another process logged the same reminder a moment ago, skip it.
                if (!await logs.TryClaimAsync(log, cancellationToken))
                {
                    alreadySent++;
                    continue;
                }
                alreadyLogged.Add(key);

                if (await DeliverAsync(log, recipients, content, linkToken, cancellationToken))
                    sent++;
                else
                    failed++;
            }
        }

        var result = new ReminderRunResultDto
        {
            RunDate = today,
            Trigger = trigger.ToString(),
            StartedAt = startedAt,
            FinishedAt = clock.UtcNow,
            ServicesChecked = services.Count,
            RemindersDue = due,
            Sent = sent,
            Failed = failed,
            AlreadySent = alreadySent,
            SkippedNotActiveClients = notActive,
            ChannelsUsed = usable.Select(c => c.Channel.ToString()).ToList(),
            ChannelsSkipped = channels.Where(c => !c.Usable).Select(c => $"{c.Channel}: {c.SkipReason}").ToList()
        };

        logger.LogInformation(
            "Reminder pass ({Trigger}) for {RunDate}: {ServicesChecked} services checked, {RemindersDue} due, " +
            "{Sent} sent, {Failed} failed, {AlreadySent} already sent, {NotActive} skipped (client on hold / inactive). " +
            "Channels: {Channels}; skipped: {Skipped}",
            trigger, today, result.ServicesChecked, due, sent, failed, alreadySent, notActive,
            string.Join(", ", result.ChannelsUsed), string.Join("; ", result.ChannelsSkipped));

        return result;
    }

    public async Task<RetrySweepResult> RetryFailedAsync(CancellationToken cancellationToken = default)
    {
        var today = clock.Today;
        var maxAttempts = await settings.GetIntAsync(SettingKeys.ReminderMaxRetryAttempts, cancellationToken);
        var staleBefore = clock.UtcNow - ReminderSchedule.StalePendingAfter;
        var candidates = await logs.GetRetryCandidatesAsync(today, maxAttempts, staleBefore, cancellationToken);
        if (candidates.Count == 0)
            return new RetrySweepResult(0, 0, 0, 0);

        var channels = (await GetChannelsAsync(cancellationToken)).ToDictionary(c => c.Channel);
        var offerPushLink = await ClientPushOfferedAsync(cancellationToken);
        int sent = 0, failed = 0, skipped = 0;

        foreach (var log in candidates)
        {
            var (recipients, content, _) = PrepareResend(log, channels[log.NotificationChannel], today, offerPushLink);
            if (recipients.Count == 0 || content is null)
            {
                skipped++; // channel turned off or no recipients now; try again on a later sweep
                continue;
            }

            if (await DeliverAsync(log, recipients, content, log.Client?.PushLinkToken, cancellationToken))
                sent++;
            else
                failed++;
        }

        logger.LogInformation("Retry sweep: {Attempted} attempted, {Sent} sent, {Failed} failed, {Skipped} skipped",
            sent + failed, sent, failed, skipped);
        return new RetrySweepResult(sent + failed, sent, failed, skipped);
    }

    public async Task<NotificationLog> RetryAsync(long notificationId, CancellationToken cancellationToken = default)
    {
        var log = await logs.GetTrackedWithClientAsync(notificationId, cancellationToken)
                  ?? throw NotFoundException.For("Notification", notificationId);

        if (log.NotificationType != NotificationType.Reminder)
            throw new BusinessValidationException("Only reminders can be retried. Send a new test instead.");
        if (log.DeliveryStatus == DeliveryStatus.Sent)
            throw new ConflictException("This reminder was already sent.");
        if (log.DeliveryStatus == DeliveryStatus.Pending
            && (log.LastAttemptAt ?? log.CreatedAt) >= clock.UtcNow - ReminderSchedule.StalePendingAfter)
            throw new ConflictException("This reminder is being sent right now. Refresh in a minute.");

        var today = clock.Today;
        var channels = (await GetChannelsAsync(cancellationToken)).ToDictionary(c => c.Channel);
        var offerPushLink = await ClientPushOfferedAsync(cancellationToken);
        var (recipients, content, reason) = PrepareResend(log, channels[log.NotificationChannel], today, offerPushLink);
        if (content is null || recipients.Count == 0)
            throw new BusinessValidationException($"Cannot retry: {reason}");

        await DeliverAsync(log, recipients, content, log.Client?.PushLinkToken, cancellationToken);
        return log;
    }

    /// <summary>
    /// Recipients and fresh wording for resending <paramref name="log"/> today, or the reason it can't be
    /// resent. The text is rebuilt so "expires in 3 days" stays true on a later day.
    /// </summary>
    private (IReadOnlyList<string> Recipients, NotificationContent? Content, string Reason) PrepareResend(
        NotificationLog log, ChannelState channel, DateOnly today, bool offerPushLink)
    {
        var client = log.Client;
        if (client is null || !client.IsActive)
            return ([], null, "the client has been deleted.");
        if (client.AccountStatus != ClientAccountStatus.Active)
            return ([], null, $"the client is {ClientMapper.AccountStatusLabel(client.AccountStatus).ToLowerInvariant()}.");

        var otherService = log.ServiceType == ServiceType.Other
            ? client.OtherServices.FirstOrDefault(o => o.Id == log.OtherServiceId)
            : null;
        var currentExpiry = log.ServiceType switch
        {
            ServiceType.Other => otherService?.ExpiryDate,
            { } standard => client.GetExpiryDate(standard),
            null => null
        };
        if (currentExpiry != log.ExpiryDate)
            return ([], null, "the service's expiry date has changed since (renewed or removed).");

        var daysRemaining = ServiceStatusCalculator.DaysRemaining(log.ExpiryDate!.Value, today);
        if (daysRemaining < 0)
            return ([], null, "the service has already expired.");

        if (!channel.Usable)
            return ([], null, $"{channel.Channel}: {channel.SkipReason}.");

        var recipients = RecipientsFor(channel, client.Id, client.EmailAddress);
        if (recipients.Count == 0)
            return ([], null, log.NotificationChannel == NotificationChannel.ClientPush
                ? "the client has no devices with notifications turned on."
                : "the client has no e-mail address.");

        var facts = new ReminderFacts(client.ClientName, client.Area, client.PhoneNumber, client.EmailAddress,
            log.ServiceType!.Value, log.ExpiryDate.Value, daysRemaining, otherService?.ServiceName);
        var content = BuildContent(log.NotificationChannel, facts, offerPushLink ? client.PushLinkToken : null);

        log.Recipient = DescribeRecipients(log.NotificationChannel, recipients);
        log.Title = Truncate(content.Title, 200);
        log.Message = Truncate(content.Message, 1000);
        return (recipients, content, string.Empty);
    }

    /// <summary>
    /// Sends one notification and records the outcome on <paramref name="log"/> (which must be tracked).
    /// Never throws for a delivery failure: the failure is stored and retried later.
    /// </summary>
    private async Task<bool> DeliverAsync(
        NotificationLog log, IReadOnlyList<string> recipients, NotificationContent content, string? clientLinkToken,
        CancellationToken cancellationToken)
    {
        log.AttemptCount++;
        log.LastAttemptAt = clock.UtcNow;

        try
        {
            string? partialErrors = null;
            switch (log.NotificationChannel)
            {
                case NotificationChannel.Push:
                case NotificationChannel.ClientPush:
                    var push = await pushSender.SendAsync(recipients, new PushMessage(
                        content.Title,
                        content.Message,
                        // A client's notification opens their own page; an admin's opens the client in the app.
                        Url: log.NotificationChannel == NotificationChannel.ClientPush
                            ? (clientLinkToken is null ? "/" : $"/subscribe/{clientLinkToken}")
                            : log.ClientId is { } id ? $"/clients/{id}" : "/dashboard",
                        // One notification per client service on a device: a newer reminder replaces the older one.
                        Tag: $"reminder-{log.ClientId}-{log.ServiceType}",
                        Data: new Dictionary<string, string>
                        {
                            ["type"] = "reminder",
                            ["clientId"] = log.ClientId?.ToString() ?? string.Empty,
                            ["serviceType"] = log.ServiceType?.ToString() ?? string.Empty
                        }), cancellationToken);
                    await DeactivateTokensAsync(push.InvalidTokens, cancellationToken);
                    if (push.SuccessCount == 0)
                        throw new InvalidOperationException("No device accepted the push. " + string.Join(" | ", push.Errors));
                    if (push.Errors.Count > 0)
                        partialErrors = $"Delivered to {push.SuccessCount} of {recipients.Count} devices. " + string.Join(" | ", push.Errors);
                    break;

                case NotificationChannel.Email:
                case NotificationChannel.ClientEmail:
                    var subject = log.NotificationChannel == NotificationChannel.Email && log.ExpiryDate is not null
                        ? $"{content.Title}: {content.Message.TrimEnd('.')}"
                        : content.Title;
                    await emailSender.SendAsync(new EmailMessage(recipients, Truncate(subject, 250), content.Message, content.HtmlBody),
                        cancellationToken);
                    break;
            }

            log.DeliveryStatus = DeliveryStatus.Sent;
            log.SentAt = clock.UtcNow;
            log.ErrorMessage = partialErrors is null ? null : Truncate(partialErrors, 2000);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            log.DeliveryStatus = DeliveryStatus.Failed;
            log.ErrorMessage = Truncate(ex.Message, 2000);
            logger.LogWarning(ex,
                "Notification {NotificationId} failed: client {ClientId}, {ServiceType}, {Channel}, attempt {Attempt}",
                log.Id, log.ClientId, log.ServiceType, log.NotificationChannel, log.AttemptCount);
        }

        // Record the outcome even if shutdown was requested meanwhile; a row left Pending is retried later.
        await logs.SaveChangesAsync(CancellationToken.None);
        return log.DeliveryStatus == DeliveryStatus.Sent;
    }

    private async Task DeactivateTokensAsync(IReadOnlyList<string> invalidTokens, CancellationToken cancellationToken)
    {
        if (invalidTokens.Count == 0)
            return;

        var tracked = await devices.Query().AsTracking()
            .Where(d => invalidTokens.Contains(d.Token) && d.IsActive)
            .ToListAsync(cancellationToken);
        foreach (var device in tracked)
            device.IsActive = false;

        logger.LogInformation("Deactivated {Count} device tokens reported invalid by the push service", tracked.Count);
    }

    /// <param name="ClientDevices">ClientPush only: each client's own device tokens.</param>
    private sealed record ChannelState(
        NotificationChannel Channel, bool Usable, IReadOnlyList<string> Recipients, string? SkipReason,
        IReadOnlyDictionary<int, List<string>>? ClientDevices = null);

    /// <summary>Which channels can be used right now, and their admin recipients.</summary>
    private async Task<List<ChannelState>> GetChannelsAsync(CancellationToken cancellationToken)
    {
        var states = new List<ChannelState>();
        foreach (var channel in AllChannels)
            states.Add(await GetChannelAsync(channel, cancellationToken));
        return states;
    }

    private async Task<ChannelState> GetChannelAsync(NotificationChannel channel, CancellationToken cancellationToken)
    {
        switch (channel)
        {
            case NotificationChannel.Push:
                if (!await settings.GetBoolAsync(SettingKeys.PushEnabled, cancellationToken))
                    return new(channel, false, [], "turned off in Settings");
                if (!pushSender.IsConfigured)
                    return new(channel, false, [], "push service not configured");
                // Admin devices only: a client's device gets that client's reminders (ClientPush), not everyone's.
                var tokens = await devices.Query()
                    .Where(d => d.IsActive && d.ClientId == null && (d.User == null || d.User.IsActive))
                    .Select(d => d.Token)
                    .ToListAsync(cancellationToken);
                return tokens.Count == 0
                    ? new(channel, false, [], "no admin devices turned on")
                    : new(channel, true, tokens, null);

            case NotificationChannel.Email:
                if (!await settings.GetBoolAsync(SettingKeys.EmailEnabled, cancellationToken))
                    return new(channel, false, [], "turned off in Settings");
                if (!emailSender.IsConfigured)
                    return new(channel, false, [], "SMTP not configured on the server");
                var admins = ParseEmailList(await settings.GetStringAsync(SettingKeys.AdminEmailRecipients, cancellationToken));
                return admins.Count == 0
                    ? new(channel, false, [], "no admin recipients in Settings")
                    : new(channel, true, admins, null);

            case NotificationChannel.ClientEmail:
                if (!await settings.GetBoolAsync(SettingKeys.ClientEmailEnabled, cancellationToken))
                    return new(channel, false, [], "turned off in Settings");
                if (!emailSender.IsConfigured)
                    return new(channel, false, [], "SMTP not configured on the server");
                return new(channel, true, [], null); // recipient is each client's own address

            case NotificationChannel.ClientPush:
                if (!await settings.GetBoolAsync(SettingKeys.ClientPushEnabled, cancellationToken))
                    return new(channel, false, [], "turned off in Settings");
                if (!pushSender.IsConfigured)
                    return new(channel, false, [], "push service not configured");
                var clientDevices = (await devices.Query()
                        .Where(d => d.IsActive && d.ClientId != null)
                        .Select(d => new { ClientId = d.ClientId!.Value, d.Token })
                        .ToListAsync(cancellationToken))
                    .GroupBy(d => d.ClientId)
                    .ToDictionary(g => g.Key, g => g.Select(d => d.Token).ToList());
                return clientDevices.Count == 0
                    ? new(channel, false, [], "no client has turned on notifications yet")
                    : new(channel, true, [], null, clientDevices);

            default:
                return new(channel, false, [], "unknown channel");
        }
    }

    internal static List<string> ParseEmailList(string? value) =>
        (value ?? string.Empty)
            .Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static IReadOnlyList<string> ClientRecipients(string? email) =>
        string.IsNullOrWhiteSpace(email) ? [] : [email.Trim()];

    /// <summary>Who gets this channel's reminder for one client.</summary>
    private static IReadOnlyList<string> RecipientsFor(ChannelState channel, int clientId, string? clientEmail) =>
        channel.Channel switch
        {
            NotificationChannel.ClientEmail => ClientRecipients(clientEmail),
            NotificationChannel.ClientPush => channel.ClientDevices?.GetValueOrDefault(clientId) ?? [],
            _ => channel.Recipients
        };

    /// <summary>Client e-mails offer the push sign-up link only when client push can actually work.</summary>
    private async Task<bool> ClientPushOfferedAsync(CancellationToken cancellationToken) =>
        pushSender.IsConfigured && await settings.GetBoolAsync(SettingKeys.ClientPushEnabled, cancellationToken);

    /// <summary>Each client's personal-link token and status.</summary>
    private async Task<Dictionary<int, (string LinkToken, ClientAccountStatus Status)>> GetClientInfoAsync(
        List<int> clientIds, CancellationToken cancellationToken)
    {
        if (clientIds.Count == 0)
            return [];
        var rows = await clients.Query()
            .Where(c => clientIds.Contains(c.Id))
            .Select(c => new { c.Id, c.PushLinkToken, c.AccountStatus })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.Id, r => (r.PushLinkToken, r.AccountStatus));
    }

    private NotificationContent BuildContent(NotificationChannel channel, ReminderFacts facts, string? linkToken) =>
        channel switch
        {
            NotificationChannel.ClientEmail => NotificationTemplates.ClientReminder(facts,
                string.IsNullOrEmpty(linkToken) ? null : PushLink(appOptions.Value, linkToken)),
            NotificationChannel.ClientPush => NotificationTemplates.ClientPushReminder(facts),
            _ => NotificationTemplates.AdminReminder(facts)
        };

    /// <summary>The client's personal page for turning on push reminders.</summary>
    public static string PushLink(AppOptions options, string linkToken) =>
        $"{options.PublicUrl.TrimEnd('/')}/subscribe/{linkToken}";

    private static string DescribeRecipients(NotificationChannel channel, IReadOnlyList<string> recipients) =>
        Truncate(channel is NotificationChannel.Push or NotificationChannel.ClientPush
            ? recipients.Count == 1 ? "1 device" : $"{recipients.Count} devices"
            : string.Join(", ", recipients), 500);

    private static ReminderFacts ToFacts(ClientServiceView s, int daysRemaining) =>
        new(s.ClientName, s.Area, s.PhoneNumber, s.EmailAddress, s.ServiceType, s.ExpiryDate, daysRemaining, s.OtherServiceName);

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";
}
