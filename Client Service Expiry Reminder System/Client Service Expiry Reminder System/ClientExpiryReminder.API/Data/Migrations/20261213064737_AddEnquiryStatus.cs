using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClientExpiryReminder.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddEnquiryStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Clients_AccountStatus",
                table: "Clients");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clients_AccountStatus",
                table: "Clients",
                sql: "[AccountStatus] IN ('Active', 'OnHold', 'Inactive', 'Enquiry')");

            // Reports can filter by client status.
            migrationBuilder.Sql(@"
ALTER VIEW dbo.vw_ClientServices
AS
SELECT  c.Id           AS ClientId,
        c.ClientName,
        c.Area,
        c.PhoneNumber,
        c.EmailAddress,
        c.AccountStatus,
        s.ServiceType,
        CAST(NULL AS INT)           AS OtherServiceId,
        CAST(NULL AS NVARCHAR(100)) AS OtherServiceName,
        s.ExpiryDate
FROM    dbo.Clients AS c
CROSS APPLY (VALUES (CAST('CTE'  AS VARCHAR(10)), c.CTEExpiryDate),
                    (CAST('CCA'  AS VARCHAR(10)), c.CCAExpiryDate),
                    (CAST('CGWA' AS VARCHAR(10)), c.CGWAExpiryDate)) AS s (ServiceType, ExpiryDate)
WHERE   c.IsActive = 1
  AND   s.ExpiryDate IS NOT NULL
UNION ALL
SELECT  c.Id,
        c.ClientName,
        c.Area,
        c.PhoneNumber,
        c.EmailAddress,
        c.AccountStatus,
        CAST('Other' AS VARCHAR(10)),
        o.Id,
        o.ServiceName,
        o.ExpiryDate
FROM    dbo.Clients AS c
JOIN    dbo.ClientOtherServices AS o ON o.ClientId = c.Id
WHERE   c.IsActive = 1;");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Clients_AccountStatus",
                table: "Clients");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clients_AccountStatus",
                table: "Clients",
                sql: "[AccountStatus] IN ('Active', 'OnHold', 'Inactive')");

            migrationBuilder.Sql(@"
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
CROSS APPLY (VALUES (CAST('CTE'  AS VARCHAR(10)), c.CTEExpiryDate),
                    (CAST('CCA'  AS VARCHAR(10)), c.CCAExpiryDate),
                    (CAST('CGWA' AS VARCHAR(10)), c.CGWAExpiryDate)) AS s (ServiceType, ExpiryDate)
WHERE   c.IsActive = 1
  AND   s.ExpiryDate IS NOT NULL
UNION ALL
SELECT  c.Id,
        c.ClientName,
        c.Area,
        c.PhoneNumber,
        c.EmailAddress,
        CAST('Other' AS VARCHAR(10)),
        o.Id,
        o.ServiceName,
        o.ExpiryDate
FROM    dbo.Clients AS c
JOIN    dbo.ClientOtherServices AS o ON o.ClientId = c.Id
WHERE   c.IsActive = 1;");

        }
    }
}
