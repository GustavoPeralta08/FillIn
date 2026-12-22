using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace FillIn.Modules.Clubs.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MoveBlocksToBookings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "blocks",
                schema: "clubs");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "blocks",
                schema: "clubs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    court_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ends_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    period = table.Column<NpgsqlRange<DateTime>>(type: "tstzrange", nullable: false, computedColumnSql: "tstzrange(starts_at, ends_at, '[)')", stored: true),
                    reason = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    starts_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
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

            migrationBuilder.CreateIndex(
                name: "ix_blocks_court_id_starts_at",
                schema: "clubs",
                table: "blocks",
                columns: new[] { "court_id", "starts_at" });
        }
    }
}
