using System.Security.Claims;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace ClientExpiryReminder.API.Services;

/// <summary>Signing in, checking that a sign-in is still good, and changing one's own password.</summary>
public interface IAuthService
{
    Task<LoginResultDto> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<UserDto> GetProfileAsync(int userId, CancellationToken cancellationToken = default);

    /// <summary>Returns a new sign-in: the change ends all earlier ones, including the caller's.</summary>
    Task<LoginResultDto> ChangePasswordAsync(int userId, ChangePasswordRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// The user behind a valid token as they are now, or null when they were disabled or their password
    /// changed since. Runs on every request, so both take effect at once, as does a changed role.
    /// </summary>
    Task<ClaimsPrincipal?> RefreshPrincipalAsync(ClaimsPrincipal tokenPrincipal, CancellationToken cancellationToken = default);
}

public class AuthService(
    IRepository<User> users,
    ITokenService tokens,
    IPasswordHasher<User> passwordHasher,
    IMemoryCache cache,
    IClock clock,
    ILogger<AuthService> logger) : IAuthService
{
    /// <summary>Wrong passwords allowed for one email address before it has to wait.</summary>
    internal const int MaxFailures = 5;
    internal static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(5);

    private const string WrongCredentials = "The email address or password is not correct.";

    /// <summary>Checked for unknown addresses, so they take as long to refuse as a wrong password.</summary>
    private static readonly string DecoyHash = new PasswordHasher<User>().HashPassword(new User(), Guid.NewGuid().ToString());

    public async Task<LoginResultDto> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var email = NormalizeEmail(request.Email);
        var failures = FailuresFor($"login:{email}");
        ThrowIfTooMany(failures);

        var user = await users.Query().AsTracking().Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

        if (!PasswordMatches(user, request.Password))
        {
            failures.Add();
            logger.LogWarning("Failed sign-in for user {UserId}", user?.Id);
            throw new UnauthorizedException(WrongCredentials);
        }

        if (!user!.IsActive)
            throw new UnauthorizedException("This account is turned off. Ask your super admin to turn it on.");

        failures.Reset();
        user.LastLoginAt = clock.UtcNow;
        await users.SaveChangesAsync(cancellationToken);
        logger.LogInformation("User {UserId} signed in", user.Id);
        return SignIn(user);
    }

    public async Task<UserDto> GetProfileAsync(int userId, CancellationToken cancellationToken = default) =>
        UserService.ToDto(await FindAsync(userId, cancellationToken));

    public async Task<LoginResultDto> ChangePasswordAsync(
        int userId, ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        var failures = FailuresFor($"change-password:{userId}");
        ThrowIfTooMany(failures);

        var user = await FindAsync(userId, cancellationToken);
        if (!PasswordMatches(user, request.CurrentPassword))
        {
            failures.Add();
            throw BusinessValidationException.ForField("currentPassword", "The current password is not correct.");
        }

        failures.Reset();
        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        await users.SaveChangesAsync(cancellationToken);
        logger.LogInformation("User {UserId} changed their password", user.Id);
        return SignIn(user);
    }

    public async Task<ClaimsPrincipal?> RefreshPrincipalAsync(
        ClaimsPrincipal tokenPrincipal, CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(tokenPrincipal.FindFirstValue(AuthClaims.UserId), out var userId))
            return null;

        var user = await users.Query()
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => new { u.FullName, u.PasswordHash, Role = u.Role!.Name })
            .FirstOrDefaultAsync(cancellationToken);
        if (user is null
            || TokenService.PasswordStamp(user.PasswordHash) != tokenPrincipal.FindFirstValue(AuthClaims.PasswordStamp))
            return null;

        return new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(AuthClaims.UserId, userId.ToString()),
            new Claim(AuthClaims.Name, user.FullName),
            new Claim(AuthClaims.Role, user.Role)
        ], tokenPrincipal.Identity?.AuthenticationType, AuthClaims.Name, AuthClaims.Role));
    }

    internal static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private async Task<User> FindAsync(int userId, CancellationToken cancellationToken) =>
        await users.Query().AsTracking().Include(u => u.Role).FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
        ?? throw new UnauthorizedException("Please sign in.");

    private bool PasswordMatches(User? user, string password) =>
        passwordHasher.VerifyHashedPassword(user ?? new User(), user?.PasswordHash ?? DecoyHash, password)
            != PasswordVerificationResult.Failed
        && user is not null;

    private LoginResultDto SignIn(User user)
    {
        var (token, expiresAt) = tokens.Create(user, user.Role!.Name);
        return new LoginResultDto { Token = token, ExpiresAt = expiresAt, User = UserService.ToDto(user) };
    }

    // ----- Slowing down password guessing -----

    private FailureCounter FailuresFor(string key) =>
        cache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = FailureWindow;
            return new FailureCounter();
        })!;

    private static void ThrowIfTooMany(FailureCounter failures)
    {
        if (failures.Count >= MaxFailures)
            throw new TooManyAttemptsException("Too many wrong passwords. Wait 5 minutes, then try again.");
    }

    private sealed class FailureCounter
    {
        private int _count;
        public int Count => Volatile.Read(ref _count);
        public void Add() => Interlocked.Increment(ref _count);
        public void Reset() => Interlocked.Exchange(ref _count, 0);
    }
}
