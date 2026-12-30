using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClientExpiryReminder.Tests.Services;

/// <summary>The thank-you letter emailed to inquirers: automatic once on a new inquiry, and by hand from the inquiry page.</summary>
public class InquiryEmailServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 18);

    private readonly InMemoryAppDbContext _db = InMemoryAppDbContext.Create();
    private readonly FakeEmailSender _email = new();
    private readonly InquiryEmailService _service;

    public InquiryEmailServiceTests()
    {
        _service = new InquiryEmailService(new InquiryRepository(_db), new NotificationLogRepository(_db), _email,
            new FixedClock(Today), NullLogger<InquiryEmailService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private async Task<Inquiry> AddInquiryAsync(string? email = "owner@abc.example", string? contactPerson = null)
    {
        var inquiry = new Inquiry
        {
            ClientName = "ABC Industries", ContactPerson = contactPerson, Area = "GIDC Vatva", PhoneNumber = "9876543210",
            EmailAddress = email, InquiryDate = Today,
            Services = [new InquiryRequestedService { ServiceType = InquiryServiceType.CTE }]
        };
        _db.Inquiries.Add(inquiry);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return inquiry;
    }

    [Fact]
    public async Task NewInquiry_SendsTheLetterOnce_AndLogsIt()
    {
        var inquiry = await AddInquiryAsync();

        var result = await _service.SendThankYouAsync(inquiry.Id, manual: false);

        Assert.True(result.Sent);
        Assert.Equal("Thank-you email sent to owner@abc.example.", result.Message);
        Assert.NotNull(result.Inquiry.ThankYouEmailSentAt);
        var mail = Assert.Single(_email.Sent);
        Assert.Equal(["owner@abc.example"], mail.To);
        Assert.Equal(InquiryThankYouTemplate.Subject, mail.Subject);
        Assert.StartsWith("Dear Sir/Madam,", mail.TextBody);
        Assert.Contains("13. Email ID and Mobile Number for Registration", mail.TextBody);
        Assert.Contains("Zalak Savaliya", mail.HtmlBody);
        Assert.EndsWith("Zalak Savaliya", mail.TextBody); // the contact details come from the shared footer

        var log = Assert.Single(_db.NotificationLogs);
        Assert.Equal(NotificationType.InquiryThankYou, log.NotificationType);
        Assert.Equal(NotificationChannel.ClientEmail, log.NotificationChannel);
        Assert.Equal(inquiry.Id, log.InquiryId);
        Assert.Equal(DeliveryStatus.Sent, log.DeliveryStatus);
        Assert.NotNull((await _db.Inquiries.SingleAsync()).ThankYouEmailSentAt);

        // The automatic send never repeats.
        var again = await _service.SendThankYouAsync(inquiry.Id, manual: false);
        Assert.False(again.Sent);
        Assert.Single(_email.Sent);
    }

    [Fact]
    public async Task Manual_SendsAgainEvenWhenAlreadySent()
    {
        var inquiry = await AddInquiryAsync(contactPerson: "Mr. Shah");
        await _service.SendThankYouAsync(inquiry.Id, manual: false);

        var result = await _service.SendThankYouAsync(inquiry.Id, manual: true);

        Assert.True(result.Sent);
        Assert.Equal(2, _email.Sent.Count);
        Assert.StartsWith("Dear Mr. Shah,", _email.Sent[1].TextBody);
        Assert.Equal(2, await _db.NotificationLogs.CountAsync());
    }

    [Fact]
    public async Task NoEmailAddress_AutomaticDoesNothing_ManualExplains()
    {
        var inquiry = await AddInquiryAsync(email: null);

        var result = await _service.SendThankYouAsync(inquiry.Id, manual: false);
        Assert.False(result.Sent);
        Assert.Equal("", result.Message);

        var ex = await Assert.ThrowsAsync<BusinessValidationException>(() => _service.SendThankYouAsync(inquiry.Id, manual: true));
        Assert.Contains("no email address", ex.Message);
        Assert.Empty(_email.Sent);
        Assert.Empty(_db.NotificationLogs);
    }

    [Fact]
    public async Task Failure_AutomaticReportsAndLogs_InquiryStaysUnsent()
    {
        var inquiry = await AddInquiryAsync();
        _email.FailWith = "SMTP down";

        var result = await _service.SendThankYouAsync(inquiry.Id, manual: false);

        Assert.False(result.Sent);
        Assert.Contains("could not be sent: SMTP down", result.Message);
        Assert.Null(result.Inquiry.ThankYouEmailSentAt);
        var log = Assert.Single(_db.NotificationLogs);
        Assert.Equal(DeliveryStatus.Failed, log.DeliveryStatus);
        Assert.Equal("SMTP down", log.ErrorMessage);

        var ex = await Assert.ThrowsAsync<BusinessValidationException>(() => _service.SendThankYouAsync(inquiry.Id, manual: true));
        Assert.Equal("Email failed: SMTP down", ex.Message);
    }

    [Fact]
    public async Task EmailNotConfigured_AutomaticSaysSo_NothingLogged()
    {
        var inquiry = await AddInquiryAsync();
        _email.IsConfigured = false;

        var result = await _service.SendThankYouAsync(inquiry.Id, manual: false);

        Assert.False(result.Sent);
        Assert.Contains("not set up", result.Message);
        Assert.Empty(_db.NotificationLogs);
        await Assert.ThrowsAsync<BusinessValidationException>(() => _service.SendThankYouAsync(inquiry.Id, manual: true));
    }
}
