using ClientExpiryReminder.API.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClientExpiryReminder.API.Data.Configurations;

public class NotificationLogConfiguration : IEntityTypeConfiguration<NotificationLog>
{
    public void Configure(EntityTypeBuilder<NotificationLog> builder)
    {
        builder.ToTable("NotificationLogs", t =>
        {
            t.HasCheckConstraint("CK_NotificationLogs_NotificationType", "[NotificationType] IN ('Reminder', 'Test', 'Manual', 'InquirySummary', 'InquiryThankYou', 'Greeting')");
            t.HasCheckConstraint("CK_NotificationLogs_ServiceType", "[ServiceType] IN ('CTE', 'CCA', 'CGWA', 'Other')");
            t.HasCheckConstraint("CK_NotificationLogs_NotificationChannel",
                "[NotificationChannel] IN ('Push', 'Email', 'ClientEmail', 'ClientPush')");
            t.HasCheckConstraint("CK_NotificationLogs_DeliveryStatus",
                "[DeliveryStatus] IN ('Pending', 'Sent', 'Failed')");
            t.HasCheckConstraint("CK_NotificationLogs_ReminderDays", "[ReminderDays] BETWEEN 0 AND 365");
            t.HasCheckConstraint("CK_NotificationLogs_AttemptCount", "[AttemptCount] >= 0");
            // Reminder rows must identify client, service, expiry date and interval.
            t.HasCheckConstraint("CK_NotificationLogs_ReminderFields",
                "[NotificationType] <> 'Reminder' OR ([ClientId] IS NOT NULL AND [ServiceType] IS NOT NULL " +
                "AND [ExpiryDate] IS NOT NULL AND [ReminderDays] IS NOT NULL)");
        });

        builder.HasKey(n => n.Id).HasName("PK_NotificationLogs");

        builder.Property(n => n.NotificationType)
            .HasConversion<string>().HasMaxLength(20).IsUnicode(false)
            .HasDefaultValue(NotificationType.Reminder);
        builder.Property(n => n.ServiceType).HasConversion<string>().HasMaxLength(10).IsUnicode(false);
        builder.Property(n => n.NotificationChannel)
            .HasConversion<string>().HasMaxLength(20).IsUnicode(false).IsRequired();
        builder.Property(n => n.DeliveryStatus)
            .HasConversion<string>().HasMaxLength(20).IsUnicode(false)
            .HasDefaultValue(DeliveryStatus.Pending);

        builder.Property(n => n.Recipient).HasMaxLength(500);
        builder.Property(n => n.Title).HasMaxLength(200).IsRequired();
        builder.Property(n => n.Message).HasMaxLength(1000).IsRequired();
        builder.Property(n => n.ErrorMessage).HasMaxLength(2000);
        builder.Property(n => n.AttemptCount).HasDefaultValue(0);
        builder.Property(n => n.CreatedAt).HasDefaultValueSql("SYSUTCDATETIME()");

        builder.HasOne(n => n.Client)
            .WithMany(c => c.NotificationLogs)
            .HasForeignKey(n => n.ClientId)
            .OnDelete(DeleteBehavior.Restrict)   // clients are soft-deleted; history is kept
            .HasConstraintName("FK_NotificationLogs_Clients");

        builder.HasOne<Inquiry>()
            .WithMany()
            .HasForeignKey(n => n.InquiryId)
            .OnDelete(DeleteBehavior.Restrict)   // inquiries are soft-deleted; history is kept
            .HasConstraintName("FK_NotificationLogs_Inquiries");

        builder.HasOne<Greeting>()
            .WithMany()
            .HasForeignKey(n => n.GreetingId)
            .OnDelete(DeleteBehavior.Restrict)   // greetings are soft-deleted; history is kept
            .HasConstraintName("FK_NotificationLogs_Greetings");

        // Database-level guarantee: one reminder per client / service / expiry date / interval / channel.
        // OtherServiceId tells a client's other services apart (null for CTE / CCA / CGWA).
        builder.HasIndex(n => new { n.ClientId, n.ServiceType, n.OtherServiceId, n.ExpiryDate, n.ReminderDays, n.NotificationChannel })
            .IsUnique()
            .HasFilter("[NotificationType] = 'Reminder'")
            .HasDatabaseName("UX_NotificationLogs_Reminder");

        builder.HasIndex(n => n.CreatedAt).IsDescending().HasDatabaseName("IX_NotificationLogs_CreatedAt");
        builder.HasIndex(n => n.ClientId).HasDatabaseName("IX_NotificationLogs_ClientId");
        builder.HasIndex(n => n.InquiryId)
            .HasDatabaseName("IX_NotificationLogs_InquiryId")
            .HasFilter("[InquiryId] IS NOT NULL");
        builder.HasIndex(n => new { n.GreetingId, n.CreatedAt })
            .HasDatabaseName("IX_NotificationLogs_GreetingId_CreatedAt")
            .HasFilter("[GreetingId] IS NOT NULL");
        builder.HasIndex(n => new { n.DeliveryStatus, n.AttemptCount })
            .IncludeProperties(n => new { n.LastAttemptAt, n.CreatedAt })
            .HasFilter("[DeliveryStatus] IN ('Failed', 'Pending')")
            .HasDatabaseName("IX_NotificationLogs_Retry");
    }
}
