using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services.Notifications;
using Microsoft.EntityFrameworkCore;

namespace ClientExpiryReminder.API.Services;

/// <summary>The background half of greetings: queues the ones due today and sends what is waiting.</summary>
public interface IGreetingDeliveryService
{
    /// <summary>Queues every automatic greeting due now. Returns the number of emails queued.</summary>
    Task<int> QueueDueAsync(CancellationToken cancellationToken = default);

    /// <summary>Sends one waiting email; false when nothing is waiting. Delivery problems are recorded, not thrown.</summary>
    Task<bool> SendNextAsync(CancellationToken cancellationToken = default);

    /// <summary>Marks emails failed whose sending was cut off by a restart, so they don't stay "Pending" for ever.</summary>
    Task CloseInterruptedAsync(CancellationToken cancellationToken = default);
}

public class GreetingDeliveryService(
    IGreetingRepository greetings,
    INotificationLogRepository logs,
    ISettingsService settings,
    IEmailSender emailSender,
    IClock clock,
    ILogger<GreetingDeliveryService> logger) : IGreetingDeliveryService
{
    public async Task<int> QueueDueAsync(CancellationToken cancellationToken = default)
    {
        var candidates = await greetings.ListAsync(g => g.AutoSend, cancellationToken);
        if (candidates.Count == 0)
            return 0;

        var runTime = await GetRunTimeAsync(settings, cancellationToken);
        var localNow = clock.LocalNow;
        var due = candidates
            .Where(g => GreetingSchedule.IsDue(localNow, runTime, g.GreetingDate, g.RepeatsYearly, g.LastAutoSentOn))
            .ToList();
        if (due.Count == 0)
            return 0;

        if (!emailSender.IsConfigured)
        {
            logger.LogWarning("{Count} greeting(s) are due today but email is not set up on the server", due.Count);
            return 0;
        }

        // One email per address, also when a client has an inquiry too.
        var everyone = (await greetings.GetRecipientsAsync(cancellationToken)).Where(r => r.SameEmailAs is null).ToList();
        var queued = 0;
        foreach (var item in due)
        {
            var greeting = await greetings.GetForUpdateAsync(item.Id, cancellationToken);
            if (greeting is null)
                continue;

            // Anyone who already has it, or is about to, is left out.
            var recent = await greetings.GetRecentLogsAsync(greeting.Id, GreetingService.SameOccasionSince(clock), cancellationToken);
            var recipients = everyone
                .Where(r => r.LatestIn(recent)?.DeliveryStatus is null or DeliveryStatus.Failed)
                .ToList();

            foreach (var recipient in recipients)
                await logs.AddAsync(GreetingService.NewQueuedLog(greeting, recipient, clock.Today), cancellationToken);
            greeting.LastAutoSentOn = DateOnly.FromDateTime(localNow);

            // Saved together: if another server queued today's greeting first, nothing is added here.
            await greetings.SaveChangesAsync(cancellationToken);
            queued += recipients.Count;
            logger.LogInformation("Greeting {GreetingId} '{Name}' is due today: queued for {Clients} client(s) and {Inquiries} inquiry(ies), {Skipped} already had it",
                greeting.Id, greeting.Name, recipients.Count(r => r.ClientId is not null), recipients.Count(r => r.InquiryId is not null),
                everyone.Count - recipients.Count);
        }
        return queued;
    }

    public async Task<bool> SendNextAsync(CancellationToken cancellationToken = default)
    {
        var log = await greetings.ClaimNextQueuedAsync(clock.UtcNow, cancellationToken);
        if (log is null)
            return false;

        try
        {
            var greeting = await greetings.Query().FirstOrDefaultAsync(g => g.Id == log.GreetingId, cancellationToken);
            if (greeting is null)
                throw new InvalidOperationException("The greeting was deleted before this email was sent.");
            var recipient = await greetings.FindRecipientAsync(log, cancellationToken)
                            ?? throw new InvalidOperationException(log.InquiryId is null
                                ? "The client is no longer active or has no email address."
                                : "The inquiry is no longer open or has no email address.");

            var content = GreetingTemplate.Build(greeting, recipient.Name, clock.Today);
            log.Recipient = recipient.EmailAddress;
            log.Title = GreetingService.Truncate(content.Title, 200);
            await emailSender.SendAsync(new EmailMessage([recipient.EmailAddress], content.Title, content.Message, content.HtmlBody), cancellationToken);
            log.DeliveryStatus = DeliveryStatus.Sent;
            log.SentAt = clock.UtcNow;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Greeting email {NotificationId} (client {ClientId}, inquiry {InquiryId}) failed", log.Id, log.ClientId, log.InquiryId);
            log.DeliveryStatus = DeliveryStatus.Failed;
            log.ErrorMessage = GreetingService.Truncate(ex.Message, 2000);
        }

        await logs.SaveChangesAsync(CancellationToken.None);
        return true;
    }

    public async Task CloseInterruptedAsync(CancellationToken cancellationToken = default)
    {
        var interrupted = await greetings.GetInterruptedAsync(clock.UtcNow - ReminderSchedule.StalePendingAfter, cancellationToken);
        if (interrupted.Count == 0)
            return;

        foreach (var log in interrupted)
        {
            log.DeliveryStatus = DeliveryStatus.Failed;
            log.ErrorMessage = "The server stopped while sending this email. It may or may not have arrived.";
        }
        await logs.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Greetings go out at the same time of day as reminders.</summary>
    internal static async Task<TimeOnly> GetRunTimeAsync(ISettingsService settings, CancellationToken cancellationToken) =>
        ReminderSchedule.TryParseRunTime(await settings.GetStringAsync(SettingKeys.ReminderRunTime, cancellationToken), out var parsed)
            ? parsed
            : ReminderSchedule.DefaultRunTime;
}
