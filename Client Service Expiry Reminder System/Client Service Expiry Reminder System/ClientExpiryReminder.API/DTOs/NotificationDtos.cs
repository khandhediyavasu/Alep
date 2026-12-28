using System.ComponentModel.DataAnnotations;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.DTOs;

/// <summary>One row of the Notification History page.</summary>
public class NotificationLogDto
{
    public long Id { get; init; }
    public NotificationType NotificationType { get; init; }
    public int? ClientId { get; init; }

    /// <summary>Shown even when the client has since been deleted.</summary>
    public string? ClientName { get; init; }

    public bool ClientDeleted { get; init; }

    /// <summary>Set on thank-you emails: the inquiry they were sent for.</summary>
    public int? InquiryId { get; init; }

    /// <summary>Greeting emails: the greeting they were made from.</summary>
    public int? GreetingId { get; init; }
    public ServiceType? ServiceType { get; init; }
    public DateOnly? ExpiryDate { get; init; }

    /// <summary>The reminder interval: 30, 15, 7, 3, 1 or 0 days before expiry.</summary>
    public int? ReminderDays { get; init; }

    public NotificationChannel NotificationChannel { get; init; }
    public string? Recipient { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public DeliveryStatus DeliveryStatus { get; init; }
    public int AttemptCount { get; init; }

    /// <summary>UTC: when the notification was generated.</summary>
    public DateTime CreatedAt { get; init; }

    public DateTime? SentAt { get; init; }
    public DateTime? LastAttemptAt { get; init; }
    public string? ErrorMessage { get; init; }

    /// <summary>True for failed (or stuck) reminders, which the Retry button can resend.</summary>
    public bool CanRetry { get; init; }
}

/// <summary>Query string of <c>GET /api/notifications/history</c>. Newest first.</summary>
public class NotificationHistoryQuery : IValidatableObject
{
    /// <summary>Generated on or after this date (business time zone, yyyy-MM-dd).</summary>
    public DateOnly? FromDate { get; set; }

    /// <summary>Generated on or before this date (business time zone, yyyy-MM-dd).</summary>
    public DateOnly? ToDate { get; set; }

    public int? ClientId { get; set; }

    /// <summary>Client name contains this text.</summary>
    [StringLength(100)]
    public string? ClientName { get; set; }

    public ServiceType? ServiceType { get; set; }
    public NotificationChannel? Channel { get; set; }
    public DeliveryStatus? Status { get; set; }
    public NotificationType? Type { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Page must be 1 or more.")]
    public int Page { get; set; } = 1;

    [Range(1, 100, ErrorMessage = "Page size must be between 1 and 100.")]
    public int PageSize { get; set; } = 25;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (FromDate is { } from && ToDate is { } to && from > to)
            yield return new ValidationResult(ValidationMessages.DateRangeOrder, [nameof(FromDate)]);
    }
}

/// <summary>
/// Reminder and notification settings (the Settings page). Read and written as a whole.
/// Validated by <c>ReminderSettingsService</c>, so every problem is reported in one response.
/// </summary>
public class ReminderSettingsDto
{
    /// <summary>Master switch for the daily reminder job.</summary>
    public bool ReminderEnabled { get; set; }

    /// <summary>Daily run time, 24-hour "HH:mm", in the business time zone.</summary>
    public string RunTime { get; set; } = "09:00";

    /// <summary>Days before expiry on which reminders are sent (0–365, at most 10), e.g. [30, 15, 7, 3, 1, 0].</summary>
    public List<int> IntervalDays { get; set; } = [];

    /// <summary>A service is "Expiring Soon" when this many days or fewer remain (1–365).</summary>
    public int ExpiringSoonDays { get; set; } = 30;

    /// <summary>Automatic retries for a failed notification (0–10).</summary>
    public int MaxRetryAttempts { get; set; } = 3;

    public bool PushEnabled { get; set; }
    public bool EmailEnabled { get; set; }

    /// <summary>Admin addresses that receive reminder e-mails.</summary>
    public List<string> AdminEmailRecipients { get; set; } = [];

    /// <summary>Also e-mail each reminder to the client's own address.</summary>
    public bool ClientEmailEnabled { get; set; }

    /// <summary>Push each reminder to the client's own devices (turned on through their sign-up link).</summary>
    public bool ClientPushEnabled { get; set; }

    /// <summary>Send admins a weekly summary of open inquiries and follow-ups.</summary>
    public bool InquirySummaryEnabled { get; set; }

    /// <summary>Day of the week the inquiry summary goes out ("Monday" … "Sunday"), at <see cref="RunTime"/>.</summary>
    public string InquirySummaryDay { get; set; } = "Monday";

    /// <summary>Email the inquiry summary to <see cref="AdminEmailRecipients"/>.</summary>
    public bool InquiryEmailEnabled { get; set; }

    /// <summary>Send the inquiry summary as a phone notification to admin devices.</summary>
    public bool InquiryPushEnabled { get; set; }
}

/// <summary>What sending the inquiry summary did.</summary>
public class InquirySummaryResultDto
{
    public int Sent { get; init; }
    public int Failed { get; init; }

    /// <summary>True when there was nothing to report, so nothing was sent.</summary>
    public bool NothingToReport { get; init; }

    /// <summary>e.g. "5 open · 3 follow-ups due this week (1 overdue) · 2 ready to convert".</summary>
    public string? Headline { get; init; }

    public IReadOnlyList<string> ChannelsUsed { get; init; } = [];
    public IReadOnlyList<string> ChannelsSkipped { get; init; } = [];
    public string Message { get; init; } = string.Empty;
}

/// <summary>What one reminder pass did.</summary>
public class ReminderRunResultDto
{
    /// <summary>The business date the pass ran for.</summary>
    public DateOnly RunDate { get; init; }

    /// <summary>Scheduled (the daily job) or Manual (Run now).</summary>
    public string Trigger { get; init; } = string.Empty;

    public DateTime StartedAt { get; init; }
    public DateTime FinishedAt { get; init; }

    /// <summary>Services expiring within the largest reminder interval.</summary>
    public int ServicesChecked { get; init; }

    /// <summary>Of those, services with a reminder interval due today.</summary>
    public int RemindersDue { get; init; }

    public int Sent { get; init; }
    public int Failed { get; init; }

    /// <summary>Reminders already sent earlier for the same interval and channel (not sent again).</summary>
    public int AlreadySent { get; init; }

    /// <summary>Reminders due today but not sent because the client is On hold or Inactive.</summary>
    public int SkippedNotActiveClients { get; init; }

    /// <summary>Channels used in this pass, e.g. ["Email"].</summary>
    public IReadOnlyList<string> ChannelsUsed { get; init; } = [];

    /// <summary>Channels not used, with the reason, e.g. "Push: no devices registered".</summary>
    public IReadOnlyList<string> ChannelsSkipped { get; init; } = [];

    /// <summary>Set when the pass stopped because of an error.</summary>
    public string? Error { get; init; }
}

/// <summary>Scheduler state and channel readiness, shown on the Settings page.</summary>
public class ReminderStatusDto
{
    public bool ReminderEnabled { get; init; }
    public string RunTime { get; init; } = string.Empty;
    public string TimeZone { get; init; } = string.Empty;
    public DateOnly Today { get; init; }

    /// <summary>Business date of the last completed daily pass.</summary>
    public DateOnly? LastRunDate { get; init; }

    /// <summary>Next daily pass (business time zone, with offset); null when the job is off.</summary>
    public DateTimeOffset? NextRunAt { get; init; }

    /// <summary>Result of the last pass since the API started (scheduled or manual).</summary>
    public ReminderRunResultDto? LastRun { get; init; }

    public bool EmailConfigured { get; init; }

    /// <summary>"pickup folder" in development, otherwise the SMTP host.</summary>
    public string? EmailDelivery { get; init; }

    /// <summary>Development: e-mails are saved as files on the server, not delivered.</summary>
    public bool EmailSavedToFolder { get; init; }

    public bool PushConfigured { get; init; }

    /// <summary>Admin devices that receive every reminder.</summary>
    public int ActiveDevices { get; init; }

    /// <summary>Clients with at least one device turned on through their sign-up link.</summary>
    public int ClientsWithPush { get; init; }
    public int PendingRetries { get; init; }

    public bool InquirySummaryEnabled { get; init; }

    /// <summary>Next weekly inquiry summary (business time zone, with offset); null when it is off.</summary>
    public DateTimeOffset? InquirySummaryNextAt { get; init; }

    /// <summary>Business date the last weekly inquiry summary went out.</summary>
    public DateOnly? InquirySummaryLastSentDate { get; init; }
}
