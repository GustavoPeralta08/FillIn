using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FillIn.Modules.Payments.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "payments");

            migrationBuilder.CreateTable(
                name: "mercado_pago_connections",
                schema: "payments",
                columns: table => new
                {
                    club_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mp_user_id = table.Column<long>(type: "bigint", nullable: false),
                    encrypted_access_token = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    encrypted_refresh_token = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    public_key = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    live_mode = table.Column<bool>(type: "boolean", nullable: false),
                    connected_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    connected_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_mercado_pago_connections", x => x.club_id);
                });

            migrationBuilder.CreateTable(
                name: "payments",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: true),
                    participant_id = table.Column<Guid>(type: "uuid", nullable: true),
                    payer_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    club_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    platform_fee = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    mp_preference_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    mp_payment_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_payments", x => x.id);
                    table.CheckConstraint("ck_payments_amount", "amount > 0");
                    table.CheckConstraint("ck_payments_platform_fee", "platform_fee >= 0 AND platform_fee <= amount");
                    table.CheckConstraint("ck_payments_single_target", "num_nonnulls(booking_id, participant_id) = 1");
                    table.CheckConstraint("ck_payments_status", "status IN ('pending', 'approved', 'rejected', 'refunded')");
                });

            migrationBuilder.CreateTable(
                name: "webhook_notifications",
                schema: "payments",
                columns: table => new
                {
                    id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    topic = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    resource_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    processed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_webhook_notifications", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_mercado_pago_connections_mp_user_id",
                schema: "payments",
                table: "mercado_pago_connections",
                column: "mp_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_payments_booking_id",
                schema: "payments",
                table: "payments",
                column: "booking_id");

            migrationBuilder.CreateIndex(
                name: "ix_payments_mp_payment_id",
                schema: "payments",
                table: "payments",
                column: "mp_payment_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_payments_participant_id",
                schema: "payments",
                table: "payments",
                column: "participant_id");

            migrationBuilder.CreateIndex(
                name: "ix_payments_payer_user_id",
                schema: "payments",
                table: "payments",
                column: "payer_user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "mercado_pago_connections",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "payments",
                schema: "payments");

            migrationBuilder.DropTable(
                name: "webhook_notifications",
                schema: "payments");
        }
    }
}
