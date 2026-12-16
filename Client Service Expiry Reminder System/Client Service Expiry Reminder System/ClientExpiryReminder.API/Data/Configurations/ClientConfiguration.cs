using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClientExpiryReminder.API.Data.Configurations;

public class ClientConfiguration : IEntityTypeConfiguration<Client>
{
    public void Configure(EntityTypeBuilder<Client> builder)
    {
        builder.ToTable("Clients", t =>
        {
            t.HasCheckConstraint("CK_Clients_ClientName", "LEN(TRIM([ClientName])) > 0");
            t.HasCheckConstraint("CK_Clients_Area", "LEN(TRIM([Area])) > 0");
            t.HasCheckConstraint("CK_Clients_PhoneNumber",
                "[PhoneNumber] LIKE '[6-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'");
            t.HasCheckConstraint("CK_Clients_EmailAddress", "[EmailAddress] LIKE N'%_@_%._%'");
            t.HasCheckConstraint("CK_Clients_AccountStatus", "[AccountStatus] IN ('Active', 'OnHold', 'Inactive', 'Enquiry')");
            // "At least one service" now spans the ClientOtherServices table too, so the API enforces it.
            t.HasCheckConstraint("CK_Clients_CTEExpiryDate_Range",
                "[CTEExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'");
            t.HasCheckConstraint("CK_Clients_CCAExpiryDate_Range",
                "[CCAExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'");
            t.HasCheckConstraint("CK_Clients_CGWAExpiryDate_Range",
                "[CGWAExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'");
        });

        builder.HasKey(c => c.Id).HasName("PK_Clients");

        // Soft delete: inactive clients are invisible to every query unless
        // IgnoreQueryFilters() is used explicitly.
        builder.HasQueryFilter(c => c.IsActive);

        builder.Property(c => c.ClientName).HasMaxLength(200).IsRequired();
        builder.Property(c => c.Area).HasMaxLength(100).IsRequired();
        builder.Property(c => c.PhoneNumber).HasMaxLength(10).IsUnicode(false).IsRequired();
        builder.Property(c => c.EmailAddress).HasMaxLength(256).IsRequired();
        builder.Property(c => c.GpcbId).HasMaxLength(50);
        builder.Navigation(c => c.OtherServices).AutoInclude();
        builder.Property(c => c.AccountStatus)
            .HasConversion<string>()
            .HasMaxLength(10)
            .IsUnicode(false)
            .HasDefaultValue(ClientAccountStatus.Active)
            .HasSentinel((ClientAccountStatus)(-1)); // always send the value: Active is the CLR default too

        builder.Property(c => c.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(c => c.UpdatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        // Sentinel = true: EF only omits the column (letting the DB default apply) when the
        // value is true, so an explicit "false" is always written.
        builder.Property(c => c.IsActive).HasDefaultValue(true).HasSentinel(true);

        // 32 hex characters from NEWID(): filled in by SQL Server for new and existing rows.
        builder.Property(c => c.PushLinkToken)
            .HasMaxLength(32).IsUnicode(false).IsRequired()
            .HasDefaultValueSql("LOWER(REPLACE(CONVERT(varchar(36), NEWID()), '-', ''))")
            .ValueGeneratedOnAdd();
        builder.HasIndex(c => c.PushLinkToken).IsUnique().HasDatabaseName("UX_Clients_PushLinkToken");

        builder.HasIndex(c => c.ClientName)
            .HasDatabaseName("IX_Clients_ClientName")
            .IncludeProperties(c => new { c.Area, c.PhoneNumber, c.IsActive });
        builder.HasIndex(c => c.Area).HasDatabaseName("IX_Clients_Area");
        builder.HasIndex(c => c.PhoneNumber).HasDatabaseName("IX_Clients_PhoneNumber");

        builder.HasIndex(c => c.CTEExpiryDate)
            .HasDatabaseName("IX_Clients_CTEExpiryDate")
            .HasFilter("[IsActive] = 1 AND [CTEExpiryDate] IS NOT NULL");
        builder.HasIndex(c => c.CCAExpiryDate)
            .HasDatabaseName("IX_Clients_CCAExpiryDate")
            .HasFilter("[IsActive] = 1 AND [CCAExpiryDate] IS NOT NULL");
        builder.HasIndex(c => c.CGWAExpiryDate)
            .HasDatabaseName("IX_Clients_CGWAExpiryDate")
            .HasFilter("[IsActive] = 1 AND [CGWAExpiryDate] IS NOT NULL");
    }
}
