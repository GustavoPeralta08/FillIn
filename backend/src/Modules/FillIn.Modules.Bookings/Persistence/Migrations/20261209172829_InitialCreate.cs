using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;
using FillIn.Modules.Bookings.Persistence;

#nullable disable

namespace FillIn.Modules.Bookings.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "bookings");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:btree_gist", ",,");

            migrationBuilder.CreateTable(
                name: "bookings",
                schema: "bookings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    court_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    period = table.Column<NpgsqlRange<DateTime>>(type: "tstzrange", nullable: false, computedColumnSql: "tstzrange(starts_at, ends_at, '[)')", stored: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    customer_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    payment_mode = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    is_open_match = table.Column<bool>(type: "boolean", nullable: false),
                    category = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    total_slots = table.Column<short>(type: "smallint", nullable: false),
                    free_slots = table.Column<short>(type: "smallint", nullable: false),
                    organizer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    invite_code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    remainder_paid_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    paid_at_club_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    hold_expires_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_bookings", x => x.id);
                    table.CheckConstraint("ck_bookings_category", "category IS NULL OR (is_open_match AND category IN ('seventh', 'sixth', 'fifth', 'fourth', 'third', 'second'))");
                    table.CheckConstraint("ck_bookings_customer_name", "source = 'manual' OR customer_name IS NULL");
                    table.CheckConstraint("ck_bookings_hold_expiry", "status <> 'held' OR hold_expires_at IS NOT NULL");
                    table.CheckConstraint("ck_bookings_payment_mode", "payment_mode IN ('full', 'split', 'alias', 'offline')");
                    table.CheckConstraint("ck_bookings_period", "ends_at > starts_at");
                    table.CheckConstraint("ck_bookings_price", "price >= 0");
                    table.CheckConstraint("ck_bookings_slots", "total_slots > 0 AND free_slots BETWEEN 0 AND total_slots");
                    table.CheckConstraint("ck_bookings_source", "source IN ('app', 'manual')");
                    table.CheckConstraint("ck_bookings_status", "status IN ('held', 'confirmed', 'cancelled')");
                });

            migrationBuilder.CreateTable(
                name: "participants",
                schema: "bookings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    booking_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false),
                    payment_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_participants", x => x.id);
                    table.CheckConstraint("ck_participants_amount", "amount >= 0");
                    table.CheckConstraint("ck_participants_payment_status", "payment_status IN ('pending', 'claims_paid', 'paid')");
                    table.ForeignKey(
                        name: "fk_participants_bookings_booking_id",
                        column: x => x.booking_id,
                        principalSchema: "bookings",
                        principalTable: "bookings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_bookings_held_expiry",
                schema: "bookings",
                table: "bookings",
                column: "hold_expires_at",
                filter: "status = 'held'");

            migrationBuilder.CreateIndex(
                name: "ix_bookings_invite_code",
                schema: "bookings",
                table: "bookings",
                column: "invite_code",
                unique: true,
                filter: "invite_code IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_bookings_open_matches",
                schema: "bookings",
                table: "bookings",
                column: "starts_at",
                filter: "is_open_match AND free_slots > 0 AND status <> 'cancelled'");

            migrationBuilder.CreateIndex(
                name: "ix_bookings_organizer_id",
                schema: "bookings",
                table: "bookings",
                column: "organizer_id");

            migrationBuilder.CreateIndex(
                name: "ix_participants_user_id",
                schema: "bookings",
                table: "participants",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "ux_participants_booking_id_user_id",
                schema: "bookings",
                table: "participants",
                columns: new[] { "booking_id", "user_id" },
                unique: true);
            
            // Needed by the exclusion constraints below (uuid/int with = inside a gist index).
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");
            // CRITICAL RULE: no two non-cancelled bookings of a court may overlap.
            migrationBuilder.Sql(BookingConstraints.CreateNoOverlapSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(BookingConstraints.DropNoOverlapSql);

            migrationBuilder.DropTable(
                name: "participants",
                schema: "bookings");

            migrationBuilder.DropTable(
                name: "bookings",
                schema: "bookings");
        }
    }
}
