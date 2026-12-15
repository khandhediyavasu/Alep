using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.API.Services;

/// <summary>
/// The weekly inquiry summary to admins: open inquiries, follow-ups due this week, and confirmed
/// inquiries waiting to be converted. Sent by email and/or phone notification, as chosen in Settings.
/// </summary>
public interface IInquirySummaryService
{
    /// <summary>
    /// Builds and sends the summary on the inquiry channels turned on in Settings, logging one row per channel.
    /// <paramref name="manual"/>: "Send inquiry summary now" — fails with a reason when no channel can be used.
    /// </summary>
    Task<InquirySummaryResultDto> SendAsync(bool manual, CancellationToken cancellationToken = default);

    /// <summary>The figures and lists the summary would contain today.</summary>
    Task<InquirySummaryData> BuildAsync(CancellationToken cancellationToken = default);
}

public class InquirySummaryService(
    IInquiryRepository inquiries,
    INotificationLogRepository logs,
    IRepository<DeviceToken> devices,
    ISettingsService settings,
    IEmailSender emailSender,
    IPushSender pushSender,
    IClock clock,
    IOptions<AppOptions> appOptions,
    ILogger<InquirySummaryService> logger) : IInquirySummaryService
{
    /// <summary>One summary at a time in this process (the weekly job and "Send now").</summary>
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public async Task<InquirySummaryData> BuildAsync(CancellationToken cancellationToken = default)
    {
        var today = clock.Today;
        var weekEnd = today.AddDays(6);
        var weekAgoUtc = clock.UtcNow.AddDays(-7);
        var openStatuses = Enum.GetValues<InquiryStatus>().Where(Inquiry.IsOpen).ToArray();

        var open = await inquiries.Query()
            .Where(i => openStatuses.Contains(i.Status))
            .Select(i => new
            {
                i.Id, i.ClientName, i.ContactPerson, i.Area, i.PhoneNumber, i.Status, i.NextFollowUpDate,
                i.OtherServiceDetails, i.InquiryDate,
                Services = i.Services.Select(s => s.ServiceType).ToList(),
                LastRemark = i.Remarks.OrderByDescending(r => r.CreatedAt).ThenByDescending(r => r.Id)
                    .Select(r => r.Remark).FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var weekAgo = today.AddDays(-7);
        var newLastWeek = await inquiries.Query().CountAsync(i => i.InquiryDate > weekAgo, cancellationToken);
        var convertedLastWeek = await inquiries.Query()
            .CountAsync(i => i.ConvertedAt != null && i.ConvertedAt >= weekAgoUtc, cancellationToken);

        var items = open.Select(i => new InquirySummaryItem(
                i.Id, i.ClientName, i.ContactPerson, i.Area, i.PhoneNumber,
                i.Services.Order().Select(s => InquirySummaryTemplate.ServiceLabel(s, i.OtherServiceDetails)).ToList(),
                i.Status, i.NextFollowUpDate, i.LastRemark))
            .ToList();

        return new InquirySummaryData(
            today,
            OpenCount: items.Count,
            NewLastWeek: newLastWeek,
            ConvertedLastWeek: convertedLastWeek,
            OpenWithoutFollowUp: items.Count(i => i.NextFollowUpDate is null),
            FollowUps: items.Where(i => i.NextFollowUpDate <= weekEnd)
                .OrderBy(i => i.NextFollowUpDate).ThenBy(i => i.Id).ToList(),
            ReadyToConvert: items.Where(i => i.Status == InquiryStatus.Confirmed)
                .OrderBy(i => i.Id).ToList());
    }

    public async Task<InquirySummaryResultDto> SendAsync(bool manual, CancellationToken cancellationToken = default)
    {
        if (!await Gate.WaitAsync(TimeSpan.FromMinutes(1), cancellationToken))
            throw new ConflictException("The inquiry summary is already being sent. Try again in a minute.");

        try
        {
            return await SendCoreAsync(manual, cancellationToken);
        }
        finally
        {
            Gate.Release();
        }
    }

    private async Task<InquirySummaryResultDto> SendCoreAsync(bool manual, CancellationToken cancellationToken)
    {
        // Which channels can be used, and why not.
        var skipped = new List<string>();
        IReadOnlyList<string> recipients = [];
        if (!await settings.GetBoolAsync(SettingKeys.InquiryEmailEnabled, cancellationToken))
            skipped.Add("Email: turned off in Settings");
        else if (!emailSender.IsConfigured)
            skipped.Add("Email: not set up on the server");
        else if ((recipients = ReminderService.ParseEmailList(
                     await settings.GetStringAsync(SettingKeys.AdminEmailRecipients, cancellationToken))).Count == 0)
            skipped.Add("Email: no admin email addresses in Settings");

        List<string> tokens = [];
        if (!await settings.GetBoolAsync(SettingKeys.InquiryPushEnabled, cancellationToken))
            skipped.Add("Phone notification: turned off in Settings");
        else if (!pushSender.IsConfigured)
            skipped.Add("Phone notification: not set up on the server");
        else if ((tokens = await devices.Query()
                     .Where(d => d.IsActive && d.ClientId == null && (d.User == null || d.User.IsActive))
                     .Select(d => d.Token)
                     .ToListAsync(cancellationToken)).Count == 0)
            skipped.Add("Phone notification: no admin devices turned on");

        var useEmail = recipients.Count > 0;
        var usePush = tokens.Count > 0;
        if (!useEmail && !usePush)
        {
            if (manual)
                throw new BusinessValidationException(
                    "Cannot send the inquiry summary. " + string.Join("; ", skipped) + ".");
            return new InquirySummaryResultDto { ChannelsSkipped = skipped, Message = "No channel is available: " + string.Join("; ", skipped) + "." };
        }

        var data = await BuildAsync(cancellationToken);
        if (data.IsEmpty)
            return new InquirySummaryResultDto
            {
                NothingToReport = true,
                ChannelsSkipped = skipped,
                Message = "Nothing to report: there are no open inquiries and none came in or were converted in the last 7 days."
            };

        var headline = InquirySummaryTemplate.Headline(data);
        var used = new List<string>();
        int sent = 0, failed = 0;

        if (useEmail)
        {
            used.Add("Email");
            var content = InquirySummaryTemplate.Email(data, appOptions.Value.PublicUrl);
            var ok = await DeliverAsync(NotificationChannel.Email, string.Join(", ", recipients), content.Title, headline,
                () => emailSender.SendAsync(new EmailMessage(recipients, Truncate(content.Title, 250), content.Message, content.HtmlBody),
                    cancellationToken), cancellationToken);
            if (ok) sent++; else failed++;
        }

        if (usePush)
        {
            used.Add("Phone notification");
            var content = InquirySummaryTemplate.Push(data);
            var ok = await DeliverAsync(NotificationChannel.Push, $"{tokens.Count} admin device{(tokens.Count == 1 ? "" : "s")}",
                content.Title, headline, async () =>
                {
                    var push = await pushSender.SendAsync(tokens, new PushMessage(
                        content.Title, content.Message,
                        Url: data.FollowUps.Count > 0 ? "/inquiries?followUpDue=true" : "/inquiries",
                        Tag: "inquiry-summary",
                        Data: new Dictionary<string, string> { ["type"] = "inquiry-summary" }), cancellationToken);
                    await DeactivateTokensAsync(push.InvalidTokens, cancellationToken);
                    if (push.SuccessCount == 0)
                        throw new InvalidOperationException("No device accepted the notification. " + string.Join(" | ", push.Errors));
                }, cancellationToken);
            if (ok) sent++; else failed++;
        }

        var message = failed == 0
            ? $"Inquiry summary sent ({string.Join(" and ", used).ToLowerInvariant()}): {headline}."
            : sent == 0
                ? "The inquiry summary could not be sent. See Notification History for the error."
                : $"Inquiry summary partly sent: {sent} sent, {failed} failed. See Notification History.";
        if (useEmail && failed == 0 && emailSender.SavesToPickupFolder)
            message += " (Email is in test mode: saved on the server, not delivered.)";

        logger.LogInformation("Inquiry summary ({Trigger}): {Sent} sent, {Failed} failed. {Headline}",
            manual ? "manual" : "weekly", sent, failed, headline);

        return new InquirySummaryResultDto
        {
            Sent = sent,
            Failed = failed,
            ChannelsUsed = used,
            ChannelsSkipped = skipped,
            Headline = headline,
            Message = message
        };
    }

    /// <summary>Logs the attempt as Pending, sends, then records Sent or Failed.</summary>
    private async Task<bool> DeliverAsync(NotificationChannel channel, string recipient, string title, string message,
        Func<Task> send, CancellationToken cancellationToken)
    {
        var log = new NotificationLog
        {
            NotificationType = NotificationType.InquirySummary,
            NotificationChannel = channel,
            Recipient = Truncate(recipient, 500),
            Title = Truncate(title, 200),
            Message = Truncate(message, 1000),
            DeliveryStatus = DeliveryStatus.Pending,
            AttemptCount = 1,
            LastAttemptAt = clock.UtcNow
        };
        await logs.AddAsync(log, cancellationToken);
        await logs.SaveChangesAsync(cancellationToken);

        try
        {
            await send();
            log.DeliveryStatus = DeliveryStatus.Sent;
            log.SentAt = clock.UtcNow;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Inquiry summary by {Channel} failed", channel);
            log.DeliveryStatus = DeliveryStatus.Failed;
            log.ErrorMessage = Truncate(ex.Message, 2000);
        }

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
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
