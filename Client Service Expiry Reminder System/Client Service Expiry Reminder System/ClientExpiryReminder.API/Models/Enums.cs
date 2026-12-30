namespace ClientExpiryReminder.API.Models;

/// <summary>The three regulatory services a client can hold.</summary>
public enum ServiceType
{
    /// <summary>Consent to Establish.</summary>
    CTE,
    /// <summary>Consolidated Consent and Authorisation.</summary>
    CCA,
    /// <summary>Central Ground Water Authority NOC.</summary>
    CGWA,
    /// <summary>Any other service; its name is the client's <c>OtherServiceName</c>.</summary>
    Other
}

/// <summary>
/// The client's status, chosen by the user. Only Active clients get automatic reminders; On hold and Inactive
/// clients stay in lists and reports. (Deleting a client is separate: see Client.IsActive.)
/// </summary>
public enum ClientAccountStatus
{
    Active,
    OnHold,
    Inactive,

    /// <summary>A prospective client who asked about services: no reminders, service dates optional.</summary>
    Enquiry
}

/// <summary>Computed (never stored) status of a service relative to today.</summary>
public enum ServiceStatus
{
    Active,
    ExpiringSoon,
    Expired
}

public enum NotificationType
{
    /// <summary>Sent by the daily reminder job (or "Send due reminders now").</summary>
    Reminder,
    Test,
    /// <summary>Sent by hand from a client's page ("Send reminder email"), outside the schedule.</summary>
    Manual,
    /// <summary>The weekly inquiry summary to admins (or "Send inquiry summary now").</summary>
    InquirySummary,
    /// <summary>The thank-you letter with the documents list, emailed to the person who made an inquiry.</summary>
    InquiryThankYou,
    /// <summary>A festival or New Year email to a client.</summary>
    Greeting
}

public enum NotificationChannel
{
    /// <summary>Firebase Cloud Messaging push to registered admin devices.</summary>
    Push,
    /// <summary>E-mail to the configured admin recipients.</summary>
    Email,
    /// <summary>E-mail directly to the client (optional).</summary>
    ClientEmail,
    /// <summary>Push to the client's own devices, turned on through the client's personal sign-up link.</summary>
    ClientPush
}

public enum DeliveryStatus
{
    Pending,
    Sent,
    Failed
}

public enum DevicePlatform
{
    Android,
    iOS,
    Desktop,
    Unknown
}
