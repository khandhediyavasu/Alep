namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// Names, defaults and descriptions of the rows in <c>ApplicationSettings</c>.
/// This list is the single source used by the seeder and by <c>SettingsService</c> fallbacks.
/// Secrets (SMTP password, Firebase credentials, JWT key) are never stored here.
/// </summary>
public static class SettingKeys
{
    public const string ReminderEnabled = "Reminder.Enabled";
    public const string ReminderRunTime = "Reminder.RunTime";
    public const string ReminderIntervalDays = "Reminder.IntervalDays";
    public const string ReminderExpiringSoonDays = "Reminder.ExpiringSoonDays";
    public const string ReminderMaxRetryAttempts = "Reminder.MaxRetryAttempts";
    public const string ReminderLastRunDate = "Reminder.LastRunDate";
    public const string PushEnabled = "Notification.PushEnabled";
    public const string EmailEnabled = "Notification.EmailEnabled";
    public const string AdminEmailRecipients = "Notification.AdminEmailRecipients";
    public const string ClientEmailEnabled = "Notification.ClientEmailEnabled";
    public const string ClientPushEnabled = "Notification.ClientPushEnabled";

    public sealed record SettingDefinition(string Name, string DefaultValue, string Description);

    public static readonly IReadOnlyList<SettingDefinition> Definitions =
    [
        new(ReminderEnabled, "true", "Master switch for the daily reminder job."),
        new(ReminderRunTime, "09:00", "Daily run time (24-hour HH:mm) in the server's configured time zone."),
        new(ReminderIntervalDays, "30,15,7,3,1,0", "Days before expiry on which reminders are sent (comma-separated)."),
        new(ReminderExpiringSoonDays, "30", "A service is \"Expiring Soon\" when this many days or fewer remain."),
        new(ReminderMaxRetryAttempts, "3", "Automatic retry limit for failed notifications."),
        new(ReminderLastRunDate, "", "System-managed: date of the last completed daily run. Do not edit."),
        new(PushEnabled, "true", "Send push notifications (FCM) to registered admin devices."),
        new(EmailEnabled, "false", "Send reminder e-mails to admin recipients (requires SMTP configuration)."),
        new(AdminEmailRecipients, "", "Comma-separated admin e-mail addresses for reminders."),
        new(ClientEmailEnabled, "false", "Also e-mail the reminder directly to the client."),
        new(ClientPushEnabled, "true", "Push the reminder to the client's own devices (turned on through their sign-up link)."),
    ];

    public static string DefaultFor(string name) =>
        Definitions.FirstOrDefault(d => d.Name == name)?.DefaultValue ?? string.Empty;
}
