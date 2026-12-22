using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FillIn.Modules.Identity.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRefreshTokenTwoFactorScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "includes_two_factor_roles",
                schema: "identity",
                table: "refresh_tokens",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "includes_two_factor_roles",
                schema: "identity",
                table: "refresh_tokens");
        }
    }
}
