using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verso.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EditionCoverResolution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Editions had Postgres' system column xmin as their concurrency token, which cannot be renamed or
            // reused: the token becomes an ordinary column, raised only when the bibliographic data is edited
            // (so the cover worker's updates never make a user's loaded edit form stale).
            migrationBuilder.AddColumn<long>(
                name: "version",
                table: "editions",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cover_checked_at",
                table: "editions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cover_source",
                table: "editions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cover_status",
                table: "editions",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "NotFound");

            // Editions that already exist: those with a cover are Found (the step that supplied it is unknown).
            // Those without one that can be looked up are Pending, so the app's next start runs the chain for
            // them; the rest (manual, no ISBN) have nothing to look up.
            migrationBuilder.Sql(
                """
                UPDATE editions SET
                    cover_status = CASE
                        WHEN cover_image_id IS NOT NULL THEN 'Found'
                        WHEN isbn13 IS NOT NULL OR (source <> 'Manual' AND source_key IS NOT NULL) THEN 'Pending'
                        ELSE 'NotFound' END,
                    cover_checked_at = CASE
                        WHEN cover_image_id IS NOT NULL OR (isbn13 IS NULL AND NOT (source <> 'Manual' AND source_key IS NOT NULL))
                            THEN now() ELSE NULL END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "cover_checked_at", table: "editions");
            migrationBuilder.DropColumn(name: "cover_source", table: "editions");
            migrationBuilder.DropColumn(name: "cover_status", table: "editions");
            migrationBuilder.DropColumn(name: "version", table: "editions");
        }
    }
}
