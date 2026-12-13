using System.Globalization;
using System.Net;
using ClientExpiryReminder.API.Models;

namespace ClientExpiryReminder.API.Helpers;

/// <summary>The facts a reminder message is built from.</summary>
public sealed record ReminderFacts(
    string ClientName,
    string Area,
    string PhoneNumber,
    string EmailAddress,
    ServiceType ServiceType,
    DateOnly ExpiryDate,
    int DaysRemaining,
    string? OtherServiceName = null)
{
    /// <summary>"CTE", or the other service's own name.</summary>
    public string ShortName => NotificationTemplates.ShortName(ServiceType, OtherServiceName);

    /// <summary>"CTE (Consent to Establish)", or the other service's own name.</summary>
    public string LongName => NotificationTemplates.LongName(ServiceType, OtherServiceName);
}

/// <summary>A rendered notification: title/subject plus plain-text and HTML bodies.</summary>
public sealed record NotificationContent(string Title, string Message, string? HtmlBody = null);

/// <summary>
/// Reminder wording (architecture §6.4). The admin message is the one stored in NotificationLogs
/// and shown on the Notification History page.
/// </summary>
public static class NotificationTemplates
{
    public const string ReminderTitle = "Expiry Reminder";

    public static string ShortName(ServiceType type, string? otherName) =>
        type == ServiceType.Other && !string.IsNullOrWhiteSpace(otherName) ? otherName : type.ToString();

    public static string LongName(ServiceType type, string? otherName) =>
        type == ServiceType.Other ? ShortName(type, otherName) : $"{type} ({ServiceName(type)})";

    public static string ServiceName(ServiceType type) => type switch
    {
        ServiceType.CTE => "Consent to Establish",
        ServiceType.CCA => "Consolidated Consent & Authorisation",
        ServiceType.CGWA => "Central Ground Water Authority NOC",
        ServiceType.Other => "Other service",
        _ => type.ToString()
    };

    public static string FormatDate(DateOnly date) => date.ToString("dd-MM-yyyy", CultureInfo.InvariantCulture);

    /// <summary>"expires in 7 days", "expires tomorrow", "expires today", "expired 2 days ago".</summary>
    public static string DescribeExpiry(int daysRemaining) => daysRemaining switch
    {
        > 1 => $"expires in {daysRemaining} days",
        1 => "expires tomorrow",
        0 => "expires today",
        -1 => "expired yesterday",
        _ => $"expired {-daysRemaining} days ago"
    };

    /// <summary>"7 days before expiry", "1 day before expiry", "On the expiry date".</summary>
    public static string DescribeInterval(int reminderDays) => reminderDays switch
    {
        0 => "On the expiry date",
        1 => "1 day before expiry",
        _ => $"{reminderDays} days before expiry"
    };

    /// <summary>
    /// Admin reminder (push and admin e-mail), e.g.
    /// "ABC Industries – CTE service expires in 7 days (31-12-2026)."
    /// </summary>
    public static NotificationContent AdminReminder(ReminderFacts f)
    {
        var line = $"{f.ClientName} – {f.ShortName} service {DescribeExpiry(f.DaysRemaining)} ({FormatDate(f.ExpiryDate)}).";
        var html =
            $"""
            <p style="font-size:15px">{Encode(line)}</p>
            <table cellpadding="6" style="border-collapse:collapse;font-size:14px">
              <tr><td><b>Client</b></td><td>{Encode(f.ClientName)}</td></tr>
              <tr><td><b>Area</b></td><td>{Encode(f.Area)}</td></tr>
              <tr><td><b>Phone</b></td><td>{Encode(PhoneNumberHelper.Format(f.PhoneNumber))}</td></tr>
              <tr><td><b>Email</b></td><td>{Encode(f.EmailAddress)}</td></tr>
              <tr><td><b>Service</b></td><td>{Encode(f.LongName)}</td></tr>
              <tr><td><b>Valid up to</b></td><td>{FormatDate(f.ExpiryDate)}</td></tr>
            </table>
            <p style="color:#666;font-size:12px">Sent automatically by Client Expiry Reminder.</p>
            """;
        return new NotificationContent(ReminderTitle, line, html);
    }

    /// <summary>
    /// E-mail sent directly to the client (Notification.ClientEmailEnabled). When <paramref name="pushLink"/> is
    /// given, the e-mail also offers the client's personal link to get these reminders as phone notifications.
    /// </summary>
    public static NotificationContent ClientReminder(ReminderFacts f, string? pushLink = null)
    {
        var service = f.LongName;
        var subject = $"Reminder: your {f.ShortName} {DescribeExpiry(f.DaysRemaining)} ({FormatDate(f.ExpiryDate)})";
        var text =
            $"Dear {f.ClientName},\n\n" +
            $"This is a reminder that your {service} is valid up to {FormatDate(f.ExpiryDate)} and " +
            $"{DescribeExpiry(f.DaysRemaining)}. Please start the renewal process in time.\n\n" +
            (pushLink is null ? "" : $"Get these reminders as notifications on your phone: {pushLink}\n\n") +
            "Regards,";
        var linkHtml = pushLink is null ? "" :
            $"""
            <p style="font-size:13px">Get these reminders as notifications on your phone:
            <a href="{Encode(pushLink)}">turn on notifications</a>.</p>
            """;
        var html =
            $"""
            <p>Dear {Encode(f.ClientName)},</p>
            <p>This is a reminder that your <b>{Encode(service)}</b> is valid up to <b>{FormatDate(f.ExpiryDate)}</b>
            and {DescribeExpiry(f.DaysRemaining)}. Please start the renewal process in time.</p>
            {linkHtml}
            <p>Regards,</p>
            """;
        return new NotificationContent(subject, text, html);
    }

    /// <summary>
    /// E-mail sent by hand from the client's page: every service that is expiring soon or expired, in one message.
    /// </summary>
    public static NotificationContent ClientManualReminder(
        string clientName, IReadOnlyList<(string ShortName, string LongName, DateOnly ExpiryDate, int DaysRemaining)> services,
        string? pushLink)
    {
        string Line((string ShortName, string LongName, DateOnly ExpiryDate, int DaysRemaining) s) =>
            $"{s.LongName}: valid up to {FormatDate(s.ExpiryDate)}, {DescribeExpiry(s.DaysRemaining)}";

        var subject = services.Count == 1
            ? $"Renewal reminder: your {services[0].ShortName} {DescribeExpiry(services[0].DaysRemaining)} ({FormatDate(services[0].ExpiryDate)})"
            : $"Renewal reminder: {services.Count} of your services need renewal";
        var anyExpired = services.Any(s => s.DaysRemaining < 0);
        var ask = anyExpired
            ? "Please renew as soon as possible."
            : "Please start the renewal process in time.";

        var text =
            $"Dear {clientName},\n\n" +
            "This is a reminder about the following:\n\n" +
            string.Join("\n", services.Select(s => "- " + Line(s))) + "\n\n" +
            ask + "\n\n" +
            (pushLink is null ? "" : $"Get these reminders as notifications on your phone: {pushLink}\n\n") +
            "Regards,";

        var rows = string.Join("", services.Select(s =>
            $"<li><b>{Encode(s.LongName)}</b>: valid up to <b>{FormatDate(s.ExpiryDate)}</b>, " +
            $"{DescribeExpiry(s.DaysRemaining)}</li>"));
        var linkHtml = pushLink is null ? "" :
            $"""<p style="font-size:13px">Get these reminders as notifications on your phone: <a href="{Encode(pushLink)}">turn on notifications</a>.</p>""";
        var html =
            $"""
            <p>Dear {Encode(clientName)},</p>
            <p>This is a reminder about the following:</p>
            <ul>{rows}</ul>
            <p>{ask}</p>
            {linkHtml}
            <p>Regards,</p>
            """;
        return new NotificationContent(subject, text, html);
    }

    /// <summary>
    /// Push notification on the client's own devices, e.g.
    /// "Your CTE (Consent to Establish) expires in 7 days (31-12-2026). Please renew in time."
    /// </summary>
    public static NotificationContent ClientPushReminder(ReminderFacts f) => new(
        "Renewal reminder",
        $"Your {f.LongName} {DescribeExpiry(f.DaysRemaining)} " +
        $"({FormatDate(f.ExpiryDate)}). Please renew in time.");

    /// <summary>
    /// A reminder sent by hand to the client's own phones, e.g.
    /// "Your CTE (Consent to Establish) expires in 7 days (20-12-2026). Please renew in time." or, for several,
    /// "3 of your services need renewal: CTE expires in 3 days, CCA expires tomorrow, CGWA expires today. Please renew in time."
    /// </summary>
    public static NotificationContent ClientManualPush(
        IReadOnlyList<(string ShortName, string LongName, DateOnly ExpiryDate, int DaysRemaining)> services)
    {
        var ask = services.Any(s => s.DaysRemaining < 0) ? "Please renew as soon as possible." : "Please renew in time.";
        var body = services.Count == 1
            ? $"Your {services[0].LongName} {DescribeExpiry(services[0].DaysRemaining)} ({FormatDate(services[0].ExpiryDate)}). {ask}"
            : $"{services.Count} of your services need renewal: " +
              string.Join(", ", services.Select(s => $"{s.ShortName} {DescribeExpiry(s.DaysRemaining)}")) + ". " + ask;
        return new NotificationContent("Renewal reminder", body);
    }

    public static NotificationContent TestEmail(DateTime localNow) => new(
        "Test email from Client Expiry Reminder",
        $"This is a test email sent at {localNow.ToString("dd-MM-yyyy HH:mm", CultureInfo.InvariantCulture)}. " +
        "If you received it, reminder emails are configured correctly.");

    public static NotificationContent TestPush(DateTime localNow) => new(
        "Test notification",
        $"Push notifications are working on this device. Sent {localNow.ToString("dd-MM-yyyy hh:mm tt", CultureInfo.InvariantCulture)}.");

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
