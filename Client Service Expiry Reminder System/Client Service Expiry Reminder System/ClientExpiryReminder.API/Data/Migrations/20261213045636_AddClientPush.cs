using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClientExpiryReminder.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddClientPush : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_NotificationLogs_NotificationChannel",
                table: "NotificationLogs");

            migrationBuilder.AddColumn<int>(
                name: "ClientId",
                table: "DeviceTokens",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PushLinkToken",
                table: "Clients",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: false,
                defaultValueSql: "LOWER(REPLACE(CONVERT(varchar(36), NEWID()), '-', ''))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NotificationLogs_NotificationChannel",
                table: "NotificationLogs",
                sql: "[NotificationChannel] IN ('Push', 'Email', 'ClientEmail', 'ClientPush')");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceTokens_ClientId_IsActive",
                table: "DeviceTokens",
                columns: new[] { "ClientId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "UX_Clients_PushLinkToken",
                table: "Clients",
                column: "PushLinkToken",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DeviceTokens_Clients",
                table: "DeviceTokens",
                column: "ClientId",
                principalTable: "Clients",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DeviceTokens_Clients",
                table: "DeviceTokens");

            migrationBuilder.DropCheckConstraint(
                name: "CK_NotificationLogs_NotificationChannel",
                table: "NotificationLogs");

            migrationBuilder.DropIndex(
                name: "IX_DeviceTokens_ClientId_IsActive",
                table: "DeviceTokens");

            migrationBuilder.DropIndex(
                name: "UX_Clients_PushLinkToken",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "ClientId",
                table: "DeviceTokens");

            migrationBuilder.DropColumn(
                name: "PushLinkToken",
                table: "Clients");

            migrationBuilder.AddCheckConstraint(
                name: "CK_NotificationLogs_NotificationChannel",
                table: "NotificationLogs",
                sql: "[NotificationChannel] IN ('Push', 'Email', 'ClientEmail')");
        }
    }
}
