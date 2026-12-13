namespace ClientExpiryReminder.API.Models;

public class Role : IHasCreatedAt
{
    /// <summary>Name of the built-in administrator role.</summary>
    public const string Admin = "Admin";

    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; }

    public ICollection<User> Users { get; set; } = new List<User>();
}
