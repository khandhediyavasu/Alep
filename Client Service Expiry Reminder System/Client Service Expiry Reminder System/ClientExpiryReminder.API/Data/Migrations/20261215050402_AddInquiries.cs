using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClientExpiryReminder.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddInquiries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Inquiries",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ClientName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ContactPerson = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Area = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PhoneNumber = table.Column<string>(type: "varchar(10)", unicode: false, maxLength: 10, nullable: false),
                    EmailAddress = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    InquiryDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Source = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    OtherServiceDetails = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Requirement = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    QuotedAmount = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    NextFollowUpDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ConvertedClientId = table.Column<int>(type: "int", nullable: true),
                    ConvertedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()"),
                    IsActive = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Inquiries", x => x.Id);
                    table.CheckConstraint("CK_Inquiries_Area", "LEN(TRIM([Area])) > 0");
                    table.CheckConstraint("CK_Inquiries_ClientName", "LEN(TRIM([ClientName])) > 0");
                    table.CheckConstraint("CK_Inquiries_Converted", "([Status] = 'Converted' AND [ConvertedClientId] IS NOT NULL) OR ([Status] <> 'Converted' AND [ConvertedClientId] IS NULL)");
                    table.CheckConstraint("CK_Inquiries_EmailAddress", "[EmailAddress] IS NULL OR [EmailAddress] LIKE N'%_@_%._%'");
                    table.CheckConstraint("CK_Inquiries_InquiryDate_Range", "[InquiryDate] BETWEEN '2000-01-01' AND '2099-12-31'");
                    table.CheckConstraint("CK_Inquiries_NextFollowUpDate_Range", "[NextFollowUpDate] BETWEEN '2000-01-01' AND '2099-12-31'");
                    table.CheckConstraint("CK_Inquiries_PhoneNumber", "[PhoneNumber] LIKE '[6-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'");
                    table.CheckConstraint("CK_Inquiries_QuotedAmount", "[QuotedAmount] IS NULL OR [QuotedAmount] >= 0");
                    table.CheckConstraint("CK_Inquiries_Source", "[Source] IN ('PhoneCall', 'WalkIn', 'Email', 'WhatsApp', 'Reference', 'Website', 'Other')");
                    table.CheckConstraint("CK_Inquiries_Status", "[Status] IN ('New', 'FollowUp', 'QuotationSent', 'Confirmed', 'Converted', 'Lost')");
                    table.ForeignKey(
                        name: "FK_Inquiries_Clients_ConvertedClientId",
                        column: x => x.ConvertedClientId,
                        principalTable: "Clients",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "InquiryRemarks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    InquiryId = table.Column<int>(type: "int", nullable: false),
                    Remark = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2(0)", nullable: false, defaultValueSql: "SYSUTCDATETIME()")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InquiryRemarks", x => x.Id);
                    table.CheckConstraint("CK_InquiryRemarks_Remark", "LEN(TRIM([Remark])) > 0");
                    table.ForeignKey(
                        name: "FK_InquiryRemarks_Inquiries",
                        column: x => x.InquiryId,
                        principalTable: "Inquiries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "InquiryServices",
                columns: table => new
                {
                    InquiryId = table.Column<int>(type: "int", nullable: false),
                    ServiceType = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InquiryServices", x => new { x.InquiryId, x.ServiceType });
                    table.CheckConstraint("CK_InquiryServices_ServiceType", "[ServiceType] IN ('CTE', 'CCA', 'EPR', 'CGWA', 'ECMining', 'ECConstruction', 'ETP', 'STP', 'Other')");
                    table.ForeignKey(
                        name: "FK_InquiryServices_Inquiries",
                        column: x => x.InquiryId,
                        principalTable: "Inquiries",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Inquiries_ClientName",
                table: "Inquiries",
                column: "ClientName");

            migrationBuilder.CreateIndex(
                name: "IX_Inquiries_ConvertedClientId",
                table: "Inquiries",
                column: "ConvertedClientId",
                filter: "[ConvertedClientId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Inquiries_NextFollowUpDate",
                table: "Inquiries",
                column: "NextFollowUpDate",
                filter: "[IsActive] = 1 AND [NextFollowUpDate] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Inquiries_PhoneNumber",
                table: "Inquiries",
                column: "PhoneNumber");

            migrationBuilder.CreateIndex(
                name: "IX_Inquiries_Status_InquiryDate",
                table: "Inquiries",
                columns: new[] { "Status", "InquiryDate" });

            migrationBuilder.CreateIndex(
                name: "IX_InquiryRemarks_InquiryId_CreatedAt",
                table: "InquiryRemarks",
                columns: new[] { "InquiryId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_InquiryServices_ServiceType",
                table: "InquiryServices",
                column: "ServiceType");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InquiryRemarks");

            migrationBuilder.DropTable(
                name: "InquiryServices");

            migrationBuilder.DropTable(
                name: "Inquiries");
        }
    }
}
