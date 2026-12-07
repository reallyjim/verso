using Microsoft.EntityFrameworkCore;
using Npgsql;
using Verso.Domain.Catalog;

namespace Verso.Integration.Tests.Persistence;

[Collection(PostgresCollection.Name)]
public class CatalogPersistenceTests(PostgresDatabase database)
{
    [Fact]
    public async Task An_edition_round_trips_with_ordered_contributors_and_subjects()
    {
        var tolkien = Person.Create("J. R. R. Tolkien", Seed.Now);
        var lee = Person.Create("Alan Lee", Seed.Now);
        var edition = Edition.Create(
            new EditionDetails("The Hobbit", "or There and Back Again", PublicationYear: 1937, PageCount: 310, Format: BookFormat.Hardcover),
            [new Contribution(tolkien), new Contribution(lee, ContributorRole.Illustrator)],
            Seed.Now, Seed.UniqueIsbn(), source: EditionSource.OpenLibrary, subjects: ["Fantasy", "Dragons"]);

        await using (var db = database.CreateContext(libraryId: null))
        {
            db.Editions.Add(edition);
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateContext(libraryId: null))
        {
            var loaded = await db.Editions
                .Include(e => e.Contributors).ThenInclude(c => c.Person)
                .SingleAsync(e => e.Id == edition.Id);

            Assert.Equal("or There and Back Again", loaded.Subtitle);
            Assert.Equal(["J. R. R. Tolkien", "Alan Lee"], loaded.Contributors.OrderBy(c => c.Position).Select(c => c.Person.Name));
            Assert.Equal(ContributorRole.Illustrator, loaded.Contributors.Single(c => c.Position == 1).Role);
            Assert.Equal(["Fantasy", "Dragons"], loaded.Subjects);
            Assert.Equal(Seed.Now, loaded.FetchedAt);
            Assert.NotEqual(0u, loaded.Version);
        }

        // Enums are stored as their names, not numbers.
        var stored = await database.QueryAsync<string>("SELECT format || '/' || source FROM editions WHERE id = $1", edition.Id);
        Assert.Equal(["Hardcover/OpenLibrary"], stored);
    }

    [Fact]
    public async Task Isbn13_is_unique_across_the_catalog()
    {
        var isbn = Seed.UniqueIsbn();
        await using (var db = database.CreateContext(libraryId: null))
        {
            db.Editions.Add(Seed.Edition(isbn: isbn));
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateContext(libraryId: null))
        {
            db.Editions.Add(Seed.Edition(title: "A duplicate", isbn: isbn));
            var ex = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(ex.InnerException).SqlState);
        }
    }

    [Fact]
    public async Task Many_editions_may_have_no_isbn()
    {
        await using var db = database.CreateContext(libraryId: null);
        var first = Seed.Edition(title: "Family recipes");
        var second = Seed.Edition(title: "Grandad's diary");
        first.SetIsbn(null);
        second.SetIsbn(null);
        db.Editions.AddRange(first, second);

        await db.SaveChangesAsync(); // must not throw
    }

    [Fact]
    public async Task Full_text_search_matches_title_and_author_words()
    {
        var marker = $"Zyx{Guid.NewGuid():N}"[..12]; // a word no other test uses
        var edition = Seed.Edition(title: $"The {marker} Chronicles", author: "Octavia Butler");
        await using (var db = database.CreateContext(libraryId: null))
        {
            db.Editions.Add(edition);
            await db.SaveChangesAsync();
        }

        const string search = "SELECT id FROM editions WHERE search_vector @@ plainto_tsquery('simple', $1)";
        Assert.Contains(edition.Id, await database.QueryAsync<Guid>(search, marker.ToLowerInvariant()));
        Assert.Contains(edition.Id, await database.QueryAsync<Guid>(search, $"butler {marker}"));
    }

    [Fact]
    public async Task Trigram_matching_tolerates_a_typo_in_the_title()
    {
        var marker = $"Quixotic{Random.Shared.Next(100_000, 999_999)}";
        var edition = Seed.Edition(title: $"{marker} Lighthouse Keeper");
        await using (var db = database.CreateContext(libraryId: null))
        {
            db.Editions.Add(edition);
            await db.SaveChangesAsync();
        }

        // "Lighthouse Keper" is missing an "e"; word_similarity still finds it.
        var matches = await database.QueryAsync<Guid>(
            "SELECT id FROM editions WHERE $1 <% title AND title LIKE $2", "Lighthouse Keper", $"{marker}%");

        Assert.Equal([edition.Id], matches);
    }

    [Fact]
    public async Task A_stale_edition_update_is_rejected()
    {
        var edition = Seed.Edition();
        await using (var db = database.CreateContext(libraryId: null))
        {
            db.Editions.Add(edition);
            await db.SaveChangesAsync();
        }

        await using var first = database.CreateContext(libraryId: null);
        await using var second = database.CreateContext(libraryId: null);
        var a = await first.Editions.Include(e => e.Contributors).ThenInclude(c => c.Person).SingleAsync(e => e.Id == edition.Id);
        var b = await second.Editions.Include(e => e.Contributors).ThenInclude(c => c.Person).SingleAsync(e => e.Id == edition.Id);

        a.Update(new EditionDetails("First edit"), a.Contributors.Select(c => new Contribution(c.Person, c.Role)).ToList(), Seed.Now);
        await first.SaveChangesAsync();

        b.Update(new EditionDetails("Second edit"), b.Contributors.Select(c => new Contribution(c.Person, c.Role)).ToList(), Seed.Now);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }
}
