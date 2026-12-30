using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ClientExpiryReminder.API.Repositories;

/// <summary>Someone a greeting can go to: an active client or an open inquiry (exactly one id is set).</summary>
public sealed record GreetingRecipient(int? ClientId, int? InquiryId, string Name, string Area, string EmailAddress)
{
    /// <summary>
    /// For an inquiry: the active client or newer inquiry with the same email address. Automatic sending leaves such
    /// an inquiry out, so one address gets one email; by hand it can still be chosen.
    /// </summary>
    public string? SameEmailAs { get; init; }

    /// <summary>
    /// The latest of <paramref name="logs"/> (oldest first) sent to them. The email address counts too, so an inquiry
    /// that has become a client since is not greeted twice.
    /// </summary>
    public NotificationLog? LatestIn(IReadOnlyList<NotificationLog> logs) =>
        logs.LastOrDefault(n => (ClientId is not null && n.ClientId == ClientId)
                                || (InquiryId is not null && n.InquiryId == InquiryId)
                                || (SameEmailAs is null && string.Equals(n.Recipient, EmailAddress, StringComparison.OrdinalIgnoreCase)));
}

/// <summary>
/// Greetings and their email queue. The queue is the notification log itself: a Greeting row that is Pending
/// with no attempts is waiting to be sent, so a restart never loses or repeats an email.
/// </summary>
public interface IGreetingRepository : IRepository<Greeting>
{
    /// <summary>Tracked, or null when it does not exist or was deleted.</summary>
    Task<Greeting?> GetForUpdateAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Active clients, then open inquiries (not lost, not converted), by name; only those with an email address.
    /// See <see cref="GreetingRecipient.SameEmailAs"/> for those who share an address.
    /// </summary>
    Task<List<GreetingRecipient>> GetRecipientsAsync(CancellationToken cancellationToken = default);

    /// <summary>Who a queued email is for, as they are now; null when they may no longer get it.</summary>
    Task<GreetingRecipient?> FindRecipientAsync(NotificationLog log, CancellationToken cancellationToken = default);

    /// <summary>The emails of this greeting since <paramref name="sinceUtc"/>, oldest first.</summary>
    Task<List<NotificationLog>> GetRecentLogsAsync(int greetingId, DateTime sinceUtc, CancellationToken cancellationToken = default);

    /// <summary>When each greeting last reached someone.</summary>
    Task<Dictionary<int, DateTime>> GetLastSentAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes the oldest waiting email (marks its first attempt) and returns it tracked.
    /// Null when nothing is waiting. No other server can take the same row.
    /// </summary>
    Task<NotificationLog?> ClaimNextQueuedAsync(DateTime nowUtc, CancellationToken cancellationToken = default);

    /// <summary>Tracked rows whose sending was cut off (the server stopped) before <paramref name="staleBeforeUtc"/>.</summary>
    Task<List<NotificationLog>> GetInterruptedAsync(DateTime staleBeforeUtc, CancellationToken cancellationToken = default);
}

public class GreetingRepository(AppDbContext db) : Repository<Greeting>(db), IGreetingRepository
{
    public Task<Greeting?> GetForUpdateAsync(int id, CancellationToken cancellationToken = default) =>
        Set.FirstOrDefaultAsync(g => g.Id == id, cancellationToken);

    public async Task<List<GreetingRecipient>> GetRecipientsAsync(CancellationToken cancellationToken = default)
    {
        var recipients = await EligibleClients()
            .OrderBy(c => c.ClientName)
            .Select(c => new GreetingRecipient(c.Id, null, c.ClientName, c.Area, c.EmailAddress))
            .ToListAsync(cancellationToken);
        var inquiries = await EligibleInquiries()
            .OrderByDescending(i => i.Id)
            .Select(i => new GreetingRecipient(null, i.Id, i.ClientName, i.Area, i.EmailAddress!))
            .ToListAsync(cancellationToken);

        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var client in recipients)
            owners.TryAdd(client.EmailAddress, client.Name);
        recipients.AddRange(inquiries
            .Select(i => owners.TryAdd(i.EmailAddress, i.Name) ? i : i with { SameEmailAs = owners[i.EmailAddress] })
            .ToList()
            .OrderBy(i => i.Name));
        return recipients;
    }

    public Task<GreetingRecipient?> FindRecipientAsync(NotificationLog log, CancellationToken cancellationToken = default) =>
        log.InquiryId is { } inquiryId
            ? EligibleInquiries().Where(i => i.Id == inquiryId)
                .Select(i => new GreetingRecipient(null, i.Id, i.ClientName, i.Area, i.EmailAddress!))
                .FirstOrDefaultAsync(cancellationToken)
            : EligibleClients().Where(c => c.Id == log.ClientId)
                .Select(c => new GreetingRecipient(c.Id, null, c.ClientName, c.Area, c.EmailAddress))
                .FirstOrDefaultAsync(cancellationToken);

    public Task<List<NotificationLog>> GetRecentLogsAsync(
        int greetingId, DateTime sinceUtc, CancellationToken cancellationToken = default) =>
        Db.NotificationLogs.AsNoTracking()
            .Where(n => n.GreetingId == greetingId && n.CreatedAt >= sinceUtc)
            .OrderBy(n => n.Id)
            .ToListAsync(cancellationToken);

    public async Task<Dictionary<int, DateTime>> GetLastSentAsync(CancellationToken cancellationToken = default)
    {
        var rows = await Db.NotificationLogs.AsNoTracking()
            .Where(n => n.GreetingId != null && n.SentAt != null)
            .GroupBy(n => n.GreetingId!.Value)
            .Select(g => new { GreetingId = g.Key, SentAt = g.Max(n => n.SentAt!.Value) })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.GreetingId, r => r.SentAt);
    }

    public async Task<NotificationLog?> ClaimNextQueuedAsync(DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        while (true)
        {
            var id = await Queued().OrderBy(n => n.Id).Select(n => (long?)n.Id).FirstOrDefaultAsync(cancellationToken);
            if (id is not { } next)
                return null;
            if (await TryStartAsync(next, nowUtc, cancellationToken))
                return await Db.NotificationLogs.SingleAsync(n => n.Id == next, cancellationToken);
            // Another server took it; look for the next one.
        }
    }

    public Task<List<NotificationLog>> GetInterruptedAsync(DateTime staleBeforeUtc, CancellationToken cancellationToken = default) =>
        Db.NotificationLogs
            .Where(n => n.NotificationType == NotificationType.Greeting && n.DeliveryStatus == DeliveryStatus.Pending
                        && n.AttemptCount > 0 && n.LastAttemptAt < staleBeforeUtc)
            .ToListAsync(cancellationToken);

    private IQueryable<Client> EligibleClients() =>
        Db.Clients.AsNoTracking().Where(c => c.AccountStatus == ClientAccountStatus.Active && c.EmailAddress != "");

    private IQueryable<Inquiry> EligibleInquiries() =>
        Db.Inquiries.AsNoTracking().Where(i => i.Status != InquiryStatus.Lost && i.Status != InquiryStatus.Converted
                                               && i.EmailAddress != null && i.EmailAddress != "");

    protected IQueryable<NotificationLog> Queued() =>
        Db.NotificationLogs.Where(n => n.NotificationType == NotificationType.Greeting
                                       && n.DeliveryStatus == DeliveryStatus.Pending && n.AttemptCount == 0);

    /// <summary>One UPDATE statement, so only one caller can succeed. (Virtual: the in-memory test provider has no ExecuteUpdate.)</summary>
    protected virtual async Task<bool> TryStartAsync(long id, DateTime nowUtc, CancellationToken cancellationToken) =>
        await Queued().Where(n => n.Id == id).ExecuteUpdateAsync(s => s
            .SetProperty(n => n.AttemptCount, 1)
            .SetProperty(n => n.LastAttemptAt, nowUtc), cancellationToken) == 1;
}
