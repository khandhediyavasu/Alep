namespace ClientExpiryReminder.API.Models;

public class Role : IHasCreatedAt
{
    /// <summary>Everything a user can do, plus managing the people who can sign in.</summary>
    public const string SuperAdmin = "SuperAdmin";

    /// <summary>Everyday use of the app: clients, inquiries, reports, notifications and settings.</summary>
    public const string User = "User";

    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public DateTime CreatedAt { get; set; }

    public ICollection<User> Users { get; set; } = new List<User>();
}
