namespace ClientExpiryReminder.API.Helpers;

/// <summary>Bound from the <c>App</c> configuration section.</summary>
public class AppOptions
{
    public const string SectionName = "App";

    public string Name { get; set; } = "Client Expiry Reminder";

    /// <summary>
    /// IANA (e.g. <c>Asia/Kolkata</c>) or Windows (e.g. <c>India Standard Time</c>) time zone ID.
    /// Defines "today" for status calculation and the reminder schedule.
    /// </summary>
    public string TimeZone { get; set; } = "Asia/Kolkata";

    /// <summary>
    /// Public address of the web app, used to build links sent to clients (their push sign-up link).
    /// Development: <c>http://localhost:4200</c>; production: the HTTPS address of the site.
    /// </summary>
    public string PublicUrl { get; set; } = "http://localhost:4200";
}

/// <summary>Bound from the <c>Database</c> configuration section.</summary>
public class DatabaseOptions
{
    public const string SectionName = "Database";

    /// <summary>Apply pending EF Core migrations at start-up (development convenience).</summary>
    public bool MigrateOnStartup { get; set; }

    /// <summary>Insert the 12 sample clients when the Clients table is empty.</summary>
    public bool SeedSampleData { get; set; }
}

/// <summary>Bound from the <c>Cors</c> configuration section.</summary>
public class CorsOptions
{
    public const string SectionName = "Cors";
    public const string PolicyName = "UiPolicy";

    /// <summary>Origins allowed to call the API, e.g. <c>http://localhost:4200</c>.</summary>
    public string[] AllowedOrigins { get; set; } = [];
}
