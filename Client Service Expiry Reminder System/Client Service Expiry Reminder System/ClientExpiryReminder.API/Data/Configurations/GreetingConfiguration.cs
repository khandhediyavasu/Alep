using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClientExpiryReminder.API.Data.Configurations;

public class GreetingConfiguration : IEntityTypeConfiguration<Greeting>
{
    public void Configure(EntityTypeBuilder<Greeting> builder)
    {
        builder.ToTable("Greetings", t =>
        {
            t.HasCheckConstraint("CK_Greetings_Name", "LEN(TRIM([Name])) > 0");
            t.HasCheckConstraint("CK_Greetings_Theme", "[Theme] IN ('NewYear', 'Festival', 'Nature', 'Simple')");
            t.HasCheckConstraint("CK_Greetings_GreetingDate_Range", "[GreetingDate] BETWEEN '2000-01-01' AND '2099-12-31'");
            // Automatic sending needs a date.
            t.HasCheckConstraint("CK_Greetings_AutoSend", "[AutoSend] = 0 OR [GreetingDate] IS NOT NULL");
        });

        builder.HasKey(g => g.Id).HasName("PK_Greetings");
        builder.HasQueryFilter(g => g.IsActive);

        builder.Property(g => g.Name).HasMaxLength(100).IsRequired();
        builder.Property(g => g.Subject).HasMaxLength(200).IsRequired();
        builder.Property(g => g.Heading).HasMaxLength(150).IsRequired();
        builder.Property(g => g.Message).HasMaxLength(4000).IsRequired();
        builder.Property(g => g.Theme).HasConversion<string>().HasMaxLength(20).IsUnicode(false);
        builder.Property(g => g.LastAutoSentOn).IsConcurrencyToken();

        builder.Property(g => g.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(g => g.UpdatedAt).HasDefaultValueSql("SYSUTCDATETIME()");
        builder.Property(g => g.IsActive).HasDefaultValue(true).HasSentinel(true);
    }
}
