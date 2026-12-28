using ClientExpiryReminder.API.BackgroundJobs;
using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.Tests.Services;

/// <summary>The in-memory provider has no ExecuteUpdate, so the claim is a normal save here.</summary>
public sealed class InMemoryGreetingRepository(AppDbContext db) : GreetingRepository(db)
{
    protected override async Task<bool> TryStartAsync(long id, DateTime nowUtc, CancellationToken cancellationToken)
    {
        var log = await Queued().SingleAsync(n => n.Id == id, cancellationToken);
        log.AttemptCount = 1;
        log.LastAttemptAt = nowUtc;
        await Db.SaveChangesAsync(cancellationToken);
        return true;
    }
}

public class GreetingServiceTests : IDisposable
{
    private static readonly DateOnly NewYearsEve = new(2026, 12, 31);
    private static readonly DateOnly NewYearsDay = new(2027, 1, 1);

    private readonly InMemoryAppDbContext _db =
        InMemoryAppDbContext.Create(new FixedTimeProvider(new DateTimeOffset(2026, 12, 31, 4, 0, 0, TimeSpan.Zero)));
    private readonly MovableClock _clock = new(NewYearsEve);
    private readonly FakeEmailSender _email = new();
    private readonly GreetingService _service;
    private readonly GreetingDeliveryService _delivery;
    private readonly int _greetingId;

    public GreetingServiceTests()
    {
        var greetings = new InMemoryGreetingRepository(_db);
        var logs = new NotificationLogRepository(_db);
        var settings = new SettingsService(new Repository<ApplicationSetting>(_db), new MemoryCache(new MemoryCacheOptions()));
        _service = new GreetingService(greetings, logs, settings, _email, Options.Create(new CompanyOptions()),
            new GreetingQueueSignal(), _clock, NullLogger<GreetingService>.Instance);
        _delivery = new GreetingDeliveryService(greetings, logs, settings, _email, _clock, NullLogger<GreetingDeliveryService>.Instance);

        _db.Clients.AddRange(
            NewClient("Active One"),
            NewClient("Active Two"),
            NewClient("On Hold", ClientAccountStatus.OnHold),
            NewClient("Inactive", ClientAccountStatus.Inactive),
            NewClient("Enquiry", ClientAccountStatus.Enquiry),
            NewClient("Deleted", isActive: false));
        var greeting = GreetingTemplate.NewYear(NewYearsEve);
        greeting.AutoSend = true;
        _db.Greetings.Add(greeting);
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
        _greetingId = greeting.Id;
    }

    public void Dispose() => _db.Dispose();

    private static Client NewClient(string name, ClientAccountStatus status = ClientAccountStatus.Active, bool isActive = true) => new()
    {
        ClientName = name, Area = "GIDC", PhoneNumber = "9000000001",
        EmailAddress = $"{name.Replace(" ", ".").ToLowerInvariant()}@example.com", AccountStatus = status, IsActive = isActive
    };

    private int ClientId(string name) => _db.Clients.IgnoreQueryFilters().Single(c => c.ClientName == name).Id;

    private static GreetingSendRequest ToClients(params int[] ids) => new() { ClientIds = [.. ids] };

    private static GreetingSendRequest ToInquiries(params int[] ids) => new() { InquiryIds = [.. ids] };

    private int AddInquiry(string name, InquiryStatus status = InquiryStatus.New, string? email = null, bool isActive = true)
    {
        var inquiry = new Inquiry
        {
            ClientName = name, Area = "Sanand", PhoneNumber = "9000000002", InquiryDate = NewYearsEve, Status = status, IsActive = isActive,
            EmailAddress = email ?? $"{name.Replace(" ", ".").ToLowerInvariant()}@example.com"
        };
        _db.Inquiries.Add(inquiry);
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
        return inquiry.Id;
    }

    private async Task<int> SendAllAsync()
    {
        var count = 0;
        while (await _delivery.SendNextAsync())
            count++;
        return count;
    }

    private static GreetingSaveRequest Request(string name = "Diwali", DateOnly? date = null, bool autoSend = false) => new()
    {
        Name = name, Subject = "Happy\nDiwali", Heading = "Happy Diwali", Message = "Dear {client},", GreetingDate = date, AutoSend = autoSend
    };

    [Fact]
    public async Task Automatic_greeting_goes_once_to_active_clients_only()
    {
        Assert.Equal(0, await _delivery.QueueDueAsync()); // the day before

        _clock.Today = NewYearsDay;
        Assert.Equal(2, await _delivery.QueueDueAsync());
        Assert.Equal(0, await _delivery.QueueDueAsync()); // the next check a minute later
        Assert.Equal(2, await SendAllAsync());

        Assert.Equal(["active.one@example.com", "active.two@example.com"], _email.Sent.Select(m => Assert.Single(m.To)).Order());
        Assert.All(_email.Sent, m => Assert.Equal("Happy New Year 2027 from ALEP Environmental Services", m.Subject));
        Assert.All(_db.NotificationLogs, l => Assert.Equal((DeliveryStatus.Sent, 1), (l.DeliveryStatus, l.AttemptCount)));
    }

    [Fact]
    public async Task Clients_greeted_by_hand_are_left_out_of_the_automatic_send()
    {
        await _service.SendAsync(_greetingId, ToClients(ClientId("Active One")));
        await SendAllAsync();

        _clock.Today = NewYearsDay;
        Assert.Equal(1, await _delivery.QueueDueAsync());
        await SendAllAsync();

        Assert.Equal(["active.one@example.com", "active.two@example.com"], _email.Sent.Select(m => m.To[0]));
    }

    [Fact]
    public async Task Sending_by_hand_goes_to_exactly_the_chosen_clients()
    {
        var result = await _service.SendAsync(_greetingId, ToClients(ClientId("Active Two")));
        Assert.Equal(1, result.Queued);
        Assert.Empty(_email.Sent); // the page does not wait for it

        await SendAllAsync();
        Assert.Contains("Dear Active Two,", Assert.Single(_email.Sent).TextBody);
        var recipients = await _service.GetRecipientsAsync(_greetingId);
        Assert.Equal([(DeliveryStatus?)null, DeliveryStatus.Sent], recipients.Select(r => r.Status));
    }

    [Theory]
    [InlineData("On Hold")]
    [InlineData("Inactive")]
    [InlineData("Enquiry")]
    [InlineData("Deleted")]
    public async Task Clients_who_are_not_active_are_refused(string name)
    {
        await Assert.ThrowsAsync<BusinessValidationException>(
            () => _service.SendAsync(_greetingId, ToClients(ClientId("Active One"), ClientId(name))));
        Assert.Empty(_db.NotificationLogs);
    }

    [Fact]
    public async Task A_second_click_while_sending_is_refused()
    {
        await _service.SendAsync(_greetingId, ToClients(ClientId("Active One")));

        await Assert.ThrowsAsync<ConflictException>(() => _service.SendAsync(_greetingId, ToClients(ClientId("Active One"))));
        Assert.Equal(1, await SendAllAsync());
    }

    [Fact]
    public async Task A_failed_email_is_recorded_and_does_not_stop_the_queue()
    {
        await _service.SendAsync(_greetingId, ToClients(ClientId("Active One"), ClientId("Active Two")));
        _email.FailWith = "SMTP down";
        Assert.Equal(2, await SendAllAsync());

        Assert.All(await _service.GetRecipientsAsync(_greetingId),
            r => Assert.Equal((DeliveryStatus.Failed, "SMTP down"), (r.Status!.Value, r.ErrorMessage)));
    }

    [Fact]
    public async Task Nothing_is_sent_after_the_greeting_or_client_is_gone()
    {
        await _service.SendAsync(_greetingId, ToClients(ClientId("Active One"), ClientId("Active Two")));
        _db.Clients.Single(c => c.ClientName == "Active One").AccountStatus = ClientAccountStatus.OnHold;
        await _db.SaveChangesAsync();
        Assert.True(await _delivery.SendNextAsync());
        await _service.DeleteAsync(_greetingId);
        Assert.True(await _delivery.SendNextAsync());

        Assert.Empty(_email.Sent);
        Assert.All(_db.NotificationLogs, l => Assert.Equal(DeliveryStatus.Failed, l.DeliveryStatus));
    }

    [Fact]
    public async Task An_interrupted_email_is_closed_and_not_sent_again()
    {
        await _service.SendAsync(_greetingId, ToClients(ClientId("Active One")));
        var log = _db.NotificationLogs.Single();
        (log.AttemptCount, log.LastAttemptAt) = (1, _clock.UtcNow.AddHours(-1)); // the server stopped mid-send
        await _db.SaveChangesAsync();

        Assert.Equal(0, await SendAllAsync());
        await _delivery.CloseInterruptedAsync();

        Assert.Equal(DeliveryStatus.Failed, _db.NotificationLogs.Single().DeliveryStatus);
    }

    [Fact]
    public async Task A_test_email_does_not_count_as_sent_to_a_client()
    {
        await _service.SendTestAsync(_greetingId, "me@example.com");

        Assert.Equal(["me@example.com"], Assert.Single(_email.Sent).To);
        Assert.All(await _service.GetRecipientsAsync(_greetingId), r => Assert.Null(r.Status));
        Assert.Null((await _service.GetAsync(_greetingId)).LastSentAt);
    }

    [Fact]
    public async Task Saving_checks_the_name_and_the_automatic_date()
    {
        var saved = await _service.CreateAsync(Request());
        Assert.Equal("Happy Diwali", saved.Subject); // one line, whatever was pasted

        await Assert.ThrowsAsync<BusinessValidationException>(() => _service.CreateAsync(Request()));
        await Assert.ThrowsAsync<BusinessValidationException>(
            () => _service.CreateAsync(Request("Holi", NewYearsEve.AddDays(-1), autoSend: true)));
        Assert.Equal("Diwali", (await _service.UpdateAsync(saved.Id, Request(date: NewYearsDay, autoSend: true))).Name);
    }

    [Fact]
    public async Task Automatic_greeting_also_goes_to_open_inquiries()
    {
        AddInquiry("New Party");
        AddInquiry("Quoted Party", InquiryStatus.QuotationSent);
        AddInquiry("Lost Party", InquiryStatus.Lost);
        AddInquiry("Converted Party", InquiryStatus.Converted);
        AddInquiry("Deleted Party", isActive: false);
        AddInquiry("Phone Only", email: "");

        _clock.Today = NewYearsDay;
        Assert.Equal(4, await _delivery.QueueDueAsync());
        await SendAllAsync();

        Assert.Equal(["active.one@example.com", "active.two@example.com", "new.party@example.com", "quoted.party@example.com"],
            _email.Sent.Select(m => Assert.Single(m.To)).Order());
        Assert.Contains("Dear New Party,", _email.Sent.Single(m => m.To[0] == "new.party@example.com").TextBody);
    }

    [Fact]
    public async Task An_inquiry_can_be_chosen_by_hand_and_is_recorded_as_an_inquiry()
    {
        var id = AddInquiry("New Party");

        Assert.Equal(1, (await _service.SendAsync(_greetingId, ToInquiries(id))).Queued);
        await SendAllAsync();

        Assert.Equal(["new.party@example.com"], Assert.Single(_email.Sent).To);
        var log = _db.NotificationLogs.Single();
        Assert.Equal(((int?)null, (int?)id, DeliveryStatus.Sent), (log.ClientId, log.InquiryId, log.DeliveryStatus));
        Assert.Equal(DeliveryStatus.Sent, (await _service.GetRecipientsAsync(_greetingId)).Single(r => r.InquiryId == id).Status);
    }

    [Fact]
    public async Task One_email_address_is_greeted_once()
    {
        var sharing = AddInquiry("Client Asking Again", email: "ACTIVE.ONE@example.com");
        AddInquiry("Same Party", email: "party@example.com");
        AddInquiry("Same Party Again", email: "Party@example.com");

        _clock.Today = NewYearsDay;
        Assert.Equal(3, await _delivery.QueueDueAsync()); // two clients and one inquiry
        await SendAllAsync();

        // The page still lists the inquiry, says why, and lets it be sent by hand.
        var listed = (await _service.GetRecipientsAsync(_greetingId)).Single(r => r.InquiryId == sharing);
        Assert.Equal(("Active One", (DeliveryStatus?)null), (listed.SameEmailAs, listed.Status));
        Assert.Equal(1, (await _service.SendAsync(_greetingId, ToInquiries(sharing))).Queued);
        await SendAllAsync();
        Assert.Contains("Dear Client Asking Again,", _email.Sent[^1].TextBody);
    }

    [Fact]
    public async Task An_inquiry_that_became_a_client_is_not_greeted_again()
    {
        var id = AddInquiry("New Party");
        await _service.SendAsync(_greetingId, ToInquiries(id));
        await SendAllAsync();
        _db.Inquiries.Single(i => i.Id == id).Status = InquiryStatus.Converted;
        _db.Clients.Add(NewClient("New Party"));
        await _db.SaveChangesAsync();

        _clock.Today = NewYearsDay;
        Assert.Equal(2, await _delivery.QueueDueAsync()); // the two other clients
    }

    [Fact]
    public async Task A_closed_inquiry_is_refused_or_stopped()
    {
        await Assert.ThrowsAsync<BusinessValidationException>(
            async () => await _service.SendAsync(_greetingId, ToInquiries(AddInquiry("Lost Party", InquiryStatus.Lost))));

        var id = AddInquiry("New Party");
        await _service.SendAsync(_greetingId, ToInquiries(id));
        _db.Inquiries.Single(i => i.Id == id).Status = InquiryStatus.Lost; // while it waits
        await _db.SaveChangesAsync();
        await SendAllAsync();

        Assert.Empty(_email.Sent);
        Assert.Equal(DeliveryStatus.Failed, _db.NotificationLogs.Single().DeliveryStatus);
    }
}
