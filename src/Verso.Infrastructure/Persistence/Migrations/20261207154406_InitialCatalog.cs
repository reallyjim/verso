using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace Verso.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:pg_trgm", ",,");

            migrationBuilder.CreateTable(
                name: "editions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    isbn13 = table.Column<string>(type: "character(13)", fixedLength: true, maxLength: 13, nullable: true),
                    isbn10 = table.Column<string>(type: "character(10)", fixedLength: true, maxLength: 10, nullable: true),
                    title = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    subtitle = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    edition_statement = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    has_unknown_author = table.Column<bool>(type: "boolean", nullable: false),
                    author_names = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    primary_author_sort_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    publisher = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    publication_year = table.Column<int>(type: "integer", nullable: true),
                    page_count = table.Column<int>(type: "integer", nullable: true),
                    language = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: true),
                    description = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    format = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    cover_image_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    source_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    fetched_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    subjects = table.Column<string[]>(type: "text[]", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    search_vector = table.Column<NpgsqlTsVector>(type: "tsvector", nullable: true, computedColumnSql: "setweight(to_tsvector('simple', coalesce(title, '')), 'A') || setweight(to_tsvector('simple', coalesce(author_names, '')), 'B') || setweight(to_tsvector('simple', coalesce(subtitle, '')), 'C') || setweight(to_tsvector('simple', coalesce(publisher, '')), 'D')", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_editions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "libraries",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_libraries", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "people",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    sort_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    provider_key = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_people", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "copies",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    library_id = table.Column<Guid>(type: "uuid", nullable: false),
                    edition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    condition = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    location = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    is_signed = table.Column<bool>(type: "boolean", nullable: false),
                    signed_notes = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    is_first_edition = table.Column<bool>(type: "boolean", nullable: false),
                    is_rare_collectible = table.Column<bool>(type: "boolean", nullable: false),
                    date_acquired = table.Column<DateOnly>(type: "date", nullable: true),
                    acquisition_source = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    reading_status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    personal_rating = table.Column<int>(type: "integer", nullable: true),
                    personal_notes = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    user_cover_image_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false),
                    purchase_price_amount = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    purchase_price_currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_copies", x => x.id);
                    table.UniqueConstraint("ak_copies_library_id_id", x => new { x.library_id, x.id });
                    table.ForeignKey(
                        name: "fk_copies_editions_edition_id",
                        column: x => x.edition_id,
                        principalTable: "editions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_copies_libraries_library_id",
                        column: x => x.library_id,
                        principalTable: "libraries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tags",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    library_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    normalized_name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tags", x => x.id);
                    table.UniqueConstraint("ak_tags_library_id_id", x => new { x.library_id, x.id });
                    table.ForeignKey(
                        name: "fk_tags_libraries_library_id",
                        column: x => x.library_id,
                        principalTable: "libraries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "edition_contributors",
                columns: table => new
                {
                    edition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    position = table.Column<int>(type: "integer", nullable: false),
                    person_id = table.Column<Guid>(type: "uuid", nullable: false),
                    role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_edition_contributors", x => new { x.edition_id, x.position });
                    table.ForeignKey(
                        name: "fk_edition_contributors_editions_edition_id",
                        column: x => x.edition_id,
                        principalTable: "editions",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_edition_contributors_people_person_id",
                        column: x => x.person_id,
                        principalTable: "people",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "copy_tags",
                columns: table => new
                {
                    copy_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tag_id = table.Column<Guid>(type: "uuid", nullable: false),
                    library_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_copy_tags", x => new { x.copy_id, x.tag_id });
                    table.ForeignKey(
                        name: "fk_copy_tags_copies_library_id_copy_id",
                        columns: x => new { x.library_id, x.copy_id },
                        principalTable: "copies",
                        principalColumns: new[] { "library_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_copy_tags_tags_library_id_tag_id",
                        columns: x => new { x.library_id, x.tag_id },
                        principalTable: "tags",
                        principalColumns: new[] { "library_id", "id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_copies_edition_id",
                table: "copies",
                column: "edition_id");

            migrationBuilder.CreateIndex(
                name: "ix_copies_library_id_edition_id",
                table: "copies",
                columns: new[] { "library_id", "edition_id" });

            migrationBuilder.CreateIndex(
                name: "ix_copies_library_id_reading_status",
                table: "copies",
                columns: new[] { "library_id", "reading_status" });

            migrationBuilder.CreateIndex(
                name: "ix_copy_tags_library_id_copy_id",
                table: "copy_tags",
                columns: new[] { "library_id", "copy_id" });

            migrationBuilder.CreateIndex(
                name: "ix_copy_tags_library_id_tag_id",
                table: "copy_tags",
                columns: new[] { "library_id", "tag_id" });

            migrationBuilder.CreateIndex(
                name: "ix_edition_contributors_person_id",
                table: "edition_contributors",
                column: "person_id");

            migrationBuilder.CreateIndex(
                name: "ix_editions_author_names_trgm",
                table: "editions",
                column: "author_names")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_editions_isbn13",
                table: "editions",
                column: "isbn13",
                unique: true,
                filter: "isbn13 IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_editions_search_vector",
                table: "editions",
                column: "search_vector")
                .Annotation("Npgsql:IndexMethod", "gin");

            migrationBuilder.CreateIndex(
                name: "ix_editions_title_trgm",
                table: "editions",
                column: "title")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_libraries_owner_user_id",
                table: "libraries",
                column: "owner_user_id");

            migrationBuilder.CreateIndex(
                name: "ix_people_normalized_name",
                table: "people",
                column: "normalized_name");

            migrationBuilder.CreateIndex(
                name: "ix_people_provider_key",
                table: "people",
                column: "provider_key");

            migrationBuilder.CreateIndex(
                name: "ix_tags_library_id_normalized_name",
                table: "tags",
                columns: new[] { "library_id", "normalized_name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "copy_tags");

            migrationBuilder.DropTable(
                name: "edition_contributors");

            migrationBuilder.DropTable(
                name: "copies");

            migrationBuilder.DropTable(
                name: "tags");

            migrationBuilder.DropTable(
                name: "people");

            migrationBuilder.DropTable(
                name: "editions");

            migrationBuilder.DropTable(
                name: "libraries");
        }
    }
}
