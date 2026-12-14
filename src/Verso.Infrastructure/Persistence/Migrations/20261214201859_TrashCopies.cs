using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verso.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class TrashCopies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "deleted_at",
                table: "copies",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "deleted_by_user_id",
                table: "copies",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_copies_deleted_by_user_id",
                table: "copies",
                column: "deleted_by_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_copies_library_id",
                table: "copies",
                column: "library_id",
                filter: "deleted_at IS NULL");

            migrationBuilder.AddForeignKey(
                name: "fk_copies_users_deleted_by_user_id",
                table: "copies",
                column: "deleted_by_user_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_copies_users_deleted_by_user_id",
                table: "copies");

            migrationBuilder.DropIndex(
                name: "ix_copies_deleted_by_user_id",
                table: "copies");

            migrationBuilder.DropIndex(
                name: "ix_copies_library_id",
                table: "copies");

            migrationBuilder.DropColumn(
                name: "deleted_at",
                table: "copies");

            migrationBuilder.DropColumn(
                name: "deleted_by_user_id",
                table: "copies");
        }
    }
}
