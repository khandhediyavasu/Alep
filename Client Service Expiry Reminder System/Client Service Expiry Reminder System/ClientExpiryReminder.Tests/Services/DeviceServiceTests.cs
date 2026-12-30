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

public class DeviceServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 12, 11);
    private const int UserId = 1;

    private readonly InMemoryAppDbContext _db = InMemoryAppDbContext.Create();
    private readonly MovableClock _clock = new(Today);
    private readonly FakePushSender _push = new();
    private readonly FirebaseOptions _firebase = new();

    private DeviceService CreateService(IPushSender? push = null) => new(
        new Repository<DeviceToken>(_db), new Repository<Client>(_db), new NotificationLogRepository(_db),
        new SettingsService(new Repository<ApplicationSetting>(_db), new MemoryCache(new MemoryCacheOptions())),
        push ?? _push, Options.Create(_firebase), Options.Create(new AppOptions()), _clock, NullLogger<DeviceService>.Instance);

    private static RegisterDeviceRequest Request(string fid, DevicePlatform platform = DevicePlatform.Desktop, string? name = "Chrome on Windows") =>
        new() { Token = fid, Platform = platform, DeviceName = name };

    private Client AddClient(string link = "0123456789abcdef0123456789abcdef")
    {
        var client = new Client
        {
            ClientName = "ABC Industries", Area = "GIDC", PhoneNumber = "9876543210", EmailAddress = "abc@example.com",
            CTEExpiryDate = Today.AddDays(7), CCAExpiryDate = Today.AddDays(-2), PushLinkToken = link
        };
        _db.Clients.Add(client);
        _db.SaveChanges();
        return client;
    }

    [Fact]
    public async Task Client_link_shows_only_that_clients_services()
    {
        AddClient();
        _firebase.CredentialsPath = "key.json";

        var page = await CreateService().GetSubscribePageAsync("0123456789ABCDEF0123456789ABCDEF");

        Assert.Equal("ABC Industries", page.ClientName);
        Assert.Equal([ServiceType.CTE, ServiceType.CCA], page.Services.Select(s => s.ServiceType));
        Assert.Equal(ServiceStatus.ExpiringSoon, page.Services[0].Status);
        Assert.Equal(ServiceStatus.Expired, page.Services[1].Status);
    }

    [Theory]
    [InlineData("ffffffffffffffffffffffffffffffff")] // unknown
    [InlineData("not-a-link")]                       // malformed
    [InlineData("")]
    public async Task A_bad_client_link_is_not_found(string link)
    {
        AddClient();
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().GetSubscribePageAsync(link));
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().RegisterClientDeviceAsync(link, Request("fid-x")));
    }

    [Fact]
    public async Task A_client_device_belongs_to_the_client_and_is_not_an_admin_device()
    {
        var client = AddClient();
        await CreateService().RegisterAsync(Request("admin-fid"), UserId);

        await CreateService().RegisterClientDeviceAsync(client.PushLinkToken, Request("client-fid", DevicePlatform.Android, "Chrome on Android"));

        Assert.Equal(client.Id, _db.DeviceTokens.AsNoTracking().Single(d => d.Token == "client-fid").ClientId);
        Assert.Equal(["admin-fid"], (await CreateService().GetDevicesAsync()).Select(d => d.Id)
            .Select(id => _db.DeviceTokens.AsNoTracking().Single(d => d.Id == id).Token));
        var push = await CreateService().GetClientPushAsync(client.Id);
        Assert.Equal("Chrome on Android", Assert.Single(push.Devices).DeviceName);
        Assert.Equal($"http://localhost:4200/subscribe/{client.PushLinkToken}", push.SignUpLink);

        // The same browser opening the admin app again moves back to the admins.
        await CreateService().RegisterAsync(Request("client-fid"), UserId);
        Assert.Null(_db.DeviceTokens.AsNoTracking().Single(d => d.Token == "client-fid").ClientId);
    }

    [Fact]
    public async Task A_client_can_turn_off_only_their_own_device()
    {
        var client = AddClient();
        await CreateService().RegisterClientDeviceAsync(client.PushLinkToken, Request("client-fid"));
        await CreateService().RegisterAsync(Request("admin-fid"), UserId);

        await CreateService().UnregisterClientDeviceAsync(client.PushLinkToken, "admin-fid"); // not theirs: ignored
        await CreateService().UnregisterClientDeviceAsync(client.PushLinkToken, "client-fid");

        Assert.True(_db.DeviceTokens.AsNoTracking().Single(d => d.Token == "admin-fid").IsActive);
        Assert.False(_db.DeviceTokens.AsNoTracking().Single(d => d.Token == "client-fid").IsActive);
    }

    [Fact]
    public async Task Client_test_push_goes_to_the_clients_devices_only()
    {
        var client = AddClient();
        await CreateService().RegisterAsync(Request("admin-fid"), UserId);
        await CreateService().RegisterClientDeviceAsync(client.PushLinkToken, Request("client-fid"));

        var result = await CreateService().SendClientTestAsync(client.Id);

        Assert.Equal(["client-fid"], _push.Sent.Single().Tokens);
        Assert.Equal($"/subscribe/{client.PushLinkToken}", _push.Sent.Single().Message.Url);
        Assert.Equal(NotificationChannel.ClientPush, result.Log.NotificationChannel);
    }

    [Fact]
    public async Task Register_adds_a_device_owned_by_the_signed_in_user()
    {
        var device = await CreateService().RegisterAsync(Request("  fid-1  "), UserId);

        var row = _db.DeviceTokens.AsNoTracking().Single();
        Assert.Equal("fid-1", row.Token);
        Assert.Equal(UserId, row.UserId);
        Assert.True(row.IsActive);
        Assert.Equal(_clock.UtcNow, row.LastSeenAt);
        Assert.Equal(row.Id, device.Id);
        Assert.Equal(DevicePlatform.Desktop, device.Platform);
        Assert.Equal("Chrome on Windows", device.DeviceName);
    }

    [Fact]
    public async Task Registering_the_same_device_again_updates_it_instead_of_adding_a_copy()
    {
        var first = await CreateService().RegisterAsync(Request("fid-1"), UserId);
        await CreateService().UnregisterAsync(first.Id);

        _clock.Today = Today.AddDays(3);
        var again = await CreateService().RegisterAsync(Request("fid-1", DevicePlatform.Android, "Chrome on Android"), UserId);

        var row = _db.DeviceTokens.AsNoTracking().Single();
        Assert.Equal(first.Id, again.Id);
        Assert.True(row.IsActive);                  // turned on again
        Assert.Equal(DevicePlatform.Android, row.Platform);
        Assert.Equal("Chrome on Android", row.DeviceName);
        Assert.Equal(_clock.UtcNow, row.LastSeenAt);
    }

    [Fact]
    public async Task Register_rejects_an_empty_id()
    {
        var ex = await Assert.ThrowsAsync<BusinessValidationException>(() => CreateService().RegisterAsync(Request("   "), UserId));
        Assert.Contains("token", ex.Errors!.Keys);
        Assert.Empty(_db.DeviceTokens);
    }

    [Fact]
    public async Task List_shows_only_active_devices_most_recent_first()
    {
        var service = CreateService();
        var older = await service.RegisterAsync(Request("fid-old", name: "Old laptop"), UserId);
        _clock.Today = Today.AddDays(1);
        var newer = await service.RegisterAsync(Request("fid-new", name: "Phone"), UserId);
        var removed = await service.RegisterAsync(Request("fid-removed", name: "Removed"), UserId);
        await service.UnregisterAsync(removed.Id);

        var devices = await CreateService().GetDevicesAsync();

        Assert.Equal([newer.Id, older.Id], devices.Select(d => d.Id));
    }

    [Fact]
    public async Task Unregister_turns_the_device_off_and_unknown_ids_are_not_found()
    {
        var device = await CreateService().RegisterAsync(Request("fid-1"), UserId);

        await CreateService().UnregisterAsync(device.Id);

        Assert.False(_db.DeviceTokens.AsNoTracking().Single().IsActive);
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().UnregisterAsync(device.Id)); // already off
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().UnregisterAsync(999));
    }

    [Fact]
    public void Push_config_explains_what_is_missing()
    {
        var config = CreateService().GetPushConfig();
        Assert.False(config.Enabled);
        Assert.Contains("service-account key", config.Reason);

        _firebase.CredentialsPath = @"C:\secrets\firebase.json";
        _firebase.ProjectId = "expiry-demo";
        _firebase.Web.ApiKey = "api-key";
        config = CreateService().GetPushConfig();
        Assert.False(config.Enabled);
        Assert.Equal("Firebase web settings are missing on the server: Firebase:Web:MessagingSenderId, Firebase:Web:AppId, Firebase:Web:VapidKey.",
            config.Reason);

        _firebase.Web.MessagingSenderId = "1234";
        _firebase.Web.AppId = "1:1234:web:abcd";
        _firebase.Web.VapidKey = "BPublicKey";
        config = CreateService().GetPushConfig();
        Assert.True(config.Enabled);
        Assert.Null(config.Reason);
        Assert.Equal("expiry-demo", config.ProjectId); // falls back to the server project id
        Assert.Equal("BPublicKey", config.VapidKey);
    }

    [Fact]
    public async Task Test_push_needs_firebase_and_at_least_one_device()
    {
        _push.IsConfigured = false;
        var ex = await Assert.ThrowsAsync<BusinessValidationException>(() => CreateService().SendTestAsync(null));
        Assert.Contains("not configured", ex.Message);

        _push.IsConfigured = true;
        ex = await Assert.ThrowsAsync<BusinessValidationException>(() => CreateService().SendTestAsync(null));
        Assert.Contains("No devices", ex.Message);
        await Assert.ThrowsAsync<NotFoundException>(() => CreateService().SendTestAsync(42));

        Assert.Empty(_db.NotificationLogs);
    }

    [Fact]
    public async Task Test_push_goes_to_all_devices_and_is_logged()
    {
        await CreateService().RegisterAsync(Request("fid-1"), UserId);
        await CreateService().RegisterAsync(Request("fid-2"), UserId);

        var result = await CreateService().SendTestAsync(null);

        var (tokens, message) = _push.Sent.Single();
        Assert.Equal(["fid-1", "fid-2"], tokens.Order());
        Assert.Equal("Test notification", message.Title);
        Assert.Equal("/settings", message.Url);
        Assert.Equal("Test notification sent to 2 devices. It should appear within a few seconds.", result.Message);

        var log = _db.NotificationLogs.AsNoTracking().Single();
        Assert.Equal(NotificationType.Test, log.NotificationType);
        Assert.Equal(NotificationChannel.Push, log.NotificationChannel);
        Assert.Equal(DeliveryStatus.Sent, log.DeliveryStatus);
        Assert.Equal("2 devices", log.Recipient);
        Assert.Null(log.ClientId);
        Assert.False(result.Log.CanRetry);
    }

    [Fact]
    public async Task Test_push_to_one_device_only()
    {
        await CreateService().RegisterAsync(Request("fid-1"), UserId);
        var second = await CreateService().RegisterAsync(Request("fid-2"), UserId);

        await CreateService().SendTestAsync(second.Id);

        Assert.Equal(["fid-2"], _push.Sent.Single().Tokens);
    }

    [Fact]
    public async Task Test_push_removes_devices_that_no_longer_exist()
    {
        await CreateService().RegisterAsync(Request("fid-good"), UserId);
        await CreateService().RegisterAsync(Request("fid-gone"), UserId);
        _push.InvalidTokens.Add("fid-gone");

        var result = await CreateService().SendTestAsync(null);

        Assert.StartsWith("Test notification sent to 1 of 2 devices.", result.Message);
        Assert.EndsWith("1 device(s) no longer accept notifications and were removed.", result.Message);
        Assert.False(_db.DeviceTokens.AsNoTracking().Single(d => d.Token == "fid-gone").IsActive);
        Assert.Equal(DeliveryStatus.Sent, _db.NotificationLogs.AsNoTracking().Single().DeliveryStatus);
    }

    [Fact]
    public async Task Test_push_failure_is_logged_as_failed()
    {
        await CreateService().RegisterAsync(Request("fid-gone"), UserId);
        _push.InvalidTokens.Add("fid-gone");

        var result = await CreateService().SendTestAsync(null);

        Assert.StartsWith("Test notification failed: fid-gone: Unregistered", result.Message);
        var log = _db.NotificationLogs.AsNoTracking().Single();
        Assert.Equal(DeliveryStatus.Failed, log.DeliveryStatus);
        Assert.Equal("fid-gone: Unregistered", log.ErrorMessage);
    }

    [Fact]
    public async Task Test_push_records_a_failure_of_the_whole_request()
    {
        await CreateService().RegisterAsync(Request("fid-1"), UserId);
        var service = CreateService(new ThrowingPushSender());

        var result = await service.SendTestAsync(null);

        Assert.Equal("Test notification failed: Firebase service-account file not found", result.Message);
        Assert.Equal(DeliveryStatus.Failed, _db.NotificationLogs.AsNoTracking().Single().DeliveryStatus);
        Assert.True(_db.DeviceTokens.AsNoTracking().Single().IsActive); // a server problem never removes devices
    }

    private sealed class ThrowingPushSender : IPushSender
    {
        public bool IsConfigured => true;

        public Task<PushSendResult> SendAsync(IReadOnlyList<string> deviceTokens, PushMessage message, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Firebase service-account file not found");
    }

    public void Dispose()
    {
        _db.Dispose();
        GC.SuppressFinalize(this);
    }
}
