namespace ClientExpiryReminder.API.Models;

/// <summary>
/// One row per reminder per channel (or per test notification).
/// Retries update the same row; a filtered unique index prevents duplicate reminders.
/// </summary>
public class NotificationLog : IHasCreatedAt
{
    public long Id { get; set; }
    public NotificationType NotificationType { get; set; } = NotificationType.Reminder;

    /// <summary>Required for reminders; null for test notifications.</summary>
    public int? ClientId { get; set; }
    public Client? Client { get; set; }

    /// <summary>The inquiry an <see cref="NotificationType.InquiryThankYou"/> email was sent for.</summary>
    public int? InquiryId { get; set; }

    /// <summary>The greeting a <see cref="NotificationType.Greeting"/> email was made from.</summary>
    public int? GreetingId { get; set; }

    public ServiceType? ServiceType { get; set; }

    /// <summary>For ServiceType Other: the ClientOtherServices row reminded about (kept if that service is removed later).</summary>
    public int? OtherServiceId { get; set; }

    /// <summary>The expiry date this reminder was about (a renewal starts a new cycle).</summary>
    public DateOnly? ExpiryDate { get; set; }

    /// <summary>The reminder interval (30, 15, 7, 3, 1, 0).</summary>
    public short? ReminderDays { get; set; }

    public NotificationChannel NotificationChannel { get; set; }
    public string? Recipient { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public DeliveryStatus DeliveryStatus { get; set; } = DeliveryStatus.Pending;
    public int AttemptCount { get; set; }

    /// <summary>Notification date (UTC): when the reminder was generated.</summary>
    public DateTime CreatedAt { get; set; }

    public DateTime? SentAt { get; set; }
    public DateTime? LastAttemptAt { get; set; }
    public string? ErrorMessage { get; set; }
}
