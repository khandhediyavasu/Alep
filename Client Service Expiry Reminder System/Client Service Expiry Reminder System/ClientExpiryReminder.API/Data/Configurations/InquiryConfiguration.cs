using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClientExpiryReminder.API.Data.Configurations;

public class InquiryConfiguration : IEntityTypeConfiguration<Inquiry>
{
    public void Configure(EntityTypeBuilder<Inquiry> builder)
    {
        builder.ToTable("Inquiries", t =>
        {
            t.HasCheckConstraint("CK_Inquiries_ClientName", "LEN(TRIM([ClientName])) > 0");
            t.HasCheckConstraint("CK_Inquiries_Area", "LEN(TRIM([Area])) > 0");
            t.HasCheckConstraint("CK_Inquiries_PhoneNumber",
                "[PhoneNumber] LIKE '[6-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'");
            t.HasCheckConstraint("CK_Inquiries_EmailAddress", "[EmailAddress] IS NULL OR [EmailAddress] LIKE N'%_@_%._%'");
            t.HasCheckConstraint("CK_Inquiries_Status",
                "[Status] IN ('New', 'FollowUp', 'QuotationSent', 'Confirmed', 'Converted', 'Lost')");
            t.HasCheckConstraint("CK_Inquiries_Source",
                "[Source] IN ('PhoneCall', 'WalkIn', 'Email', 'WhatsApp', 'Reference', 'Website', 'Other')");
            t.HasCheckConstraint("CK_Inquiries_QuotedAmount", "[QuotedAmount] IS NULL OR [QuotedAmount] >= 0");
            t.HasCheckConstraint("CK_Inquiries_InquiryDate_Range", "[InquiryDate] BETWEEN '2000-01-01' AND '2099-12-31'");
            t.HasCheckConstraint("CK_Inquiries_NextFollowUpDate_Range",
                "[NextFollowUpDate] BETWEEN '2000-01-01' AND '2099-12-31'");
            // A converted inquiry always points at its client.
            t.HasCheckConstraint("CK_Inquiries_Converted",
                "([Status] = 'Converted' AND [ConvertedClientId] IS NOT NULL) OR ([Status] <> 'Converted' AND [ConvertedClientId] IS NULL)");
        });

        builder.HasKey(i => i.Id).HasName("PK_Inquiries");
        builder.HasQueryFilter(i => i.IsActive);

        builder.Property(i => i.ClientName).HasMaxLength(200).IsRequired();
        builder.Property(i => i.ContactPerson).HasMaxLength(100);
        builder.Property(i => i.Area).HasMaxLength(100).IsRequired();
        builder.Property(i => i.PhoneNumber).HasMaxLength(10).IsUnicode(false).IsRequired();
        builder.Property(i => i.EmailAddress).HasMaxLength(256);
        builder.Property(i => i.OtherServiceDetails).HasMaxLength(200);
        builder.Property(i => i.Requirement).HasMaxLength(2000);
        builder.Property(i => i.QuotedAmount).HasPrecision(12, 2);

        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(i => i.Source).HasConversion<string>().HasMaxLength(20).IsUnicode(false);

        builder.Property(i => i.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(i => i.UpdatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(i => i.IsActive).HasDefaultValue(true).HasSentinel(true);

        builder.Navigation(i => i.Services).AutoInclude();

        // Clients are soft-deleted, so the link never dangles; NO ACTION keeps a hard delete from orphaning it silently.
        builder.HasOne(i => i.ConvertedClient)
            .WithMany()
            .HasForeignKey(i => i.ConvertedClientId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_Inquiries_Clients_ConvertedClientId");

        builder.HasIndex(i => i.ConvertedClientId)
            .HasDatabaseName("IX_Inquiries_ConvertedClientId")
            .HasFilter("[ConvertedClientId] IS NOT NULL");
        builder.HasIndex(i => new { i.Status, i.InquiryDate }).HasDatabaseName("IX_Inquiries_Status_InquiryDate");
        builder.HasIndex(i => i.NextFollowUpDate)
            .HasDatabaseName("IX_Inquiries_NextFollowUpDate")
            .HasFilter("[IsActive] = 1 AND [NextFollowUpDate] IS NOT NULL");
        builder.HasIndex(i => i.ClientName).HasDatabaseName("IX_Inquiries_ClientName");
        builder.HasIndex(i => i.PhoneNumber).HasDatabaseName("IX_Inquiries_PhoneNumber");
    }
}

public class InquiryRequestedServiceConfiguration : IEntityTypeConfiguration<InquiryRequestedService>
{
    public void Configure(EntityTypeBuilder<InquiryRequestedService> builder)
    {
        builder.ToTable("InquiryServices", t =>
            t.HasCheckConstraint("CK_InquiryServices_ServiceType",
                "[ServiceType] IN ('CTE', 'CCA', 'EPR', 'CGWA', 'ECMining', 'ECConstruction', 'ETP', 'STP', 'Other')"));

        builder.HasKey(s => new { s.InquiryId, s.ServiceType }).HasName("PK_InquiryServices");
        builder.Property(s => s.ServiceType).HasConversion<string>().HasMaxLength(20).IsUnicode(false);

        builder.HasOne(s => s.Inquiry)
            .WithMany(i => i.Services)
            .HasForeignKey(s => s.InquiryId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_InquiryServices_Inquiries");

        builder.HasIndex(s => s.ServiceType).HasDatabaseName("IX_InquiryServices_ServiceType");
    }
}

public class InquiryRemarkConfiguration : IEntityTypeConfiguration<InquiryRemark>
{
    public void Configure(EntityTypeBuilder<InquiryRemark> builder)
    {
        builder.ToTable("InquiryRemarks", t =>
            t.HasCheckConstraint("CK_InquiryRemarks_Remark", "LEN(TRIM([Remark])) > 0"));

        builder.HasKey(r => r.Id).HasName("PK_InquiryRemarks");
        builder.Property(r => r.Remark).HasMaxLength(1000).IsRequired();
        builder.Property(r => r.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasOne(r => r.Inquiry)
            .WithMany(i => i.Remarks)
            .HasForeignKey(r => r.InquiryId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_InquiryRemarks_Inquiries");

        builder.HasIndex(r => new { r.InquiryId, r.CreatedAt }).HasDatabaseName("IX_InquiryRemarks_InquiryId_CreatedAt");
    }
}
