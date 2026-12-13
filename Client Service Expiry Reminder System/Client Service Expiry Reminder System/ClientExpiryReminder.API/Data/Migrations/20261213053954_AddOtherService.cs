using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClientExpiryReminder.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOtherService : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_NotificationLogs_ServiceType",
                table: "NotificationLogs");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clients_AtLeastOneService",
                table: "Clients");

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

            migrationBuilder.AddCheckConstraint(
                name: "CK_NotificationLogs_ServiceType",
                table: "NotificationLogs",
                sql: "[ServiceType] IN ('CTE', 'CCA', 'CGWA', 'Other')");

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

            // vw_ClientServices: add the other service as a fourth row per client, with its name.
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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"EXEC(N'
ALTER VIEW dbo.vw_ClientServices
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

            migrationBuilder.DropCheckConstraint(
                name: "CK_NotificationLogs_ServiceType",
                table: "NotificationLogs");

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

            migrationBuilder.AddCheckConstraint(
                name: "CK_NotificationLogs_ServiceType",
                table: "NotificationLogs",
                sql: "[ServiceType] IN ('CTE', 'CCA', 'CGWA')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clients_AtLeastOneService",
                table: "Clients",
                sql: "[CTEExpiryDate] IS NOT NULL OR [CCAExpiryDate] IS NOT NULL OR [CGWAExpiryDate] IS NOT NULL");
        }
    }
}
