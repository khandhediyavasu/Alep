using System.Security.Cryptography;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.API.Data;

/// <summary>
/// Inserts reference data that the application needs (roles, settings, the sign-in key) and,
/// optionally, sample clients for testing. Safe to run on every start-up: it only inserts what is missing
/// and never overwrites values an admin has changed.
/// </summary>
public class DbSeeder(
    AppDbContext db,
    IClock clock,
    IOptions<DatabaseOptions> options,
    ILogger<DbSeeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        await SeedRolesAsync(cancellationToken);
        await SeedSigningKeyAsync(cancellationToken);
        await WarnIfNoSuperAdminAsync(cancellationToken);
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

    /// <summary>One random key per database, so sign-ins survive restarts and deployments.</summary>
    private async Task SeedSigningKeyAsync(CancellationToken ct)
    {
        if (await db.AppSecrets.AnyAsync(s => s.Name == AppSecret.SigningKey, ct))
            return;

        db.AppSecrets.Add(new AppSecret
        {
            Name = AppSecret.SigningKey,
            Value = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
        });
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Created the key that signs sign-ins");
    }

    private async Task WarnIfNoSuperAdminAsync(CancellationToken ct)
    {
        if (!await db.Users.AnyAsync(u => u.IsActive && u.Role!.Name == Role.SuperAdmin, ct))
            logger.LogWarning(
                "There is no super admin, so nobody can manage users. Create one with: dotnet ClientExpiryReminder.API.dll {Command}",
                SuperAdminCommand.Name);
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
