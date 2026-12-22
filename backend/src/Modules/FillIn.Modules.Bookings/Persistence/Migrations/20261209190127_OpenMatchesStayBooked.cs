using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FillIn.Modules.Bookings.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OpenMatchesStayBooked : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "pay_by",
                schema: "bookings",
                table: "participants");

            migrationBuilder.AddColumn<DateTime>(
                name: "join_closes_at",
                schema: "bookings",
                table: "bookings",
                type: "timestamp with time zone",
                nullable: true);

            // Existing open matches: the old fill deadline becomes the join deadline, and a match still waiting
            // to fill is now simply booked (it is no longer released for not filling).
            migrationBuilder.Sql(@"
                UPDATE bookings.bookings
                   SET join_closes_at = hold_expires_at
                 WHERE is_open_match AND hold_expires_at IS NOT NULL;
                UPDATE bookings.bookings
                   SET status = 'confirmed', hold_expires_at = NULL
                 WHERE is_open_match AND status = 'held';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "join_closes_at",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.AddColumn<DateTime>(
                name: "pay_by",
                schema: "bookings",
                table: "participants",
                type: "timestamp with time zone",
                nullable: true);
        }
    }
}
