using System.Net;
using System.Net.Http.Json;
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

    /// <summary>A copy in a second library (inserted directly, so it is not in the signed-in user's library).</summary>
    private async Task<Guid> SeedOtherLibraryCopyAsync()
    {
        var edition = Seed.Edition("Not mine", "Someone Else");
        var (other, owner) = Seed.Library("Other library");
        var theirs = Verso.Domain.Libraries.Copy.Create(other.Id, edition.Id, new Verso.Domain.Libraries.CopyDetails(), Seed.Now);
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<Verso.Infrastructure.Persistence.VersoDbContext>();
        Verso.Infrastructure.Persistence.PersistenceRegistration.Configure(options, ConnectionString);
        await using var db = new Verso.Infrastructure.Persistence.VersoDbContext(options.Options, new Verso.Application.Libraries.FixedCurrentLibrary(null));
        db.AddRange(owner, edition, other, theirs);
        await db.SaveChangesAsync();
        return theirs.Id;
    }

    [Fact]
    public async Task Another_librarys_copies_are_never_counted()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("Mine", year: null));
        await SeedOtherLibraryCopyAsync();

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

    private static string[] GroupCopyTitles(JsonElement group) =>
        [.. group.GetProperty("copies").EnumerateArray().Select(c => c.GetProperty("title").GetString()!)];

    private static Task<HttpResponseMessage> DismissAsync(HttpClient client, params string[] copyIds) =>
        client.PostAsJsonAsync("/api/attention/duplicate-dismissals", new { copyIds });

    private static Task<HttpResponseMessage> UndoAsync(HttpClient client, params string[] copyIds) =>
        client.DeleteAsync("/api/attention/duplicate-dismissals?" + string.Join('&', copyIds.Select(id => $"copyIds={id}")));

    private async Task<long> DismissalRowsAsync() => (await QueryAsync<long>("SELECT count(*) FROM duplicate_dismissals"))[0];

    [Fact]
    public async Task Two_copies_of_one_edition_are_a_possible_duplicate_and_the_group_lists_each_copy()
    {
        var client = await AdminClientAsync();
        var (first, edition) = await AddAsync(client, Book("Dune", author: "Frank Herbert", isbn: "9780441172719", location: "Study", tags: ["Sci-Fi"]));
        var second = (await BookApiTests.CreateAsync(client, new { editionId = edition, copy = new { tags = Array.Empty<string>() } })).GetProperty("id").GetString();
        await AddAsync(client, Book("Emma", author: "Jane Austen", isbn: "9780141439587")); // owned once: not flagged

        var page = await GetAsync(client, "/api/attention/possible-duplicates");

        Assert.Equal(1, page.GetProperty("total").GetInt32());
        Assert.Equal(1, Counts(await GetAsync(client, "/api/attention"))["possible-duplicates"]);
        var group = page.GetProperty("groups")[0];
        Assert.Equal("Dune", group.GetProperty("title").GetString());
        Assert.Equal("Frank Herbert", group.GetProperty("authors").GetString());
        var copies = group.GetProperty("copies").EnumerateArray().ToList();
        Assert.Equal([first, second], copies.Select(c => c.GetProperty("copyId").GetString())); // oldest first
        Assert.Equal("9780441172719", copies[0].GetProperty("isbn13").GetString());
        Assert.Equal("Study", copies[0].GetProperty("location").GetString());
        Assert.Equal(["Sci-Fi"], copies[0].GetProperty("tags").EnumerateArray().Select(t => t.GetString()));
        Assert.False(copies[0].GetProperty("hasNotes").GetBoolean());
    }

    [Fact]
    public async Task Different_isbns_never_match_even_with_the_same_title_author_and_format()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("The Hobbit", author: "J. R. R. Tolkien", isbn: "9780547928227", format: "Hardcover"));
        await AddAsync(client, Book("The Hobbit", author: "J. R. R. Tolkien", isbn: "9780261102217", format: "Hardcover")); // another printing
        await AddAsync(client, Book("hobbit!", author: "J.R.R. Tolkien", isbn: "9780141439518", format: "Paperback"));

        Assert.Equal(0, Counts(await GetAsync(client, "/api/attention"))["possible-duplicates"]);
        Assert.Empty((await GetAsync(client, "/api/attention/possible-duplicates")).GetProperty("groups").EnumerateArray());
    }

    [Fact]
    public async Task Editions_without_an_isbn_match_on_normalized_title_first_author_and_format()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("The Hobbit", author: "J. R. R. Tolkien", format: "Hardcover"));
        await AddAsync(client, Book("hobbit!", author: "J.R.R. Tolkien", format: "Hardcover")); // no ISBN on either: a match
        await AddAsync(client, Book("The Hobbit", author: "J. R. R. Tolkien", format: "Paperback")); // another format
        await AddAsync(client, Book("The Hobbit", author: "Someone Else", format: "Hardcover")); // another author
        await AddAsync(client, Book("Emma", author: "Jane Austen", format: null));
        await AddAsync(client, Book("Emma", author: "Jane Austen", format: "Paperback")); // a missing format matches only a missing format

        var groups = (await GetAsync(client, "/api/attention/possible-duplicates")).GetProperty("groups").EnumerateArray().ToList();

        Assert.Single(groups);
        Assert.Equal(["The Hobbit", "hobbit!"], GroupCopyTitles(groups[0]));
    }

    [Fact]
    public async Task An_edition_without_an_isbn_matches_one_that_has_one_and_two_missing_formats_match_each_other()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("Dune", author: "Frank Herbert", isbn: "9780441172719", format: "Paperback"));
        await AddAsync(client, Book("Dune", author: "Frank Herbert", format: "Paperback")); // typed in by hand, no ISBN
        await AddAsync(client, Book("Emma", author: "Jane Austen", format: null));
        await AddAsync(client, Book("Emma", author: "Jane Austen", format: null));

        var groups = (await GetAsync(client, "/api/attention/possible-duplicates?sort=Title")).GetProperty("groups").EnumerateArray().ToList();

        Assert.Equal(["Dune", "Emma"], groups.Select(g => g.GetProperty("title").GetString()));
        Assert.All(groups, g => Assert.Equal(2, g.GetProperty("copies").GetArrayLength()));
    }

    [Fact]
    public async Task A_trashed_copy_does_not_make_a_duplicate()
    {
        var client = await AdminClientAsync();
        var (_, edition) = await AddAsync(client, Book("Dune", author: "Frank Herbert", isbn: "9780441172719"));
        var second = (await BookApiTests.CreateAsync(client, new { editionId = edition, copy = new { tags = Array.Empty<string>() } })).GetProperty("id").GetString();
        Assert.Equal(1, Counts(await GetAsync(client, "/api/attention"))["possible-duplicates"]);

        await client.DeleteAsync($"/api/copies/{second}");

        Assert.Equal(0, Counts(await GetAsync(client, "/api/attention"))["possible-duplicates"]);
    }

    [Fact]
    public async Task Duplicate_groups_are_placed_by_their_first_member_in_the_chosen_order_and_paged()
    {
        var client = await AdminClientAsync();
        // Group "Beta" is added first (oldest) but is the youngest book (2001); "Alpha" is added second (1950).
        await AddAsync(client, Book("Beta", author: "Anna Author", year: 2001));
        await AddAsync(client, Book("Alpha", author: "Zoe Author", year: 1950));
        await AddAsync(client, Book("beta", author: "Anna Author", year: 1999));
        await AddAsync(client, Book("alpha!", author: "Zoe Author", year: 1960));

        Assert.Equal(["alpha", "beta"], GroupTitles(await GetAsync(client, "/api/attention/possible-duplicates"))); // newest group member first
        Assert.Equal(["beta", "alpha"], GroupTitles(await GetAsync(client, "/api/attention/possible-duplicates?sort=Title&dir=Desc")));
        Assert.Equal(["alpha", "beta"], GroupTitles(await GetAsync(client, "/api/attention/possible-duplicates?sort=PublicationYear&dir=Asc")));
        Assert.Equal(["beta", "alpha"], GroupTitles(await GetAsync(client, "/api/attention/possible-duplicates?sort=Author&dir=Asc")));
        var second = await GetAsync(client, "/api/attention/possible-duplicates?sort=Title&page=2&pageSize=1");
        Assert.Equal(2, second.GetProperty("total").GetInt32());
        Assert.Equal(["beta"], GroupTitles(second));
    }

    [Fact]
    public async Task The_filters_narrow_the_duplicate_groups_like_the_other_checks()
    {
        var client = await AdminClientAsync();
        await AddAsync(client, Book("Dune", author: "Frank Herbert", tags: ["Sci-Fi"]));
        await AddAsync(client, Book("Dune", author: "Frank Herbert"));

        Assert.Equal(1, Counts(await GetAsync(client, "/api/attention"))["possible-duplicates"]);
        Assert.Equal(0, Counts(await GetAsync(client, "/api/attention?tag=sci-fi"))["possible-duplicates"]); // only one of the two matches
    }

    [Fact]
    public async Task Both_are_real_removes_the_group_for_good_and_undo_brings_it_back()
    {
        var client = await AdminClientAsync();
        var (first, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));
        var (second, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));

        var response = await DismissAsync(client, second, first);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(1, await DismissalRowsAsync());
        Assert.Equal(0, Counts(await GetAsync(client, "/api/attention"))["possible-duplicates"]);
        Assert.Empty((await GetAsync(client, "/api/attention/possible-duplicates")).GetProperty("groups").EnumerateArray());

        Assert.Equal(HttpStatusCode.NoContent, (await UndoAsync(client, first, second)).StatusCode);

        Assert.Equal(0, await DismissalRowsAsync());
        Assert.Equal(1, Counts(await GetAsync(client, "/api/attention"))["possible-duplicates"]);
    }

    [Fact]
    public async Task A_new_matching_copy_brings_a_dismissed_group_back_with_every_copy_listed()
    {
        var client = await AdminClientAsync();
        var (first, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));
        var (second, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));
        await DismissAsync(client, first, second);

        var (third, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));

        var group = (await GetAsync(client, "/api/attention/possible-duplicates")).GetProperty("groups")[0];
        Assert.Equal([first, second, third], group.GetProperty("copies").EnumerateArray().Select(c => c.GetProperty("copyId").GetString()));

        Assert.Equal(HttpStatusCode.NoContent, (await DismissAsync(client, first, second, third)).StatusCode);

        Assert.Equal(3, await DismissalRowsAsync()); // the pair from before, plus the two new ones
        Assert.Equal(0, Counts(await GetAsync(client, "/api/attention"))["possible-duplicates"]);
    }

    [Fact]
    public async Task Dismissing_is_idempotent_and_so_is_undoing()
    {
        var client = await AdminClientAsync();
        var (first, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));
        var (second, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));

        Assert.Equal(HttpStatusCode.NoContent, (await DismissAsync(client, first, second)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await DismissAsync(client, first, second)).StatusCode);
        Assert.Equal(1, await DismissalRowsAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await UndoAsync(client, first, second)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await UndoAsync(client, first, second)).StatusCode);
        Assert.Equal(0, await DismissalRowsAsync());

        var entries = (await ReadJsonAsync(await client.GetAsync("/api/admin/activity?pageSize=100&entityType=Copy"))).GetProperty("items")
            .EnumerateArray().Select(e => e.GetProperty("action").GetString()).Where(a => a!.StartsWith("Duplicate", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["DuplicateDismissalUndone", "DuplicatesDismissed"], entries); // one entry per real change
    }

    [Fact]
    public async Task Copies_that_are_not_one_group_are_a_400_and_another_librarys_copy_is_a_404()
    {
        var client = await AdminClientAsync();
        var (dune1, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));
        var (dune2, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));
        var (emma, _) = await AddAsync(client, Book("Emma", author: "Jane Austen"));
        var theirs = await SeedOtherLibraryCopyAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await DismissAsync(client, dune1, emma)).StatusCode); // not one group
        Assert.Equal(HttpStatusCode.BadRequest, (await DismissAsync(client, dune1)).StatusCode); // needs two
        Assert.Equal(HttpStatusCode.BadRequest, (await DismissAsync(client, dune1, dune1)).StatusCode); // two different ones
        Assert.Equal(HttpStatusCode.NotFound, (await DismissAsync(client, dune1, theirs.ToString())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DismissAsync(client, dune1, Guid.NewGuid().ToString())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await UndoAsync(client, dune1)).StatusCode);
        Assert.Equal(0, await DismissalRowsAsync());
        Assert.NotEqual(dune1, dune2);
    }

    [Fact]
    public async Task A_dismissal_is_removed_with_a_copy_deleted_forever_but_kept_for_a_copy_in_the_trash()
    {
        var client = await AdminClientAsync();
        var (first, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));
        var (second, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));
        await DismissAsync(client, first, second);

        await client.DeleteAsync($"/api/copies/{second}");
        Assert.Equal(1, await DismissalRowsAsync()); // in the Trash: kept, so a restore keeps the decision

        await client.PostAsync($"/api/trash/{second}/restore", null);
        Assert.Equal(0, Counts(await GetAsync(client, "/api/attention"))["possible-duplicates"]);

        await client.DeleteAsync($"/api/copies/{second}");
        await client.DeleteAsync($"/api/trash/{second}");
        Assert.Equal(0, await DismissalRowsAsync());
    }

    [Fact]
    public async Task Each_decision_writes_one_entry_that_names_the_book_and_the_number_of_copies()
    {
        var client = await AdminClientAsync();
        var (first, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));
        var (second, _) = await AddAsync(client, Book("Dune", author: "Frank Herbert"));

        await DismissAsync(client, first, second);

        var entry = (await ReadJsonAsync(await client.GetAsync("/api/admin/activity?pageSize=100&entityType=Copy"))).GetProperty("items")
            .EnumerateArray().Single(e => e.GetProperty("action").GetString() == "DuplicatesDismissed");
        Assert.Equal("Marked 'Dune' as not duplicates (2 copies)", entry.GetProperty("summary").GetString());
        Assert.Equal(first, entry.GetProperty("entityId").GetString());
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
