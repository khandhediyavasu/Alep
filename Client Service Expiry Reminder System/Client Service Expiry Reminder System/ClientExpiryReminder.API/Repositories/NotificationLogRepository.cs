using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ClientExpiryReminder.API.Repositories;

/// <summary>The uniqueness key of a reminder (matches index UX_NotificationLogs_Reminder).</summary>
public readonly record struct ReminderKey(
    int ClientId, ServiceType ServiceType, DateOnly ExpiryDate, int ReminderDays, NotificationChannel Channel,
    int? OtherServiceId = null);

/// <summary>A history row with the client's name (also for soft-deleted clients).</summary>
public sealed record NotificationLogRow(NotificationLog Log, string? ClientName, bool ClientDeleted);

public interface INotificationLogRepository : IRepository<NotificationLog>
{
    /// <summary>Newest first. <paramref name="fromUtc"/> inclusive, <paramref name="toUtcExclusive"/> exclusive.</summary>
    Task<(IReadOnlyList<NotificationLogRow> Items, int TotalCount)> SearchAsync(
        NotificationHistoryQuery query, DateTime? fromUtc, DateTime? toUtcExclusive, CancellationToken cancellationToken = default);

    /// <summary>Keys of reminders already logged for expiry dates on or after <paramref name="fromExpiry"/>.</summary>
    Task<HashSet<ReminderKey>> GetReminderKeysAsync(DateOnly fromExpiry, CancellationToken cancellationToken = default);

    /// <summary>
    /// Inserts a Pending reminder row (the "claim"). Returns false when the unique index reports that
    /// another run already logged the same reminder; nothing is inserted then.
    /// </summary>
    Task<bool> TryClaimAsync(NotificationLog log, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tracked reminder rows to retry automatically: Failed with attempts left, or Pending since before
    /// <paramref name="staleBeforeUtc"/>; only while the service is still current (client active, same
    /// expiry date, not expired).
    /// </summary>
    Task<List<NotificationLog>> GetRetryCandidatesAsync(
        DateOnly today, int maxAttempts, DateTime staleBeforeUtc, CancellationToken cancellationToken = default);

    Task<int> CountRetryCandidatesAsync(DateOnly today, int maxAttempts, DateTime staleBeforeUtc, CancellationToken cancellationToken = default);

    /// <summary>Tracked row with its client (including a soft-deleted client).</summary>
    Task<NotificationLog?> GetTrackedWithClientAsync(long id, CancellationToken cancellationToken = default);
}

public class NotificationLogRepository(AppDbContext db) : Repository<NotificationLog>(db), INotificationLogRepository
{
    public async Task<(IReadOnlyList<NotificationLogRow> Items, int TotalCount)> SearchAsync(
        NotificationHistoryQuery query, DateTime? fromUtc, DateTime? toUtcExclusive, CancellationToken cancellationToken = default)
    {
        // IgnoreQueryFilters: history must still show the names of soft-deleted clients.
        var rows = Set.AsNoTracking().IgnoreQueryFilters();

        if (fromUtc is { } from) rows = rows.Where(n => n.CreatedAt >= from);
        if (toUtcExclusive is { } to) rows = rows.Where(n => n.CreatedAt < to);
        if (query.ClientId is { } clientId) rows = rows.Where(n => n.ClientId == clientId);
        if (!string.IsNullOrWhiteSpace(query.ClientName))
        {
            var name = query.ClientName.Trim();
            rows = rows.Where(n => n.Client != null && n.Client.ClientName.Contains(name));
        }
        if (query.ServiceType is { } serviceType) rows = rows.Where(n => n.ServiceType == serviceType);
        if (query.Channel is { } channel) rows = rows.Where(n => n.NotificationChannel == channel);
        if (query.Status is { } status) rows = rows.Where(n => n.DeliveryStatus == status);
        if (query.Type is { } type) rows = rows.Where(n => n.NotificationType == type);

        var total = await rows.CountAsync(cancellationToken);
        var items = await rows
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(n => new NotificationLogRow(
                n,
                n.Client != null ? n.Client.ClientName : null,
                n.Client != null && !n.Client.IsActive))
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public async Task<HashSet<ReminderKey>> GetReminderKeysAsync(DateOnly fromExpiry, CancellationToken cancellationToken = default)
    {
        var keys = await Set.AsNoTracking()
            .Where(n => n.NotificationType == NotificationType.Reminder && n.ExpiryDate >= fromExpiry)
            .Select(n => new { n.ClientId, n.ServiceType, n.OtherServiceId, n.ExpiryDate, n.ReminderDays, n.NotificationChannel })
            .ToListAsync(cancellationToken);

        return keys
            .Select(k => new ReminderKey(k.ClientId!.Value, k.ServiceType!.Value, k.ExpiryDate!.Value, k.ReminderDays!.Value,
                k.NotificationChannel, k.OtherServiceId))
            .ToHashSet();
    }

    public async Task<bool> TryClaimAsync(NotificationLog log, CancellationToken cancellationToken = default)
    {
        await Set.AddAsync(log, cancellationToken);
        try
        {
            await Db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            Db.Entry(log).State = EntityState.Detached;
            return false;
        }
    }

    public Task<List<NotificationLog>> GetRetryCandidatesAsync(
        DateOnly today, int maxAttempts, DateTime staleBeforeUtc, CancellationToken cancellationToken = default) =>
        RetryCandidates(today, maxAttempts, staleBeforeUtc)
            .Include(n => n.Client)
            .OrderBy(n => n.Id)
            .ToListAsync(cancellationToken);

    public Task<int> CountRetryCandidatesAsync(DateOnly today, int maxAttempts, DateTime staleBeforeUtc, CancellationToken cancellationToken = default) =>
        RetryCandidates(today, maxAttempts, staleBeforeUtc).CountAsync(cancellationToken);

    public Task<NotificationLog?> GetTrackedWithClientAsync(long id, CancellationToken cancellationToken = default) =>
        Set.IgnoreQueryFilters().Include(n => n.Client).FirstOrDefaultAsync(n => n.Id == id, cancellationToken);

    private IQueryable<NotificationLog> RetryCandidates(DateOnly today, int maxAttempts, DateTime staleBeforeUtc) =>
        Set.Where(n => n.NotificationType == NotificationType.Reminder
                       && n.ExpiryDate >= today
                       && ((n.DeliveryStatus == DeliveryStatus.Failed && n.AttemptCount < maxAttempts)
                           || (n.DeliveryStatus == DeliveryStatus.Pending
                               && (n.LastAttemptAt ?? n.CreatedAt) < staleBeforeUtc))
                       // Still current: client active (the global filter hides deleted clients) and not renewed.
                       && n.Client != null
                       && n.Client.AccountStatus == ClientAccountStatus.Active
                       && ((n.ServiceType == ServiceType.CTE && n.Client.CTEExpiryDate == n.ExpiryDate)
                           || (n.ServiceType == ServiceType.CCA && n.Client.CCAExpiryDate == n.ExpiryDate)
                           || (n.ServiceType == ServiceType.CGWA && n.Client.CGWAExpiryDate == n.ExpiryDate)
                           || (n.ServiceType == ServiceType.Other
                               && n.Client.OtherServices.Any(o => o.Id == n.OtherServiceId && o.ExpiryDate == n.ExpiryDate))));

    /// <summary>SQL Server 2601 / 2627: duplicate key in a unique index / constraint.</summary>
    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException { Number: 2601 or 2627 };
}
