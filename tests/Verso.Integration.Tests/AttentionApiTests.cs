using System.Net;
using System.Text.Json;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// Needs attention (docs/SPEC.md 12.7; acceptance criteria 41 and 44), against real Postgres so the counting,
/// grouping and sorting are the real queries.
/// </summary>
public class AttentionApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private static object Book(
        string title, string author = "Ursula K. Le Guin", int? year = 1990, string? format = "Paperback", string? isbn = null,
        bool signed = false, string? signedNotes = null, string[]? tags = null, string? location = null) => new
    {
        edition = new { title, isbn, authors = new[] { new { name = author, role = "Author" } }, publicationYear = year, format },
        copy = new { tags = tags ?? [], isSigned = signed, signedNotes, location },
    };

    private async Task<(string CopyId, string EditionId)> AddAsync(HttpClient client, object book)
    {
        var copy = await BookApiTests.CreateAsync(client, book);
        Time.Advance(TimeSpan.FromMinutes(1)); // a distinct "date added" for each
        return (copy.GetProperty("id").GetString()!, copy.GetProperty("edition").GetProperty("id").GetString()!);
    }

    private static async Task<JsonElement> GetAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJsonAsync(response);
    }

    private static Dictionary<string, int> Counts(JsonElement counts) =>
        counts.GetProperty("checks").EnumerateArray().ToDictionary(c => c.GetProperty("check").GetString()!, c => c.GetProperty("count").GetInt32());

    private static string[] Titles(JsonElement page) =>
        [.. page.GetProperty("copies").EnumerateArray().Select(c => c.GetProperty("title").GetString()!)];

    private static string[] GroupTitles(JsonElement page) =>
        [.. page.GetProperty("groups").EnumerateArray().Select(g => g.GetProperty("title").GetString()!.ToLowerInvariant())];

    /// <summary>A small library with exactly one book for each of the four copy-level checks, plus two clean books.</summary>
    private async Task<HttpClient> SeededAsync()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("Clean one"));
        await AddAsync(client, Book("No year", year: null));
        await AddAsync(client, Book("No format", format: null));
        await AddAsync(client, Book("Signed blank", signed: true));
        await AddAsync(client, Book("Signed noted", signed: true, signedNotes: "To Jim"));
        var (_, noCover) = await AddAsync(client, Book("No cover"));
        var (photoCopy, photoEdition) = await AddAsync(client, Book("Photo only"));
        await ExecuteAsync("UPDATE editions SET cover_status = 'Found'"); // the rest of the library has a cover
        await ExecuteAsync("UPDATE editions SET cover_status = 'NotFound' WHERE id = ANY($1)", new[] { Guid.Parse(noCover), Guid.Parse(photoEdition) });
        await ExecuteAsync("UPDATE copies SET user_cover_image_id = $1 WHERE id = $2", Guid.NewGuid(), Guid.Parse(photoCopy));
        return client;
    }

    [Fact]
    public async Task Counts_report_every_check_in_one_request()
    {
        var client = await SeededAsync();

        var counts = Counts(await GetAsync(client, "/api/attention"));

        Assert.Equal(
            new Dictionary<string, int>
            {
                ["no-cover"] = 1, // "Photo only" has a photo; the rest are Pending
                ["no-year"] = 1,
                ["no-format"] = 1,
                ["signed-no-notes"] = 1,
                ["possible-duplicates"] = 0,
            },
            counts);
    }

    [Theory]
    [InlineData("no-cover", "No cover")]
    [InlineData("no-year", "No year")]
    [InlineData("no-format", "No format")]
    [InlineData("signed-no-notes", "Signed blank")]
    public async Task Each_check_lists_exactly_the_matching_copies(string check, string expected)
    {
        var client = await SeededAsync();

        var page = await GetAsync(client, $"/api/attention/{check}");

        Assert.Equal([expected], Titles(page));
        Assert.Equal(1, page.GetProperty("total").GetInt32());
        Assert.Equal(check, page.GetProperty("check").GetString());
        Assert.Empty(page.GetProperty("groups").EnumerateArray());
    }

    [Fact]
    public async Task Rows_carry_what_the_page_shows()
    {
        var client = await SeededAsync();

        var row = (await GetAsync(client, "/api/attention/no-year")).GetProperty("copies")[0];

        Assert.Equal("Ursula K. Le Guin", row.GetProperty("authors").GetString());
        Assert.Equal("Paperback", row.GetProperty("format").GetString());
        Assert.Equal(JsonValueKind.Null, row.GetProperty("publicationYear").ValueKind);
        Assert.NotEqual(Guid.Empty.ToString(), row.GetProperty("id").GetString());
    }

    [Fact]
    public async Task A_trashed_copy_is_ignored_by_every_check()
    {
        var client = await AdminClientAsync();
        var (copy, _) = await AddAsync(client, Book("Gone", year: null, format: null, signed: true));
        await client.DeleteAsync($"/api/copies/{copy}");

        var counts = Counts(await GetAsync(client, "/api/attention"));

        Assert.All(counts.Values, count => Assert.Equal(0, count));
        Assert.Empty(Titles(await GetAsync(client, "/api/attention/no-year")));
    }

    [Fact]
    public async Task Another_librarys_copies_are_never_counted()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("Mine", year: null));
        var edition = Seed.Edition("Not mine", "Someone Else");
        var (other, owner) = Seed.Library("Other library");
        var theirs = Verso.Domain.Libraries.Copy.Create(other.Id, edition.Id, new Verso.Domain.Libraries.CopyDetails(), Seed.Now);
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<Verso.Infrastructure.Persistence.VersoDbContext>();
        Verso.Infrastructure.Persistence.PersistenceRegistration.Configure(options, ConnectionString);
        await using (var db = new Verso.Infrastructure.Persistence.VersoDbContext(options.Options, new Verso.Application.Libraries.FixedCurrentLibrary(null)))
        {
            db.AddRange(owner, edition, other, theirs);
            await db.SaveChangesAsync();
        }

        var page = await GetAsync(client, "/api/attention/no-year");

        Assert.Equal(["Mine"], Titles(page));
        Assert.Equal(1, Counts(await GetAsync(client, "/api/attention"))["no-year"]);
    }

    [Fact]
    public async Task Rows_are_sorted_newest_first_by_default_and_by_title_year_or_author_on_request()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("Beta", author: "Zed Author", year: null));
        await AddAsync(client, Book("Alpha", author: "Amy Author", year: null));
        await AddAsync(client, Book("Gamma", author: "Mia Author", year: null));

        Assert.Equal(["Gamma", "Alpha", "Beta"], Titles(await GetAsync(client, "/api/attention/no-year")));
        Assert.Equal(["Beta", "Alpha", "Gamma"], Titles(await GetAsync(client, "/api/attention/no-year?dir=Asc")));
        Assert.Equal(["Alpha", "Beta", "Gamma"], Titles(await GetAsync(client, "/api/attention/no-year?sort=Title")));
        Assert.Equal(["Gamma", "Beta", "Alpha"], Titles(await GetAsync(client, "/api/attention/no-year?sort=Title&dir=Desc")));
        Assert.Equal(["Alpha", "Gamma", "Beta"], Titles(await GetAsync(client, "/api/attention/no-year?sort=Author")));
    }

    [Fact]
    public async Task Searching_does_not_switch_the_order_to_relevance()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("Dune", year: null));
        await AddAsync(client, Book("Children of Dune", year: null));

        var titles = Titles(await GetAsync(client, "/api/attention/no-year?q=dune"));

        Assert.Equal(["Children of Dune", "Dune"], titles); // newest first, not best match first
    }

    [Fact]
    public async Task Paging_returns_the_requested_slice_and_the_total()
    {
        var client = await AdminClientAsync();
        foreach (var title in new[] { "A", "B", "C" })
        {
            await AddAsync(client, Book(title, year: null));
        }

        var second = await GetAsync(client, "/api/attention/no-year?page=2&pageSize=2");

        Assert.Equal(3, second.GetProperty("total").GetInt32());
        Assert.Equal(["A"], Titles(second));
    }

    [Fact]
    public async Task Filters_narrow_both_the_counts_and_the_rows_the_way_the_library_list_does()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("Tagged gap", year: null, tags: ["Fantasy"], location: "Study"));
        await AddAsync(client, Book("Other gap", author: "Someone Else", year: null, format: null, signed: true));

        var all = Counts(await GetAsync(client, "/api/attention"));
        var tagged = Counts(await GetAsync(client, "/api/attention?tag=fantasy"));
        var byAuthor = Counts(await GetAsync(client, "/api/attention?author=someone%20else"));
        var signed = Counts(await GetAsync(client, "/api/attention?signed=true"));
        var location = Counts(await GetAsync(client, "/api/attention?location=study"));
        var search = Counts(await GetAsync(client, "/api/attention?q=other"));

        Assert.Equal(2, all["no-year"]);
        Assert.Equal(1, tagged["no-year"]);
        Assert.Equal(0, tagged["no-format"]);
        Assert.Equal(1, byAuthor["no-format"]);
        Assert.Equal(1, signed["signed-no-notes"]);
        Assert.Equal(0, signed["no-year"] - 1);
        Assert.Equal(1, location["no-year"]);
        Assert.Equal(1, search["no-year"]);
        Assert.Equal(["Tagged gap"], Titles(await GetAsync(client, "/api/attention/no-year?tag=fantasy")));
        Assert.Equal(["Other gap"], Titles(await GetAsync(client, "/api/attention/no-year?q=other")));
    }

    [Fact]
    public async Task Possible_duplicates_group_editions_by_normalized_title_and_first_author_with_different_isbns()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("The Hobbit", author: "J. R. R. Tolkien", isbn: "9780547928227", format: "Hardcover"));
        await AddAsync(client, Book("hobbit!", author: "J.R.R. Tolkien", isbn: "0-261-10221-4", format: "Paperback"));
        await AddAsync(client, Book("The Hobbit", author: "Someone Else", isbn: "9780141439518")); // another author: not the same book
        await AddAsync(client, Book("Dune", author: "Frank Herbert")); // one edition only

        var page = await GetAsync(client, "/api/attention/possible-duplicates");

        Assert.Equal(1, page.GetProperty("total").GetInt32());
        var group = page.GetProperty("groups")[0];
        Assert.Equal(2, group.GetProperty("editions").GetArrayLength());
        Assert.Equal(["9780547928227", "9780261102217"], group.GetProperty("editions").EnumerateArray().Select(e => e.GetProperty("isbn13").GetString()).Order(StringComparer.Ordinal).Reverse());
        Assert.Equal(1, Counts(await GetAsync(client, "/api/attention"))["possible-duplicates"]);
    }

    [Fact]
    public async Task Two_copies_of_one_edition_are_not_a_duplicate_and_a_trashed_copy_does_not_make_one()
    {
        var client = await AdminClientAsync();
        var book = Book("Dune", author: "Frank Herbert", isbn: "9780441172719");
        var (first, edition) = await AddAsync(client, book);
        var second = await BookApiTests.CreateAsync(client, new { editionId = edition, copy = new { tags = Array.Empty<string>() } });
        Assert.Equal(edition, second.GetProperty("edition").GetProperty("id").GetString());
        var (other, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert", isbn: "9780593099322"));

        Assert.Equal(1, Counts(await GetAsync(client, "/api/attention"))["possible-duplicates"]); // the two editions
        await client.DeleteAsync($"/api/copies/{other}");

        Assert.Equal(0, Counts(await GetAsync(client, "/api/attention"))["possible-duplicates"]);
        Assert.NotEqual(first, other);
    }

    [Fact]
    public async Task Duplicate_groups_are_placed_by_their_first_member_in_the_chosen_order_and_paged()
    {
        var client = await AdminClientAsync();
        // Group "Beta" is added first (oldest) but is the youngest book (2001); "Alpha" is added second (1950).
        await AddAsync(client, Book("Beta", author: "Anna Author", isbn: "9780547928227", year: 2001));
        await AddAsync(client, Book("Alpha", author: "Zoe Author", isbn: "9780441172719", year: 1950));
        await AddAsync(client, Book("beta", author: "Anna Author", isbn: "9780261102217", year: 1999));
        await AddAsync(client, Book("The Alpha", author: "Zoe Author", isbn: "9780593099322", year: 1960));

        Assert.Equal(["alpha", "beta"], GroupTitles(await GetAsync(client, "/api/attention/possible-duplicates"))); // newest group member first
        Assert.Equal(["beta", "alpha"], GroupTitles(await GetAsync(client, "/api/attention/possible-duplicates?sort=Title&dir=Desc")));
        Assert.Equal(["alpha", "beta"], GroupTitles(await GetAsync(client, "/api/attention/possible-duplicates?sort=PublicationYear&dir=Asc")));
        Assert.Equal(["beta", "alpha"], GroupTitles(await GetAsync(client, "/api/attention/possible-duplicates?sort=Author&dir=Asc")));
        var second = await GetAsync(client, "/api/attention/possible-duplicates?sort=Title&page=2&pageSize=1");
        Assert.Equal(2, second.GetProperty("total").GetInt32());
        Assert.Equal(["beta"], GroupTitles(second));
    }

    [Fact]
    public async Task Fixing_a_gap_removes_the_copy_from_its_list()
    {
        var client = await AdminClientAsync();
        var (_, edition) = await AddAsync(client, Book("No year", year: null));
        Assert.Equal(["No year"], Titles(await GetAsync(client, "/api/attention/no-year")));

        await ExecuteAsync("UPDATE editions SET publication_year = 1999 WHERE id = $1", Guid.Parse(edition));

        Assert.Empty(Titles(await GetAsync(client, "/api/attention/no-year")));
    }

    [Fact]
    public async Task An_unknown_check_is_404_and_a_sort_the_page_does_not_offer_is_400()
    {
        var client = await AdminClientAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/attention/no-such-check")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/attention/no-year?sort=PageCount")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/attention/no-year?sort=Relevance")).StatusCode);
    }
}
