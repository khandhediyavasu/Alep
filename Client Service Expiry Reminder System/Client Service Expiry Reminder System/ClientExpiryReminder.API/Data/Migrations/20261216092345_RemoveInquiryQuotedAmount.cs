using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClientExpiryReminder.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveInquiryQuotedAmount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Inquiries_QuotedAmount",
                table: "Inquiries");

            migrationBuilder.DropColumn(
                name: "QuotedAmount",
                table: "Inquiries");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "QuotedAmount",
                table: "Inquiries",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Inquiries_QuotedAmount",
                table: "Inquiries",
                sql: "[QuotedAmount] IS NULL OR [QuotedAmount] >= 0");
        }
    }
}
