using System.ComponentModel.DataAnnotations;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.DTOs;

/// <summary>A browser or phone registered for push notifications.</summary>
public class DeviceDto
{
    public int Id { get; init; }
    public DevicePlatform Platform { get; init; }

    /// <summary>e.g. "Chrome on Windows".</summary>
    public string? DeviceName { get; init; }

    public DateTime CreatedAt { get; init; }

    /// <summary>Last time the app on this device refreshed its registration.</summary>
    public DateTime? LastSeenAt { get; init; }
}

/// <summary>Body of <c>POST /api/devices/register</c>.</summary>
public class RegisterDeviceRequest
{
    /// <summary>The device's Firebase Installation ID (FID), from the Firebase JS SDK's <c>onRegistered</c>.</summary>
    [Required(ErrorMessage = "Device token is required.")]
    [MaxLength(512, ErrorMessage = "Device token must be at most 512 characters.")]
    public string Token { get; set; } = string.Empty;

    public DevicePlatform Platform { get; set; } = DevicePlatform.Unknown;

    [MaxLength(200, ErrorMessage = "Device name must be at most 200 characters.")]
    public string? DeviceName { get; set; }
}

/// <summary>A client's push: personal sign-up link and the devices they turned on.</summary>
public class ClientPushDto
{
    /// <summary>The page where the client turns on notifications, e.g. https://site/subscribe/3f2a….</summary>
    public string SignUpLink { get; init; } = string.Empty;

    public IReadOnlyList<DeviceDto> Devices { get; init; } = [];
}

/// <summary>The client's personal page, opened from their sign-up link.</summary>
public class SubscribePageDto
{
    public string ClientName { get; init; } = string.Empty;
    public IReadOnlyList<SubscribeServiceDto> Services { get; init; } = [];
    public PushConfigDto PushConfig { get; init; } = new();
}

public class SubscribeServiceDto
{
    public ServiceType ServiceType { get; init; }
    public string ServiceName { get; init; } = string.Empty;
    public DateOnly ExpiryDate { get; init; }
    public int DaysRemaining { get; init; }
    public ServiceStatus Status { get; init; }
}

/// <summary>Body of <c>POST /api/subscribe/{link}/unregister</c>.</summary>
public class UnregisterClientDeviceRequest
{
    [Required(ErrorMessage = "Device token is required.")]
    [MaxLength(512)]
    public string Token { get; set; } = string.Empty;
}

/// <summary>Body of <c>POST /api/notifications/test</c> (optional).</summary>
public class TestPushRequest
{
    /// <summary>Only this device; all of your devices when empty.</summary>
    public int? DeviceId { get; set; }
}

/// <summary>
/// What the browser needs to register for push: the public Firebase web-app values, and whether push
/// can work at all on this server.
/// </summary>
public class PushConfigDto
{
    /// <summary>Server key and web values are configured: devices can be turned on.</summary>
    public bool Enabled { get; init; }

    /// <summary>Why <see cref="Enabled"/> is false, for the Settings page.</summary>
    public string? Reason { get; init; }

    public string? ApiKey { get; init; }
    public string? AuthDomain { get; init; }
    public string? ProjectId { get; init; }
    public string? MessagingSenderId { get; init; }
    public string? AppId { get; init; }
    public string? VapidKey { get; init; }
}
