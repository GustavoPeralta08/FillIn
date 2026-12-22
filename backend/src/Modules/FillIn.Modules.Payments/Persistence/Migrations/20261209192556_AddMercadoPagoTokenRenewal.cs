using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FillIn.Modules.Payments.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddMercadoPagoTokenRenewal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "next_renewal_attempt_at",
                schema: "payments",
                table: "mercado_pago_connections",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "renewal_failures",
                schema: "payments",
                table: "mercado_pago_connections",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "renewed_at",
                schema: "payments",
                table: "mercado_pago_connections",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "next_renewal_attempt_at",
                schema: "payments",
                table: "mercado_pago_connections");

            migrationBuilder.DropColumn(
                name: "renewal_failures",
                schema: "payments",
                table: "mercado_pago_connections");

            migrationBuilder.DropColumn(
                name: "renewed_at",
                schema: "payments",
                table: "mercado_pago_connections");
        }
    }
}
