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

/// <summary>The weekly inquiry summary: its schedule, what it contains, and how the Settings switches apply.</summary>
public class InquirySummaryServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 14); // a Monday

    private readonly InMemoryAppDbContext _db = InMemoryAppDbContext.Create();
    private readonly FakeEmailSender _email = new();
    private readonly FakePushSender _push = new();
    private readonly SettingsService _settings;
    private readonly InquirySummaryService _service;

    public InquirySummaryServiceTests()
    {
        _settings = new SettingsService(new Repository<ApplicationSetting>(_db), new MemoryCache(new MemoryCacheOptions()));
        _service = new InquirySummaryService(new InquiryRepository(_db), new NotificationLogRepository(_db),
            new Repository<DeviceToken>(_db), _settings, _email, _push, new FixedClock(Today),
            Options.Create(new AppOptions { PublicUrl = "https://app.example.com" }),
            NullLogger<InquirySummaryService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private async Task SeedAsync()
    {
        Inquiry Make(string name, InquiryStatus status, int? followUpInDays, int daysAgo = 20, params InquiryServiceType[] services)
        {
            var inquiry = new Inquiry
            {
                ClientName = name, Area = "GIDC Vatva", PhoneNumber = "9876543210", Status = status,
                InquiryDate = Today.AddDays(-daysAgo),
                NextFollowUpDate = followUpInDays is { } d ? Today.AddDays(d) : null,
                Services = services.Select(s => new InquiryRequestedService { ServiceType = s }).ToList()
            };
            return inquiry;
        }

        var overdue = Make("Overdue Chemicals", InquiryStatus.FollowUp, -3, 20, InquiryServiceType.CTE, InquiryServiceType.ECMining);
        overdue.Remarks.Add(new InquiryRemark { Remark = "Asked for the quotation again." });
        _db.Inquiries.AddRange(
            overdue,
            Make("Today Textiles", InquiryStatus.New, 0, 2, InquiryServiceType.EPR),
            Make("Friday Pharma", InquiryStatus.QuotationSent, 4, 10, InquiryServiceType.STP),
            Make("Next Month Metals", InquiryStatus.FollowUp, 30, 10, InquiryServiceType.ETP),
            Make("Confirmed Polymers", InquiryStatus.Confirmed, null, 10, InquiryServiceType.CCA),
            Make("Lost Ltd", InquiryStatus.Lost, -1, 3, InquiryServiceType.CTE),
            new Inquiry
            {
                ClientName = "Converted Co", Area = "Naroda", PhoneNumber = "9876500000", Status = InquiryStatus.Converted,
                InquiryDate = Today.AddDays(-30), ConvertedAt = Today.AddDays(-2).ToDateTime(new TimeOnly(6, 0), DateTimeKind.Utc),
                Services = [new InquiryRequestedService { ServiceType = InquiryServiceType.CTE }]
            });
        await _db.SaveChangesAsync();
    }

    private async Task TurnOnAsync(bool email = true, bool push = true, string recipients = "admin@example.com")
    {
        await _settings.SetManyAsync(new Dictionary<string, string>
        {
            [SettingKeys.InquiryEmailEnabled] = email ? "true" : "false",
            [SettingKeys.InquiryPushEnabled] = push ? "true" : "false",
            [SettingKeys.AdminEmailRecipients] = recipients
        });
    }

    private async Task AddAdminDeviceAsync()
    {
        _db.DeviceTokens.Add(new DeviceToken { Token = "admin-token", IsActive = true });
        await _db.SaveChangesAsync();
    }

    [Fact]
    public async Task Build_ListsFollowUpsDueThisWeekAndConfirmedInquiries()
    {
        await SeedAsync();

        var data = await _service.BuildAsync();

        Assert.Equal(5, data.OpenCount); // Lost and Converted are not open
        Assert.Equal(["Overdue Chemicals", "Today Textiles", "Friday Pharma"], data.FollowUps.Select(f => f.ClientName));
        Assert.Equal(1, data.OverdueCount);
        Assert.Equal("Confirmed Polymers", Assert.Single(data.ReadyToConvert).ClientName);
        Assert.Equal(2, data.NewLastWeek); // Today Textiles (2 days ago) and Lost Ltd (3 days ago)
        Assert.Equal(1, data.ConvertedLastWeek);
        Assert.Equal(1, data.OpenWithoutFollowUp);
        Assert.Equal(["CTE", "EC-Mining"], data.FollowUps[0].Services);
        Assert.Equal("Asked for the quotation again.", data.FollowUps[0].LastRemark);
    }

    [Fact]
    public async Task Send_EmailsAndNotifiesAdminsAndLogsEachChannel()
    {
        await SeedAsync();
        await TurnOnAsync();
        await AddAdminDeviceAsync();

        var result = await _service.SendAsync(manual: false);

        Assert.Equal(2, result.Sent);
        Assert.Equal(0, result.Failed);
        var mail = Assert.Single(_email.Sent);
        Assert.Equal(["admin@example.com"], mail.To);
        Assert.Equal("Weekly inquiry summary: 3 follow-ups due (1 overdue), 1 ready to convert", mail.Subject);
        Assert.Contains("Overdue since 11-12-2026", mail.TextBody);
        Assert.Contains("https://app.example.com/inquiries/", mail.HtmlBody);
        var push = Assert.Single(_push.Sent);
        Assert.Equal("5 open · 3 follow-ups due this week (1 overdue) · 1 ready to convert · 2 new", push.Message.Body);
        Assert.Equal("/inquiries?followUpDue=true", push.Message.Url);

        var logs = await _db.NotificationLogs.ToListAsync();
        Assert.Equal(2, logs.Count);
        Assert.All(logs, l =>
        {
            Assert.Equal(NotificationType.InquirySummary, l.NotificationType);
            Assert.Equal(DeliveryStatus.Sent, l.DeliveryStatus);
            Assert.Null(l.ClientId);
        });
    }

    [Fact]
    public async Task Send_SkipsChannelsTurnedOffInSettings()
    {
        await SeedAsync();
        await TurnOnAsync(email: false, push: true);
        await AddAdminDeviceAsync();

        var result = await _service.SendAsync(manual: false);

        Assert.Empty(_email.Sent);
        Assert.Single(_push.Sent);
        Assert.Equal(["Phone notification"], result.ChannelsUsed);
        Assert.Contains("Email: turned off in Settings", result.ChannelsSkipped);
    }

    [Fact]
    public async Task Send_WithBothChannelsOff_SendsNothing_AndManualSendExplainsWhy()
    {
        await SeedAsync();
        await TurnOnAsync(email: false, push: false);

        var weekly = await _service.SendAsync(manual: false);
        Assert.Equal(0, weekly.Sent);
        Assert.Empty(_email.Sent);
        Assert.Empty(_push.Sent);
        Assert.Empty(_db.NotificationLogs);

        var error = await Assert.ThrowsAsync<BusinessValidationException>(() => _service.SendAsync(manual: true));
        Assert.Contains("Email: turned off in Settings", error.Message);
    }

    [Fact]
    public async Task Send_WithNoInquiries_ReportsNothingAndSendsNothing()
    {
        await TurnOnAsync();

        var result = await _service.SendAsync(manual: true);

        Assert.True(result.NothingToReport);
        Assert.Empty(_email.Sent);
        Assert.Empty(_db.NotificationLogs);
    }

    [Fact]
    public async Task Send_LogsAFailedEmail()
    {
        await SeedAsync();
        await TurnOnAsync(push: false);
        _email.FailWith = "SMTP down";

        var result = await _service.SendAsync(manual: false);

        Assert.Equal(1, result.Failed);
        var log = Assert.Single(_db.NotificationLogs);
        Assert.Equal(DeliveryStatus.Failed, log.DeliveryStatus);
        Assert.Equal("SMTP down", log.ErrorMessage);
    }
}

public class InquirySummaryScheduleTests
{
    private static readonly TimeOnly NineAm = new(9, 0);
    private static readonly DateTime MondayEight = new(2026, 12, 14, 8, 0, 0);
    private static readonly DateTime MondayTen = new(2026, 12, 14, 10, 0, 0);
    private static readonly DateTime Wednesday = new(2026, 12, 16, 10, 0, 0);

    [Fact]
    public void IsDue_OnTheChosenDayAfterTheRunTime() =>
        Assert.True(InquirySummarySchedule.IsDue(MondayTen, DayOfWeek.Monday, NineAm, new DateOnly(2026, 12, 7), true));

    [Fact]
    public void IsNotDue_BeforeTheRunTime_OrWhenOff_OrAlreadySent()
    {
        Assert.False(InquirySummarySchedule.IsDue(MondayEight, DayOfWeek.Monday, NineAm, new DateOnly(2026, 12, 7), true));
        Assert.False(InquirySummarySchedule.IsDue(MondayTen, DayOfWeek.Monday, NineAm, new DateOnly(2026, 12, 7), false));
        Assert.False(InquirySummarySchedule.IsDue(MondayTen, DayOfWeek.Monday, NineAm, new DateOnly(2026, 12, 14), true));
    }

    [Fact]
    public void CatchesUpLaterInTheWeek_AfterDowntime() =>
        Assert.True(InquirySummarySchedule.IsDue(Wednesday, DayOfWeek.Monday, NineAm, new DateOnly(2026, 12, 7), true));

    [Fact]
    public void FirstEverSummary_WaitsForTheChosenDay()
    {
        Assert.False(InquirySummarySchedule.IsDue(Wednesday, DayOfWeek.Monday, NineAm, null, true));
        Assert.True(InquirySummarySchedule.IsDue(MondayTen, DayOfWeek.Monday, NineAm, null, true));
    }

    [Fact]
    public void NextAt_IsTheChosenDayNextWeek_OnceSent()
    {
        Assert.Equal(new DateTime(2026, 12, 21, 9, 0, 0),
            InquirySummarySchedule.NextAt(MondayTen, DayOfWeek.Monday, NineAm, new DateOnly(2026, 12, 14), true));
        Assert.Equal(new DateTime(2026, 12, 18, 9, 0, 0),
            InquirySummarySchedule.NextAt(Wednesday, DayOfWeek.Friday, NineAm, new DateOnly(2026, 12, 11), true));
        Assert.Null(InquirySummarySchedule.NextAt(Wednesday, DayOfWeek.Friday, NineAm, null, false));
    }

    [Theory]
    [InlineData("friday", DayOfWeek.Friday)]
    [InlineData("nonsense", DayOfWeek.Monday)]
    [InlineData(null, DayOfWeek.Monday)]
    public void ParseDay_FallsBackToMonday(string? value, DayOfWeek expected) =>
        Assert.Equal(expected, InquirySummarySchedule.ParseDay(value));
}
