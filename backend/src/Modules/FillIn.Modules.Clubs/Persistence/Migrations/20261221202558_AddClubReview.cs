using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FillIn.Modules.Clubs.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddClubReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_clubs_status",
                schema: "clubs",
                table: "clubs");

            migrationBuilder.AddColumn<string>(
                name: "rejection_reason",
                schema: "clubs",
                table: "clubs",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "reviewed_at",
                schema: "clubs",
                table: "clubs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_clubs_status",
                schema: "clubs",
                table: "clubs",
                sql: "status IN ('pending', 'verified', 'rejected')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_clubs_status",
                schema: "clubs",
                table: "clubs");

            migrationBuilder.DropColumn(
                name: "rejection_reason",
                schema: "clubs",
                table: "clubs");

            migrationBuilder.DropColumn(
                name: "reviewed_at",
                schema: "clubs",
                table: "clubs");

            migrationBuilder.AddCheckConstraint(
                name: "ck_clubs_status",
                schema: "clubs",
                table: "clubs",
                sql: "status IN ('pending', 'verified')");
        }
    }
}
