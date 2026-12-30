using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClientExpiryReminder.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInquiryThankYouEmail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_NotificationLogs_NotificationType",
                table: "NotificationLogs");

            migrationBuilder.AddColumn<int>(
                name: "InquiryId",
                table: "NotificationLogs",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ThankYouEmailSentAt",
                table: "Inquiries",
                type: "datetime2(0)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLogs_InquiryId",
                table: "NotificationLogs",
                column: "InquiryId",
                filter: "[InquiryId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NotificationLogs_NotificationType",
                table: "NotificationLogs",
                sql: "[NotificationType] IN ('Reminder', 'Test', 'Manual', 'InquirySummary', 'InquiryThankYou')");

            migrationBuilder.AddForeignKey(
                name: "FK_NotificationLogs_Inquiries",
                table: "NotificationLogs",
                column: "InquiryId",
                principalTable: "Inquiries",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_NotificationLogs_Inquiries",
                table: "NotificationLogs");

            migrationBuilder.DropIndex(
                name: "IX_NotificationLogs_InquiryId",
                table: "NotificationLogs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_NotificationLogs_NotificationType",
                table: "NotificationLogs");

            migrationBuilder.DropColumn(
                name: "InquiryId",
                table: "NotificationLogs");

            migrationBuilder.DropColumn(
                name: "ThankYouEmailSentAt",
                table: "Inquiries");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NotificationLogs_NotificationType",
                table: "NotificationLogs",
                sql: "[NotificationType] IN ('Reminder', 'Test', 'Manual', 'InquirySummary')");
        }
    }
}
