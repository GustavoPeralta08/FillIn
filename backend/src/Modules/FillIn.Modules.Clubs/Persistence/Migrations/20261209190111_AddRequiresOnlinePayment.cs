using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FillIn.Modules.Clubs.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRequiresOnlinePayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "requires_online_payment",
                schema: "clubs",
                table: "clubs",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "requires_online_payment",
                schema: "clubs",
                table: "clubs");
        }
    }
}
