using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ClientExpiryReminder.API.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options, TimeProvider timeProvider) : DbContext(options)
{
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<NotificationLog> NotificationLogs => Set<NotificationLog>();
    public DbSet<DeviceToken> DeviceTokens => Set<DeviceToken>();
    public DbSet<ApplicationSetting> ApplicationSettings => Set<ApplicationSetting>();
    public DbSet<AppSecret> AppSecrets => Set<AppSecret>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Inquiry> Inquiries => Set<Inquiry>();
    public DbSet<InquiryRemark> InquiryRemarks => Set<InquiryRemark>();
    public DbSet<Greeting> Greetings => Set<Greeting>();

    /// <summary>Read-only: one row per active client service (view <c>vw_ClientServices</c>).</summary>
    public DbSet<ClientServiceView> ClientServices => Set<ClientServiceView>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // All timestamps are UTC, stored to the second, and read back with Kind = Utc so the
        // API serialises them with a trailing "Z".
        configurationBuilder.Properties<DateTime>()
            .HaveColumnType("datetime2(0)")
            .HaveConversion<UtcDateTimeConverter>();
        configurationBuilder.Properties<DateTime?>()
            .HaveColumnType("datetime2(0)")
            .HaveConversion<UtcDateTimeConverter>();

        // Business dates have no time component.
        configurationBuilder.Properties<DateOnly>().HaveColumnType("date");
        configurationBuilder.Properties<DateOnly?>().HaveColumnType("date");
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampTimestamps();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampTimestamps();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    /// <summary>Sets CreatedAt on insert and UpdatedAt on insert/update, so callers never have to.</summary>
    private void StampTimestamps()
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Added && entry.Entity is IHasCreatedAt created)
                created.CreatedAt = now;

            if (entry.State is EntityState.Added or EntityState.Modified && entry.Entity is IHasUpdatedAt updated)
                updated.UpdatedAt = now;

            // CreatedAt is immutable once written.
            if (entry.State == EntityState.Modified && entry.Entity is IHasCreatedAt)
                entry.Property(nameof(IHasCreatedAt.CreatedAt)).IsModified = false;
        }
    }

    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        toDb => toDb.Kind == DateTimeKind.Local ? toDb.ToUniversalTime() : DateTime.SpecifyKind(toDb, DateTimeKind.Utc),
        fromDb => DateTime.SpecifyKind(fromDb, DateTimeKind.Utc));
}
