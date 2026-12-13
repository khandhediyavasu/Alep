using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClientExpiryReminder.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ApplicationSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    SettingName = table.Column<string>(type: "varchar(100)", unicode: false, maxLength: 100, nullable: false),
                    SettingValue = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApplicationSettings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Clients",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClientName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Area = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PhoneNumber = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: false),
                    EmailAddress = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CTEExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CCAExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CGWAExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clients", x => x.Id);
                    table.CheckConstraint("CK_Clients_Area", "LEN(TRIM([Area])) > 0");
                    table.CheckConstraint("CK_Clients_AtLeastOneService", "[CTEExpiryDate] IS NOT NULL OR [CCAExpiryDate] IS NOT NULL OR [CGWAExpiryDate] IS NOT NULL");
                    table.CheckConstraint("CK_Clients_CCAExpiryDate_Range", "[CCAExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'");
                    table.CheckConstraint("CK_Clients_CGWAExpiryDate_Range", "[CGWAExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'");
                    table.CheckConstraint("CK_Clients_ClientName", "LEN(TRIM([ClientName])) > 0");
                    table.CheckConstraint("CK_Clients_CTEExpiryDate_Range", "[CTEExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'");
                    table.CheckConstraint("CK_Clients_EmailAddress", "[EmailAddress] LIKE N'%_@_%._%'");
                    table.CheckConstraint("CK_Clients_PhoneNumber", "[PhoneNumber] LIKE '[6-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'");
                });

            migrationBuilder.CreateTable(
                name: "Roles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "NotificationLogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    NotificationType = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false, defaultValue: "Reminder"),
                    ClientId = table.Column<int>(type: "int", nullable: true),
                    ServiceType = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: true),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ReminderDays = table.Column<short>(type: "smallint", nullable: true),
                    NotificationChannel = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Recipient = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Title = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    DeliveryStatus = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false, defaultValue: "Pending"),
                    AttemptCount = table.Column<int>(type: "int", nullable: false, defaultValue: 0),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    SentAt = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    LastAttemptAt = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    ErrorMessage = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationLogs", x => x.Id);
                    table.CheckConstraint("CK_NotificationLogs_AttemptCount", "[AttemptCount] >= 0");
                    table.CheckConstraint("CK_NotificationLogs_DeliveryStatus", "[DeliveryStatus] IN ('Pending', 'Sent', 'Failed')");
                    table.CheckConstraint("CK_NotificationLogs_NotificationChannel", "[NotificationChannel] IN ('Push', 'Email', 'ClientEmail')");
                    table.CheckConstraint("CK_NotificationLogs_NotificationType", "[NotificationType] IN ('Reminder', 'Test')");
                    table.CheckConstraint("CK_NotificationLogs_ReminderDays", "[ReminderDays] BETWEEN 0 AND 365");
                    table.CheckConstraint("CK_NotificationLogs_ReminderFields", "[NotificationType] <> 'Reminder' OR ([ClientId] IS NOT NULL AND [ServiceType] IS NOT NULL AND [ExpiryDate] IS NOT NULL AND [ReminderDays] IS NOT NULL)");
                    table.CheckConstraint("CK_NotificationLogs_ServiceType", "[ServiceType] IN ('CTE', 'CCA', 'CGWA')");
                    table.ForeignKey(
                        name: "FK_NotificationLogs_Clients",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FullName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    RoleId = table.Column<int>(type: "int", nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    LastLoginAt = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                    table.CheckConstraint("CK_Users_Email", "[Email] LIKE N'%_@_%._%'");
                    table.ForeignKey(
                        name: "FK_Users_Roles",
                        column: x => x.RoleId,
                        principalTable: "Roles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DeviceTokens",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    DeviceToken = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                    Platform = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    DeviceName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    LastSeenAt = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DeviceTokens", x => x.Id);
                    table.CheckConstraint("CK_DeviceTokens_Platform", "[Platform] IN ('Android', 'iOS', 'Desktop', 'Unknown')");
                    table.ForeignKey(
                        name: "FK_DeviceTokens_Users",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "UX_ApplicationSettings_SettingName",
                table: "ApplicationSettings",
                column: "SettingName",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Clients_Area",
                table: "Clients",
                column: "Area");

            migrationBuilder.CreateIndex(
                name: "IX_Clients_CCAExpiryDate",
                table: "Clients",
                column: "CCAExpiryDate",
                filter: "[IsActive] = 1 AND [CCAExpiryDate] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Clients_CGWAExpiryDate",
                table: "Clients",
                column: "CGWAExpiryDate",
                filter: "[IsActive] = 1 AND [CGWAExpiryDate] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Clients_ClientName",
                table: "Clients",
                column: "ClientName")
                .Annotation("SqlServer:Include", new[] { "Area", "PhoneNumber", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "IX_Clients_CTEExpiryDate",
                table: "Clients",
                column: "CTEExpiryDate",
                filter: "[IsActive] = 1 AND [CTEExpiryDate] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Clients_PhoneNumber",
                table: "Clients",
                column: "PhoneNumber");

            migrationBuilder.CreateIndex(
                name: "IX_DeviceTokens_UserId_IsActive",
                table: "DeviceTokens",
                columns: new[] { "UserId", "IsActive" });

            migrationBuilder.CreateIndex(
                name: "UX_DeviceTokens_DeviceToken",
                table: "DeviceTokens",
                column: "DeviceToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLogs_ClientId",
                table: "NotificationLogs",
                column: "ClientId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLogs_CreatedAt",
                table: "NotificationLogs",
                column: "CreatedAt",
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationLogs_Retry",
                table: "NotificationLogs",
                columns: new[] { "DeliveryStatus", "AttemptCount" },
                filter: "[DeliveryStatus] IN ('Failed', 'Pending')")
                .Annotation("SqlServer:Include", new[] { "LastAttemptAt", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "UX_NotificationLogs_Reminder",
                table: "NotificationLogs",
                columns: new[] { "ClientId", "ServiceType", "ExpiryDate", "ReminderDays", "NotificationChannel" },
                unique: true,
                filter: "[NotificationType] = 'Reminder'");

            migrationBuilder.CreateIndex(
                name: "UX_Roles_Name",
                table: "Roles",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_RoleId",
                table: "Users",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "UX_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);

            // EF Core does not create views: vw_ClientServices (mapped to ClientServiceView)
            // unpivots the three expiry columns into one row per active client service.
            // Wrapped in EXEC because CREATE VIEW must start its own batch, and the
            // idempotent script places each statement inside an IF block.
            migrationBuilder.Sql(@"EXEC(N'
CREATE VIEW dbo.vw_ClientServices
AS
SELECT  c.Id           AS ClientId,
        c.ClientName,
        c.Area,
        c.PhoneNumber,
        c.EmailAddress,
        s.ServiceType,
        s.ExpiryDate
FROM    dbo.Clients AS c
CROSS APPLY (VALUES (CAST(''CTE''  AS VARCHAR(10)), c.CTEExpiryDate),
                    (CAST(''CCA''  AS VARCHAR(10)), c.CCAExpiryDate),
                    (CAST(''CGWA'' AS VARCHAR(10)), c.CGWAExpiryDate)) AS s (ServiceType, ExpiryDate)
WHERE   c.IsActive = 1
  AND   s.ExpiryDate IS NOT NULL;');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP VIEW IF EXISTS dbo.vw_ClientServices;");

            migrationBuilder.DropTable(
                name: "ApplicationSettings");

            migrationBuilder.DropTable(
                name: "DeviceTokens");

            migrationBuilder.DropTable(
                name: "NotificationLogs");

            migrationBuilder.DropTable(
                name: "Users");

            migrationBuilder.DropTable(
                name: "Clients");

            migrationBuilder.DropTable(
                name: "Roles");
        }
    }
}
