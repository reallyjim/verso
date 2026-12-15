using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verso.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class LibraryDeletion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_activity_log_libraries_library_id",
                table: "activity_log");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddForeignKey(
                name: "fk_activity_log_libraries_library_id",
                table: "activity_log",
                column: "library_id",
                principalTable: "libraries",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
