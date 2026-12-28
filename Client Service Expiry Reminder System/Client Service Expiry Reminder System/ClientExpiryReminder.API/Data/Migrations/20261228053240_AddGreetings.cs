using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClientExpiryReminder.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddGreetings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_NotificationLogs_NotificationType",
                table: "NotificationLogs");

            migrationBuilder.AddColumn<int>(
                name: "GreetingId",
                table: "NotificationLogs",
                type: "int",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Greetings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Heading = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Theme = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    GreetingDate = table.Column<DateOnly>(type: "date", nullable: true),
                    RepeatsYearly = table.Column<bool>(type: "bit", nullable: false),
                    AutoSend = table.Column<bool>(type: "bit", nullable: false),
                    LastAutoSentOn = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Greetings", x => x.Id);
                    table.CheckConstraint("CK_Greetings_AutoSend", "[AutoSend] = 0 OR [GreetingDate] IS NOT NULL");
                    table.CheckConstraint("CK_Greetings_GreetingDate_Range", "[GreetingDate] BETWEEN '2000-01-01' AND '2099-12-31'");
                    table.CheckConstraint("CK_Greetings_Name", "LEN(TRIM([Name])) > 0");
                    table.CheckConstraint("CK_Greetings_Theme", "[Theme] IN ('NewYear', 'Festival', 'Nature', 'Simple')");
                });

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLogs_GreetingId_CreatedAt",
                table: "NotificationLogs",
                columns: new[] { "GreetingId", "CreatedAt" },
                filter: "[GreetingId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NotificationLogs_NotificationType",
                table: "NotificationLogs",
                sql: "[NotificationType] IN ('Reminder', 'Test', 'Manual', 'InquirySummary', 'InquiryThankYou', 'Greeting')");

            migrationBuilder.AddForeignKey(
                name: "FK_NotificationLogs_Greetings",
                table: "NotificationLogs",
                column: "GreetingId",
                principalTable: "Greetings",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_NotificationLogs_Greetings",
                table: "NotificationLogs");

            migrationBuilder.DropTable(
                name: "Greetings");

            migrationBuilder.DropIndex(
                name: "IX_NotificationLogs_GreetingId_CreatedAt",
                table: "NotificationLogs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_NotificationLogs_NotificationType",
                table: "NotificationLogs");

            migrationBuilder.DropColumn(
                name: "GreetingId",
                table: "NotificationLogs");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NotificationLogs_NotificationType",
                table: "NotificationLogs",
                sql: "[NotificationType] IN ('Reminder', 'Test', 'Manual', 'InquirySummary', 'InquiryThankYou')");
        }
    }
}
