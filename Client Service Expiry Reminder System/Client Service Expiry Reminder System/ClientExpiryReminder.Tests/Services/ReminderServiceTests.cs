using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services;
using ClientExpiryReminder.API.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.Tests.Services;

/// <summary>A clock whose business date can be moved forward.</summary>
public sealed class MovableClock(DateOnly today) : IClock
{
    public DateOnly Today { get; set; } = today;
    public DateTime UtcNow => Today.ToDateTime(new TimeOnly(4, 0), DateTimeKind.Utc);
    public DateTime LocalNow => Today.ToDateTime(new TimeOnly(9, 30));
    public TimeZoneInfo TimeZone => TimeZoneInfo.Utc;
}

public sealed class FakeEmailSender : IEmailSender
{
    public bool IsConfigured { get; set; } = true;
    public bool SavesToPickupFolder => false;
    public string? FailWith { get; set; }
    public List<EmailMessage> Sent { get; } = [];

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
    {
        if (FailWith is not null)
            throw new InvalidOperationException(FailWith);
        Sent.Add(message);
        return Task.CompletedTask;
    }
}

public sealed class FakePushSender : IPushSender
{
    public bool IsConfigured { get; set; } = true;
    public HashSet<string> InvalidTokens { get; } = [];
    public List<(IReadOnlyList<string> Tokens, PushMessage Message)> Sent { get; } = [];

    public Task<PushSendResult> SendAsync(IReadOnlyList<string> deviceTokens, PushMessage message, CancellationToken cancellationToken = default)
    {
        Sent.Add((deviceTokens, message));
        var invalid = deviceTokens.Where(InvalidTokens.Contains).ToList();
        return Task.FromResult(new PushSendResult(deviceTokens.Count - invalid.Count, invalid,
            invalid.Select(t => $"{t}: Unregistered").ToList()));
    }
}

public class ReminderServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 11);

    private readonly InMemoryAppDbContext _db = InMemoryAppDbContext.Create();
    private readonly MovableClock _clock = new(Today);
    private readonly FakeEmailSender _email = new();
    private readonly FakePushSender _push = new() { IsConfigured = false };
    private readonly SettingsService _settings;
    private readonly ReminderService _service;

    public ReminderServiceTests()
    {
        _settings = new SettingsService(new Repository<ApplicationSetting>(_db), new MemoryCache(new MemoryCacheOptions()));
        _service = new ReminderService(new ClientServiceRepository(_db), new NotificationLogRepository(_db),
            new Repository<DeviceToken>(_db), new Repository<Client>(_db), _settings, _email, _push, _clock,
            Options.Create(new AppOptions()), NullLogger<ReminderService>.Instance);

        // The 12 sample clients (days from today) plus one soft-deleted client that must be ignored.
        (string Name, int? Cte, int? Cca, int? Cgwa, bool Active)[] rows =
        [
            ("ABC Industries", 7, 400, null, true),
            ("Shree Ganesh Chemicals", -10, 15, 200, true),
            ("Om Textiles", null, 30, null, true),
            ("Patel Engineering Works", 3, 1, 0, true),
            ("Gujarat Polymers", 365, 500, 730, true),
            ("Krishna Pharma", -45, -1, null, true),
            ("Sai Food Products", 90, null, 20, true),
            ("Mahalaxmi Dyes", null, null, 5, true),
            ("Riddhi Siddhi Plastics", 29, 31, null, true),
            ("Bharat Steel Fabricators", 180, -200, 10, true),
            ("Narmada Agro Industries", 2, 60, 120, true),
            ("Shiv Shakti Packaging", null, 12, -3, true),
            ("Deleted Co", 1, -5, 10, false),
        ];
        DateOnly? At(int? offset) => offset is null ? null : Today.AddDays(offset.Value);
        var phone = 9000000001L;
        _db.Clients.AddRange(rows.Select(r => new Client
        {
            ClientName = r.Name, Area = "GIDC", PhoneNumber = (phone++).ToString(),
            EmailAddress = $"{r.Name.Split(' ')[0].ToLowerInvariant()}@example.com",
            CTEExpiryDate = At(r.Cte), CCAExpiryDate = At(r.Cca), CGWAExpiryDate = At(r.Cgwa), IsActive = r.Active
        }));
        _db.SaveChanges();

        // Admin email on; push not configured (as in Phase 5); client email off.
        _settings.SetManyAsync(new Dictionary<string, string>
        {
            [SettingKeys.EmailEnabled] = "true",
            [SettingKeys.AdminEmailRecipients] = "admin@example.com, owner@example.com",
        }).GetAwaiter().GetResult();
    }

    public void Dispose() => _db.Dispose();

    private Client ClientNamed(string name) => _db.Clients.IgnoreQueryFilters().Single(c => c.ClientName == name);

    private List<NotificationLog> Logs() => _db.NotificationLogs.AsNoTracking().OrderBy(n => n.Id).ToList();

    [Fact]
    public async Task First_run_sends_one_email_per_service_in_the_window()
    {
        var result = await _service.RunAsync(ReminderTrigger.Manual);

        // 12 active services have 0–30 days left (the deleted client's are ignored).
        Assert.Equal(12, result.RemindersDue);
        Assert.Equal(12, result.Sent);
        Assert.Equal(0, result.Failed);
        Assert.Equal(["Email"], result.ChannelsUsed);
        Assert.Contains("Push: push service not configured", result.ChannelsSkipped);
        Assert.Contains("ClientEmail: turned off in Settings", result.ChannelsSkipped);

        Assert.Equal(12, _email.Sent.Count);
        Assert.All(_email.Sent, m => Assert.Equal(["admin@example.com", "owner@example.com"], m.To));

        var logs = Logs();
        Assert.Equal(12, logs.Count);
        Assert.All(logs, l =>
        {
            Assert.Equal(DeliveryStatus.Sent, l.DeliveryStatus);
            Assert.Equal(1, l.AttemptCount);
            Assert.Equal(NotificationChannel.Email, l.NotificationChannel);
            Assert.NotNull(l.SentAt);
        });

        var abc = ClientNamed("ABC Industries");
        var abcLog = Assert.Single(logs, l => l.ClientId == abc.Id);
        Assert.Equal((short)7, abcLog.ReminderDays);
        Assert.Equal("ABC Industries – CTE service expires in 7 days (18-12-2026).", abcLog.Message);

        // 29 days left → the 30-day reminder, with the true number of days in the text.
        var riddhi = Assert.Single(logs, l => l.ClientId == ClientNamed("Riddhi Siddhi Plastics").Id);
        Assert.Equal((short)30, riddhi.ReminderDays);
        Assert.Contains("expires in 29 days", riddhi.Message);

        var patelToday = Assert.Single(logs, l => l.ClientId == ClientNamed("Patel Engineering Works").Id && l.ServiceType == ServiceType.CGWA);
        Assert.Equal((short)0, patelToday.ReminderDays);
        Assert.Contains("expires today", patelToday.Message);
    }

    [Fact]
    public async Task Running_again_the_same_day_sends_nothing_twice()
    {
        await _service.RunAsync(ReminderTrigger.Scheduled);
        var second = await _service.RunAsync(ReminderTrigger.Manual);

        Assert.Equal(0, second.Sent);
        Assert.Equal(12, second.AlreadySent);
        Assert.Equal(12, _email.Sent.Count);
        Assert.Equal(12, Logs().Count);
    }

    [Fact]
    public async Task Next_day_sends_only_newly_due_intervals()
    {
        await _service.RunAsync(ReminderTrigger.Scheduled);
        _email.Sent.Clear();

        _clock.Today = Today.AddDays(1);
        var result = await _service.RunAsync(ReminderTrigger.Scheduled);

        // Patel CCA reaches 0 (on expiry day), Narmada CTE reaches 1, Riddhi CCA enters the window at 30.
        Assert.Equal(3, result.Sent);
        var newLogs = Logs().Skip(12).Select(l => (ClientNamed2(l.ClientId), l.ServiceType, l.ReminderDays)).ToList();
        Assert.Contains(("Patel Engineering Works", ServiceType.CCA, (short?)0), newLogs);
        Assert.Contains(("Narmada Agro Industries", ServiceType.CTE, (short?)1), newLogs);
        Assert.Contains(("Riddhi Siddhi Plastics", ServiceType.CCA, (short?)30), newLogs);
    }

    private string ClientNamed2(int? id) => _db.Clients.IgnoreQueryFilters().Single(c => c.Id == id).ClientName;

    [Fact]
    public async Task A_missed_day_still_gets_its_reminder_a_day_late()
    {
        _clock.Today = Today.AddDays(1); // the job never ran on Today
        await _service.RunAsync(ReminderTrigger.Scheduled);

        var abc = Assert.Single(Logs(), l => l.ClientId == ClientNamed("ABC Industries").Id);
        Assert.Equal((short)7, abc.ReminderDays);
        Assert.Contains("expires in 6 days", abc.Message);
    }

    [Fact]
    public async Task Disabled_or_unready_channels_write_no_log_rows()
    {
        await _settings.SetAsync(SettingKeys.EmailEnabled, "false");

        var result = await _service.RunAsync(ReminderTrigger.Manual);

        Assert.Equal(12, result.RemindersDue);
        Assert.Equal(0, result.Sent);
        Assert.Empty(result.ChannelsUsed);
        Assert.Contains("Email: turned off in Settings", result.ChannelsSkipped);
        Assert.Empty(Logs());
    }

    [Fact]
    public async Task Failures_are_logged_and_retried_on_the_same_row()
    {
        _email.FailWith = "SMTP server unavailable";
        var first = await _service.RunAsync(ReminderTrigger.Scheduled);

        Assert.Equal(12, first.Failed);
        Assert.All(Logs(), l =>
        {
            Assert.Equal(DeliveryStatus.Failed, l.DeliveryStatus);
            Assert.Equal(1, l.AttemptCount);
            Assert.Equal("SMTP server unavailable", l.ErrorMessage);
        });

        _email.FailWith = null;
        var sweep = await _service.RetryFailedAsync();

        Assert.Equal(12, sweep.Sent);
        var logs = Logs();
        Assert.Equal(12, logs.Count); // no new rows
        Assert.All(logs, l =>
        {
            Assert.Equal(DeliveryStatus.Sent, l.DeliveryStatus);
            Assert.Equal(2, l.AttemptCount);
            Assert.Null(l.ErrorMessage);
        });
    }

    [Fact]
    public async Task Automatic_retries_stop_at_the_limit_but_manual_retry_still_works()
    {
        await _settings.SetAsync(SettingKeys.ReminderMaxRetryAttempts, "1");
        _email.FailWith = "down";
        await _service.RunAsync(ReminderTrigger.Scheduled);
        _email.FailWith = null;

        var sweep = await _service.RetryFailedAsync();
        Assert.Equal(0, sweep.Attempted);

        var id = Logs()[0].Id;
        var retried = await _service.RetryAsync(id);
        Assert.Equal(DeliveryStatus.Sent, retried.DeliveryStatus);
        Assert.Equal(2, retried.AttemptCount);

        await Assert.ThrowsAsync<ConflictException>(() => _service.RetryAsync(id)); // already sent
    }

    [Fact]
    public async Task A_renewal_starts_a_new_cycle_and_the_old_failure_is_not_retried()
    {
        _email.FailWith = "down";
        await _service.RunAsync(ReminderTrigger.Scheduled);
        _email.FailWith = null;

        // Renew ABC's CTE to a date 15 days away.
        var abc = _db.Clients.Single(c => c.ClientName == "ABC Industries");
        abc.CTEExpiryDate = Today.AddDays(15);
        _db.SaveChanges();

        var oldRow = Logs().Single(l => l.ClientId == abc.Id);
        var sweep = await _service.RetryFailedAsync();
        Assert.Equal(11, sweep.Sent); // every failure except ABC's old date
        Assert.Equal(DeliveryStatus.Failed, Logs().Single(l => l.Id == oldRow.Id).DeliveryStatus);

        var ex = await Assert.ThrowsAsync<BusinessValidationException>(() => _service.RetryAsync(oldRow.Id));
        Assert.Contains("expiry date has changed", ex.Message);

        var run = await _service.RunAsync(ReminderTrigger.Scheduled);
        Assert.Equal(1, run.Sent);
        var renewed = Logs().Last();
        Assert.Equal(Today.AddDays(15), renewed.ExpiryDate);
        Assert.Equal((short)15, renewed.ReminderDays);
    }

    [Fact]
    public async Task Deleted_clients_are_not_reminded_or_retried()
    {
        _email.FailWith = "down";
        await _service.RunAsync(ReminderTrigger.Scheduled);
        _email.FailWith = null;

        var abc = _db.Clients.Single(c => c.ClientName == "ABC Industries");
        abc.IsActive = false;
        _db.SaveChanges();

        var sweep = await _service.RetryFailedAsync();
        Assert.Equal(11, sweep.Sent);
        var ex = await Assert.ThrowsAsync<BusinessValidationException>(() =>
            _service.RetryAsync(Logs().Single(l => l.ClientId == abc.Id).Id));
        Assert.Contains("deleted", ex.Message);
    }

    [Fact]
    public async Task Client_email_goes_to_the_clients_own_address_with_client_wording()
    {
        await _settings.SetManyAsync(new Dictionary<string, string>
        {
            [SettingKeys.EmailEnabled] = "false",
            [SettingKeys.ClientEmailEnabled] = "true"
        });

        var result = await _service.RunAsync(ReminderTrigger.Manual);

        Assert.Equal(12, result.Sent);
        var toAbc = Assert.Single(_email.Sent, m => m.To.SequenceEqual(["abc@example.com"]));
        Assert.Equal("Reminder: your CTE expires in 7 days (18-12-2026)", toAbc.Subject);
        Assert.StartsWith("Dear ABC Industries,", toAbc.TextBody);
        Assert.All(Logs(), l => Assert.Equal(NotificationChannel.ClientEmail, l.NotificationChannel));
    }

    [Fact]
    public async Task Push_goes_to_active_devices_and_invalid_tokens_are_deactivated()
    {
        _push.IsConfigured = true;
        _push.InvalidTokens.Add("stale-token");
        await _settings.SetAsync(SettingKeys.EmailEnabled, "false");
        _db.Users.AddRange(
            new User { Id = 1, FullName = "Admin", Email = "admin@example.com", PasswordHash = "x", RoleId = 1 },
            new User { Id = 2, FullName = "Former admin", Email = "former@example.com", PasswordHash = "x", RoleId = 1, IsActive = false });
        _db.DeviceTokens.AddRange(
            new DeviceToken { UserId = 1, Token = "good-token" },
            new DeviceToken { UserId = 1, Token = "stale-token" },
            new DeviceToken { UserId = 1, Token = "old-token", IsActive = false },
            new DeviceToken { UserId = null, Token = "no-owner-fid" },          // registered before sign-in existed
            new DeviceToken { UserId = 2, Token = "disabled-user-token" });    // owner's account is disabled
        _db.SaveChanges();

        var result = await _service.RunAsync(ReminderTrigger.Manual);

        Assert.Equal(12, result.Sent);
        Assert.Equal(["good-token", "no-owner-fid", "stale-token"], _push.Sent[0].Tokens.Order());
        Assert.Equal("3 devices", Logs()[0].Recipient);
        Assert.Contains("Delivered to 2 of 3 devices", Logs()[0].ErrorMessage);
        Assert.False(_db.DeviceTokens.AsNoTracking().Single(d => d.Token == "stale-token").IsActive);

        // Clicking the notification opens the client; a later reminder for the same service replaces it.
        var abc = _db.Clients.Single(c => c.ClientName == "ABC Industries");
        var abcPush = _push.Sent.Single(p => p.Message.Body.StartsWith("ABC Industries")).Message;
        Assert.Equal($"/clients/{abc.Id}", abcPush.Url);
        Assert.Equal($"reminder-{abc.Id}-CTE", abcPush.Tag);
        Assert.Equal("reminder", abcPush.Data!["type"]);

        // From now on only the working devices are used.
        _clock.Today = Today.AddDays(1);
        await _service.RunAsync(ReminderTrigger.Manual);
        Assert.Equal(["good-token", "no-owner-fid"], _push.Sent[^1].Tokens.Order());
    }

    [Fact]
    public async Task Client_push_goes_only_to_that_clients_devices_and_admin_push_skips_them()
    {
        _push.IsConfigured = true;
        await _settings.SetAsync(SettingKeys.EmailEnabled, "false");
        var abc = ClientNamed("ABC Industries");
        abc.PushLinkToken = "0123456789abcdef0123456789abcdef";
        _db.DeviceTokens.AddRange(
            new DeviceToken { Token = "admin-fid" },
            new DeviceToken { Token = "abc-phone", ClientId = abc.Id },
            new DeviceToken { Token = "abc-old", ClientId = abc.Id, IsActive = false });
        _db.SaveChanges();

        var result = await _service.RunAsync(ReminderTrigger.Manual);

        Assert.Contains("ClientPush", result.ChannelsUsed);
        var clientLogs = Logs().Where(l => l.NotificationChannel == NotificationChannel.ClientPush).ToList();
        var clientLog = Assert.Single(clientLogs);                  // only ABC has a device: one service due (CTE, 7 days)
        Assert.Equal(abc.Id, clientLog.ClientId);
        Assert.Equal(DeliveryStatus.Sent, clientLog.DeliveryStatus);
        Assert.Equal("1 device", clientLog.Recipient);

        var clientPush = _push.Sent.Single(p => p.Tokens.Contains("abc-phone"));
        Assert.Equal(["abc-phone"], clientPush.Tokens);
        Assert.Equal("Renewal reminder", clientPush.Message.Title);
        Assert.StartsWith("Your CTE (Consent to Establish) expires in 7 days", clientPush.Message.Body);
        Assert.Equal("/subscribe/0123456789abcdef0123456789abcdef", clientPush.Message.Url);

        // Admin push: every due service, to admin devices only.
        var adminPushes = _push.Sent.Where(p => p.Tokens.Contains("admin-fid")).ToList();
        Assert.Equal(12, adminPushes.Count);
        Assert.All(adminPushes, p => Assert.Equal(["admin-fid"], p.Tokens));

        // Never twice.
        var again = await _service.RunAsync(ReminderTrigger.Manual);
        Assert.Equal(0, again.Sent);
    }

    [Fact]
    public async Task Client_email_offers_the_push_sign_up_link_when_client_push_works()
    {
        _push.IsConfigured = true;
        await _settings.SetAsync(SettingKeys.EmailEnabled, "false");
        await _settings.SetAsync(SettingKeys.ClientEmailEnabled, "true");
        var abc = ClientNamed("ABC Industries");
        abc.PushLinkToken = "0123456789abcdef0123456789abcdef";
        _db.SaveChanges();

        await _service.RunAsync(ReminderTrigger.Manual);

        var abcEmail = _email.Sent.Single(m => m.To.Contains(abc.EmailAddress));
        Assert.Contains("http://localhost:4200/subscribe/0123456789abcdef0123456789abcdef", abcEmail.TextBody);

        // Client push turned off: no link in the e-mail.
        await _settings.SetAsync(SettingKeys.ClientPushEnabled, "false");
        _clock.Today = Today.AddDays(4); // ABC's CTE: 3-day reminder due
        await _service.RunAsync(ReminderTrigger.Manual);
        Assert.DoesNotContain("/subscribe/", _email.Sent.Last(m => m.To.Contains(abc.EmailAddress)).TextBody);
    }

    [Fact]
    public async Task Each_other_service_is_reminded_under_its_own_name_even_with_the_same_date()
    {
        await _settings.SetAsync(SettingKeys.ClientEmailEnabled, "true");
        var gujarat = ClientNamed("Gujarat Polymers"); // nothing else due for a year
        gujarat.OtherServices.Add(new ClientOtherService { ServiceName = "Fire NOC", ExpiryDate = Today.AddDays(7) });
        gujarat.OtherServices.Add(new ClientOtherService { ServiceName = "Factory Licence", ExpiryDate = Today.AddDays(7) });
        _db.SaveChanges();

        await _service.RunAsync(ReminderTrigger.Manual);

        var admin = _email.Sent.Where(m => m.To.Contains("admin@example.com") && m.TextBody.StartsWith("Gujarat Polymers"))
            .Select(m => m.TextBody).Order().ToList();
        var when = NotificationTemplates.FormatDate(Today.AddDays(7));
        Assert.Equal([$"Gujarat Polymers – Factory Licence service expires in 7 days ({when}).",
                      $"Gujarat Polymers – Fire NOC service expires in 7 days ({when})."], admin);
        var client = _email.Sent.Where(m => m.To.Contains(gujarat.EmailAddress)).Select(m => m.Subject).Order().ToList();
        Assert.Equal([$"Reminder: your Factory Licence expires in 7 days ({when})",
                      $"Reminder: your Fire NOC expires in 7 days ({when})"], client);

        var otherLogs = Logs().Where(l => l.ClientId == gujarat.Id && l.ServiceType == ServiceType.Other).ToList();
        Assert.Equal(4, otherLogs.Count); // 2 services x (admin email + client email)
        Assert.Equal(gujarat.OtherServices.Select(o => (int?)o.Id).Order(), otherLogs.Select(l => l.OtherServiceId).Distinct().Order());

        // Running again sends nothing new for them.
        var count = _email.Sent.Count;
        await _service.RunAsync(ReminderTrigger.Manual);
        Assert.Equal(count, _email.Sent.Count);
    }

    [Fact]
    public async Task A_failed_other_service_reminder_is_retried_unless_that_service_was_renewed()
    {
        var gujarat = ClientNamed("Gujarat Polymers");
        var fire = new ClientOtherService { ServiceName = "Fire NOC", ExpiryDate = Today.AddDays(7) };
        var factory = new ClientOtherService { ServiceName = "Factory Licence", ExpiryDate = Today.AddDays(7) };
        gujarat.OtherServices.Add(fire);
        gujarat.OtherServices.Add(factory);
        _db.SaveChanges();
        _email.FailWith = "SMTP down";
        await _service.RunAsync(ReminderTrigger.Manual);
        _email.FailWith = null;
        Assert.All(Logs().Where(l => l.OtherServiceId != null), l => Assert.Equal(DeliveryStatus.Failed, l.DeliveryStatus));

        factory.ExpiryDate = Today.AddDays(400); // renewed since: its old reminder is no longer relevant
        _db.SaveChanges();
        await _service.RetryFailedAsync();

        Assert.Contains(_email.Sent, m => m.TextBody.Contains("Fire NOC"));
        Assert.DoesNotContain(_email.Sent, m => m.TextBody.Contains("Factory Licence"));
        Assert.Equal(DeliveryStatus.Sent, Logs().Single(l => l.OtherServiceId == fire.Id).DeliveryStatus);
        Assert.Equal(DeliveryStatus.Failed, Logs().Single(l => l.OtherServiceId == factory.Id).DeliveryStatus);
    }

    [Fact]
    public async Task Manual_client_email_names_the_other_service()
    {
        var gujarat = ClientNamed("Gujarat Polymers");
        gujarat.OtherServices.Add(new ClientOtherService { ServiceName = "Fire NOC", ExpiryDate = Today.AddDays(-2) });
        _db.SaveChanges();

        await History().SendClientReminderAsync(gujarat.Id);

        var mail = Assert.Single(_email.Sent);
        Assert.Equal("Renewal reminder: your Fire NOC expired 2 days ago (" +
                     NotificationTemplates.FormatDate(Today.AddDays(-2)) + ")", mail.Subject);
        Assert.Contains("Please renew as soon as possible.", mail.TextBody);
    }

    [Fact]
    public async Task On_hold_and_inactive_clients_get_no_automatic_reminders()
    {
        ClientNamed("ABC Industries").AccountStatus = ClientAccountStatus.OnHold;     // CTE in 7 days
        ClientNamed("Patel Engineering Works").AccountStatus = ClientAccountStatus.Inactive; // 3 services due
        _db.SaveChanges();

        var result = await _service.RunAsync(ReminderTrigger.Manual);

        Assert.Equal(4, result.SkippedNotActiveClients);
        Assert.Equal(8, result.RemindersDue); // 12 due in the seed, minus those 4
        Assert.Equal(8, result.Sent);
        Assert.DoesNotContain(_email.Sent, m => m.TextBody.StartsWith("ABC Industries") || m.TextBody.StartsWith("Patel"));

        // Back to Active: the reminder goes out on the next run.
        ClientNamed("ABC Industries").AccountStatus = ClientAccountStatus.Active;
        _db.SaveChanges();
        var again = await _service.RunAsync(ReminderTrigger.Manual);
        Assert.Equal(1, again.Sent);
        Assert.Contains(_email.Sent, m => m.TextBody.StartsWith("ABC Industries"));
    }

    [Fact]
    public async Task A_failed_reminder_is_not_retried_once_the_client_is_put_on_hold()
    {
        _email.FailWith = "SMTP down";
        await _service.RunAsync(ReminderTrigger.Manual);
        _email.FailWith = null;

        var abc = ClientNamed("ABC Industries");
        abc.AccountStatus = ClientAccountStatus.OnHold;
        _db.SaveChanges();

        var sweep = await _service.RetryFailedAsync();
        Assert.Equal(11, sweep.Sent); // every failed reminder except ABC's
        Assert.DoesNotContain(_email.Sent, m => m.TextBody.StartsWith("ABC Industries"));

        var abcLog = Logs().Single(l => l.ClientId == abc.Id);
        var ex = await Assert.ThrowsAsync<BusinessValidationException>(() => _service.RetryAsync(abcLog.Id));
        Assert.Contains("on hold", ex.Message);
    }

    private NotificationService History() =>
        new(new NotificationLogRepository(_db), _service, _settings, _email, _clock,
            NullLogger<NotificationService>.Instance, new Repository<Client>(_db), _push, Options.Create(new AppOptions()), new Repository<DeviceToken>(_db));

    [Fact]
    public async Task Manual_client_email_lists_every_due_service_and_does_not_touch_the_schedule()
    {
        // Patel: CTE in 3 days, CCA in 1, CGWA today; all within 30 days.
        var patel = ClientNamed("Patel Engineering Works");

        var result = await History().SendClientReminderAsync(patel.Id);

        var mail = Assert.Single(_email.Sent);
        Assert.Equal([patel.EmailAddress], mail.To);
        Assert.Equal("Renewal reminder: 3 of your services need renewal", mail.Subject);
        Assert.Contains("CTE (Consent to Establish)", mail.TextBody);
        Assert.Contains("CGWA", mail.TextBody);
        Assert.Equal(DeliveryStatus.Sent, Assert.Single(result.Logs).DeliveryStatus);
        Assert.Equal(NotificationType.Manual, result.Logs[0].NotificationType);
        Assert.Equal(NotificationChannel.ClientEmail, result.Logs[0].NotificationChannel);
        Assert.Null(result.Logs[0].ServiceType); // several services: listed in the message instead

        // Sending again by hand is allowed, and the scheduled reminders still go out.
        await History().SendClientReminderAsync(patel.Id);
        Assert.Equal(2, _email.Sent.Count);
        await _service.RunAsync(ReminderTrigger.Manual);
        Assert.Contains(Logs(), l => l.NotificationType == NotificationType.Reminder && l.ClientId == patel.Id);
    }

    [Fact]
    public async Task Manual_client_email_with_one_due_service_keeps_it_on_the_log()
    {
        // ABC: CTE in 7 days, CCA in 400: only CTE is mentioned.
        var abc = ClientNamed("ABC Industries");

        var result = await History().SendClientReminderAsync(abc.Id);

        var mail = Assert.Single(_email.Sent);
        Assert.StartsWith("Renewal reminder: your CTE expires in 7 days", mail.Subject);
        Assert.DoesNotContain("CCA", mail.TextBody);
        Assert.Equal(ServiceType.CTE, result.Logs[0].ServiceType);
    }

    [Fact]
    public async Task Manual_client_email_is_refused_when_nothing_is_due_or_no_address()
    {
        var gujarat = ClientNamed("Gujarat Polymers"); // everything valid for 365+ days
        var ex = await Assert.ThrowsAsync<BusinessValidationException>(() => History().SendClientReminderAsync(gujarat.Id));
        Assert.Contains("Nothing to remind", ex.Message);

        var abc = ClientNamed("ABC Industries");
        abc.EmailAddress = "";
        _db.SaveChanges();
        await Assert.ThrowsAsync<BusinessValidationException>(() => History().SendClientReminderAsync(abc.Id));

        await Assert.ThrowsAsync<NotFoundException>(() => History().SendClientReminderAsync(99999));
        Assert.Empty(_email.Sent);
    }

    [Fact]
    public async Task Manual_reminder_also_goes_to_the_clients_own_phones()
    {
        _push.IsConfigured = true;
        _push.InvalidTokens.Add("abc-old-phone");
        var abc = ClientNamed("ABC Industries"); // CTE in 7 days
        _db.DeviceTokens.AddRange(
            new DeviceToken { ClientId = abc.Id, Token = "abc-phone" },
            new DeviceToken { ClientId = abc.Id, Token = "abc-old-phone" },
            new DeviceToken { ClientId = abc.Id, Token = "abc-off", IsActive = false },
            new DeviceToken { ClientId = ClientNamed("Patel Engineering Works").Id, Token = "patel-phone" },
            new DeviceToken { UserId = null, Token = "admin-phone" });
        _db.SaveChanges();

        var result = await History().SendClientReminderAsync(abc.Id);

        Assert.Single(_email.Sent);
        var (tokens, message) = Assert.Single(_push.Sent);
        Assert.Equal(["abc-old-phone", "abc-phone"], tokens.Order()); // only ABC's own, active phones
        Assert.Equal("Renewal reminder", message.Title);
        Assert.StartsWith("Your CTE (Consent to Establish) expires in 7 days", message.Body);
        Assert.Equal($"/subscribe/{abc.PushLinkToken}", message.Url);

        Assert.Equal([NotificationChannel.ClientEmail, NotificationChannel.ClientPush], result.Logs.Select(l => l.NotificationChannel));
        Assert.All(result.Logs, l => Assert.Equal(DeliveryStatus.Sent, l.DeliveryStatus));
        Assert.Equal("2 devices", result.Logs[1].Recipient);
        Assert.Contains("Email sent", result.Message);
        Assert.Contains("Phone notification sent to 1 device", result.Message);
        Assert.False(_db.DeviceTokens.AsNoTracking().Single(d => d.Token == "abc-old-phone").IsActive);
        // The client already gets phone notifications: the email doesn't invite them again.
        Assert.DoesNotContain("/subscribe/", _email.Sent[0].TextBody);
    }

    [Fact]
    public async Task Manual_push_lists_several_services_and_is_sent_even_without_an_email_address()
    {
        _push.IsConfigured = true;
        var patel = ClientNamed("Patel Engineering Works"); // CTE in 3 days, CCA in 1, CGWA today
        patel.EmailAddress = "";
        _db.DeviceTokens.Add(new DeviceToken { ClientId = patel.Id, Token = "patel-phone" });
        _db.SaveChanges();

        var result = await History().SendClientReminderAsync(patel.Id);

        Assert.Empty(_email.Sent);
        var log = Assert.Single(result.Logs);
        Assert.Equal(NotificationChannel.ClientPush, log.NotificationChannel);
        Assert.Equal("3 of your services need renewal: CGWA expires today, CCA expires tomorrow, CTE expires in 3 days. Please renew in time.",
            _push.Sent[0].Message.Body);
        Assert.Contains("No email: the client has no email address.", result.Message);
    }

    [Fact]
    public async Task Manual_reminder_is_refused_when_neither_email_nor_phone_can_reach_the_client()
    {
        _push.IsConfigured = true;
        var abc = ClientNamed("ABC Industries");
        abc.EmailAddress = "";
        _db.SaveChanges();

        var ex = await Assert.ThrowsAsync<BusinessValidationException>(() => History().SendClientReminderAsync(abc.Id));
        Assert.Equal("Cannot remind ABC Industries: the client has no email address, and the client has not turned on phone notifications.",
            ex.Message);
        Assert.Empty(_push.Sent);
        Assert.Empty(Logs());
    }

    [Fact]
    public async Task Manual_client_email_failure_is_logged_as_failed()
    {
        _email.FailWith = "SMTP down";
        var abc = ClientNamed("ABC Industries");

        var result = await History().SendClientReminderAsync(abc.Id);

        Assert.Equal(DeliveryStatus.Failed, Assert.Single(result.Logs).DeliveryStatus);
        Assert.Contains("SMTP down", result.Message);
        Assert.False(result.Logs[0].CanRetry); // manual emails are not retried automatically
    }

    [Fact]
    public async Task History_shows_deleted_clients_by_name_and_filters()
    {
        _email.FailWith = "down";
        await _service.RunAsync(ReminderTrigger.Scheduled);
        var abc = _db.Clients.Single(c => c.ClientName == "ABC Industries");
        abc.IsActive = false;
        _db.SaveChanges();

        var history = new NotificationService(new NotificationLogRepository(_db), _service, _settings, _email, _clock,
            NullLogger<NotificationService>.Instance, new Repository<Client>(_db), _push, Options.Create(new AppOptions()), new Repository<DeviceToken>(_db));

        var page = await history.GetHistoryAsync(new NotificationHistoryQuery { ClientName = "ABC" });
        var row = Assert.Single(page.Items);
        Assert.Equal("ABC Industries", row.ClientName);
        Assert.True(row.ClientDeleted);
        Assert.False(row.CanRetry);

        var failed = await history.GetHistoryAsync(new NotificationHistoryQuery { Status = DeliveryStatus.Failed, PageSize = 5 });
        Assert.Equal(12, failed.TotalCount);
        Assert.Equal(5, failed.Items.Count);
        Assert.Equal(11, (await history.GetHistoryAsync(new NotificationHistoryQuery { PageSize = 100 })).Items.Count(i => i.CanRetry));

        // CreatedAt is stamped with the real clock by the DbContext; the test clock's time zone is UTC.
        var realToday = DateOnly.FromDateTime(DateTime.UtcNow);
        Assert.Equal(12, (await history.GetHistoryAsync(new NotificationHistoryQuery { FromDate = realToday, ToDate = realToday })).TotalCount);
        Assert.Equal(0, (await history.GetHistoryAsync(new NotificationHistoryQuery { FromDate = realToday.AddDays(1) })).TotalCount);
    }

    [Fact]
    public async Task Settings_are_validated_and_saved_together()
    {
        var settingsService = new ReminderSettingsService(_settings, new Repository<DeviceToken>(_db),
            new NotificationLogRepository(_db), _email, _push, coordinator: null!,
            Options.Create(new SmtpOptions()), _clock);

        var dto = await settingsService.GetAsync();
        Assert.Equal([30, 15, 7, 3, 1, 0], dto.IntervalDays);
        Assert.Equal(["admin@example.com", "owner@example.com"], dto.AdminEmailRecipients);

        dto.IntervalDays = [];
        dto.AdminEmailRecipients = ["not-an-email"];
        dto.RunTime = "9am";
        dto.ExpiringSoonDays = 0;
        dto.MaxRetryAttempts = 11;
        var ex = await Assert.ThrowsAsync<BusinessValidationException>(() => settingsService.UpdateAsync(dto));
        Assert.Equal(["adminEmailRecipients", "expiringSoonDays", "intervalDays", "maxRetryAttempts", "runTime"],
            ex.Errors.Keys.Order(StringComparer.Ordinal));
        dto.ExpiringSoonDays = 30;
        dto.MaxRetryAttempts = 3;

        dto.IntervalDays = [7, 60, 7, 0];
        dto.AdminEmailRecipients = [" boss@example.com ", "BOSS@example.com"];
        dto.RunTime = "08:30";
        var saved = await settingsService.UpdateAsync(dto);

        Assert.Equal([60, 7, 0], saved.IntervalDays);
        Assert.Equal(["boss@example.com"], saved.AdminEmailRecipients);
        Assert.Equal("08:30", saved.RunTime);
    }
}
