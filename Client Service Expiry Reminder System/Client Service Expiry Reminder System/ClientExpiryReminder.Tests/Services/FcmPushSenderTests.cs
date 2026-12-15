using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Services.Notifications;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.Tests.Services;

public class FcmPushSenderTests
{
    [Fact]
    public void Message_targets_installation_ids_and_carries_the_link_and_tag()
    {
        var message = FcmPushSender.BuildMessage(["fid-1", "fid-2"], new PushMessage(
            "Expiry reminder", "ABC Industries – CTE service expires in 7 days (18-12-2026).",
            Url: "/clients/5", Tag: "reminder-5-CTE",
            Data: new Dictionary<string, string> { ["clientId"] = "5" }));

        Assert.Equal(["fid-1", "fid-2"], message.Fids);
        Assert.Equal("/clients/5", message.Data["url"]);
        Assert.Equal("Expiry reminder", message.Data["title"]);
        Assert.Equal("5", message.Data["clientId"]);

        var notification = message.Webpush.Notification;
        Assert.Equal("Expiry reminder", notification.Title);
        Assert.Equal("ABC Industries – CTE service expires in 7 days (18-12-2026).", notification.Body);
        Assert.Equal("reminder-5-CTE", notification.Tag);
        Assert.True(notification.Renotify);
        Assert.Equal("/icons/icon-192x192.png", notification.Icon);
        Assert.Equal("high", message.Webpush.Headers["Urgency"]);
        Assert.Equal("86400", message.Webpush.Headers["TTL"]);
    }

    [Fact]
    public void Message_without_a_tag_does_not_renotify()
    {
        var message = FcmPushSender.BuildMessage(["fid-1"], new PushMessage("Title", "Body"));

        Assert.Null(message.Webpush.Notification.Tag);
        Assert.False(message.Webpush.Notification.Renotify);
        Assert.Equal("/dashboard", message.Data["url"]);
    }

    [Fact]
    public void Repeated_errors_are_grouped()
    {
        var summary = FcmPushSender.Summarise(["Unregistered: gone", "Unavailable: try later", "Unregistered: gone", "Unregistered: gone"]);

        Assert.Equal(["3 devices: Unregistered: gone", "Unavailable: try later"], summary);
    }

    [Fact]
    public async Task Without_a_service_account_key_push_is_not_configured()
    {
        var sender = Create(new FirebaseOptions());

        Assert.False(sender.IsConfigured);
        Assert.Equal(0, (await sender.SendAsync([], new PushMessage("T", "B"))).SuccessCount); // nothing to send: no Firebase call
        await Assert.ThrowsAsync<InvalidOperationException>(() => sender.SendAsync(["fid-1"], new PushMessage("T", "B")));
    }

    [Fact]
    public async Task A_missing_key_file_gives_a_clear_error()
    {
        // A full path on this OS (Windows or Linux) that does not exist.
        var missing = Path.Combine(Path.GetTempPath(), $"nowhere-{Guid.NewGuid():N}", "firebase-key.json");
        var sender = Create(new FirebaseOptions { CredentialsPath = missing });

        Assert.True(sender.IsConfigured);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => sender.SendAsync(["fid-1"], new PushMessage("T", "B")));
        Assert.Equal($"Firebase service-account file not found: {missing}", ex.Message);
    }

    private static FcmPushSender Create(FirebaseOptions options) =>
        new(Options.Create(options), new TestHostEnvironment(), NullLogger<FcmPushSender>.Instance);

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }
}
