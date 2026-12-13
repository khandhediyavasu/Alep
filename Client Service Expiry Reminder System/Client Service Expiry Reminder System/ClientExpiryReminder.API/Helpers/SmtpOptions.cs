namespace ClientExpiryReminder.API.Helpers;

/// <summary>
/// Bound from the <c>Smtp</c> configuration section. Only the password is secret: set it with
/// User Secrets in development (<c>dotnet user-secrets set "Smtp:Password" "..."</c>) and the
/// environment variable <c>Smtp__Password</c> on the server. Never put it in appsettings*.json.
/// </summary>
public class SmtpOptions
{
    public const string SectionName = "Smtp";

    /// <summary>SMTP server, e.g. <c>smtp.office365.com</c> or <c>smtp.gmail.com</c>. Empty = e-mail not configured.</summary>
    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    /// <summary>
    /// <c>Auto</c> (default), <c>StartTls</c> (port 587), <c>SslOnConnect</c> (port 465) or <c>None</c>
    /// (only for a trusted internal relay).
    /// </summary>
    public string Security { get; set; } = "Auto";

    /// <summary>Login name; leave empty for a relay that does not require authentication.</summary>
    public string? UserName { get; set; }

    /// <summary>Secret: User Secrets / environment variable only.</summary>
    public string? Password { get; set; }

    /// <summary>Sender address, e.g. <c>reminders@yourcompany.com</c>.</summary>
    public string? FromAddress { get; set; }

    public string FromName { get; set; } = "ALEP Environmental Services";

    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// Development / testing: when set, e-mails are written as <c>.eml</c> files to this folder
    /// instead of being sent. Open them with Outlook or any mail client to check the content.
    /// </summary>
    public string? PickupDirectory { get; set; }

    public bool UsesPickupDirectory => !string.IsNullOrWhiteSpace(PickupDirectory);

    public bool IsConfigured =>
        UsesPickupDirectory || (!string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(FromAddress));
}
