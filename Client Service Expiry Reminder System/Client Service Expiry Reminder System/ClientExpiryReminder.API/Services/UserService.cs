using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClientExpiryReminder.API.Services;

/// <summary>The people who can sign in. Used by super admins only.</summary>
public interface IUserService
{
    Task<IReadOnlyList<UserDto>> GetUsersAsync(CancellationToken cancellationToken = default);
    Task<UserDto> GetUserAsync(int id, CancellationToken cancellationToken = default);
    Task<UserDto> CreateUserAsync(UserCreateRequest request, CancellationToken cancellationToken = default);

    /// <summary><c>currentUserId</c> is the super admin making the change: they can't lock themselves out.</summary>
    Task<UserDto> UpdateUserAsync(int id, UserUpdateRequest request, int currentUserId, CancellationToken cancellationToken = default);

    /// <summary>Sets a new password and ends the user's sign-ins.</summary>
    Task ResetPasswordAsync(int id, ResetPasswordRequest request, int currentUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// For the server's command line (<see cref="SuperAdminCommand"/>): creates this super admin, or gives an existing
    /// user this password, the super admin role and a working sign-in. Returns true when the user is new.
    /// </summary>
    Task<bool> SetSuperAdminAsync(string email, string password, CancellationToken cancellationToken = default);
}

public class UserService(
    IRepository<User> users,
    IRepository<Role> roles,
    IPasswordHasher<User> passwordHasher,
    ILogger<UserService> logger) : IUserService
{
    public async Task<IReadOnlyList<UserDto>> GetUsersAsync(CancellationToken cancellationToken = default)
    {
        var list = await users.Query().Include(u => u.Role).OrderBy(u => u.FullName).ToListAsync(cancellationToken);
        return list.Select(ToDto).ToList();
    }

    public async Task<UserDto> GetUserAsync(int id, CancellationToken cancellationToken = default) =>
        ToDto(await FindAsync(id, cancellationToken));

    public async Task<UserDto> CreateUserAsync(UserCreateRequest request, CancellationToken cancellationToken = default)
    {
        var user = new User();
        await ApplyAsync(user, request, cancellationToken);
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);

        await users.AddAsync(user, cancellationToken);
        await users.SaveChangesAsync(cancellationToken);
        logger.LogInformation("User {UserId} created with role {Role}", user.Id, request.Role);
        return ToDto(user);
    }

    public async Task<UserDto> UpdateUserAsync(
        int id, UserUpdateRequest request, int currentUserId, CancellationToken cancellationToken = default)
    {
        var user = await FindAsync(id, cancellationToken);

        // The super admin making changes always stays one, so there is always someone who can manage users.
        if (id == currentUserId)
        {
            if (!request.IsActive)
                throw BusinessValidationException.ForField("isActive", "You can't turn off your own account.");
            if (request.Role != Role.SuperAdmin)
                throw BusinessValidationException.ForField("role", "You can't remove your own super admin role.");
        }

        await ApplyAsync(user, request, cancellationToken);
        await users.SaveChangesAsync(cancellationToken);
        logger.LogInformation("User {UserId} updated (role {Role}, active {IsActive})", id, request.Role, request.IsActive);
        return ToDto(user);
    }

    public async Task ResetPasswordAsync(
        int id, ResetPasswordRequest request, int currentUserId, CancellationToken cancellationToken = default)
    {
        if (id == currentUserId)
            throw new BusinessValidationException("Use Change password in the account menu for your own password.");

        var user = await FindAsync(id, cancellationToken);
        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        await users.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Password of user {UserId} was reset", id);
    }

    public async Task<bool> SetSuperAdminAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        email = AuthService.NormalizeEmail(email);
        if (!ValidationRules.IsEmail(email) || email.Length > 256)
            throw BusinessValidationException.ForField("email", "Enter a valid email address.");
        if (password.Length is < PasswordRules.MinLength or > PasswordRules.MaxLength)
            throw BusinessValidationException.ForField("password", PasswordRules.WrongLength);

        var user = await users.Query().AsTracking().FirstOrDefaultAsync(u => u.Email == email, cancellationToken);
        var isNew = user is null;
        user ??= new User { FullName = "Super Admin", Email = email };
        user.Role = await roles.Query().AsTracking().FirstAsync(r => r.Name == Role.SuperAdmin, cancellationToken);
        user.IsActive = true;
        user.PasswordHash = passwordHasher.HashPassword(user, password);

        if (isNew)
            await users.AddAsync(user, cancellationToken);
        await users.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Super admin {UserId} was set from the command line", user.Id);
        return isNew;
    }

    internal static UserDto ToDto(User user) => new()
    {
        Id = user.Id,
        FullName = user.FullName,
        Email = user.Email,
        Role = user.Role?.Name ?? string.Empty,
        IsActive = user.IsActive,
        LastLoginAt = user.LastLoginAt,
        CreatedAt = user.CreatedAt
    };

    private async Task ApplyAsync(User user, UserUpdateRequest request, CancellationToken cancellationToken)
    {
        var email = AuthService.NormalizeEmail(request.Email);
        if (await users.AnyAsync(u => u.Email == email && u.Id != user.Id, cancellationToken))
            throw BusinessValidationException.ForField("email", "Another user already has this email address.");

        var role = await roles.Query().AsTracking().FirstOrDefaultAsync(r => r.Name == request.Role, cancellationToken)
                   ?? throw BusinessValidationException.ForField("role", "Choose User or Super admin.");

        user.FullName = request.FullName.Trim();
        user.Email = email;
        user.Role = role;
        user.RoleId = role.Id;
        user.IsActive = request.IsActive;
    }

    private async Task<User> FindAsync(int id, CancellationToken cancellationToken) =>
        await users.Query().AsTracking().Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == id, cancellationToken)
        ?? throw NotFoundException.For("User", id);
}
