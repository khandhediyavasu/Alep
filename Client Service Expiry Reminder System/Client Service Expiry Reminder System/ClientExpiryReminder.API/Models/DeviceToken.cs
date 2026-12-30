namespace ClientExpiryReminder.API.Models;

/// <summary>A browser or phone that receives push notifications through Firebase Cloud Messaging.</summary>
public class DeviceToken : IHasCreatedAt
{
    public int Id { get; set; }
    /// <summary>The signed-in user who turned the device on. Null for clients' devices and ones registered before sign-in existed.</summary>
    public int? UserId { get; set; }
    public User? User { get; set; }

    /// <summary>
    /// Set when a client turned the device on through their personal sign-up link: the device then gets
    /// that client's reminders only. Null = an admin device, which gets every reminder.
    /// </summary>
    public int? ClientId { get; set; }
    public Client? Client { get; set; }

    /// <summary>
    /// The device's FCM address (column <c>DeviceToken</c>): its Firebase Installation ID (FID) from the
    /// Firebase JS SDK's <c>onRegistered</c>. Older SDKs gave a registration token; both fit this column.
    /// </summary>
    public string Token { get; set; } = string.Empty;

    public DevicePlatform Platform { get; set; } = DevicePlatform.Unknown;
    public string? DeviceName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastSeenAt { get; set; }
    public bool IsActive { get; set; } = true;
}
