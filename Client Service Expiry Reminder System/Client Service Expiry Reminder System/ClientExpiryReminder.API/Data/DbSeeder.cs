using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.API.Data;

/// <summary>
/// Inserts reference data that the application needs (roles, settings, the first super admin) and,
/// optionally, sample clients for testing. Safe to run on every start-up: it only inserts what is missing
/// and never overwrites values an admin has changed.
/// </summary>
public class DbSeeder(
    AppDbContext db,
    IClock clock,
    IOptions<DatabaseOptions> options,
    IOptions<SeedOptions> seedOptions,
    IPasswordHasher<User> passwordHasher,
    ILogger<DbSeeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await SeedRolesAsync(cancellationToken);
        await SeedSuperAdminAsync(cancellationToken);
        await SeedSettingsAsync(cancellationToken);
        await SeedGreetingsAsync(cancellationToken);

        if (options.Value.SeedSampleData)
            await SeedSampleClientsAsync(cancellationToken);
    }

    private async Task SeedRolesAsync(CancellationToken ct)
    {
        (string Name, string Description)[] roles =
        [
            (Role.SuperAdmin, "Full access, including managing users."),
            (Role.User, "Clients, inquiries, reports, notifications and settings. Cannot manage users.")
        ];
        var existing = await db.Roles.Select(r => r.Name).ToListAsync(ct);
        var missing = roles.Where(r => !existing.Contains(r.Name)).ToList();
        if (missing.Count == 0)
            return;

        db.Roles.AddRange(missing.Select(r => new Role { Name = r.Name, Description = r.Description }));
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded role(s): {Roles}", string.Join(", ", missing.Select(r => r.Name)));
    }

    /// <summary>
    /// Creates the first super admin from <c>Seed:AdminEmail</c> / <c>Seed:AdminPassword</c>, only while there is
    /// none. Later changes to those values do nothing, so the password can safely be changed in the app.
    /// </summary>
    private async Task SeedSuperAdminAsync(CancellationToken ct)
    {
        if (await db.Users.AnyAsync(u => u.Role!.Name == Role.SuperAdmin, ct))
            return;

        var seed = seedOptions.Value;
        if (string.IsNullOrWhiteSpace(seed.AdminEmail) || string.IsNullOrWhiteSpace(seed.AdminPassword))
        {
            logger.LogWarning(
                "There is no super admin, so nobody can sign in. Set Seed__AdminEmail and Seed__AdminPassword " +
                "(or User Secrets in development) and restart the API.");
            return;
        }

        var email = AuthService.NormalizeEmail(seed.AdminEmail);
        if (!ValidationRules.IsEmail(email) || seed.AdminPassword.Length is < PasswordRules.MinLength or > PasswordRules.MaxLength)
        {
            logger.LogError(
                "The first super admin was not created: Seed:AdminEmail must be an email address and Seed:AdminPassword {Min} to {Max} characters.",
                PasswordRules.MinLength, PasswordRules.MaxLength);
            return;
        }

        if (await db.Users.AnyAsync(u => u.Email == email, ct))
        {
            logger.LogError("The first super admin was not created: Seed:AdminEmail already belongs to another user.");
            return;
        }

        var admin = new User
        {
            FullName = seed.AdminName,
            Email = email,
            Role = await db.Roles.FirstAsync(r => r.Name == Role.SuperAdmin, ct)
        };
        admin.PasswordHash = passwordHasher.HashPassword(admin, seed.AdminPassword);
        db.Users.Add(admin);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Created the first super admin (user {UserId})", admin.Id);
    }

    private async Task SeedSettingsAsync(CancellationToken ct)
    {
        var existing = await db.ApplicationSettings.Select(s => s.SettingName).ToListAsync(ct);
        var missing = SettingKeys.Definitions.Where(d => !existing.Contains(d.Name)).ToList();
        if (missing.Count == 0)
            return;

        db.ApplicationSettings.AddRange(missing.Select(d => new ApplicationSetting
        {
            SettingName = d.Name,
            SettingValue = d.DefaultValue,
            Description = d.Description
        }));
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded {Count} application setting(s): {Names}",
            missing.Count, string.Join(", ", missing.Select(m => m.Name)));
    }

    /// <summary>The New Year greeting, once. Deleted greetings count, so it does not come back after being deleted.</summary>
    private async Task SeedGreetingsAsync(CancellationToken ct)
    {
        if (await db.Greetings.IgnoreQueryFilters().AnyAsync(ct))
            return;

        var greeting = GreetingTemplate.NewYear(clock.Today);
        db.Greetings.Add(greeting);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded greeting {Name} (automatic sending is off)", greeting.Name);
    }

    /// <summary>
    /// The same 12 clients as Database/Scripts/03_SeedData.sql. Expiry dates are offsets from
    /// today (India) so every status and reminder interval is represented whenever you seed.
    /// </summary>
    private async Task SeedSampleClientsAsync(CancellationToken ct)
    {
        if (await db.Clients.IgnoreQueryFilters().AnyAsync(ct))
            return;

        var today = clock.Today;
        DateOnly? At(int? offset) => offset is null ? null : today.AddDays(offset.Value);

        (string Name, string Area, string Phone, string Email, int? Cte, int? Cca, int? Cgwa)[] samples =
        [
            ("ABC Industries",           "GIDC Vatva",         "9000000001", "abc.industries@example.com",          7,  400, null),
            ("Shree Ganesh Chemicals",   "Ankleshwar GIDC",    "9000000002", "ganesh.chemicals@example.com",      -10,   15,  200),
            ("Om Textiles",              "Naroda GIDC",        "9000000003", "om.textiles@example.com",          null,   30, null),
            ("Patel Engineering Works",  "Sanand GIDC",        "9000000004", "patel.engineering@example.com",       3,    1,    0),
            ("Gujarat Polymers",         "Vapi GIDC",          "9000000005", "gujarat.polymers@example.com",      365,  500,  730),
            ("Krishna Pharma",           "Changodar",          "9000000006", "krishna.pharma@example.com",        -45,   -1, null),
            ("Sai Food Products",        "Kathwada GIDC",      "9000000007", "sai.foods@example.com",              90, null,   20),
            ("Mahalaxmi Dyes",           "Odhav GIDC",         "9000000008", "mahalaxmi.dyes@example.com",       null, null,    5),
            ("Riddhi Siddhi Plastics",   "Sachin GIDC, Surat", "9000000009", "riddhisiddhi.plastics@example.com",  29,   31, null),
            ("Bharat Steel Fabricators", "Dahej SEZ",          "9000000010", "bharat.steel@example.com",          180, -200,   10),
            ("Narmada Agro Industries",  "Bharuch",            "9000000011", "narmada.agro@example.com",            2,   60,  120),
            ("Shiv Shakti Packaging",    "Kalol GIDC",         "9000000012", "shivshakti.packaging@example.com", null,   12,   -3),
        ];

        db.Clients.AddRange(samples.Select(s => new Client
        {
            ClientName = s.Name,
            Area = s.Area,
            PhoneNumber = s.Phone,
            EmailAddress = s.Email,
            CTEExpiryDate = At(s.Cte),
            CCAExpiryDate = At(s.Cca),
            CGWAExpiryDate = At(s.Cgwa)
        }));
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Seeded {Count} sample clients (today = {Today:dd-MM-yyyy})", samples.Length, today);
    }
}
