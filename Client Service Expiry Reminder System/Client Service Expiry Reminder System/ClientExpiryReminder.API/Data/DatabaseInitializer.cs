using ClientExpiryReminder.API.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.API.Data;

public static class DatabaseInitializer
{
    /// <summary>
    /// Runs at start-up: applies migrations when <c>Database:MigrateOnStartup</c> is true
    /// (development), otherwise only warns about pending ones; then seeds reference data.
    /// Fails fast if the database is unreachable, so a misconfigured connection string is
    /// obvious immediately rather than at the first request.
    /// </summary>
    public static async Task InitialiseDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var logger = services.GetRequiredService<ILogger<AppDbContext>>();
        var db = services.GetRequiredService<AppDbContext>();
        var options = services.GetRequiredService<IOptions<DatabaseOptions>>().Value;

        // Name the target up front (never the password), so a run pointed at the wrong
        // server or database is obvious in the log before anything is created.
        var connection = db.Database.GetDbConnection();
        logger.LogInformation("Database target: {DataSource} / {Database} (MigrateOnStartup={Migrate})",
            connection.DataSource, connection.Database, options.MigrateOnStartup);

        if (options.MigrateOnStartup)
        {
            var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
            if (pending.Count > 0)
            {
                logger.LogInformation("Applying {Count} migration(s): {Migrations}", pending.Count, string.Join(", ", pending));
                await db.Database.MigrateAsync();
            }
        }
        else
        {
            var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
            if (pending.Count > 0)
            {
                logger.LogWarning(
                    "Database has {Count} pending migration(s) ({Migrations}). Apply Database/Migrations/ClientExpiryReminder_Idempotent.sql or enable Database:MigrateOnStartup.",
                    pending.Count, string.Join(", ", pending));
                return; // tables may not exist yet - skip seeding
            }
        }

        await services.GetRequiredService<DbSeeder>().SeedAsync();
    }
}
