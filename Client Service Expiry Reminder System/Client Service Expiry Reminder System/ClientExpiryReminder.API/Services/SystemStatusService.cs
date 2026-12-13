using System.Reflection;
using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ClientExpiryReminder.API.Services;

public interface ISystemStatusService
{
    Task<SystemStatusDto> GetStatusAsync(CancellationToken cancellationToken = default);
}

/// <summary>Diagnostics used to confirm deployment, database connectivity, migrations and time zone.</summary>
public class SystemStatusService(
    AppDbContext db,
    IClock clock,
    IHostEnvironment environment,
    IOptions<AppOptions> appOptions,
    ILogger<SystemStatusService> logger) : ISystemStatusService
{
    public async Task<SystemStatusDto> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var connected = false;
        IReadOnlyList<string> applied = [];
        IReadOnlyList<string> pending = [];
        int activeClients = 0, activeServices = 0, settings = 0;

        try
        {
            connected = await db.Database.CanConnectAsync(cancellationToken);
            if (connected)
            {
                applied = (await db.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
                pending = (await db.Database.GetPendingMigrationsAsync(cancellationToken)).ToList();
                if (pending.Count == 0)
                {
                    activeClients = await db.Clients.CountAsync(cancellationToken);
                    activeServices = await db.ClientServices.CountAsync(cancellationToken);
                    settings = await db.ApplicationSettings.CountAsync(cancellationToken);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "System status: database check failed");
            connected = false;
        }

        return new SystemStatusDto
        {
            Application = appOptions.Value.Name,
            Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "1.0.0",
            Environment = environment.EnvironmentName,
            DatabaseConnected = connected,
            DatabaseName = connected ? db.Database.GetDbConnection().Database : null,
            AppliedMigrations = applied,
            PendingMigrations = pending,
            TimeZone = clock.TimeZone.Id,
            ServerTimeUtc = clock.UtcNow,
            LocalTime = clock.LocalNow,
            Today = clock.Today,
            ActiveClients = activeClients,
            ActiveServices = activeServices,
            Settings = settings
        };
    }
}
