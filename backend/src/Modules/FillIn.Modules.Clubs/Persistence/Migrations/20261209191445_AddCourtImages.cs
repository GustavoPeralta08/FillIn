using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FillIn.Modules.Clubs.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCourtImages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "court_images",
                schema: "clubs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    court_id = table.Column<Guid>(type: "uuid", nullable: false),
                    storage_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    content_type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    size_bytes = table.Column<int>(type: "integer", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_court_images", x => x.id);
                    table.CheckConstraint("ck_court_images_content_type", "content_type IN ('image/jpeg', 'image/png', 'image/webp')");
                    table.CheckConstraint("ck_court_images_size", "size_bytes > 0");
                    table.ForeignKey(
                        name: "fk_court_images_courts_court_id",
                        column: x => x.court_id,
                        principalSchema: "clubs",
                        principalTable: "courts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_court_images_court_id_position",
                schema: "clubs",
                table: "court_images",
                columns: new[] { "court_id", "position" });

            migrationBuilder.CreateIndex(
                name: "ix_court_images_storage_key",
                schema: "clubs",
                table: "court_images",
                column: "storage_key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "court_images",
                schema: "clubs");
        }
    }
}
