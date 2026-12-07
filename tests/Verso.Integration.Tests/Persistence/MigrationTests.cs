using Microsoft.EntityFrameworkCore;

namespace Verso.Integration.Tests.Persistence;

[Collection(PostgresCollection.Name)]
public class MigrationTests(PostgresDatabase database)
{
    [Fact]
    public async Task All_migrations_are_applied_and_rerunning_them_is_a_no_op()
    {
        await using var db = database.CreateContext(libraryId: null);

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        await db.Database.MigrateAsync(); // must not throw
        Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task The_model_has_no_changes_missing_from_the_migrations()
    {
        await using var db = database.CreateContext(libraryId: null);

        Assert.False(db.Database.HasPendingModelChanges(),
            "The model changed without a migration. Run: dotnet ef migrations add <Name> -p src/Verso.Infrastructure -s src/Verso.Infrastructure -o Persistence/Migrations");
    }

    [Fact]
    public async Task Pg_trgm_extension_is_enabled()
    {
        var extensions = await database.QueryAsync<string>("SELECT extname::text FROM pg_extension");

        Assert.Contains("pg_trgm", extensions);
    }

    [Theory]
    [InlineData("ix_editions_isbn13", "UNIQUE INDEX", "(isbn13) WHERE (isbn13 IS NOT NULL)")]
    [InlineData("ix_editions_search_vector", "USING gin (search_vector)", null)]
    [InlineData("ix_editions_title_trgm", "USING gin (title gin_trgm_ops)", null)]
    [InlineData("ix_editions_author_names_trgm", "USING gin (author_names gin_trgm_ops)", null)]
    [InlineData("ix_copies_library_id_edition_id", "(library_id, edition_id)", null)]
    [InlineData("ix_copies_library_id_reading_status", "(library_id, reading_status)", null)]
    [InlineData("ix_tags_library_id_normalized_name", "UNIQUE INDEX", "(library_id, normalized_name)")]
    [InlineData("ix_copy_tags_library_id_tag_id", "(library_id, tag_id)", null)]
    public async Task Required_indexes_exist(string name, string expected, string? alsoExpected)
    {
        var definitions = await database.QueryAsync<string>("SELECT indexdef FROM pg_indexes WHERE indexname = $1", name);

        var definition = Assert.Single(definitions);
        Assert.Contains(expected, definition, StringComparison.Ordinal);
        if (alsoExpected is not null)
        {
            Assert.Contains(alsoExpected, definition, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Timestamps_are_timestamptz_and_money_is_numeric_12_2()
    {
        var types = await database.QueryAsync<string>("""
            SELECT table_name || '.' || column_name || ':' || data_type
                   || coalesce('(' || numeric_precision || ',' || numeric_scale || ')', '')
            FROM information_schema.columns
            WHERE (table_name, column_name) IN (('copies', 'created_at'), ('editions', 'fetched_at'), ('copies', 'purchase_price_amount'))
            ORDER BY 1
            """);

        Assert.Equal(
            [
                "copies.created_at:timestamp with time zone",
                "copies.purchase_price_amount:numeric(12,2)",
                "editions.fetched_at:timestamp with time zone",
            ],
            types);
    }
}
