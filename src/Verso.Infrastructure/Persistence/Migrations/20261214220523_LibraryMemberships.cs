using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verso.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LibraryMemberships : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "library_id",
                table: "invitations",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "library_memberships",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    library_id = table.Column<Guid>(type: "uuid", nullable: false),
                    joined_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_library_memberships", x => x.user_id);
                    table.ForeignKey(
                        name: "fk_library_memberships_libraries_library_id",
                        column: x => x.library_id,
                        principalTable: "libraries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_library_memberships_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_invitations_library_id",
                table: "invitations",
                column: "library_id");

            migrationBuilder.CreateIndex(
                name: "ix_library_memberships_library_id",
                table: "library_memberships",
                column: "library_id");

            // Existing data keeps working: each user joins the library they already owned (the oldest, if
            // several), so nothing moves until an admin moves someone. Invitations still open or used
            // before this change are attached to their inviter's library.
            migrationBuilder.Sql("""
                INSERT INTO library_memberships (user_id, library_id, joined_at)
                SELECT DISTINCT ON (owner_user_id) owner_user_id, id, created_at
                FROM libraries
                ORDER BY owner_user_id, created_at, id;
                """);
            migrationBuilder.Sql("""
                UPDATE invitations i
                SET library_id = COALESCE(
                    (SELECT m.library_id FROM library_memberships m WHERE m.user_id = i.invited_by_user_id),
                    (SELECT l.id FROM libraries l ORDER BY l.created_at, l.id LIMIT 1));
                """);

            migrationBuilder.AddForeignKey(
                name: "fk_invitations_libraries_library_id",
                table: "invitations",
                column: "library_id",
                principalTable: "libraries",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_invitations_libraries_library_id",
                table: "invitations");

            migrationBuilder.DropTable(
                name: "library_memberships");

            migrationBuilder.DropIndex(
                name: "ix_invitations_library_id",
                table: "invitations");

            migrationBuilder.DropColumn(
                name: "library_id",
                table: "invitations");
        }
    }
}
