namespace ClientExpiryReminder.API.Models;

/// <summary>A secret the app creates for itself, so it needs no server setup. Never returned by the API.</summary>
public class AppSecret : IHasCreatedAt
{
    /// <summary>Signs the sign-in tokens. Deleting the row signs everyone out at the next start.</summary>
    public const string SigningKey = "Jwt.SigningKey";

    public string Name { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
