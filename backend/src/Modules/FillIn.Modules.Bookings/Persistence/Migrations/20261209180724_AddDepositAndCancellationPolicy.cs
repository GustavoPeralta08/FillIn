using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FillIn.Modules.Bookings.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDepositAndCancellationPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "cancellation_notice_hours",
                schema: "bookings",
                table: "bookings",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "cancelled_at",
                schema: "bookings",
                table: "bookings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "deposit_percentage",
                schema: "bookings",
                table: "bookings",
                type: "numeric(5,2)",
                precision: 5,
                scale: 2,
                nullable: false,
                defaultValue: 100m);

            migrationBuilder.AddCheckConstraint(
                name: "ck_bookings_cancellation_notice",
                schema: "bookings",
                table: "bookings",
                sql: "cancellation_notice_hours >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_bookings_deposit",
                schema: "bookings",
                table: "bookings",
                sql: "deposit_percentage > 0 AND deposit_percentage <= 100");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_bookings_cancellation_notice",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropCheckConstraint(
                name: "ck_bookings_deposit",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "cancellation_notice_hours",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "cancelled_at",
                schema: "bookings",
                table: "bookings");

            migrationBuilder.DropColumn(
                name: "deposit_percentage",
                schema: "bookings",
                table: "bookings");
        }
    }
}
