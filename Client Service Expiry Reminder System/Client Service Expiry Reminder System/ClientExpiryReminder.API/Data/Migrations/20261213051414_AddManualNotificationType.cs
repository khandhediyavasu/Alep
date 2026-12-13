using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClientExpiryReminder.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddManualNotificationType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_NotificationLogs_NotificationType",
                table: "NotificationLogs");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NotificationLogs_NotificationType",
                table: "NotificationLogs",
                sql: "[NotificationType] IN ('Reminder', 'Test', 'Manual')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_NotificationLogs_NotificationType",
                table: "NotificationLogs");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NotificationLogs_NotificationType",
                table: "NotificationLogs",
                sql: "[NotificationType] IN ('Reminder', 'Test')");
        }
    }
}
