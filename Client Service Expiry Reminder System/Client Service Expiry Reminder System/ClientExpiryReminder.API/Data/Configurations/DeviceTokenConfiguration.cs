using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClientExpiryReminder.API.Data.Configurations;

public class DeviceTokenConfiguration : IEntityTypeConfiguration<DeviceToken>
{
    public void Configure(EntityTypeBuilder<DeviceToken> builder)
    {
        builder.ToTable("DeviceTokens", t =>
            t.HasCheckConstraint("CK_DeviceTokens_Platform", "[Platform] IN ('Android', 'iOS', 'Desktop', 'Unknown')"));

        builder.HasKey(d => d.Id).HasName("PK_DeviceTokens");

        builder.Property(d => d.Token).HasColumnName("DeviceToken").HasMaxLength(512).IsRequired();
        builder.Property(d => d.Platform).HasConversion<string>().HasMaxLength(20).IsUnicode(false).IsRequired();
        builder.Property(d => d.DeviceName).HasMaxLength(200);
        builder.Property(d => d.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(d => d.IsActive).HasDefaultValue(true).HasSentinel(true);

        builder.HasOne(d => d.User)
            .WithMany(u => u.DeviceTokens)
            .HasForeignKey(d => d.UserId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("FK_DeviceTokens_Users");

        builder.HasOne(d => d.Client)
            .WithMany(c => c.DeviceTokens)
            .HasForeignKey(d => d.ClientId)
            .OnDelete(DeleteBehavior.NoAction)
            .HasConstraintName("FK_DeviceTokens_Clients");

        builder.HasIndex(d => new { d.ClientId, d.IsActive }).HasDatabaseName("IX_DeviceTokens_ClientId_IsActive");
        builder.HasIndex(d => d.Token).IsUnique().HasDatabaseName("UX_DeviceTokens_DeviceToken");
        builder.HasIndex(d => new { d.UserId, d.IsActive }).HasDatabaseName("IX_DeviceTokens_UserId_IsActive");
    }
}
