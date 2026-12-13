namespace ClientExpiryReminder.API.Models;

/// <summary>Entities whose <c>CreatedAt</c> is stamped (UTC) by <c>AppDbContext</c> on insert.</summary>
public interface IHasCreatedAt
{
    DateTime CreatedAt { get; set; }
}

/// <summary>Entities whose <c>UpdatedAt</c> is stamped (UTC) by <c>AppDbContext</c> on insert and update.</summary>
public interface IHasUpdatedAt
{
    DateTime UpdatedAt { get; set; }
}
