using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ClientExpiryReminder.API.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddClientGpcbId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GpcbId",
                table: "Clients",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "GpcbId",
                table: "Clients");
        }
    }
}
