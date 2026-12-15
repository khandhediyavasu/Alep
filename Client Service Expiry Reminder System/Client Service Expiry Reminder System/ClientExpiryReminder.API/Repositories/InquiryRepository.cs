using System.Text.RegularExpressions;
using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.DTOs;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ClientExpiryReminder.API.Repositories;

public interface IInquiryRepository : IRepository<Inquiry>
{
    /// <summary>Filters, sorts and pages active inquiries (services, remarks and converted client included).</summary>
    Task<(IReadOnlyList<Inquiry> Items, int TotalCount)> SearchAsync(
        InquiryQueryParameters query, DateOnly today, CancellationToken cancellationToken = default);

    /// <summary>Active inquiry with remarks and converted client, read-only. Null if missing or soft-deleted.</summary>
    Task<Inquiry?> GetActiveAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Active inquiry with remarks, tracked for update. Null if missing or soft-deleted.</summary>
    Task<Inquiry?> GetForUpdateAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Count of active inquiries per status, and how many open ones have a follow-up due by <paramref name="today"/>.</summary>
    Task<(IReadOnlyDictionary<InquiryStatus, int> ByStatus, int FollowUpsDue)> GetSummaryAsync(
        DateOnly today, CancellationToken cancellationToken = default);
}

public partial class InquiryRepository(AppDbContext db) : Repository<Inquiry>(db), IInquiryRepository
{
    private static readonly InquiryStatus[] OpenStatuses =
        Enum.GetValues<InquiryStatus>().Where(Inquiry.IsOpen).ToArray();

    public async Task<(IReadOnlyList<Inquiry> Items, int TotalCount)> SearchAsync(
        InquiryQueryParameters query, DateOnly today, CancellationToken cancellationToken = default)
    {
        var inquiries = ApplyFilters(Set.AsNoTracking(), query, today);

        var totalCount = await inquiries.CountAsync(cancellationToken);
        var items = await ApplySorting(inquiries, query.SortBy, query.SortDir)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Include(i => i.Remarks)
            .Include(i => i.ConvertedClient)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public Task<Inquiry?> GetActiveAsync(int id, CancellationToken cancellationToken = default) =>
        Set.AsNoTracking()
            .Include(i => i.Remarks)
            .Include(i => i.ConvertedClient)
            .AsSplitQuery()
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public Task<Inquiry?> GetForUpdateAsync(int id, CancellationToken cancellationToken = default) =>
        Set.Include(i => i.Remarks)
            .Include(i => i.ConvertedClient)
            .AsSplitQuery()
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken);

    public async Task<(IReadOnlyDictionary<InquiryStatus, int> ByStatus, int FollowUpsDue)> GetSummaryAsync(
        DateOnly today, CancellationToken cancellationToken = default)
    {
        var counts = await Set.AsNoTracking()
            .GroupBy(i => i.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var byStatus = Enum.GetValues<InquiryStatus>()
            .ToDictionary(s => s, s => counts.FirstOrDefault(c => c.Status == s)?.Count ?? 0);

        var due = await Set.AsNoTracking()
            .CountAsync(i => OpenStatuses.Contains(i.Status) && i.NextFollowUpDate != null && i.NextFollowUpDate <= today,
                cancellationToken);

        return (byStatus, due);
    }

    internal static IQueryable<Inquiry> ApplyFilters(IQueryable<Inquiry> inquiries, InquiryQueryParameters query, DateOnly today)
    {
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            var number = InquiryNumberPattern().Match(term);
            if (number.Success && int.TryParse(number.Groups[1].Value, out var id))
            {
                inquiries = inquiries.Where(i => i.Id == id);
            }
            else
            {
                var digits = PhoneNumberHelper.ToSearchDigits(term);
                inquiries = digits.Length >= 3
                    ? inquiries.Where(i => i.ClientName.Contains(term) || i.Area.Contains(term)
                                           || (i.ContactPerson != null && i.ContactPerson.Contains(term))
                                           || (i.EmailAddress != null && i.EmailAddress.Contains(term))
                                           || i.PhoneNumber.Contains(digits))
                    : inquiries.Where(i => i.ClientName.Contains(term) || i.Area.Contains(term)
                                           || (i.ContactPerson != null && i.ContactPerson.Contains(term))
                                           || (i.EmailAddress != null && i.EmailAddress.Contains(term)));
            }
        }

        if (query.Status is { } status)
            inquiries = inquiries.Where(i => i.Status == status);
        else if (query.OpenOnly == true)
            inquiries = inquiries.Where(i => OpenStatuses.Contains(i.Status));

        if (query.ServiceType is { } service)
            inquiries = inquiries.Where(i => i.Services.Any(s => s.ServiceType == service));

        if (query.Source is { } source)
            inquiries = inquiries.Where(i => i.Source == source);

        if (query.FollowUpDue == true)
            inquiries = inquiries.Where(i => OpenStatuses.Contains(i.Status)
                                             && i.NextFollowUpDate != null && i.NextFollowUpDate <= today);

        if (query.FromDate is { } from)
            inquiries = inquiries.Where(i => i.InquiryDate >= from);
        if (query.ToDate is { } to)
            inquiries = inquiries.Where(i => i.InquiryDate <= to);

        return inquiries;
    }

    private static IQueryable<Inquiry> ApplySorting(IQueryable<Inquiry> inquiries, InquirySortBy sortBy, SortDirection direction)
    {
        var desc = direction == SortDirection.Desc;
        IOrderedQueryable<Inquiry> ordered = sortBy switch
        {
            InquirySortBy.Name => desc ? inquiries.OrderByDescending(i => i.ClientName) : inquiries.OrderBy(i => i.ClientName),
            // Inquiries without a follow-up date go last either way.
            InquirySortBy.NextFollowUp => desc
                ? inquiries.OrderBy(i => i.NextFollowUpDate == null).ThenByDescending(i => i.NextFollowUpDate)
                : inquiries.OrderBy(i => i.NextFollowUpDate == null).ThenBy(i => i.NextFollowUpDate),
            InquirySortBy.CreatedAt => desc ? inquiries.OrderByDescending(i => i.CreatedAt) : inquiries.OrderBy(i => i.CreatedAt),
            _ => desc ? inquiries.OrderByDescending(i => i.InquiryDate) : inquiries.OrderBy(i => i.InquiryDate)
        };
        return desc ? ordered.ThenByDescending(i => i.Id) : ordered.ThenBy(i => i.Id); // stable paging
    }

    /// <summary>"INQ-0007", "inq 7", "INQ7".</summary>
    [GeneratedRegex(@"^INQ[-\s]?(\d{1,9})$", RegexOptions.IgnoreCase)]
    private static partial Regex InquiryNumberPattern();
}
