using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClientExpiryReminder.API.Data.Configurations;

public class ApplicationSettingConfiguration : IEntityTypeConfiguration<ApplicationSetting>
{
    public void Configure(EntityTypeBuilder<ApplicationSetting> builder)
    {
        builder.ToTable("ApplicationSettings");
        builder.HasKey(s => s.Id).HasName("PK_ApplicationSettings");

        builder.Property(s => s.SettingName).HasMaxLength(100).IsUnicode(false).IsRequired();
        builder.Property(s => s.SettingValue).HasMaxLength(1000).IsRequired();
        builder.Property(s => s.Description).HasMaxLength(300);
        builder.Property(s => s.UpdatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasIndex(s => s.SettingName).IsUnique().HasDatabaseName("UX_ApplicationSettings_SettingName");
    }
}

public class AppSecretConfiguration : IEntityTypeConfiguration<AppSecret>
{
    public void Configure(EntityTypeBuilder<AppSecret> builder)
    {
        builder.ToTable("AppSecrets");
        builder.HasKey(s => s.Name).HasName("PK_AppSecrets");

        builder.Property(s => s.Name).HasMaxLength(100).IsUnicode(false);
        builder.Property(s => s.Value).HasMaxLength(500).IsUnicode(false).IsRequired();
        builder.Property(s => s.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
    }
}

/// <summary>
/// Maps the keyless, read-only view <c>vw_ClientServices</c>. EF does not create views,
/// so the view's SQL lives in the InitialCreate migration.
/// </summary>
public class ClientServiceViewConfiguration : IEntityTypeConfiguration<ClientServiceView>
{
    public void Configure(EntityTypeBuilder<ClientServiceView> builder)
    {
        builder.HasNoKey();
        builder.ToView("vw_ClientServices");

        builder.Property(v => v.ServiceType).HasConversion<string>().HasMaxLength(10).IsUnicode(false);
        builder.Property(v => v.AccountStatus).HasConversion<string>().HasMaxLength(10).IsUnicode(false);
        builder.Property(v => v.PhoneNumber).HasMaxLength(10).IsUnicode(false);
        builder.Property(v => v.OtherServiceName).HasMaxLength(100);
    }
}
