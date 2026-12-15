using ClientExpiryReminder.API.Data;
using ClientExpiryReminder.API.Helpers;
using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;

namespace ClientExpiryReminder.Tests;

/// <summary>A clock frozen at a given business date.</summary>
public sealed class FixedClock(DateOnly today) : IClock
{
    public DateTime UtcNow => today.ToDateTime(new TimeOnly(4, 0), DateTimeKind.Utc);
    public DateTime LocalNow => today.ToDateTime(new TimeOnly(9, 30));
    public DateOnly Today => today;
    public TimeZoneInfo TimeZone => TimeZoneInfo.Utc;
}

/// <summary>A TimeProvider frozen at one UTC instant, so CreatedAt stamps don't depend on the real date.</summary>
public sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;
}

/// <summary>
/// AppDbContext for the EF in-memory provider. SQL Server serves <c>vw_ClientServices</c> from a
/// real view; in memory the same unpivot is expressed in LINQ so view-based queries can be tested.
/// </summary>
public class InMemoryAppDbContext(DbContextOptions<AppDbContext> options, TimeProvider? timeProvider = null)
    : AppDbContext(options, timeProvider ?? TimeProvider.System)
{
    /// <param name="timeProvider">Stamps CreatedAt/UpdatedAt; the real clock when null.</param>
    public static InMemoryAppDbContext Create(TimeProvider? timeProvider = null) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase($"test-{Guid.NewGuid()}").Options, timeProvider);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Like the SQL view, filter IsActive explicitly. (EF Core 10's in-memory provider cannot apply
        // the global query filter inside a defining query, so it is bypassed here.)
        modelBuilder.Entity<ClientServiceView>().ToInMemoryQuery(() =>
            Set<Client>().IgnoreQueryFilters().Where(c => c.IsActive && c.CTEExpiryDate != null)
                .Select(c => new ClientServiceView
                {
                    ClientId = c.Id, ClientName = c.ClientName, Area = c.Area, PhoneNumber = c.PhoneNumber,
                    EmailAddress = c.EmailAddress, AccountStatus = c.AccountStatus, ServiceType = ServiceType.CTE, OtherServiceId = null, OtherServiceName = null, ExpiryDate = c.CTEExpiryDate!.Value
                })
                .Concat(Set<Client>().IgnoreQueryFilters().Where(c => c.IsActive && c.CCAExpiryDate != null)
                    .Select(c => new ClientServiceView
                    {
                        ClientId = c.Id, ClientName = c.ClientName, Area = c.Area, PhoneNumber = c.PhoneNumber,
                        EmailAddress = c.EmailAddress, AccountStatus = c.AccountStatus, ServiceType = ServiceType.CCA, OtherServiceId = null, OtherServiceName = null, ExpiryDate = c.CCAExpiryDate!.Value
                    }))
                .Concat(Set<Client>().IgnoreQueryFilters().Where(c => c.IsActive && c.CGWAExpiryDate != null)
                    .Select(c => new ClientServiceView
                    {
                        ClientId = c.Id, ClientName = c.ClientName, Area = c.Area, PhoneNumber = c.PhoneNumber,
                        EmailAddress = c.EmailAddress, AccountStatus = c.AccountStatus, ServiceType = ServiceType.CGWA, OtherServiceId = null, OtherServiceName = null, ExpiryDate = c.CGWAExpiryDate!.Value
                    }))
                .Concat(Set<ClientOtherService>().IgnoreQueryFilters()
                    .Join(Set<Client>().IgnoreQueryFilters().Where(c => c.IsActive), o => o.ClientId, c => c.Id,
                        (o, c) => new ClientServiceView
                        {
                            ClientId = c.Id, ClientName = c.ClientName, Area = c.Area, PhoneNumber = c.PhoneNumber,
                            EmailAddress = c.EmailAddress, AccountStatus = c.AccountStatus, ServiceType = ServiceType.Other, OtherServiceId = o.Id,
                            OtherServiceName = o.ServiceName, ExpiryDate = o.ExpiryDate
                        })));
    }
}
