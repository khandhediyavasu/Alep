using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClientExpiryReminder.API.Data.Configurations;

public class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("Roles");
        builder.HasKey(r => r.Id).HasName("PK_Roles");

        builder.Property(r => r.Name).HasMaxLength(50).IsRequired();
        builder.Property(r => r.Description).HasMaxLength(200);
        builder.Property(r => r.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasIndex(r => r.Name).IsUnique().HasDatabaseName("UX_Roles_Name");
    }
}

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users", t => t.HasCheckConstraint("CK_Users_Email", "[Email] LIKE N'%_@_%._%'"));
        builder.HasKey(u => u.Id).HasName("PK_Users");

        builder.Property(u => u.FullName).HasMaxLength(150).IsRequired();
        builder.Property(u => u.Email).HasMaxLength(256).IsRequired();
        builder.Property(u => u.PasswordHash).HasMaxLength(500).IsRequired();
        builder.Property(u => u.IsActive).HasDefaultValue(true).HasSentinel(true);
        builder.Property(u => u.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(u => u.UpdatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasOne(u => u.Role)
            .WithMany(r => r.Users)
            .HasForeignKey(u => u.RoleId)
            .OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("FK_Users_Roles");

        builder.HasIndex(u => u.Email).IsUnique().HasDatabaseName("UX_Users_Email");
        builder.HasIndex(u => u.RoleId).HasDatabaseName("IX_Users_RoleId");
    }
}
