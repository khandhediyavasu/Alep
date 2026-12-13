using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ClientExpiryReminder.API.Repositories;

/// <summary>Per-service counts for one service type.</summary>
public sealed record ServiceTypeCounts(ServiceType ServiceType, int Total, int Expired, int ExpiringSoon);

/// <summary>
/// Read-only queries over <c>vw_ClientServices</c> (one row per active client service).
/// Used by the dashboard, the expiry report and (Phase 5) the reminder engine.
/// </summary>
public interface IClientServiceRepository
{
    Task<(IReadOnlyList<ClientServiceView> Items, int TotalCount)> SearchAsync(
        ExpiryQueryParameters query, DateOnly today, int expiringSoonDays, CancellationToken cancellationToken = default);

    /// <summary>Services whose expiry date is between <paramref name="from"/> and <paramref name="to"/> (inclusive; null = open).</summary>
    Task<IReadOnlyList<ClientServiceView>> ListByExpiryAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ServiceTypeCounts>> CountByServiceTypeAsync(DateOnly today, int expiringSoonDays, CancellationToken cancellationToken = default);
}

public class ClientServiceRepository(AppDbContext db) : IClientServiceRepository
{
    public async Task<(IReadOnlyList<ClientServiceView> Items, int TotalCount)> SearchAsync(
        ExpiryQueryParameters query, DateOnly today, int expiringSoonDays, CancellationToken cancellationToken = default)
    {
        var rows = ApplyFilters(db.ClientServices.AsNoTracking(), query, today, expiringSoonDays);

        var total = await rows.CountAsync(cancellationToken);
        var items = await ApplySorting(rows, query.SortBy, query.SortDir)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public async Task<IReadOnlyList<ClientServiceView>> ListByExpiryAsync(DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default)
    {
        var rows = db.ClientServices.AsNoTracking();
        if (from is { } f) rows = rows.Where(s => s.ExpiryDate >= f);
        if (to is { } t) rows = rows.Where(s => s.ExpiryDate <= t);

        return await rows.OrderBy(s => s.ExpiryDate).ThenBy(s => s.ClientName).ThenBy(s => s.ServiceType)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ServiceTypeCounts>> CountByServiceTypeAsync(DateOnly today, int expiringSoonDays, CancellationToken cancellationToken = default)
    {
        var soonEnd = today.AddDays(expiringSoonDays);

        var counts = await db.ClientServices.AsNoTracking()
            .GroupBy(s => s.ServiceType)
            .Select(g => new
            {
                ServiceType = g.Key,
                Total = g.Count(),
                Expired = g.Count(s => s.ExpiryDate < today),
                ExpiringSoon = g.Count(s => s.ExpiryDate >= today && s.ExpiryDate <= soonEnd)
            })
            .ToListAsync(cancellationToken);

        return counts.Select(c => new ServiceTypeCounts(c.ServiceType, c.Total, c.Expired, c.ExpiringSoon)).ToList();
    }

    internal static IQueryable<ClientServiceView> ApplyFilters(
        IQueryable<ClientServiceView> rows, ExpiryQueryParameters query, DateOnly today, int expiringSoonDays)
    {
        if (!string.IsNullOrWhiteSpace(query.ClientName))
        {
            var name = query.ClientName.Trim();
            rows = rows.Where(s => s.ClientName.Contains(name));
        }

        if (!string.IsNullOrWhiteSpace(query.Area))
        {
            var area = query.Area.Trim();
            rows = rows.Where(s => s.Area.Contains(area));
        }

        if (!string.IsNullOrWhiteSpace(query.Phone))
        {
            var digits = PhoneNumberHelper.ToSearchDigits(query.Phone);
            if (digits.Length > 0)
                rows = rows.Where(s => s.PhoneNumber.Contains(digits));
        }

        if (query.ServiceType is { } serviceType)
            rows = rows.Where(s => s.ServiceType == serviceType);

        if (query.AccountStatus is { } accountStatus)
            rows = rows.Where(s => s.AccountStatus == accountStatus);

        var (from, to) = (query.FromDate, query.ToDate);
        if (query.Status is { } status)
        {
            var (statusFrom, statusTo) = ServiceStatusCalculator.GetExpiryRange(status, today, expiringSoonDays);
            if (statusFrom is { } sf && (from is null || sf > from)) from = sf;
            if (statusTo is { } st && (to is null || st < to)) to = st;
        }

        if (from is { } f) rows = rows.Where(s => s.ExpiryDate >= f);
        if (to is { } t) rows = rows.Where(s => s.ExpiryDate <= t);

        return rows;
    }

    private static IQueryable<ClientServiceView> ApplySorting(IQueryable<ClientServiceView> rows, ExpirySortBy sortBy, SortDirection direction)
    {
        var desc = direction == SortDirection.Desc;
        IOrderedQueryable<ClientServiceView> ordered = sortBy switch
        {
            ExpirySortBy.ClientName => desc ? rows.OrderByDescending(s => s.ClientName) : rows.OrderBy(s => s.ClientName),
            ExpirySortBy.Area => (desc ? rows.OrderByDescending(s => s.Area) : rows.OrderBy(s => s.Area)).ThenBy(s => s.ClientName),
            ExpirySortBy.ServiceType => (desc ? rows.OrderByDescending(s => s.ServiceType) : rows.OrderBy(s => s.ServiceType)).ThenBy(s => s.ExpiryDate),
            _ => (desc ? rows.OrderByDescending(s => s.ExpiryDate) : rows.OrderBy(s => s.ExpiryDate)).ThenBy(s => s.ClientName)
        };

        // Stable paging: a (client, service) pair is unique.
        return ordered.ThenBy(s => s.ClientId).ThenBy(s => s.ServiceType);
    }
}
