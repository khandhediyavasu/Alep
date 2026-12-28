using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.API.Services;

/// <summary>Notification history, manual retry and the test e-mail.</summary>
public interface INotificationService
{
    Task<PagedResult<NotificationLogDto>> GetHistoryAsync(NotificationHistoryQuery query, CancellationToken cancellationToken = default);
    Task<NotificationLogDto> RetryAsync(long id, CancellationToken cancellationToken = default);

    /// <summary>Sends a test e-mail to the admin recipients and logs it (type Test).</summary>
    Task<TestEmailResult> SendTestEmailAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Emails the client now, by hand, about every service that is expiring soon or expired (one email).
    /// Logged as type Manual; it does not change the automatic reminder schedule.
    /// </summary>
    /// <summary>Reminds the client now about every service expiring soon or expired: by email and on their phones.</summary>
    Task<ClientReminderResult> SendClientReminderAsync(int clientId, CancellationToken cancellationToken = default);
}

/// <summary>The logged test e-mail and a message for the user.</summary>
public sealed record TestEmailResult(NotificationLogDto Log, string Message);

/// <summary>One log row per channel used (email, phone) and a message for the user.</summary>
public sealed record ClientReminderResult(IReadOnlyList<NotificationLogDto> Logs, string Message);

public class NotificationService(
    INotificationLogRepository logs,
    IReminderService reminders,
    ISettingsService settings,
    IEmailSender emailSender,
    IClock clock,
    ILogger<NotificationService> logger,
    IRepository<Client> clients,
    IPushSender pushSender,
    IOptions<AppOptions> appOptions,
    IRepository<DeviceToken> devices) : INotificationService
{
    public async Task<PagedResult<NotificationLogDto>> GetHistoryAsync(NotificationHistoryQuery query, CancellationToken cancellationToken = default)
    {
        // Date filters are business dates (IST): convert to a UTC range over CreatedAt.
        DateTime? fromUtc = query.FromDate is { } from ? ToUtc(from) : null;
        DateTime? toUtc = query.ToDate is { } to ? ToUtc(to.AddDays(1)) : null;

        var (items, total) = await logs.SearchAsync(query, fromUtc, toUtc, cancellationToken);
        var staleBefore = clock.UtcNow - ReminderSchedule.StalePendingAfter;

        return new PagedResult<NotificationLogDto>
        {
            Items = items.Select(r => ToDto(r.Log, r.ClientName, r.ClientDeleted, staleBefore)).ToList(),
            Page = query.Page,
            PageSize = query.PageSize,
            TotalCount = total
        };
    }

    public async Task<NotificationLogDto> RetryAsync(long id, CancellationToken cancellationToken = default)
    {
        var log = await reminders.RetryAsync(id, cancellationToken);
        return ToDto(log, log.Client?.ClientName, log.Client is { IsActive: false }, clock.UtcNow - ReminderSchedule.StalePendingAfter);
    }

    public async Task<TestEmailResult> SendTestEmailAsync(CancellationToken cancellationToken = default)
    {
        if (!emailSender.IsConfigured)
            throw new BusinessValidationException(
                "Email is not configured on the server. Set Smtp:Host and Smtp:FromAddress (see the Phase 5 documentation).");

        var recipients = ReminderService.ParseEmailList(await settings.GetStringAsync(SettingKeys.AdminEmailRecipients, cancellationToken));
        if (recipients.Count == 0)
            throw BusinessValidationException.ForField("adminEmailRecipients", "Add at least one admin email recipient and save first.");

        var content = NotificationTemplates.TestEmail(clock.LocalNow);
        var log = new NotificationLog
        {
            NotificationType = NotificationType.Test,
            NotificationChannel = NotificationChannel.Email,
            Recipient = string.Join(", ", recipients),
            Title = content.Title,
            Message = content.Message,
            AttemptCount = 1,
            LastAttemptAt = clock.UtcNow
        };

        try
        {
            await emailSender.SendAsync(new EmailMessage(recipients, content.Title, content.Message), cancellationToken);
            log.DeliveryStatus = DeliveryStatus.Sent;
            log.SentAt = clock.UtcNow;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Test email failed");
            log.DeliveryStatus = DeliveryStatus.Failed;
            log.ErrorMessage = ex.Message.Length > 2000 ? ex.Message[..2000] : ex.Message;
        }

        await logs.AddAsync(log, cancellationToken);
        await logs.SaveChangesAsync(CancellationToken.None);

        var message = log.DeliveryStatus != DeliveryStatus.Sent
            ? $"Test email failed: {log.ErrorMessage}"
            : emailSender.SavesToPickupFolder
                ? "Test email saved to the server's mail-pickup folder, NOT delivered: this server is in development mode. " +
                  "Configure SMTP to deliver real emails."
                : $"Test email sent to {log.Recipient}.";
        return new TestEmailResult(ToDto(log, null, false, DateTime.MinValue), message);
    }

    public async Task<ClientReminderResult> SendClientReminderAsync(int clientId, CancellationToken cancellationToken = default)
    {
        var client = await clients.Query().FirstOrDefaultAsync(c => c.Id == clientId, cancellationToken)
                     ?? throw NotFoundException.For("Client", clientId);

        var today = clock.Today;
        var expiringSoonDays = await settings.GetIntAsync(SettingKeys.ReminderExpiringSoonDays, cancellationToken);
        var due = client.AllServices()
            .Select(s => (Type: s.ServiceType, s.ExpiryDate, DaysRemaining: ServiceStatusCalculator.DaysRemaining(s.ExpiryDate, today),
                ShortName: NotificationTemplates.ShortName(s.ServiceType, s.OtherServiceName),
                LongName: NotificationTemplates.LongName(s.ServiceType, s.OtherServiceName)))
            .Where(s => s.DaysRemaining <= expiringSoonDays)
            .OrderBy(s => s.DaysRemaining)
            .ToList();
        if (due.Count == 0)
            throw new BusinessValidationException(
                $"Nothing to remind {client.ClientName} about: every service is valid for more than {expiringSoonDays} days.");

        // Which channels can reach the client: email (address + SMTP) and push (their own phones + Firebase).
        string? emailSkip = !emailSender.IsConfigured ? "email is not configured on the server"
            : string.IsNullOrWhiteSpace(client.EmailAddress) ? "the client has no email address"
            : null;
        var deviceTokens = await devices.Query()
            .Where(d => d.IsActive && d.ClientId == client.Id)
            .Select(d => d.Token)
            .ToListAsync(cancellationToken);
        string? pushSkip = !pushSender.IsConfigured ? "push notifications are not configured on the server"
            : deviceTokens.Count == 0 ? "the client has not turned on phone notifications"
            : null;
        if (emailSkip is not null && pushSkip is not null)
            throw new BusinessValidationException($"Cannot remind {client.ClientName}: {emailSkip}, and {pushSkip}.");

        var services = due.Select(s => (s.ShortName, s.LongName, s.ExpiryDate, s.DaysRemaining)).ToList();
        // One service: keep it on the log rows; several: the message lists them.
        var single = due.Count == 1 && due[0].Type != ServiceType.Other;
        var summary = Truncate(string.Join("; ", due.Select(s =>
            $"{s.ShortName} {NotificationTemplates.DescribeExpiry(s.DaysRemaining)} ({NotificationTemplates.FormatDate(s.ExpiryDate)})")), 1000);
        NotificationLog NewLog(NotificationChannel channel, string recipient, string title) => new()
        {
            NotificationType = NotificationType.Manual,
            NotificationChannel = channel,
            ClientId = client.Id,
            ServiceType = single ? due[0].Type : null,
            ExpiryDate = single ? due[0].ExpiryDate : null,
            Recipient = recipient,
            Title = Truncate(title, 200),
            Message = summary,
            AttemptCount = 1,
            LastAttemptAt = clock.UtcNow
        };

        var sentLogs = new List<NotificationLog>();
        var parts = new List<string>();

        // ---- email
        if (emailSkip is null)
        {
            var offerLink = pushSender.IsConfigured
                            && await settings.GetBoolAsync(SettingKeys.ClientPushEnabled, cancellationToken)
                            && deviceTokens.Count == 0; // already on their phone: no need to invite them
            var link = offerLink && !string.IsNullOrEmpty(client.PushLinkToken)
                ? ReminderService.PushLink(appOptions.Value, client.PushLinkToken)
                : null;
            var content = NotificationTemplates.ClientManualReminder(client.ClientName, services, link);
            var log = NewLog(NotificationChannel.ClientEmail, client.EmailAddress, content.Title);
            try
            {
                await emailSender.SendAsync(
                    new EmailMessage([client.EmailAddress], Truncate(content.Title, 250), content.Message, content.HtmlBody), cancellationToken);
                log.DeliveryStatus = DeliveryStatus.Sent;
                log.SentAt = clock.UtcNow;
                parts.Add(emailSender.SavesToPickupFolder
                    ? "Email saved to the server's mail-pickup folder, NOT delivered (development mode)."
                    : $"Email sent to {client.EmailAddress}.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Manual reminder email to client {ClientId} failed", client.Id);
                log.DeliveryStatus = DeliveryStatus.Failed;
                log.ErrorMessage = Truncate(ex.Message, 2000);
                parts.Add($"Email failed: {log.ErrorMessage}");
            }
            sentLogs.Add(log);
        }
        else
        {
            parts.Add($"No email: {emailSkip}.");
        }

        // ---- push to the client's own phones
        if (pushSkip is null)
        {
            var content = NotificationTemplates.ClientManualPush(services);
            var log = NewLog(NotificationChannel.ClientPush,
                deviceTokens.Count == 1 ? "1 device" : $"{deviceTokens.Count} devices", content.Title);
            try
            {
                var push = await pushSender.SendAsync(deviceTokens, new PushMessage(
                    content.Title,
                    content.Message,
                    Url: string.IsNullOrEmpty(client.PushLinkToken) ? "/" : $"/subscribe/{client.PushLinkToken}",
                    Tag: $"manual-{client.Id}",
                    Data: new Dictionary<string, string> { ["type"] = "reminder", ["clientId"] = client.Id.ToString() }),
                    cancellationToken);
                await DeactivateTokensAsync(push.InvalidTokens, cancellationToken);
                if (push.SuccessCount == 0)
                    throw new InvalidOperationException("No device accepted the push. " + string.Join(" | ", push.Errors));
                if (push.Errors.Count > 0)
                    log.ErrorMessage = Truncate(
                        $"Delivered to {push.SuccessCount} of {deviceTokens.Count} devices. " + string.Join(" | ", push.Errors), 2000);
                log.DeliveryStatus = DeliveryStatus.Sent;
                log.SentAt = clock.UtcNow;
                parts.Add(push.SuccessCount == 1 ? "Phone notification sent to 1 device." : $"Phone notification sent to {push.SuccessCount} devices.");
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Manual reminder push to client {ClientId} failed", client.Id);
                log.DeliveryStatus = DeliveryStatus.Failed;
                log.ErrorMessage = Truncate(ex.Message, 2000);
                parts.Add($"Phone notification failed: {log.ErrorMessage}");
            }
            sentLogs.Add(log);
        }
        else
        {
            parts.Add($"No phone notification: {pushSkip}.");
        }

        foreach (var log in sentLogs)
            await logs.AddAsync(log, cancellationToken);
        await logs.SaveChangesAsync(CancellationToken.None);
        logger.LogInformation("Manual reminder to client {ClientId}: {Outcome}", client.Id,
            string.Join(", ", sentLogs.Select(l => $"{l.NotificationChannel} {l.DeliveryStatus}")));

        return new ClientReminderResult(
            sentLogs.Select(l => ToDto(l, client.ClientName, false, DateTime.MinValue)).ToList(),
            string.Join(" ", parts));
    }

    private async Task DeactivateTokensAsync(IReadOnlyList<string> invalidTokens, CancellationToken cancellationToken)
    {
        if (invalidTokens.Count == 0)
            return;
        var tracked = await devices.Query().AsTracking()
            .Where(d => invalidTokens.Contains(d.Token) && d.IsActive)
            .ToListAsync(cancellationToken);
        foreach (var device in tracked)
            device.IsActive = false; // saved with the log rows
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";

    private DateTime ToUtc(DateOnly businessDate) =>
        TimeZoneInfo.ConvertTimeToUtc(businessDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), clock.TimeZone);

    internal static NotificationLogDto ToDto(NotificationLog n, string? clientName, bool clientDeleted, DateTime staleBeforeUtc) => new()
    {
        Id = n.Id,
        NotificationType = n.NotificationType,
        ClientId = n.ClientId,
        ClientName = clientName,
        ClientDeleted = clientDeleted,
        InquiryId = n.InquiryId,
        GreetingId = n.GreetingId,
        ServiceType = n.ServiceType,
        ExpiryDate = n.ExpiryDate,
        ReminderDays = n.ReminderDays,
        NotificationChannel = n.NotificationChannel,
        Recipient = n.Recipient,
        Title = n.Title,
        Message = n.Message,
        DeliveryStatus = n.DeliveryStatus,
        AttemptCount = n.AttemptCount,
        CreatedAt = n.CreatedAt,
        SentAt = n.SentAt,
        LastAttemptAt = n.LastAttemptAt,
        ErrorMessage = n.ErrorMessage,
        CanRetry = n.NotificationType == NotificationType.Reminder && !clientDeleted
                   && (n.DeliveryStatus == DeliveryStatus.Failed
                       || (n.DeliveryStatus == DeliveryStatus.Pending && (n.LastAttemptAt ?? n.CreatedAt) < staleBeforeUtc))
    };
}
