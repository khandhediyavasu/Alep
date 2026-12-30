using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services.Notifications;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.API.Services;

/// <summary>
/// Devices that receive push notifications (through Firebase Cloud Messaging), the browser's push
/// configuration, and the test push. A device belongs to the user who turned it on; every active device
/// receives every reminder, until its user's account is turned off.
/// </summary>
public interface IDeviceService
{
    PushConfigDto GetPushConfig();
    Task<IReadOnlyList<DeviceDto>> GetDevicesAsync(CancellationToken cancellationToken = default);

    /// <summary>Adds the device, or refreshes it if the token is already known (a token is never stored twice).</summary>
    /// <remarks><c>userId</c>: the signed-in user who turned the device on.</remarks>
    Task<DeviceDto> RegisterAsync(RegisterDeviceRequest request, int userId, CancellationToken cancellationToken = default);

    /// <summary>Stops push to one device.</summary>
    Task UnregisterAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Sends a test push to every active admin device (or one of them) and logs it (type Test).</summary>
    Task<TestPushResult> SendTestAsync(int? deviceId, CancellationToken cancellationToken = default);

    /// <summary>Admin view of a client's push: their personal sign-up link and the devices they turned on.</summary>
    Task<ClientPushDto> GetClientPushAsync(int clientId, CancellationToken cancellationToken = default);

    /// <summary>Sends a test push to the client's own devices and logs it (type Test, channel ClientPush).</summary>
    Task<TestPushResult> SendClientTestAsync(int clientId, CancellationToken cancellationToken = default);

    /// <summary>The client's personal page (public, opened from the sign-up link).</summary>
    Task<SubscribePageDto> GetSubscribePageAsync(string linkToken, CancellationToken cancellationToken = default);

    /// <summary>Turns push on for one of the client's devices (from their sign-up link).</summary>
    Task<DeviceDto> RegisterClientDeviceAsync(string linkToken, RegisterDeviceRequest request, CancellationToken cancellationToken = default);

    /// <summary>Turns push off for one of the client's devices, identified by its FCM installation ID.</summary>
    Task UnregisterClientDeviceAsync(string linkToken, string deviceToken, CancellationToken cancellationToken = default);
}

/// <summary>The logged test push and a message for the user.</summary>
public sealed record TestPushResult(NotificationLogDto Log, string Message);

public class DeviceService(
    IRepository<DeviceToken> devices,
    IRepository<Client> clients,
    INotificationLogRepository logs,
    ISettingsService settings,
    IPushSender pushSender,
    IOptions<FirebaseOptions> firebaseOptions,
    IOptions<AppOptions> appOptions,
    IClock clock,
    ILogger<DeviceService> logger) : IDeviceService
{
    public PushConfigDto GetPushConfig()
    {
        var options = firebaseOptions.Value;
        var web = options.Web;
        var missing = web.MissingValues(options.ProjectId);

        var reason = !options.HasServerCredentials
            ? "The server has no Firebase service-account key (Firebase:CredentialsPath)."
            : missing.Count > 0
                ? $"Firebase web settings are missing on the server: {string.Join(", ", missing)}."
                : null;

        return new PushConfigDto
        {
            Enabled = reason is null,
            Reason = reason,
            ApiKey = web.ApiKey,
            AuthDomain = string.IsNullOrWhiteSpace(web.AuthDomain) ? null : web.AuthDomain,
            ProjectId = string.IsNullOrWhiteSpace(web.ProjectId) ? options.ProjectId : web.ProjectId,
            MessagingSenderId = web.MessagingSenderId,
            AppId = web.AppId,
            VapidKey = web.VapidKey
        };
    }

    public async Task<IReadOnlyList<DeviceDto>> GetDevicesAsync(CancellationToken cancellationToken = default)
    {
        return await ListDevicesAsync(null, cancellationToken);
    }

    /// <summary>Active devices of one client, or the admin devices when <paramref name="clientId"/> is null.</summary>
    private async Task<IReadOnlyList<DeviceDto>> ListDevicesAsync(int? clientId, CancellationToken cancellationToken) =>
        await devices.Query()
            .Where(d => d.IsActive && d.ClientId == clientId)
            .OrderByDescending(d => d.LastSeenAt ?? d.CreatedAt)
            .Select(d => new DeviceDto
            {
                Id = d.Id,
                Platform = d.Platform,
                DeviceName = d.DeviceName,
                CreatedAt = d.CreatedAt,
                LastSeenAt = d.LastSeenAt
            })
            .ToListAsync(cancellationToken);

    public Task<DeviceDto> RegisterAsync(RegisterDeviceRequest request, int userId, CancellationToken cancellationToken = default) =>
        RegisterForAsync(null, userId, request, cancellationToken);

    /// <summary>
    /// Adds or refreshes a device for a client, or for one of our users when <paramref name="clientId"/> is null.
    /// A browser has one FCM address, so registering it again for someone else moves it to them.
    /// </summary>
    private async Task<DeviceDto> RegisterForAsync(
        int? clientId, int? userId, RegisterDeviceRequest request, CancellationToken cancellationToken)
    {
        var token = request.Token.Trim();
        if (token.Length == 0)
            throw BusinessValidationException.ForField("token", "Device token is required.");

        var name = string.IsNullOrWhiteSpace(request.DeviceName) ? null : request.DeviceName.Trim();

        var device = await devices.Query().AsTracking().FirstOrDefaultAsync(d => d.Token == token, cancellationToken);
        if (device is null)
        {
            device = new DeviceToken { Token = token };
            await devices.AddAsync(device, cancellationToken);
            logger.LogInformation("Registered a new push device ({Platform}, {DeviceName}) for {Owner}",
                request.Platform, name, clientId is null ? $"user {userId}" : $"client {clientId}");
        }

        // Same token again: the browser refreshed its registration. Turning it on again reactivates it.
        device.ClientId = clientId;
        device.UserId = userId;
        device.Platform = request.Platform;
        device.DeviceName = name;
        device.IsActive = true;
        device.LastSeenAt = clock.UtcNow;
        await devices.SaveChangesAsync(cancellationToken);

        return new DeviceDto
        {
            Id = device.Id,
            Platform = device.Platform,
            DeviceName = device.DeviceName,
            CreatedAt = device.CreatedAt == default ? clock.UtcNow : device.CreatedAt,
            LastSeenAt = device.LastSeenAt
        };
    }

    public async Task UnregisterAsync(int id, CancellationToken cancellationToken = default)
    {
        var device = await devices.Query().AsTracking()
                         .FirstOrDefaultAsync(d => d.Id == id && d.IsActive, cancellationToken)
                     ?? throw new NotFoundException($"Device {id} was not found.");

        device.IsActive = false;
        await devices.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Push device {DeviceId} turned off", id);
    }

    public async Task<TestPushResult> SendTestAsync(int? deviceId, CancellationToken cancellationToken = default)
    {
        if (!pushSender.IsConfigured)
            throw new BusinessValidationException(
                "Push notifications are not configured on the server. Add the Firebase service-account key (see the Phase 6 documentation).");

        var targets = await devices.Query()
            .Where(d => d.IsActive && d.ClientId == null && (deviceId == null || d.Id == deviceId))
            .Select(d => d.Token)
            .ToListAsync(cancellationToken);

        if (targets.Count == 0)
            throw deviceId is null
                ? new BusinessValidationException("No devices are turned on yet. Turn on notifications on this device first.")
                : new NotFoundException($"Device {deviceId} was not found.");

        return await SendTestToAsync(targets, NotificationChannel.Push, null, "/settings", cancellationToken);
    }

    public async Task<TestPushResult> SendClientTestAsync(int clientId, CancellationToken cancellationToken = default)
    {
        if (!pushSender.IsConfigured)
            throw new BusinessValidationException("Push notifications are not configured on the server.");

        var client = await clients.Query().FirstOrDefaultAsync(c => c.Id == clientId, cancellationToken)
                     ?? throw NotFoundException.For("Client", clientId);
        var targets = await devices.Query()
            .Where(d => d.IsActive && d.ClientId == clientId)
            .Select(d => d.Token)
            .ToListAsync(cancellationToken);
        if (targets.Count == 0)
            throw new BusinessValidationException(
                $"{client.ClientName} has not turned on notifications yet. Send them their sign-up link first.");

        return await SendTestToAsync(targets, NotificationChannel.ClientPush, clientId,
            $"/subscribe/{client.PushLinkToken}", cancellationToken);
    }

    private async Task<TestPushResult> SendTestToAsync(
        List<string> targets, NotificationChannel channel, int? clientId, string url, CancellationToken cancellationToken)
    {
        var content = NotificationTemplates.TestPush(clock.LocalNow);
        var log = new NotificationLog
        {
            NotificationType = NotificationType.Test,
            NotificationChannel = channel,
            ClientId = clientId,
            Recipient = targets.Count == 1 ? "1 device" : $"{targets.Count} devices",
            Title = content.Title,
            Message = content.Message,
            AttemptCount = 1,
            LastAttemptAt = clock.UtcNow
        };

        string message;
        try
        {
            var result = await pushSender.SendAsync(targets,
                new PushMessage(content.Title, content.Message, Url: url, Tag: "test"), cancellationToken);
            await DeactivateAsync(result.InvalidTokens, cancellationToken);

            var errors = string.Join(" | ", result.Errors);
            if (result.SuccessCount > 0)
            {
                log.DeliveryStatus = DeliveryStatus.Sent;
                log.SentAt = clock.UtcNow;
                log.ErrorMessage = result.Errors.Count == 0 ? null : Truncate(errors, 2000);
                message = result.SuccessCount == targets.Count
                    ? $"Test notification sent to {log.Recipient}. It should appear within a few seconds."
                    : $"Test notification sent to {result.SuccessCount} of {targets.Count} devices. {errors}";
            }
            else
            {
                log.DeliveryStatus = DeliveryStatus.Failed;
                log.ErrorMessage = Truncate(errors, 2000);
                message = $"Test notification failed: {errors}";
            }

            if (result.InvalidTokens.Count > 0)
                message += $" {result.InvalidTokens.Count} device(s) no longer accept notifications and were removed.";
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Test push failed");
            log.DeliveryStatus = DeliveryStatus.Failed;
            log.ErrorMessage = Truncate(ex.Message, 2000);
            message = $"Test notification failed: {ex.Message}";
        }

        await logs.AddAsync(log, cancellationToken);
        await logs.SaveChangesAsync(CancellationToken.None);
        return new TestPushResult(NotificationService.ToDto(log, null, false, DateTime.MinValue), message);
    }

    public async Task<ClientPushDto> GetClientPushAsync(int clientId, CancellationToken cancellationToken = default)
    {
        var client = await clients.Query().FirstOrDefaultAsync(c => c.Id == clientId, cancellationToken)
                     ?? throw NotFoundException.For("Client", clientId);
        return new ClientPushDto
        {
            SignUpLink = ReminderService.PushLink(appOptions.Value, client.PushLinkToken),
            Devices = await ListDevicesAsync(clientId, cancellationToken)
        };
    }

    public async Task<SubscribePageDto> GetSubscribePageAsync(string linkToken, CancellationToken cancellationToken = default)
    {
        var client = await FindByLinkAsync(linkToken, cancellationToken);
        var today = clock.Today;
        var expiringSoonDays = await settings.GetIntAsync(SettingKeys.ReminderExpiringSoonDays, cancellationToken);

        var services = new List<SubscribeServiceDto>();
        foreach (var (type, _, otherName, expiry) in client.AllServices())
        {
            var days = ServiceStatusCalculator.DaysRemaining(expiry, today);
            services.Add(new SubscribeServiceDto
            {
                ServiceType = type,
                ServiceName = type == ServiceType.Other ? otherName ?? "Other service" : NotificationTemplates.ServiceName(type),
                ExpiryDate = expiry,
                DaysRemaining = days,
                Status = ServiceStatusCalculator.GetStatus(days, expiringSoonDays)
            });
        }

        var pushOn = await settings.GetBoolAsync(SettingKeys.ClientPushEnabled, cancellationToken);
        var config = GetPushConfig();
        return new SubscribePageDto
        {
            ClientName = client.ClientName,
            Services = services,
            PushConfig = pushOn ? config : new PushConfigDto { Enabled = false, Reason = "Notifications for clients are turned off." }
        };
    }

    public async Task<DeviceDto> RegisterClientDeviceAsync(
        string linkToken, RegisterDeviceRequest request, CancellationToken cancellationToken = default)
    {
        var client = await FindByLinkAsync(linkToken, cancellationToken);
        return await RegisterForAsync(client.Id, null, request, cancellationToken);
    }

    public async Task UnregisterClientDeviceAsync(string linkToken, string deviceToken, CancellationToken cancellationToken = default)
    {
        var client = await FindByLinkAsync(linkToken, cancellationToken);
        var token = deviceToken.Trim();
        var device = await devices.Query().AsTracking()
            .FirstOrDefaultAsync(d => d.Token == token && d.ClientId == client.Id && d.IsActive, cancellationToken);
        if (device is null)
            return; // already off
        device.IsActive = false;
        await devices.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Client {ClientId} turned off push on device {DeviceId}", client.Id, device.Id);
    }

    /// <summary>Unknown, malformed and deleted clients' links all give the same 404, so links can't be probed.</summary>
    private async Task<Client> FindByLinkAsync(string linkToken, CancellationToken cancellationToken)
    {
        var token = (linkToken ?? string.Empty).Trim().ToLowerInvariant();
        Client? client = null;
        if (token.Length == 32 && token.All(Uri.IsHexDigit))
            client = await clients.Query().FirstOrDefaultAsync(c => c.PushLinkToken == token, cancellationToken);
        return client ?? throw new NotFoundException("This link is not valid any more. Ask for a new one.");
    }

    private async Task DeactivateAsync(IReadOnlyList<string> tokens, CancellationToken cancellationToken)
    {
        if (tokens.Count == 0)
            return;

        var tracked = await devices.Query().AsTracking()
            .Where(d => tokens.Contains(d.Token) && d.IsActive)
            .ToListAsync(cancellationToken);
        foreach (var device in tracked)
            device.IsActive = false;
        logger.LogInformation("Deactivated {Count} device tokens reported invalid by the push service", tracked.Count);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..(max - 1)] + "…";
}
