using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Verso.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AttentionMatchKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Used by the Needs attention "possible duplicates" check (docs/SPEC.md 12.7): lower-case, only
            // letters and digits (in any alphabet), and optionally without a leading "the".
            migrationBuilder.Sql(@"
CREATE FUNCTION verso_match_key(value text, drop_leading_the boolean) RETURNS text
LANGUAGE sql IMMUTABLE PARALLEL SAFE AS $$
    SELECT regexp_replace(
        CASE WHEN drop_leading_the THEN regexp_replace(lower(coalesce(value, '')), '^\s*the\s+', '')
             ELSE lower(coalesce(value, '')) END,
        '[^[:alnum:]]+', '', 'g')
$$;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION verso_match_key(text, boolean);");
        }
    }
}
