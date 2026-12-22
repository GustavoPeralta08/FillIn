using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FillIn.Modules.Bookings.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBlockBookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_bookings_source",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.AddColumn<string>(
                name: "block_reason",
                schema: "bookings",
                table: "bookings",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_bookings_block_reason",
                schema: "bookings",
                table: "bookings",
                sql: "(source = 'block') = (block_reason IS NOT NULL) AND (block_reason IS NULL OR block_reason IN ('maintenance', 'event', 'manual_booking'))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_bookings_source",
                schema: "bookings",
                table: "bookings",
                sql: "source IN ('app', 'manual', 'block')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_bookings_block_reason",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_bookings_source",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "block_reason",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.AddCheckConstraint(
                name: "ck_bookings_source",
                schema: "bookings",
                table: "bookings",
                sql: "source IN ('app', 'manual')");
        }
    }
}
