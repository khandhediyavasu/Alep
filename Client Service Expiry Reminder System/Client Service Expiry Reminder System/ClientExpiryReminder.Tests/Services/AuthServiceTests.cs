using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.Repositories;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using System.Security.Claims;

namespace ClientExpiryReminder.Tests.Services;

/// <summary>Seeding the super admin, signing in, and managing users, over the EF Core in-memory provider.</summary>
public class AuthServiceTests : IDisposable
{
    private const string AdminEmail = "owner@example.com";
    private const string AdminPassword = "first-admin-pass";

    private readonly InMemoryAppDbContext _db = InMemoryAppDbContext.Create();
    private readonly PasswordHasher<User> _hasher = new();
    private readonly FixedClock _clock = new(new DateOnly(2026, 12, 30));
    private readonly TokenService _tokens = new(
        Options.Create(new JwtOptions { Key = new string('k', 40) }), TimeProvider.System, NullLogger<TokenService>.Instance);
    private readonly AuthService _auth;
    private readonly UserService _users;

    public AuthServiceTests()
    {
        _auth = new AuthService(new Repository<User>(_db), _tokens, _hasher, new MemoryCache(new MemoryCacheOptions()),
            _clock, NullLogger<AuthService>.Instance);
        _users = new UserService(new Repository<User>(_db), new Repository<Role>(_db), _hasher, NullLogger<UserService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    private Task SeedAsync(string? email = AdminEmail, string? password = AdminPassword) =>
        new DbSeeder(_db, _clock, Options.Create(new DatabaseOptions()),
            Options.Create(new SeedOptions { AdminEmail = email, AdminPassword = password }),
            _hasher, NullLogger<DbSeeder>.Instance).SeedAsync();

    private Task<LoginResultDto> LoginAsync(string email, string password) =>
        _auth.LoginAsync(new LoginRequest { Email = email, Password = password });

    private static UserCreateRequest NewUser(string email = "staff@example.com") => new()
    {
        FullName = " Staff Member ", Email = email, Password = "staff-password", Role = Role.User
    };

    private static UserUpdateRequest Update(UserDto user, string? role = null, bool? isActive = null) => new()
    {
        FullName = user.FullName, Email = user.Email, Role = role ?? user.Role, IsActive = isActive ?? user.IsActive
    };

    /// <summary>Checks a token the way the API does on each request.</summary>
    private async Task<ClaimsPrincipal?> UseTokenAsync(string token)
    {
        var result = await new JsonWebTokenHandler { MapInboundClaims = false }
            .ValidateTokenAsync(token, _tokens.ValidationParameters);
        Assert.True(result.IsValid, result.Exception?.Message);
        return await _auth.RefreshPrincipalAsync(new ClaimsPrincipal(result.ClaimsIdentity));
    }

    [Fact]
    public async Task Seed_creates_one_super_admin_who_can_sign_in()
    {
        await SeedAsync(" Owner@Example.com ");
        await SeedAsync("someone.else@example.com", "another-password");

        var user = Assert.Single(await _db.Users.ToListAsync());
        Assert.NotEqual(AdminPassword, user.PasswordHash);

        var login = await LoginAsync("OWNER@example.com", AdminPassword);
        Assert.Equal(Role.SuperAdmin, login.User.Role);
        Assert.NotNull(login.User.LastLoginAt);

        var principal = await UseTokenAsync(login.Token);
        Assert.True(principal!.IsInRole(Role.SuperAdmin));
        Assert.Equal(user.Id, principal.GetUserId());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(AdminEmail, "")]
    [InlineData(AdminEmail, "short")]
    [InlineData("not-an-email", AdminPassword)]
    public async Task Seed_skips_the_super_admin_when_its_settings_are_missing_or_bad(string? email, string? password)
    {
        await SeedAsync(email, password);
        Assert.Empty(await _db.Users.ToListAsync());
    }

    [Fact]
    public async Task Created_user_can_sign_in_but_is_not_a_super_admin()
    {
        await SeedAsync();
        var created = await _users.CreateUserAsync(NewUser(" Staff@Example.com "));

        Assert.Equal("Staff Member", created.FullName);
        Assert.Equal("staff@example.com", created.Email);

        var login = await LoginAsync("staff@example.com", "staff-password");
        var principal = await UseTokenAsync(login.Token);
        Assert.True(principal!.IsInRole(Role.User));
        Assert.False(principal.IsInRole(Role.SuperAdmin));
    }

    [Fact]
    public async Task Email_must_be_unique()
    {
        await SeedAsync();
        var ex = await Assert.ThrowsAsync<BusinessValidationException>(() => _users.CreateUserAsync(NewUser("OWNER@example.com")));
        Assert.Contains("email", ex.Errors.Keys);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_give_the_same_answer()
    {
        await SeedAsync();
        var wrong = await Assert.ThrowsAsync<UnauthorizedException>(() => LoginAsync(AdminEmail, "wrong"));
        var unknown = await Assert.ThrowsAsync<UnauthorizedException>(() => LoginAsync("nobody@example.com", "wrong"));
        Assert.Equal(wrong.Message, unknown.Message);
    }

    [Fact]
    public async Task Too_many_wrong_passwords_block_that_email_only()
    {
        await SeedAsync();
        await _users.CreateUserAsync(NewUser());
        for (var i = 0; i < AuthService.MaxFailures; i++)
            await Assert.ThrowsAsync<UnauthorizedException>(() => LoginAsync(AdminEmail, "wrong"));

        await Assert.ThrowsAsync<TooManyAttemptsException>(() => LoginAsync(AdminEmail, AdminPassword));
        await LoginAsync("staff@example.com", "staff-password");
    }

    [Fact]
    public async Task Turning_a_user_off_ends_their_sign_in_and_blocks_new_ones()
    {
        await SeedAsync();
        var admin = await LoginAsync(AdminEmail, AdminPassword);
        var staff = await _users.CreateUserAsync(NewUser());
        var login = await LoginAsync(staff.Email, "staff-password");

        await _users.UpdateUserAsync(staff.Id, Update(staff, isActive: false), admin.User.Id);

        Assert.Null(await UseTokenAsync(login.Token));
        await Assert.ThrowsAsync<UnauthorizedException>(() => LoginAsync(staff.Email, "staff-password"));
    }

    [Fact]
    public async Task Role_change_applies_to_an_existing_sign_in()
    {
        await SeedAsync();
        var admin = await LoginAsync(AdminEmail, AdminPassword);
        var staff = await _users.CreateUserAsync(NewUser());
        var login = await LoginAsync(staff.Email, "staff-password");

        await _users.UpdateUserAsync(staff.Id, Update(staff, role: Role.SuperAdmin), admin.User.Id);

        Assert.True((await UseTokenAsync(login.Token))!.IsInRole(Role.SuperAdmin));
    }

    [Fact]
    public async Task Reset_password_replaces_the_old_one_and_ends_sign_ins()
    {
        await SeedAsync();
        var admin = await LoginAsync(AdminEmail, AdminPassword);
        var staff = await _users.CreateUserAsync(NewUser());
        var login = await LoginAsync(staff.Email, "staff-password");

        await _users.ResetPasswordAsync(staff.Id, new ResetPasswordRequest { NewPassword = "brand-new-pass" }, admin.User.Id);

        Assert.Null(await UseTokenAsync(login.Token));
        await Assert.ThrowsAsync<UnauthorizedException>(() => LoginAsync(staff.Email, "staff-password"));
        await LoginAsync(staff.Email, "brand-new-pass");
    }

    [Fact]
    public async Task Change_password_needs_the_current_one_and_returns_a_fresh_sign_in()
    {
        await SeedAsync();
        var login = await LoginAsync(AdminEmail, AdminPassword);

        var ex = await Assert.ThrowsAsync<BusinessValidationException>(() => _auth.ChangePasswordAsync(login.User.Id,
            new ChangePasswordRequest { CurrentPassword = "wrong", NewPassword = "changed-password" }));
        Assert.Contains("currentPassword", ex.Errors.Keys);

        var changed = await _auth.ChangePasswordAsync(login.User.Id,
            new ChangePasswordRequest { CurrentPassword = AdminPassword, NewPassword = "changed-password" });

        Assert.Null(await UseTokenAsync(login.Token));
        Assert.NotNull(await UseTokenAsync(changed.Token));
    }

    [Fact]
    public async Task Super_admin_cannot_lock_themselves_out()
    {
        await SeedAsync();
        var me = (await LoginAsync(AdminEmail, AdminPassword)).User;

        await Assert.ThrowsAsync<BusinessValidationException>(() => _users.UpdateUserAsync(me.Id, Update(me, isActive: false), me.Id));
        await Assert.ThrowsAsync<BusinessValidationException>(() => _users.UpdateUserAsync(me.Id, Update(me, role: Role.User), me.Id));
    }
}
