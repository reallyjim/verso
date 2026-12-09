using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// Search, filters, sort and facets on the library page's endpoints (docs/SPEC.md 9, 16, 17; acceptance
/// criteria 6, 8 and 12), against real Postgres so the full-text and trigram indexes are the real ones.
/// </summary>
public class SearchApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private static object Book(
        string title, string author = "Ursula K. Le Guin", string? isbn = null, string? subtitle = null,
        string? publisher = null, int? year = null, int? pages = null, string? format = null, string[]? tags = null,
        string? notes = null, string? location = null, bool signed = false, bool firstEdition = false,
        bool rare = false, string? condition = null, string readingStatus = "Unread", string? acquired = null) => new
    {
        edition = new
        {
            title,
            subtitle,
            isbn,
            authors = new[] { new { name = author, role = "Author" } },
            publisher,
            publicationYear = year,
            pageCount = pages,
            format,
        },
        copy = new
        {
            tags = tags ?? [],
            personalNotes = notes,
            location,
            isSigned = signed,
            isFirstEdition = firstEdition,
            isRareCollectible = rare,
            condition,
            readingStatus,
            dateAcquired = acquired,
        },
    };

    /// <summary>A small library with something distinct about each book, added oldest first.</summary>
    private async Task<HttpClient> LibraryAsync()
    {
        var client = await AdminClientAsync();
        object[] books =
        [
            Book("The Hobbit", "J. R. R. Tolkien", isbn: "978-0-547-92822-7", subtitle: "There and Back Again",
                publisher: "Mariner Books", year: 1937, pages: 300, format: "Paperback", tags: ["Fantasy", "Classics"],
                location: "Study", firstEdition: true, condition: "Good", readingStatus: "Read", acquired: "2020-03-01"),
            Book("A Wizard of Earthsea", year: 1968, pages: 183, format: "Hardcover", tags: ["Fantasy"],
                notes: "Bought at the harbour bookshop", location: "study", signed: true, condition: "VeryGood",
                acquired: "2022-07-15"),
            Book("The Dispossessed", subtitle: "An Ambiguous Utopia", publisher: "Harper & Row", year: 1974, pages: 341,
                format: "Hardcover", tags: ["Science Fiction"], location: "Attic", rare: true, signed: true,
                readingStatus: "Reading", acquired: "2024-01-10"),
            Book("Dune", "Frank Herbert", isbn: "9780441013593", publisher: "Ace", year: 1965, pages: 896,
                format: "Paperback", tags: ["Science Fiction"]),
            Book("Beowulf", "Anonymous Poet"),
        ];
        foreach (var book in books)
        {
            await BookApiTests.CreateAsync(client, book);
            Time.Advance(TimeSpan.FromMinutes(1)); // distinct "date added" for each
        }

        return client;
    }

    private static async Task<string[]> TitlesAsync(HttpClient client, string query)
    {
        var response = await client.GetAsync($"/api/copies?{query}");
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{query}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        var json = await ReadJsonAsync(response);
        var titles = json.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()!).ToArray();
        Assert.Equal(titles.Length, json.GetProperty("total").GetInt32()); // every test library fits on one page
        return titles;
    }

    private static async Task<string[]> SortedTitlesAsync(HttpClient client, string query) =>
        [.. (await TitlesAsync(client, query)).Order()];

    [Theory]
    [InlineData("q=hobbit", "The Hobbit")] // title word
    [InlineData("q=HOB", "The Hobbit")] // start of a word, any case
    [InlineData("q=tolkien", "The Hobbit")] // author
    [InlineData("q=back+again", "The Hobbit")] // subtitle, every word must match
    [InlineData("q=mariner", "The Hobbit")] // publisher
    [InlineData("q=9780547928227", "The Hobbit")] // ISBN-13
    [InlineData("q=978-0-547", "The Hobbit")] // ISBN prefix with hyphens
    [InlineData("q=054792822x", "The Hobbit")] // the same book's ISBN-10
    [InlineData("q=harbour", "A Wizard of Earthsea")] // inside the personal notes
    [InlineData("q=science+fiction", "Dune", "The Dispossessed")] // tag
    [InlineData("q=hobit", "The Hobbit")] // a typo in the title
    [InlineData("q=tolkein", "The Hobbit")] // a typo in the author
    [InlineData("q=earthsea+le+guin", "A Wizard of Earthsea")] // title and author words together
    [InlineData("q=zzzz")] // nothing
    [InlineData("q=+%21%3F+", "Beowulf", "Dune", "The Dispossessed", "A Wizard of Earthsea", "The Hobbit")] // only punctuation: no search
    public async Task Search_matches_title_author_isbn_publisher_tags_and_notes(string query, params string[] expected)
    {
        var client = await LibraryAsync();

        Assert.Equal(expected.Order(), await SortedTitlesAsync(client, query));
    }

    [Fact]
    public async Task Search_text_that_would_be_query_syntax_is_treated_as_plain_words()
    {
        var client = await LibraryAsync();

        Assert.Equal(["The Hobbit"], await TitlesAsync(client, "q=" + Uri.EscapeDataString("hobbit:* & !'%_\\")));
    }

    [Fact]
    public async Task Numbers_must_match_exactly_or_as_a_prefix_never_as_a_typo()
    {
        var client = await AdminClientAsync();
        await BookApiTests.CreateAsync(client, Book("Annual Report 1984"));
        await BookApiTests.CreateAsync(client, Book("Annual Report 1985"));

        Assert.Equal(["Annual Report 1984"], await TitlesAsync(client, "q=report+1984"));
        Assert.Equal(["Annual Report 1984", "Annual Report 1985"], await SortedTitlesAsync(client, "q=reprt+198"));
    }

    [Fact]
    public async Task The_best_match_comes_first()
    {
        var client = await AdminClientAsync();
        await BookApiTests.CreateAsync(client, Book("Notes on Dune", "Some Critic", publisher: "Dune Press"));
        await BookApiTests.CreateAsync(client, Book("Dune", "Frank Herbert"));
        await BookApiTests.CreateAsync(client, Book("Children of Dune", "Frank Herbert"));

        var titles = await TitlesAsync(client, "q=dune");

        Assert.Equal("Dune", titles[0]);
        Assert.Equal(3, titles.Length);
    }

    [Theory]
    [InlineData("author=j.+r.+r.+TOLKIEN", "The Hobbit")]
    [InlineData("tag=fantasy", "The Hobbit", "A Wizard of Earthsea")]
    [InlineData("format=Hardcover", "A Wizard of Earthsea", "The Dispossessed")]
    [InlineData("condition=VeryGood", "A Wizard of Earthsea")]
    [InlineData("readingStatus=Reading", "The Dispossessed")]
    [InlineData("signed=true", "A Wizard of Earthsea", "The Dispossessed")]
    [InlineData("signed=false", "The Hobbit", "Dune", "Beowulf")]
    [InlineData("firstEdition=true", "The Hobbit")]
    [InlineData("rare=true", "The Dispossessed")]
    [InlineData("location=STUDY", "The Hobbit", "A Wizard of Earthsea")]
    [InlineData("yearFrom=1960&yearTo=1970", "A Wizard of Earthsea", "Dune")]
    [InlineData("yearFrom=1970", "The Dispossessed")]
    [InlineData("acquiredFrom=2022-01-01&acquiredTo=2023-12-31", "A Wizard of Earthsea")]
    [InlineData("acquiredTo=2020-03-01", "The Hobbit")]
    [InlineData("q=le+guin&signed=true&format=Hardcover&tag=fantasy", "A Wizard of Earthsea")] // search and filters combine
    public async Task Filters_narrow_the_list(string query, params string[] expected)
    {
        var client = await LibraryAsync();

        Assert.Equal(expected.Order(), await SortedTitlesAsync(client, query));
    }

    [Theory]
    [InlineData("", "Beowulf", "Dune", "The Dispossessed", "A Wizard of Earthsea", "The Hobbit")] // newest first
    [InlineData("sort=DateAdded&dir=Asc", "The Hobbit", "A Wizard of Earthsea", "The Dispossessed", "Dune", "Beowulf")]
    [InlineData("sort=Title", "A Wizard of Earthsea", "Beowulf", "Dune", "The Dispossessed", "The Hobbit")]
    [InlineData("sort=Title&dir=Desc", "The Hobbit", "The Dispossessed", "Dune", "Beowulf", "A Wizard of Earthsea")]
    // Sort names are derived from the last word: "Guin, Ursula K. Le" (newest added first), Herbert, Poet, Tolkien.
    [InlineData("sort=Author", "The Dispossessed", "A Wizard of Earthsea", "Dune", "Beowulf", "The Hobbit")]
    // First tag by name: Classics (Hobbit), Fantasy (Earthsea), Science Fiction (Dune, Dispossessed: newest added first); untagged last.
    [InlineData("sort=Tag", "The Hobbit", "A Wizard of Earthsea", "Dune", "The Dispossessed", "Beowulf")]
    [InlineData("sort=Tag&dir=Desc", "Dune", "The Dispossessed", "A Wizard of Earthsea", "The Hobbit", "Beowulf")]
    [InlineData("sort=PublicationYear", "The Dispossessed", "A Wizard of Earthsea", "Dune", "The Hobbit", "Beowulf")] // no year last
    [InlineData("sort=PublicationYear&dir=Asc", "The Hobbit", "Dune", "A Wizard of Earthsea", "The Dispossessed", "Beowulf")]
    [InlineData("sort=PageCount", "Dune", "The Dispossessed", "The Hobbit", "A Wizard of Earthsea", "Beowulf")]
    [InlineData("sort=DateAcquired&dir=Asc", "The Hobbit", "A Wizard of Earthsea", "The Dispossessed", "Beowulf", "Dune")] // ties: newest added
    [InlineData("sort=Relevance", "Beowulf", "Dune", "The Dispossessed", "A Wizard of Earthsea", "The Hobbit")] // no search: newest first
    public async Task Sorts_order_the_list_with_missing_values_last(string query, params string[] expected)
    {
        var client = await LibraryAsync();

        Assert.Equal(expected, await TitlesAsync(client, query));
    }

    [Fact]
    public async Task Pages_of_a_filtered_list_count_only_the_matches()
    {
        var client = await LibraryAsync();

        var json = await ReadJsonAsync(await client.GetAsync("/api/copies?signed=false&sort=Title&pageSize=2&page=2"));

        Assert.Equal(3, json.GetProperty("total").GetInt32());
        Assert.Equal(["The Hobbit"], json.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()));
    }

    [Theory]
    [InlineData("yearFrom=2000&yearTo=1990", "yearTo")]
    [InlineData("acquiredFrom=2024-01-02&acquiredTo=2024-01-01", "acquiredTo")]
    public async Task Inverted_ranges_are_validation_errors(string query, string field)
    {
        var client = await AdminClientAsync();

        var response = await client.GetAsync($"/api/copies?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty(field, out _));
    }

    [Theory]
    [InlineData("sort=Shelf")]
    [InlineData("format=Scroll")]
    [InlineData("signed=maybe")]
    [InlineData("yearFrom=last")]
    [InlineData("acquiredFrom=yesterday")]
    public async Task Unknown_values_are_bad_requests(string query)
    {
        var client = await AdminClientAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/api/copies?{query}")).StatusCode);
    }

    [Fact]
    public async Task Overlong_search_text_is_a_validation_error()
    {
        var client = await AdminClientAsync();

        var response = await client.GetAsync($"/api/copies?q={new string('a', 201)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty("q", out _));
    }

    [Fact]
    public async Task Facets_list_the_authors_tags_locations_and_formats_in_use_with_counts()
    {
        var client = await LibraryAsync();

        var facets = await ReadJsonAsync(await client.GetAsync("/api/facets"));

        static (string, int)[] Values(JsonElement list) =>
            [.. list.EnumerateArray().Select(v => (v.GetProperty("value").GetString()!, v.GetProperty("count").GetInt32()))];

        // Authors by sort name (Guin, Herbert, Poet, Tolkien), each counted per copy.
        Assert.Equal([("Ursula K. Le Guin", 2), ("Frank Herbert", 1), ("Anonymous Poet", 1), ("J. R. R. Tolkien", 1)],
            Values(facets.GetProperty("authors")));
        Assert.Equal([("Classics", 1), ("Fantasy", 2), ("Science Fiction", 2)], Values(facets.GetProperty("tags")));
        Assert.Equal([("Attic", 1), ("Study", 2)], Values(facets.GetProperty("locations"))); // "study" and "Study" are one place
        Assert.Equal([("Hardcover", 2), ("Paperback", 2)], Values(facets.GetProperty("formats")));
    }

    [Fact]
    public async Task Search_filters_and_facets_never_reach_another_librarys_books()
    {
        var admin = await LibraryAsync();
        var member = await AcceptInviteAsync(await InviteAsync(admin, "reader@verso.test"));
        await BookApiTests.CreateAsync(member, Book("The Hobbit Companion", "Someone Else", tags: ["Fantasy"], location: "Study"));

        Assert.Equal(["The Hobbit Companion"], await TitlesAsync(member, "q=hobbit"));
        Assert.Equal(["The Hobbit Companion"], await TitlesAsync(member, "tag=fantasy&location=study"));
        Assert.Empty(await TitlesAsync(member, "q=9780547928227"));
        Assert.Empty(await TitlesAsync(member, "q=harbour"));
        Assert.Empty(await TitlesAsync(member, "author=J.+R.+R.+Tolkien"));
        var facets = await ReadJsonAsync(await member.GetAsync("/api/facets"));
        Assert.Equal(["Someone Else"], facets.GetProperty("authors").EnumerateArray().Select(a => a.GetProperty("value").GetString()));
        Assert.Single(facets.GetProperty("tags").EnumerateArray());
        Assert.Empty(facets.GetProperty("formats").EnumerateArray());

        var anonymous = await AnonymousClientAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/facets")).StatusCode);
    }

    /// <summary>docs/SPEC.md 16: library page and search results in under a second with 10,000 copies.</summary>
    [Fact]
    public async Task Ten_thousand_copies_are_listed_and_searched_in_under_a_second()
    {
        var client = await AdminClientAsync();
        var libraryId = (await QueryAsync<Guid>("SELECT id FROM libraries")).Single();
        await ExecuteAsync("""
            INSERT INTO editions (id, title, has_unknown_author, author_names, primary_author_sort_name, publisher,
                                  publication_year, page_count, source, subjects, created_at, updated_at)
            SELECT md5(n::text)::uuid,
                   (ARRAY['The','A','Silent','Lost','Northern','Glass','Iron','Winter'])[1 + n % 8] || ' ' ||
                   (ARRAY['River','Garden','Empire','Lantern','Harbour','Mountain','Archive','Orchard'])[1 + (n / 8) % 8] || ' ' || n,
                   false, 'Author ' || (n % 500), 'Author ' || (n % 500), 'Publisher ' || (n % 50),
                   1900 + n % 120, 100 + n % 700, 'Manual', '{}', now(), now()
            FROM generate_series(1, 10000) AS n
            """);
        await ExecuteAsync("""
            INSERT INTO copies (id, library_id, edition_id, is_signed, is_first_edition, is_rare_collectible,
                                reading_status, personal_notes, location, created_at, updated_at)
            SELECT gen_random_uuid(), $1, md5(n::text)::uuid, n % 10 = 0, n % 25 = 0, false,
                   'Unread', 'Note about copy ' || n, 'Shelf ' || (n % 40), now() - n * interval '1 minute', now()
            FROM generate_series(1, 10000) AS n
            """, libraryId);
        await ExecuteAsync("ANALYZE editions");
        await ExecuteAsync("ANALYZE copies");

        string[] queries =
        [
            "",
            "q=harbour",
            "q=harbor+lantern", // typo
            "q=author+42&signed=true&sort=Title",
            "q=copy+777",
            "sort=Author&page=200",
            "location=shelf+7&sort=PageCount",
        ];
        foreach (var query in queries)
        {
            await client.GetAsync($"/api/copies?{query}"); // warm up the connection pool and query plans
            var timer = Stopwatch.StartNew();
            var response = await client.GetAsync($"/api/copies?{query}");
            timer.Stop();

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(timer.Elapsed < TimeSpan.FromSeconds(1), $"'{query}' took {timer.ElapsedMilliseconds} ms");
        }

        Assert.True((await ReadJsonAsync(await client.GetAsync("/api/copies?q=harbor"))).GetProperty("total").GetInt32() > 1000);
    }
}
