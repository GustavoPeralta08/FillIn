using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace FillIn.Modules.Clubs.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "clubs");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:btree_gist", ",,");

            migrationBuilder.CreateTable(
                name: "clubs",
                schema: "clubs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    address = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    area = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    mp_account_connected = table.Column<bool>(type: "boolean", nullable: false),
                    deposit_percentage = table.Column<decimal>(type: "numeric(5,2)", precision: 5, scale: 2, nullable: false),
                    cancellation_notice_hours = table.Column<int>(type: "integer", nullable: false),
                    calendar_feed_token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    archived_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_clubs", x => x.id);
                    table.CheckConstraint("ck_clubs_cancellation_notice_hours", "cancellation_notice_hours >= 0");
                    table.CheckConstraint("ck_clubs_deposit_percentage", "deposit_percentage BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_clubs_status", "status IN ('pending', 'verified')");
                });

            migrationBuilder.CreateTable(
                name: "courts",
                schema: "clubs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    club_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    sport = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    indoor = table.Column<bool>(type: "boolean", nullable: false),
                    archived_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_courts", x => x.id);
                    table.CheckConstraint("ck_courts_format_matches_sport", "(sport = 'padel' AND format IS NULL) OR (sport = 'football' AND format IS NOT NULL AND format IN ('f5', 'f7', 'f11'))");
                    table.CheckConstraint("ck_courts_sport", "sport IN ('padel', 'football')");
                    table.ForeignKey(
                        name: "fk_courts_clubs_club_id",
                        column: x => x.club_id,
                        principalSchema: "clubs",
                        principalTable: "clubs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "external_calendars",
                schema: "clubs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    club_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    connection = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_external_calendars", x => x.id);
                    table.CheckConstraint("ck_external_calendars_type", "type IN ('ics', 'google')");
                    table.ForeignKey(
                        name: "fk_external_calendars_clubs_club_id",
                        column: x => x.club_id,
                        principalSchema: "clubs",
                        principalTable: "clubs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "blocks",
                schema: "clubs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    court_id = table.Column<Guid>(type: "uuid", nullable: false),
                    starts_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ends_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    period = table.Column<NpgsqlRange<DateTime>>(type: "tstzrange", nullable: false, computedColumnSql: "tstzrange(starts_at, ends_at, '[)')", stored: true),
                    reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_blocks", x => x.id);
                    table.CheckConstraint("ck_blocks_period", "ends_at > starts_at");
                    table.CheckConstraint("ck_blocks_reason", "reason IN ('maintenance', 'event', 'manual_booking')");
                    table.ForeignKey(
                        name: "fk_blocks_courts_court_id",
                        column: x => x.court_id,
                        principalSchema: "clubs",
                        principalTable: "courts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "price_slots",
                schema: "clubs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    court_id = table.Column<Guid>(type: "uuid", nullable: false),
                    weekday = table.Column<short>(type: "smallint", nullable: false),
                    start_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    end_time = table.Column<TimeOnly>(type: "time without time zone", nullable: false),
                    price = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_price_slots", x => x.id);
                    table.CheckConstraint("ck_price_slots_price", "price >= 0");
                    table.CheckConstraint("ck_price_slots_time_window", "start_time < end_time OR end_time = '00:00'");
                    table.CheckConstraint("ck_price_slots_weekday", "weekday BETWEEN 0 AND 6");
                    table.ForeignKey(
                        name: "fk_price_slots_courts_court_id",
                        column: x => x.court_id,
                        principalSchema: "clubs",
                        principalTable: "courts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_blocks_court_id_starts_at",
                schema: "clubs",
                table: "blocks",
                columns: new[] { "court_id", "starts_at" });

            migrationBuilder.CreateIndex(
                name: "ix_clubs_area",
                schema: "clubs",
                table: "clubs",
                column: "area");

            migrationBuilder.CreateIndex(
                name: "ix_clubs_calendar_feed_token_hash",
                schema: "clubs",
                table: "clubs",
                column: "calendar_feed_token_hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_clubs_owner_user_id",
                schema: "clubs",
                table: "clubs",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ux_courts_club_id_name_active",
                schema: "clubs",
                table: "courts",
                columns: new[] { "club_id", "name" },
                unique: true,
                filter: "archived_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_external_calendars_club_id",
                schema: "clubs",
                table: "external_calendars",
                column: "club_id");

            migrationBuilder.CreateIndex(
                name: "ix_price_slots_court_id_weekday",
                schema: "clubs",
                table: "price_slots",
                columns: new[] { "court_id", "weekday" });
            
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");
            migrationBuilder.Sql(ClubsConstraints.CreatePriceSlotsNoOverlapSql);
            migrationBuilder.Sql(ClubsConstraints.CreateBlocksNoOverlapSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(ClubsConstraints.DropSql);

            migrationBuilder.DropTable(
                name: "blocks",
                schema: "clubs");

            migrationBuilder.DropTable(
                name: "external_calendars",
                schema: "clubs");

            migrationBuilder.DropTable(
                name: "price_slots",
                schema: "clubs");

            migrationBuilder.DropTable(
                name: "courts",
                schema: "clubs");

            migrationBuilder.DropTable(
                name: "clubs",
                schema: "clubs");
        }
    }
}
