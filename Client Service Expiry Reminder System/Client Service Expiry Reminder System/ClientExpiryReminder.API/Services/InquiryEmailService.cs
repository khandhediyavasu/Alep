using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services.Notifications;

namespace ClientExpiryReminder.API.Services;

/// <summary>Outcome of a thank-you email. <see cref="Message"/> is empty when nothing was tried (no email address).</summary>
public sealed record InquiryEmailResult(bool Sent, string Message, InquiryDto Inquiry);

/// <summary>The thank-you letter (documents required) emailed to the person who made an inquiry.</summary>
public interface IInquiryEmailService
{
    /// <summary>
    /// <paramref name="manual"/> false: the automatic send after a new inquiry is saved. It never throws for
    /// delivery problems (the inquiry is already saved) and is skipped once the letter has been sent.
    /// <paramref name="manual"/> true: "Send thank-you email" on the inquiry page. Always sends, and fails with
    /// the reason when it cannot.
    /// </summary>
    Task<InquiryEmailResult> SendThankYouAsync(int inquiryId, bool manual, CancellationToken cancellationToken = default);
}

public class InquiryEmailService(
    IInquiryRepository inquiries,
    INotificationLogRepository logs,
    IEmailSender emailSender,
    IClock clock,
    ILogger<InquiryEmailService> logger) : IInquiryEmailService
{
    public async Task<InquiryEmailResult> SendThankYouAsync(int inquiryId, bool manual, CancellationToken cancellationToken = default)
    {
        var inquiry = await inquiries.GetForUpdateAsync(inquiryId, cancellationToken)
                      ?? throw NotFoundException.For("Inquiry", inquiryId);
        var email = inquiry.EmailAddress;

        if (string.IsNullOrWhiteSpace(email))
            return manual
                ? throw new BusinessValidationException("This inquiry has no email address. Add one with Edit first.")
                : Result(false, "");

        if (!manual && inquiry.ThankYouEmailSentAt is not null)
            return Result(false, "");

        if (!emailSender.IsConfigured)
            return manual
                ? throw new BusinessValidationException("Email is not set up on the server.")
                : Result(false, "The thank-you email was not sent: email is not set up on the server.");

        var content = InquiryThankYouTemplate.Build(inquiry);
        var log = new NotificationLog
        {
            NotificationType = NotificationType.InquiryThankYou,
            NotificationChannel = NotificationChannel.ClientEmail,
            InquiryId = inquiry.Id,
            Recipient = email,
            Title = Truncate(content.Title, 200),
            Message = Truncate($"Thank-you letter to {inquiry.ClientName} ({Inquiry.FormatNumber(inquiry.Id)}) with the documents required.", 1000),
            DeliveryStatus = DeliveryStatus.Pending,
            AttemptCount = 1,
            LastAttemptAt = clock.UtcNow
        };
        await logs.AddAsync(log, cancellationToken);
        await logs.SaveChangesAsync(cancellationToken);

        try
        {
            await emailSender.SendAsync(new EmailMessage([email], content.Title, content.Message, content.HtmlBody, IncludeFooter: false),
                cancellationToken);
            log.DeliveryStatus = DeliveryStatus.Sent;
            log.SentAt = clock.UtcNow;
            inquiry.ThankYouEmailSentAt = clock.UtcNow;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Thank-you email for inquiry {InquiryId} to {Email} failed", inquiry.Id, email);
            log.DeliveryStatus = DeliveryStatus.Failed;
            log.ErrorMessage = Truncate(ex.Message, 2000);
        }

        await logs.SaveChangesAsync(CancellationToken.None);

        if (log.DeliveryStatus != DeliveryStatus.Sent)
            return manual
                ? throw new BusinessValidationException($"Email failed: {log.ErrorMessage}")
                : Result(false, $"The thank-you email to {email} could not be sent: {log.ErrorMessage} " +
                                "Use \"Send thank-you email\" on the inquiry page to try again.");

        logger.LogInformation("Thank-you email for inquiry {InquiryId} sent to {Email} ({Trigger})",
            inquiry.Id, email, manual ? "manual" : "new inquiry");
        var message = $"Thank-you email sent to {email}.";
        if (emailSender.SavesToPickupFolder)
            message += " (Email is in test mode: saved on the server, not delivered.)";
        return Result(true, message);

        InquiryEmailResult Result(bool sent, string text) => new(sent, text, InquiryMapper.ToDto(inquiry, clock.Today));
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}
