namespace ClientExpiryReminder.API.Helpers;

/// <summary>Bound from the <c>Jwt</c> configuration section. Only the key is secret.</summary>
public class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>HMAC-SHA256 needs a key of at least this many bytes.</summary>
    public const int MinKeyBytes = 32;

    /// <summary>
    /// Secret that signs the sign-in tokens: User Secrets in development, environment variable
    /// <c>Jwt__Key</c> on the server. When empty, a random key is used until the API restarts, so
    /// everyone has to sign in again after each restart.
    /// </summary>
    public string? Key { get; set; }

    public string Issuer { get; set; } = "ClientExpiryReminder.API";
    public string Audience { get; set; } = "ClientExpiryReminder.UI";

    /// <summary>How long a sign-in lasts.</summary>
    public int ExpiryMinutes { get; set; } = 480;
}

/// <summary>
/// Bound from the <c>Seed</c> configuration section: the first super admin, created at start-up only
/// while there is no super admin. Set with User Secrets or <c>Seed__AdminEmail</c> / <c>Seed__AdminPassword</c>.
/// </summary>
public class SeedOptions
{
    public const string SectionName = "Seed";

    public string? AdminEmail { get; set; }
    public string? AdminPassword { get; set; }
    public string AdminName { get; set; } = "Super Admin";
}
