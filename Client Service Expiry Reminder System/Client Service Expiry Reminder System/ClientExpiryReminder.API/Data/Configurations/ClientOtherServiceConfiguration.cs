using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClientExpiryReminder.API.Data.Configurations;

public class ClientOtherServiceConfiguration : IEntityTypeConfiguration<ClientOtherService>
{
    public void Configure(EntityTypeBuilder<ClientOtherService> builder)
    {
        builder.ToTable("ClientOtherServices", t =>
        {
            t.HasCheckConstraint("CK_ClientOtherServices_ServiceName", "LEN(TRIM([ServiceName])) > 0");
            t.HasCheckConstraint("CK_ClientOtherServices_ExpiryDate_Range",
                "[ExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'");
        });

        builder.HasKey(o => o.Id).HasName("PK_ClientOtherServices");
        builder.Property(o => o.ServiceName).HasMaxLength(100).IsRequired();

        builder.HasOne(o => o.Client)
            .WithMany(c => c.OtherServices)
            .HasForeignKey(o => o.ClientId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_ClientOtherServices_Clients");

        // The default collation is case-insensitive, so "Fire NOC" and "fire noc" count as the same name.
        builder.HasIndex(o => new { o.ClientId, o.ServiceName })
            .IsUnique()
            .HasDatabaseName("UX_ClientOtherServices_ClientId_ServiceName");
        builder.HasIndex(o => o.ExpiryDate).HasDatabaseName("IX_ClientOtherServices_ExpiryDate");
    }
}
