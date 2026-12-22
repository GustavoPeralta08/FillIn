using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FillIn.Modules.Bookings.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddJoinerPayByAndRefundedStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_participants_payment_status",
                schema: "bookings",
                table: "participants");

            migrationBuilder.AddColumn<DateTime>(
                name: "pay_by",
                schema: "bookings",
                table: "participants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_participants_payment_status",
                schema: "bookings",
                table: "participants",
                sql: "payment_status IN ('pending', 'claims_paid', 'paid', 'refunded')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_participants_payment_status",
                schema: "bookings",
                table: "participants");

            migrationBuilder.DropColumn(
                name: "pay_by",
                schema: "bookings",
                table: "participants");

            migrationBuilder.AddCheckConstraint(
                name: "ck_participants_payment_status",
                schema: "bookings",
                table: "participants",
                sql: "payment_status IN ('pending', 'claims_paid', 'paid')");
        }
    }
}
