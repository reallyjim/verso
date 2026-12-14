using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Verso.Application.Libraries;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;
using Verso.Infrastructure.Persistence;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// GET /api/summary (docs/SPEC.md 12.6; acceptance criteria 29 to 33), against real Postgres so the GROUP BY
/// queries are the real ones.
/// </summary>
public class SummaryApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private static object Book(
        string title, string[]? authors = null, int? year = null, string? format = null, bool signed = false,
        string? signedNotes = null, object[]? contributors = null) => new
    {
        edition = new
        {
            title,
            authors = contributors ?? (authors ?? ["Ursula K. Le Guin"]).Select(name => (object)new { name, role = "Author" }).ToArray(),
            publicationYear = year,
            format,
        },
        copy = new { tags = Array.Empty<string>(), isSigned = signed, signedNotes },
    };

    private async Task<string> AddAsync(HttpClient client, object book)
    {
        var copy = await BookApiTests.CreateAsync(client, book);
        Time.Advance(TimeSpan.FromMinutes(1)); // a distinct "date added" for each
        return copy.GetProperty("id").GetString()!;
    }

    private static async Task<JsonElement> SummaryAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/summary");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJsonAsync(response);
    }

    private static string[] Titles(JsonElement list) =>
        [.. list.EnumerateArray().Select(e => e.GetProperty("title").GetString()!)];

    [Fact]
    public async Task An_empty_library_has_zero_totals_and_no_sections()
    {
        var client = await AdminClientAsync();

        var summary = await SummaryAsync(client);

        Assert.Equal(0, summary.GetProperty("totalCopies").GetInt32());
        Assert.Equal(0, summary.GetProperty("editionsTotal").GetInt32());
        Assert.Empty(summary.GetProperty("oldest").EnumerateArray());
        Assert.Empty(summary.GetProperty("authors").EnumerateArray());
        Assert.Empty(summary.GetProperty("eras").EnumerateArray());
        Assert.Empty(summary.GetProperty("formats").EnumerateArray());
        Assert.Equal(0, summary.GetProperty("signed").GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Oldest_and_newest_order_by_year_then_title_and_leave_out_editions_without_a_year()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("Dune", year: 1965));
        await AddAsync(client, Book("Beowulf", year: 1965)); // ties with Dune: the title decides
        await AddAsync(client, Book("The Hobbit", year: 1937));
        await AddAsync(client, Book("Neuromancer", year: 1984));
        await AddAsync(client, Book("No year at all"));

        var summary = await SummaryAsync(client);

        Assert.Equal(["The Hobbit", "Beowulf", "Dune", "Neuromancer"], Titles(summary.GetProperty("oldest")));
        Assert.Equal(["Neuromancer", "Beowulf", "Dune", "The Hobbit"], Titles(summary.GetProperty("newest")));
        Assert.Equal(5, summary.GetProperty("totalCopies").GetInt32());
        Assert.Equal(5, summary.GetProperty("editionsTotal").GetInt32());
        Assert.Equal(4, summary.GetProperty("editionsWithYear").GetInt32()); // "Based on 4 of 5"
    }

    [Fact]
    public async Task Lists_hold_five_editions_and_two_copies_of_one_edition_appear_once_linking_to_the_earliest_copy()
    {
        var client = await AdminClientAsync();
        var firstCopy = await AddAsync(client, Book("Dune", year: 1965));
        var editionId = (await ReadJsonAsync(await client.GetAsync($"/api/copies/{firstCopy}")))
            .GetProperty("edition").GetProperty("id").GetString();
        await BookApiTests.CreateAsync(client, new { editionId, copy = new { tags = Array.Empty<string>() } });
        Time.Advance(TimeSpan.FromMinutes(1));
        for (var year = 1901; year <= 1906; year++)
        {
            await AddAsync(client, Book($"Book {year}", year: year));
        }

        var summary = await SummaryAsync(client);

        var oldest = summary.GetProperty("oldest").EnumerateArray().ToArray();
        Assert.Equal(["Book 1901", "Book 1902", "Book 1903", "Book 1904", "Book 1905"], oldest.Select(e => e.GetProperty("title").GetString()));
        var newest = summary.GetProperty("newest").EnumerateArray().ToArray();
        var dune = Assert.Single(newest, e => e.GetProperty("title").GetString() == "Dune");
        Assert.Equal(firstCopy, dune.GetProperty("copyId").GetString());
        Assert.Equal(8, summary.GetProperty("totalCopies").GetInt32());
        Assert.Equal(7, summary.GetProperty("editionsTotal").GetInt32());
    }

    [Fact]
    public async Task Authors_count_only_the_Author_role_ranked_by_copies_then_sort_name()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("A Wizard of Earthsea"));
        await AddAsync(client, Book("The Dispossessed"));
        await AddAsync(client, Book("Dune", ["Frank Herbert"]));
        await AddAsync(client, Book("Children of Dune", ["Frank Herbert"]));
        await AddAsync(client, Book("The Hobbit", ["J. R. R. Tolkien"]));
        // Le Guin is also an illustrator and translator here, and an editor-only person must not rank at all.
        await AddAsync(client, Book("Anthology", contributors:
        [
            new { name = "Ursula K. Le Guin", role = "Author" },
            new { name = "Ursula K. Le Guin", role = "Illustrator" },
            new { name = "Only Editor", role = "Editor" },
        ]));

        var summary = await SummaryAsync(client);

        var authors = summary.GetProperty("authors").EnumerateArray().ToArray();
        Assert.Equal(["Ursula K. Le Guin", "Frank Herbert", "J. R. R. Tolkien"], authors.Select(a => a.GetProperty("name").GetString()));
        // Le Guin: 3 copies of 3 editions, even though one edition lists her twice.
        Assert.Equal(3, authors[0].GetProperty("copies").GetInt32());
        Assert.Equal(3, authors[0].GetProperty("editions").GetInt32());
        Assert.Equal(2, authors[1].GetProperty("copies").GetInt32());
        Assert.DoesNotContain(authors, a => a.GetProperty("name").GetString() == "Only Editor");
    }

    [Fact]
    public async Task Authors_with_equal_counts_are_ordered_by_sort_name_and_cut_off_at_ten()
    {
        var client = await AdminClientAsync();
        foreach (var surname in new[] { "Kay", "Adams", "Zelazny", "Brooks", "Clarke", "Dick", "Eco", "Fowles", "Gaiman", "Herbert", "Iain" })
        {
            await AddAsync(client, Book($"Book by {surname}", [$"Ann {surname}"]));
        }

        var authors = (await SummaryAsync(client)).GetProperty("authors").EnumerateArray()
            .Select(a => a.GetProperty("name").GetString()).ToArray();

        Assert.Equal(10, authors.Length);
        Assert.Equal("Ann Adams", authors[0]);
        Assert.DoesNotContain("Ann Zelazny", authors);
    }

    [Fact]
    public async Task Eras_collapse_the_years_before_1900_and_show_empty_decades_between_as_zero()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("Old one", year: 1817));
        await AddAsync(client, Book("Older one", year: 1899));
        await AddAsync(client, Book("Edwardian", year: 1905));
        await AddAsync(client, Book("The Hobbit", year: 1937));
        await AddAsync(client, Book("Dune", year: 1965));
        await AddAsync(client, Book("Another 60s", year: 1969));
        await AddAsync(client, Book("No year"));

        var eras = (await SummaryAsync(client)).GetProperty("eras").EnumerateArray()
            .Select(e => (e.GetProperty("decadeStart").GetInt32(), e.GetProperty("copies").GetInt32(), e.GetProperty("isBefore1900").GetBoolean()))
            .ToArray();

        Assert.Equal(
            [(1800, 2, true), (1900, 1, false), (1910, 0, false), (1920, 0, false), (1930, 1, false), (1940, 0, false), (1950, 0, false), (1960, 2, false)],
            eras);
    }

    [Fact]
    public async Task Formats_are_counted_per_copy_and_empty_formats_are_left_out()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("One", format: "Hardcover"));
        await AddAsync(client, Book("Two", format: "Hardcover"));
        await AddAsync(client, Book("Three", format: "Paperback"));
        await AddAsync(client, Book("Four"));

        var formats = (await SummaryAsync(client)).GetProperty("formats").EnumerateArray()
            .Select(f => (f.GetProperty("format").GetString(), f.GetProperty("copies").GetInt32())).ToArray();

        Assert.Equal([("Hardcover", 2), ("Paperback", 1)], formats);
    }

    [Fact]
    public async Task Signed_counts_every_signed_copy_and_lists_the_six_most_recently_added_with_the_first_note_line()
    {
        var client = await AdminClientAsync();
        for (var i = 1; i <= 7; i++)
        {
            await AddAsync(client, Book($"Signed {i}", signed: true, signedNotes: i == 7 ? "At the launch\nin Portland" : null));
        }

        await AddAsync(client, Book("Unsigned"));

        var signed = (await SummaryAsync(client)).GetProperty("signed");

        Assert.Equal(7, signed.GetProperty("count").GetInt32());
        var recent = signed.GetProperty("recent").EnumerateArray().ToArray();
        Assert.Equal(["Signed 7", "Signed 6", "Signed 5", "Signed 4", "Signed 3", "Signed 2"], recent.Select(r => r.GetProperty("title").GetString()));
        Assert.Equal("At the launch", recent[0].GetProperty("signedNotesFirstLine").GetString());
        Assert.Equal(JsonValueKind.Null, recent[1].GetProperty("signedNotesFirstLine").ValueKind);
        Assert.Equal("Ursula K. Le Guin", recent[0].GetProperty("author").GetString());
    }

    [Fact]
    public async Task Another_librarys_books_never_appear_even_when_they_share_an_edition()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("Mine", year: 1950, format: "Hardcover"));
        var sharedEdition = Seed.Edition("Not mine", "Someone Else");

        var (other, owner) = Seed.Library("Other library");
        var theirCopy = Copy.Create(other.Id, sharedEdition.Id, new CopyDetails { IsSigned = true }, Seed.Now);
        var options = new DbContextOptionsBuilder<VersoDbContext>();
        PersistenceRegistration.Configure(options, ConnectionString);
        await using (var db = new VersoDbContext(options.Options, new FixedCurrentLibrary(null)))
        {
            db.AddRange(owner, sharedEdition, other, theirCopy);
            await db.SaveChangesAsync();
        }

        var summary = await SummaryAsync(client);

        Assert.Equal(1, summary.GetProperty("totalCopies").GetInt32());
        Assert.Equal(["Mine"], Titles(summary.GetProperty("oldest")));
        Assert.DoesNotContain(summary.GetProperty("authors").EnumerateArray(), a => a.GetProperty("name").GetString() == "Someone Else");
        Assert.Equal(0, summary.GetProperty("signed").GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Requires_a_signed_in_user()
    {
        var anonymous = await AnonymousClientAsync();

        var response = await anonymous.GetAsync("/api/summary");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
