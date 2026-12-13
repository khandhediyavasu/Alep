using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClientExpiryReminder.API.Data.Migrations
{
    /// <summary>
    /// Clients can hold any number of "other" services: they move from the Clients.OtherServiceName /
    /// OtherExpiryDate columns into the ClientOtherServices table (existing data is copied), and reminder
    /// logs record which other service they are about.
    /// </summary>
    public partial class MultipleOtherServices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ClientOtherServices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClientId = table.Column<int>(type: "int", nullable: false),
                    ServiceName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ExpiryDate = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClientOtherServices", x => x.Id);
                    table.CheckConstraint("CK_ClientOtherServices_ExpiryDate_Range", "[ExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'");
                    table.CheckConstraint("CK_ClientOtherServices_ServiceName", "LEN(TRIM([ServiceName])) > 0");
                    table.ForeignKey(
                        name: "FK_ClientOtherServices_Clients",
                        column: x => x.ClientId,
                        principalTable: "Clients",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ClientOtherServices_ExpiryDate",
                table: "ClientOtherServices",
                column: "ExpiryDate");

            migrationBuilder.CreateIndex(
                name: "UX_ClientOtherServices_ClientId_ServiceName",
                table: "ClientOtherServices",
                columns: new[] { "ClientId", "ServiceName" },
                unique: true);

            // Keep each client's existing other service.
            migrationBuilder.Sql(@"
INSERT INTO dbo.ClientOtherServices (ClientId, ServiceName, ExpiryDate)
SELECT Id, OtherServiceName, OtherExpiryDate
FROM   dbo.Clients
WHERE  OtherExpiryDate IS NOT NULL AND LEN(TRIM(ISNULL(OtherServiceName, N''))) > 0;");

            migrationBuilder.AddColumn<int>(
                name: "OtherServiceId",
                table: "NotificationLogs",
                type: "int",
                nullable: true);

            // Point existing "Other" reminder logs at the row their service was copied to.
            migrationBuilder.Sql(@"EXEC(N'
UPDATE n SET n.OtherServiceId = o.Id
FROM   dbo.NotificationLogs AS n
JOIN   dbo.ClientOtherServices AS o ON o.ClientId = n.ClientId
WHERE  n.ServiceType = ''Other'';');");

            migrationBuilder.DropIndex(
                name: "UX_NotificationLogs_Reminder",
                table: "NotificationLogs");

            migrationBuilder.CreateIndex(
                name: "UX_NotificationLogs_Reminder",
                table: "NotificationLogs",
                columns: new[] { "ClientId", "ServiceType", "OtherServiceId", "ExpiryDate", "ReminderDays", "NotificationChannel" },
                unique: true,
                filter: "[NotificationType] = 'Reminder'");

            // vw_ClientServices: one row per standard service, plus one per other service.
            migrationBuilder.Sql(@"EXEC(N'
ALTER VIEW dbo.vw_ClientServices
AS
SELECT  c.Id           AS ClientId,
        c.ClientName,
        c.Area,
        c.PhoneNumber,
        c.EmailAddress,
        s.ServiceType,
        CAST(NULL AS INT)           AS OtherServiceId,
        CAST(NULL AS NVARCHAR(100)) AS OtherServiceName,
        s.ExpiryDate
FROM    dbo.Clients AS c
CROSS APPLY (VALUES (CAST(''CTE''  AS VARCHAR(10)), c.CTEExpiryDate),
                    (CAST(''CCA''  AS VARCHAR(10)), c.CCAExpiryDate),
                    (CAST(''CGWA'' AS VARCHAR(10)), c.CGWAExpiryDate)) AS s (ServiceType, ExpiryDate)
WHERE   c.IsActive = 1
  AND   s.ExpiryDate IS NOT NULL
UNION ALL
SELECT  c.Id,
        c.ClientName,
        c.Area,
        c.PhoneNumber,
        c.EmailAddress,
        CAST(''Other'' AS VARCHAR(10)),
        o.Id,
        o.ServiceName,
        o.ExpiryDate
FROM    dbo.Clients AS c
JOIN    dbo.ClientOtherServices AS o ON o.ClientId = c.Id
WHERE   c.IsActive = 1;');");

            // "At least one service" now spans two tables: the API enforces it.
            migrationBuilder.DropCheckConstraint(
                name: "CK_Clients_AtLeastOneService",
                table: "Clients");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clients_OtherExpiryDate_Range",
                table: "Clients");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clients_OtherService",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "OtherExpiryDate",
                table: "Clients");

            migrationBuilder.DropColumn(
                name: "OtherServiceName",
                table: "Clients");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "OtherExpiryDate",
                table: "Clients",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "OtherServiceName",
                table: "Clients",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            // Only one other service fits the old columns: keep the one that expires first.
            migrationBuilder.Sql(@"EXEC(N'
UPDATE c SET c.OtherServiceName = o.ServiceName, c.OtherExpiryDate = o.ExpiryDate
FROM   dbo.Clients AS c
CROSS APPLY (SELECT TOP (1) ServiceName, ExpiryDate FROM dbo.ClientOtherServices
             WHERE ClientId = c.Id ORDER BY ExpiryDate, Id) AS o;');");

            migrationBuilder.Sql(@"EXEC(N'
ALTER VIEW dbo.vw_ClientServices
AS
SELECT  c.Id           AS ClientId,
        c.ClientName,
        c.Area,
        c.PhoneNumber,
        c.EmailAddress,
        s.ServiceType,
        CASE WHEN s.ServiceType = ''Other'' THEN c.OtherServiceName END AS OtherServiceName,
        s.ExpiryDate
FROM    dbo.Clients AS c
CROSS APPLY (VALUES (CAST(''CTE''  AS VARCHAR(10)), c.CTEExpiryDate),
                    (CAST(''CCA''  AS VARCHAR(10)), c.CCAExpiryDate),
                    (CAST(''CGWA'' AS VARCHAR(10)), c.CGWAExpiryDate),
                    (CAST(''Other'' AS VARCHAR(10)), c.OtherExpiryDate)) AS s (ServiceType, ExpiryDate)
WHERE   c.IsActive = 1
  AND   s.ExpiryDate IS NOT NULL;');");

            migrationBuilder.DropTable(
                name: "ClientOtherServices");

            migrationBuilder.DropIndex(
                name: "UX_NotificationLogs_Reminder",
                table: "NotificationLogs");

            migrationBuilder.DropColumn(
                name: "OtherServiceId",
                table: "NotificationLogs");

            migrationBuilder.CreateIndex(
                name: "UX_NotificationLogs_Reminder",
                table: "NotificationLogs",
                columns: new[] { "ClientId", "ServiceType", "ExpiryDate", "ReminderDays", "NotificationChannel" },
                unique: true,
                filter: "[NotificationType] = 'Reminder'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clients_AtLeastOneService",
                table: "Clients",
                sql: "[CTEExpiryDate] IS NOT NULL OR [CCAExpiryDate] IS NOT NULL OR [CGWAExpiryDate] IS NOT NULL OR [OtherExpiryDate] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clients_OtherExpiryDate_Range",
                table: "Clients",
                sql: "[OtherExpiryDate] BETWEEN '2000-01-01' AND '2099-12-31'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clients_OtherService",
                table: "Clients",
                sql: "([OtherExpiryDate] IS NULL AND [OtherServiceName] IS NULL) OR ([OtherExpiryDate] IS NOT NULL AND LEN(TRIM([OtherServiceName])) > 0)");
        }
    }
}
