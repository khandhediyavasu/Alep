namespace ClientExpiryReminder.API.Models;

public class User : IHasCreatedAt, IHasUpdatedAt
{
    public int Id { get; set; }
    public string FullName { get; set; } = string.Empty;

    /// <summary>Login name.</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>ASP.NET Core Identity PasswordHasher (PBKDF2) hash. Never plain text.</summary>
    public string PasswordHash { get; set; } = string.Empty;

    public int RoleId { get; set; }
    public Role? Role { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime? LastLoginAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ICollection<DeviceToken> DeviceTokens { get; set; } = new List<DeviceToken>();
}
