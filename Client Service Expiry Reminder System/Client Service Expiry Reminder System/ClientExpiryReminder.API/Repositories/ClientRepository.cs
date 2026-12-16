using System.Linq.Expressions;
using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ClientExpiryReminder.API.Repositories;

public interface IClientRepository : IRepository<Client>
{
    /// <summary>
    /// Filters, sorts and pages active clients. All filtering runs in SQL; status filters are
    /// turned into expiry-date ranges using <paramref name="today"/> and <paramref name="expiringSoonDays"/>.
    /// </summary>
    Task<(IReadOnlyList<Client> Items, int TotalCount)> SearchAsync(
        ClientQueryParameters query, DateOnly today, int expiringSoonDays, CancellationToken cancellationToken = default);

    /// <summary>Active client, read-only. Null if missing or soft-deleted.</summary>
    Task<Client?> GetActiveAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Active client, tracked for update. Null if missing or soft-deleted.</summary>
    Task<Client?> GetForUpdateAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Distinct areas of active clients, alphabetically (for filter drop-downs).</summary>
    Task<IReadOnlyList<string>> GetAreasAsync(CancellationToken cancellationToken = default);

    /// <summary>Name of an active client, other than <paramref name="exceptId"/>, with this email address (ignoring case). Null if none.</summary>
    Task<string?> GetNameByEmailAsync(string emailAddress, int? exceptId, CancellationToken cancellationToken = default);
}

public class ClientRepository(AppDbContext db) : Repository<Client>(db), IClientRepository
{
    /// <summary>Earliest non-null standard expiry date of a client (translated to a SQL CASE expression).</summary>
    private static readonly Expression<Func<Client, DateOnly?>> NearestStandardExpiry = c =>
        c.CTEExpiryDate != null
        && (c.CCAExpiryDate == null || c.CTEExpiryDate <= c.CCAExpiryDate)
        && (c.CGWAExpiryDate == null || c.CTEExpiryDate <= c.CGWAExpiryDate)
            ? c.CTEExpiryDate
            : c.CCAExpiryDate != null && (c.CGWAExpiryDate == null || c.CCAExpiryDate <= c.CGWAExpiryDate)
                ? c.CCAExpiryDate
                : c.CGWAExpiryDate;

    /// <summary>Earliest expiry date of the client's other services (a MIN sub-query).</summary>
    private static readonly Expression<Func<Client, DateOnly?>> NearestOtherExpiry = c =>
        c.OtherServices.Min(o => (DateOnly?)o.ExpiryDate);

    /// <summary>Earliest expiry date across all of a client's services.</summary>
    private static readonly Expression<Func<Client, DateOnly?>> NearestExpiry = Earliest(NearestStandardExpiry, NearestOtherExpiry);

    public async Task<(IReadOnlyList<Client> Items, int TotalCount)> SearchAsync(
        ClientQueryParameters query, DateOnly today, int expiringSoonDays, CancellationToken cancellationToken = default)
    {
        var clients = ApplyFilters(Set.AsNoTracking(), query, today, expiringSoonDays);

        var totalCount = await clients.CountAsync(cancellationToken);
        var items = await ApplySorting(clients, query.SortBy, query.SortDir)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public Task<Client?> GetActiveAsync(int id, CancellationToken cancellationToken = default) =>
        Set.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<Client?> GetForUpdateAsync(int id, CancellationToken cancellationToken = default) =>
        Set.FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public async Task<IReadOnlyList<string>> GetAreasAsync(CancellationToken cancellationToken = default) =>
        await Set.AsNoTracking().Select(c => c.Area).Distinct().OrderBy(a => a).ToListAsync(cancellationToken);

    public Task<string?> GetNameByEmailAsync(string emailAddress, int? exceptId, CancellationToken cancellationToken = default)
    {
        var email = emailAddress.Trim().ToLowerInvariant();
        return Set.AsNoTracking()
            .Where(c => c.EmailAddress.ToLower() == email && (exceptId == null || c.Id != exceptId))
            .OrderBy(c => c.Id)
            .Select(c => c.ClientName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    internal static IQueryable<Client> ApplyFilters(
        IQueryable<Client> clients, ClientQueryParameters query, DateOnly today, int expiringSoonDays)
    {
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            var digits = PhoneNumberHelper.ToSearchDigits(term);
            clients = digits.Length >= 3
                ? clients.Where(c => c.ClientName.Contains(term) || c.Area.Contains(term)
                                     || c.EmailAddress.Contains(term) || c.PhoneNumber.Contains(digits))
                : clients.Where(c => c.ClientName.Contains(term) || c.Area.Contains(term)
                                     || c.EmailAddress.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(query.Area))
        {
            var area = query.Area.Trim();
            clients = clients.Where(c => c.Area.Contains(area));
        }

        if (query.AccountStatus is { } accountStatus)
            clients = clients.Where(c => c.AccountStatus == accountStatus);

        if (!string.IsNullOrWhiteSpace(query.Phone))
        {
            var digits = PhoneNumberHelper.ToSearchDigits(query.Phone);
            if (digits.Length > 0)
                clients = clients.Where(c => c.PhoneNumber.Contains(digits));
        }

        // Service / status / date filters: a client matches if ONE of the selected services
        // satisfies ALL of them (e.g. "CTE expiring soon between 01-12 and 31-12").
        if (query.ServiceType is not null || query.Status is not null || query.ExpiryFrom is not null || query.ExpiryTo is not null)
        {
            var (from, to) = (query.ExpiryFrom, query.ExpiryTo);
            if (query.Status is { } status)
            {
                var (statusFrom, statusTo) = ServiceStatusCalculator.GetExpiryRange(status, today, expiringSoonDays);
                from = Max(from, statusFrom);
                to = Min(to, statusTo);
            }

            ServiceType[] services = query.ServiceType is { } single ? [single] : Enum.GetValues<ServiceType>();
            clients = clients.Where(AnyServiceExpiringBetween(services, from, to));
        }

        return clients;
    }

    private static IQueryable<Client> ApplySorting(IQueryable<Client> clients, ClientSortBy sortBy, SortDirection direction)
    {
        var descending = direction == SortDirection.Desc;

        IOrderedQueryable<Client> ordered = sortBy switch
        {
            ClientSortBy.Area => Order(clients, c => c.Area, descending).ThenBy(c => c.ClientName),
            ClientSortBy.Expiry => Order(clients, NearestExpiry, descending).ThenBy(c => c.ClientName),
            ClientSortBy.CteExpiry => OrderNullsLast(clients, c => c.CTEExpiryDate, descending),
            ClientSortBy.CcaExpiry => OrderNullsLast(clients, c => c.CCAExpiryDate, descending),
            ClientSortBy.CgwaExpiry => OrderNullsLast(clients, c => c.CGWAExpiryDate, descending),
            ClientSortBy.CreatedAt => Order(clients, c => c.CreatedAt, descending),
            _ => Order(clients, c => c.ClientName, descending)
        };

        return ordered.ThenBy(c => c.Id); // stable paging
    }

    private static IOrderedQueryable<Client> Order<TKey>(IQueryable<Client> source, Expression<Func<Client, TKey>> key, bool descending) =>
        descending ? source.OrderByDescending(key) : source.OrderBy(key);

    /// <summary>Clients without the service go last in either direction.</summary>
    private static IOrderedQueryable<Client> OrderNullsLast(IQueryable<Client> source, Expression<Func<Client, DateOnly?>> key, bool descending)
    {
        var isNull = Expression.Lambda<Func<Client, bool>>(
            Expression.Equal(key.Body, Expression.Constant(null, typeof(DateOnly?))), key.Parameters);
        var withNullsLast = source.OrderBy(isNull);
        return (descending ? withNullsLast.ThenByDescending(key) : withNullsLast.ThenBy(key)).ThenBy(c => c.ClientName);
    }

    /// <summary>
    /// Builds <c>c =&gt; (c.CTEExpiryDate != null AND c.CTEExpiryDate &gt;= from AND &lt;= to) OR (... CCA ...) OR ...</c>
    /// for the given services. Null bounds are omitted.
    /// </summary>
    private static Expression<Func<Client, bool>> AnyServiceExpiringBetween(
        IEnumerable<ServiceType> services, DateOnly? from, DateOnly? to)
    {
        var client = Expression.Parameter(typeof(Client), "c");
        Expression? any = null;

        foreach (var service in services)
        {
            if (service == ServiceType.Other)
            {
                var other = AnyOtherServiceExpiringBetween(client, from, to);
                any = any is null ? other : Expression.OrElse(any, other);
                continue;
            }

            var date = Expression.Property(client, ExpiryPropertyName(service));
            Expression condition = Expression.NotEqual(date, Expression.Constant(null, typeof(DateOnly?)));
            if (from is not null)
                condition = Expression.AndAlso(condition,
                    Expression.GreaterThanOrEqual(date, Expression.Constant(from, typeof(DateOnly?))));
            if (to is not null)
                condition = Expression.AndAlso(condition,
                    Expression.LessThanOrEqual(date, Expression.Constant(to, typeof(DateOnly?))));

            any = any is null ? condition : Expression.OrElse(any, condition);
        }

        return Expression.Lambda<Func<Client, bool>>(any ?? Expression.Constant(true), client);
    }

    /// <summary><c>c =&gt; c.OtherServices.Any(o =&gt; o.ExpiryDate between from and to)</c> on the given parameter.</summary>
    private static Expression AnyOtherServiceExpiringBetween(ParameterExpression client, DateOnly? from, DateOnly? to)
    {
        Expression<Func<Client, bool>> any = (from, to) switch
        {
            (null, null) => c => c.OtherServices.Any(),
            ({ } f, null) => c => c.OtherServices.Any(o => o.ExpiryDate >= f),
            (null, { } t) => c => c.OtherServices.Any(o => o.ExpiryDate <= t),
            ({ } f, { } t) => c => c.OtherServices.Any(o => o.ExpiryDate >= f && o.ExpiryDate <= t)
        };
        return new ParameterReplacer(any.Parameters[0], client).Visit(any.Body);
    }

    /// <summary><c>b != null &amp;&amp; (a == null || b &lt; a) ? b : a</c>: the earlier of two nullable dates.</summary>
    private static Expression<Func<Client, DateOnly?>> Earliest(
        Expression<Func<Client, DateOnly?>> first, Expression<Func<Client, DateOnly?>> second)
    {
        var client = first.Parameters[0];
        var a = first.Body;
        var b = new ParameterReplacer(second.Parameters[0], client).Visit(second.Body);
        var none = Expression.Constant(null, typeof(DateOnly?));
        var takeB = Expression.AndAlso(
            Expression.NotEqual(b, none),
            Expression.OrElse(Expression.Equal(a, none), Expression.LessThan(b, a)));
        return Expression.Lambda<Func<Client, DateOnly?>>(Expression.Condition(takeB, b, a), client);
    }

    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : node;
    }

    private static string ExpiryPropertyName(ServiceType service) => service switch
    {
        ServiceType.CTE => nameof(Client.CTEExpiryDate),
        ServiceType.CCA => nameof(Client.CCAExpiryDate),
        ServiceType.CGWA => nameof(Client.CGWAExpiryDate),
        _ => throw new ArgumentOutOfRangeException(nameof(service), service, null)
    };

    private static DateOnly? Max(DateOnly? a, DateOnly? b) => a is null ? b : b is null ? a : (a > b ? a : b);
    private static DateOnly? Min(DateOnly? a, DateOnly? b) => a is null ? b : b is null ? a : (a < b ? a : b);
}
