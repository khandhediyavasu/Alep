namespace ClientExpiryReminder.API.Helpers;

/// <summary>Bound from the <c>Jwt</c> configuration section. The signing key is in the <c>AppSecrets</c> table.</summary>
public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "ClientExpiryReminder.API";
    public string Audience { get; set; } = "ClientExpiryReminder.UI";

    /// <summary>How long a sign-in lasts.</summary>
    public int ExpiryMinutes { get; set; } = 480;
}

/// <summary>The secret that signs the sign-in tokens.</summary>
public sealed record SigningKey(byte[] Value);
