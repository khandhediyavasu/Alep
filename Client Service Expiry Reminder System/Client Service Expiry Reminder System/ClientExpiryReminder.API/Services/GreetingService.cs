using ClientExpiryReminder.API.BackgroundJobs;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.API.Services;

/// <summary>The Greetings page: write festival emails, preview them, and queue them for clients and inquiries.</summary>
public interface IGreetingService
{
    Task<IReadOnlyList<GreetingDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<GreetingDto> GetAsync(int id, CancellationToken cancellationToken = default);
    Task<GreetingDto> CreateAsync(GreetingSaveRequest request, CancellationToken cancellationToken = default);
    Task<GreetingDto> UpdateAsync(int id, GreetingSaveRequest request, CancellationToken cancellationToken = default);

    /// <summary>Soft delete: the history keeps its emails.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>The finished email for a sample client. Nothing is saved or sent.</summary>
    GreetingPreviewDto Preview(GreetingSaveRequest request);

    Task<IReadOnlyList<GreetingRecipientDto>> GetRecipientsAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues the greeting for the chosen clients and inquiries. It goes to exactly those, also when they got it
    /// before (the page shows who did). Clients no longer active and inquiries no longer open are refused.
    /// </summary>
    Task<GreetingSendResultDto> SendAsync(int id, GreetingSendRequest request, CancellationToken cancellationToken = default);

    /// <summary>Sends one test email straight away. It does not count as sent to anyone.</summary>
    Task<string> SendTestAsync(int id, string emailAddress, CancellationToken cancellationToken = default);
}

public class GreetingService(
    IGreetingRepository greetings,
    INotificationLogRepository logs,
    ISettingsService settings,
    IEmailSender emailSender,
    IOptions<CompanyOptions> company,
    GreetingQueueSignal signal,
    IClock clock,
    ILogger<GreetingService> logger) : IGreetingService
{
    private const string SampleClient = "ABC Industries";

    public async Task<IReadOnlyList<GreetingDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var runTime = await GetRunTimeAsync(cancellationToken);
        var lastSent = await greetings.GetLastSentAsync(cancellationToken);
        var items = await greetings.Query().ToListAsync(cancellationToken);
        return items
            .Select(g => ToDto(g, runTime, lastSent))
            .OrderBy(g => g.NextDate ?? DateOnly.MaxValue).ThenBy(g => g.Name)
            .ToList();
    }

    public async Task<GreetingDto> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var greeting = await greetings.Query().FirstOrDefaultAsync(g => g.Id == id, cancellationToken)
                       ?? throw NotFoundException.For("Greeting", id);
        return await ToDtoAsync(greeting, cancellationToken);
    }

    public async Task<GreetingDto> CreateAsync(GreetingSaveRequest request, CancellationToken cancellationToken = default)
    {
        var greeting = new Greeting();
        await ApplyAsync(greeting, request, cancellationToken);
        await greetings.AddAsync(greeting, cancellationToken);
        await greetings.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Greeting {GreetingId} '{Name}' created (automatic: {AutoSend})", greeting.Id, greeting.Name, greeting.AutoSend);
        return await ToDtoAsync(greeting, cancellationToken);
    }

    public async Task<GreetingDto> UpdateAsync(int id, GreetingSaveRequest request, CancellationToken cancellationToken = default)
    {
        var greeting = await greetings.GetForUpdateAsync(id, cancellationToken) ?? throw NotFoundException.For("Greeting", id);
        await ApplyAsync(greeting, request, cancellationToken);
        await greetings.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Greeting {GreetingId} '{Name}' updated (automatic: {AutoSend})", greeting.Id, greeting.Name, greeting.AutoSend);
        return await ToDtoAsync(greeting, cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var greeting = await greetings.GetForUpdateAsync(id, cancellationToken) ?? throw NotFoundException.For("Greeting", id);
        greeting.IsActive = false;
        await greetings.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Greeting {GreetingId} '{Name}' deleted", greeting.Id, greeting.Name);
    }

    public GreetingPreviewDto Preview(GreetingSaveRequest request)
    {
        var greeting = new Greeting();
        Copy(request, greeting);
        var content = GreetingTemplate.Build(greeting, SampleClient, clock.Today);
        return new GreetingPreviewDto(content.Title, EmailLayout.WrapHtml(content.HtmlBody, content.Message, company.Value, hasLogo: true));
    }

    public async Task<IReadOnlyList<GreetingRecipientDto>> GetRecipientsAsync(int id, CancellationToken cancellationToken = default)
    {
        if (!await greetings.AnyAsync(g => g.Id == id, cancellationToken))
            throw NotFoundException.For("Greeting", id);

        var recipients = await greetings.GetRecipientsAsync(cancellationToken);
        var recent = await greetings.GetRecentLogsAsync(id, SameOccasionSince(clock), cancellationToken);
        return recipients.Select(r =>
        {
            var log = r.LatestIn(recent);
            return new GreetingRecipientDto
            {
                ClientId = r.ClientId,
                InquiryId = r.InquiryId,
                Name = r.Name,
                Area = r.Area,
                EmailAddress = r.EmailAddress,
                SameEmailAs = r.SameEmailAs,
                Status = log?.DeliveryStatus,
                StatusAt = log?.SentAt ?? log?.LastAttemptAt ?? log?.CreatedAt,
                ErrorMessage = log?.ErrorMessage
            };
        }).ToList();
    }

    public async Task<GreetingSendResultDto> SendAsync(int id, GreetingSendRequest request, CancellationToken cancellationToken = default)
    {
        var greeting = await greetings.Query().FirstOrDefaultAsync(g => g.Id == id, cancellationToken)
                       ?? throw NotFoundException.For("Greeting", id);
        EnsureEmailConfigured();

        var clientIds = request.ClientIds.ToHashSet();
        var inquiryIds = request.InquiryIds.ToHashSet();
        var chosen = (await greetings.GetRecipientsAsync(cancellationToken))
            .Where(r => r.ClientId is { } clientId ? clientIds.Contains(clientId) : inquiryIds.Contains(r.InquiryId!.Value))
            .ToList();
        if (chosen.Count != clientIds.Count + inquiryIds.Count)
            throw new BusinessValidationException("Some of the people you chose can no longer get this greeting: " +
                "the client is not active, the inquiry is closed, or there is no email address. Reload the page and choose again.");

        // Still waiting from an earlier click: don't queue the same person twice.
        var recent = await greetings.GetRecentLogsAsync(id, SameOccasionSince(clock), cancellationToken);
        if (chosen.Any(r => r.LatestIn(recent)?.DeliveryStatus == DeliveryStatus.Pending))
            throw new ConflictException("This greeting is already being sent to some of these people. Wait until it has finished.");

        foreach (var recipient in chosen)
            await logs.AddAsync(NewQueuedLog(greeting, recipient, clock.Today), cancellationToken);
        await logs.SaveChangesAsync(cancellationToken);
        signal.Wake();

        logger.LogInformation("Greeting {GreetingId} '{Name}' queued by hand for {Clients} client(s) and {Inquiries} inquiry(ies)",
            greeting.Id, greeting.Name, clientIds.Count, inquiryIds.Count);
        return new GreetingSendResultDto(chosen.Count, emailSender.SavesToPickupFolder);
    }

    public async Task<string> SendTestAsync(int id, string emailAddress, CancellationToken cancellationToken = default)
    {
        var greeting = await greetings.Query().FirstOrDefaultAsync(g => g.Id == id, cancellationToken)
                       ?? throw NotFoundException.For("Greeting", id);
        EnsureEmailConfigured();

        var to = emailAddress.Trim();
        var content = GreetingTemplate.Build(greeting, SampleClient, clock.Today);
        var log = new NotificationLog
        {
            NotificationType = NotificationType.Test,
            NotificationChannel = NotificationChannel.Email,
            Recipient = to,
            Title = Truncate($"Test: {content.Title}", 200),
            Message = Truncate($"Test of the \"{greeting.Name}\" greeting.", 1000),
            AttemptCount = 1,
            LastAttemptAt = clock.UtcNow
        };
        try
        {
            await emailSender.SendAsync(new EmailMessage([to], content.Title, content.Message, content.HtmlBody), cancellationToken);
            log.DeliveryStatus = DeliveryStatus.Sent;
            log.SentAt = clock.UtcNow;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Test of greeting {GreetingId} failed", id);
            log.DeliveryStatus = DeliveryStatus.Failed;
            log.ErrorMessage = Truncate(ex.Message, 2000);
        }
        await logs.AddAsync(log, cancellationToken);
        await logs.SaveChangesAsync(CancellationToken.None);

        if (log.DeliveryStatus != DeliveryStatus.Sent)
            throw new BusinessValidationException($"Test email failed: {log.ErrorMessage}");
        return emailSender.SavesToPickupFolder
            ? "Test email saved on the server, not delivered (email is in test mode)."
            : $"Test email sent to {to}.";
    }

    /// <summary>Emails since this moment belong to the same occasion.</summary>
    internal static DateTime SameOccasionSince(IClock clock) => clock.UtcNow.AddDays(-GreetingSchedule.SameOccasionDays);

    /// <summary>A waiting email. The final text is built again when it is sent.</summary>
    internal static NotificationLog NewQueuedLog(Greeting greeting, GreetingRecipient recipient, DateOnly today)
    {
        var content = GreetingTemplate.Build(greeting, recipient.Name, today);
        var inquiry = recipient.InquiryId is { } inquiryId ? $" to {recipient.Name} ({Inquiry.FormatNumber(inquiryId)})" : string.Empty;
        return new NotificationLog
        {
            NotificationType = NotificationType.Greeting,
            NotificationChannel = NotificationChannel.ClientEmail,
            GreetingId = greeting.Id,
            ClientId = recipient.ClientId,
            InquiryId = recipient.InquiryId,
            Recipient = recipient.EmailAddress,
            Title = Truncate(content.Title, 200),
            Message = Truncate($"{greeting.Name} greeting{inquiry}", 1000),
            DeliveryStatus = DeliveryStatus.Pending
        };
    }

    internal static string Truncate(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";

    private void EnsureEmailConfigured()
    {
        if (!emailSender.IsConfigured)
            throw new BusinessValidationException("Email is not set up on the server.");
    }

    private async Task ApplyAsync(Greeting greeting, GreetingSaveRequest request, CancellationToken cancellationToken)
    {
        if (request.AutoSend && GreetingSchedule.NextDate(request.GreetingDate, request.RepeatsYearly, clock.Today) is null)
            throw BusinessValidationException.ForField("greetingDate",
                "This date has passed. Choose a new date, or turn automatic sending off.");

        var name = request.Name.Trim();
        if (await greetings.AnyAsync(g => g.Name == name && g.Id != greeting.Id, cancellationToken))
            throw BusinessValidationException.ForField("name", "There is already a greeting with this name.");

        Copy(request, greeting);
    }

    private static void Copy(GreetingSaveRequest request, Greeting greeting)
    {
        greeting.Name = request.Name.Trim();
        greeting.Subject = OneLine(request.Subject);
        greeting.Heading = OneLine(request.Heading);
        greeting.Message = request.Message.Replace("\r\n", "\n").Trim();
        greeting.Theme = request.Theme;
        greeting.GreetingDate = request.GreetingDate;
        greeting.RepeatsYearly = request.RepeatsYearly && request.GreetingDate is not null;
        greeting.AutoSend = request.AutoSend;
    }

    /// <summary>Subjects and headings are single lines, whatever was pasted.</summary>
    private static string OneLine(string text) =>
        string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private async Task<string> GetRunTimeAsync(CancellationToken cancellationToken) =>
        (await GreetingDeliveryService.GetRunTimeAsync(settings, cancellationToken)).ToString("HH:mm");

    private async Task<GreetingDto> ToDtoAsync(Greeting greeting, CancellationToken cancellationToken) =>
        ToDto(greeting, await GetRunTimeAsync(cancellationToken), await greetings.GetLastSentAsync(cancellationToken));

    private GreetingDto ToDto(Greeting g, string runTime, IReadOnlyDictionary<int, DateTime> lastSent) => new()
    {
        Id = g.Id,
        Name = g.Name,
        Subject = g.Subject,
        Heading = g.Heading,
        Message = g.Message,
        Theme = g.Theme,
        GreetingDate = g.GreetingDate,
        RepeatsYearly = g.RepeatsYearly,
        AutoSend = g.AutoSend,
        NextDate = GreetingSchedule.NextDate(g.GreetingDate, g.RepeatsYearly, clock.Today),
        RunTime = runTime,
        LastSentAt = lastSent.TryGetValue(g.Id, out var sentAt) ? sentAt : null
    };
}
