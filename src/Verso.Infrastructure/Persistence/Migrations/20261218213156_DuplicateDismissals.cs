using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verso.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DuplicateDismissals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "duplicate_dismissals",
                columns: table => new
                {
                    library_id = table.Column<Guid>(type: "uuid", nullable: false),
                    copy_a_id = table.Column<Guid>(type: "uuid", nullable: false),
                    copy_b_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dismissed_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    dismissed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_duplicate_dismissals", x => new { x.library_id, x.copy_a_id, x.copy_b_id });
                    table.CheckConstraint("ck_duplicate_dismissals_order", "copy_a_id < copy_b_id");
                    table.ForeignKey(
                        name: "fk_duplicate_dismissals_copies_library_id_copy_a_id",
                        columns: x => new { x.library_id, x.copy_a_id },
                        principalTable: "copies",
                        principalColumns: new[] { "library_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_duplicate_dismissals_copies_library_id_copy_b_id",
                        columns: x => new { x.library_id, x.copy_b_id },
                        principalTable: "copies",
                        principalColumns: new[] { "library_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_duplicate_dismissals_users_dismissed_by_user_id",
                        column: x => x.dismissed_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_duplicate_dismissals_dismissed_by_user_id",
                table: "duplicate_dismissals",
                column: "dismissed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_duplicate_dismissals_library_id_copy_b_id",
                table: "duplicate_dismissals",
                columns: new[] { "library_id", "copy_b_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "duplicate_dismissals");
        }
    }
}
