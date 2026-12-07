using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>Copies and editions over HTTP: manual entry, validation, concurrency and delete (docs/SPEC.md 5, 11, 18).</summary>
public class BookApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    internal static object NewBook(
        string title = "The Hobbit", string? isbn = null, bool isSigned = false, string? signedNotes = null,
        string[]? tags = null, string[]? authors = null) => new
    {
        edition = new
        {
            title,
            isbn,
            authors = (authors ?? ["J. R. R. Tolkien"]).Select(name => new { name, role = "Author" }),
            publisher = "Allen & Unwin",
            publicationYear = 1937,
            format = "Hardcover",
        },
        copy = new
        {
            tags = tags ?? [],
            isSigned,
            signedNotes,
            readingStatus = "Read",
            location = "Study",
            purchasePrice = new { amount = 12.50m, currency = "usd" },
            dateAcquired = "2024-05-01",
            personalRating = 5,
        },
    };

    internal static async Task<JsonElement> CreateAsync(HttpClient client, object body)
    {
        var response = await client.PostAsJsonAsync("/api/copies", body);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadJsonAsync(response);
    }

    [Fact]
    public async Task A_manually_entered_book_is_created_with_its_edition_and_listed()
    {
        var client = await AdminClientAsync();

        var response = await client.PostAsJsonAsync("/api/copies", NewBook(isbn: "0-261-10221-4", tags: ["Fantasy", "Classics"]));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var copy = await ReadJsonAsync(response);
        var id = copy.GetProperty("id").GetString();
        Assert.Equal($"/api/copies/{id}", response.Headers.Location?.ToString());
        var edition = copy.GetProperty("edition");
        Assert.Equal("The Hobbit", edition.GetProperty("title").GetString());
        Assert.Equal("9780261102217", edition.GetProperty("isbn13").GetString());
        Assert.Equal("J. R. R. Tolkien", edition.GetProperty("authors")[0].GetProperty("name").GetString());
        Assert.Equal("Manual", edition.GetProperty("source").GetString());
        Assert.Equal(["Classics", "Fantasy"], copy.GetProperty("tags").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal("USD", copy.GetProperty("purchasePrice").GetProperty("currency").GetString());
        Assert.Equal(12.5m, copy.GetProperty("purchasePrice").GetProperty("amount").GetDecimal());
        Assert.Equal("2024-05-01", copy.GetProperty("dateAcquired").GetString());

        var fetched = await ReadJsonAsync(await client.GetAsync($"/api/copies/{id}"));
        Assert.Equal(copy.GetProperty("version").GetUInt32(), fetched.GetProperty("version").GetUInt32());

        var list = await ReadJsonAsync(await client.GetAsync("/api/copies"));
        Assert.Equal(1, list.GetProperty("total").GetInt32());
        var item = list.GetProperty("items")[0];
        Assert.Equal(id, item.GetProperty("id").GetString());
        Assert.Equal("J. R. R. Tolkien", item.GetProperty("authors").GetString());
        Assert.Equal(24, list.GetProperty("pageSize").GetInt32());
    }

    [Fact]
    public async Task Invalid_fields_come_back_as_problem_details_keyed_by_field()
    {
        var client = await AdminClientAsync();

        var noTitle = await client.PostAsJsonAsync("/api/copies", NewBook(title: " "));
        var noAuthor = await client.PostAsJsonAsync("/api/copies", NewBook(authors: []));
        var badIsbn = await client.PostAsJsonAsync("/api/copies", NewBook(isbn: "978-0-261-10221-8"));

        foreach (var (response, field) in new[] { (noTitle, "title"), (noAuthor, "authors"), (badIsbn, "isbn") })
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            var errors = (await ReadJsonAsync(response)).GetProperty("errors");
            Assert.True(errors.TryGetProperty(field, out _), $"Expected an error for {field}: {errors}");
        }

        Assert.Equal(0, (await ReadJsonAsync(await client.GetAsync("/api/copies"))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Signed_notes_are_kept_only_for_signed_copies()
    {
        var client = await AdminClientAsync();

        var signed = await CreateAsync(client, NewBook(isSigned: true, signedNotes: "To Jim, best wishes"));
        var unsigned = await CreateAsync(client, NewBook(title: "Farmer Giles", isSigned: false, signedNotes: "ignored"));

        Assert.Equal("To Jim, best wishes", signed.GetProperty("signedNotes").GetString());
        Assert.Equal(JsonValueKind.Null, unsigned.GetProperty("signedNotes").ValueKind);
    }

    [Fact]
    public async Task Two_copies_of_one_edition_are_distinct_and_an_isbn_is_not_entered_twice()
    {
        var client = await AdminClientAsync();
        var first = await CreateAsync(client, NewBook(isbn: "9780261102217"));
        var editionId = first.GetProperty("edition").GetProperty("id").GetString();

        var second = await CreateAsync(client, new { editionId, copy = new { tags = Array.Empty<string>(), location = "Attic" } });
        var duplicateIsbn = await client.PostAsJsonAsync("/api/copies", NewBook(isbn: "0261102214"));

        Assert.NotEqual(first.GetProperty("id").GetString(), second.GetProperty("id").GetString());
        Assert.Equal(editionId, second.GetProperty("edition").GetProperty("id").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, duplicateIsbn.StatusCode);
        Assert.True((await ReadJsonAsync(duplicateIsbn)).GetProperty("errors").TryGetProperty("isbn", out _));
        Assert.Equal(2, (await ReadJsonAsync(await client.GetAsync("/api/copies"))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Authors_and_tags_are_reused_rather_than_duplicated()
    {
        var client = await AdminClientAsync();

        await CreateAsync(client, NewBook(tags: ["Fantasy"]));
        await CreateAsync(client, NewBook(title: "The Silmarillion", authors: ["j. r. r.  tolkien"], tags: ["fantasy", "Myth"]));

        Assert.Equal([1L], await QueryAsync<long>("SELECT count(*) FROM people"));
        var tags = await ReadJsonAsync(await client.GetAsync("/api/tags"));
        Assert.Equal(["Fantasy", "Myth"], tags.EnumerateArray().Select(t => t.GetString()));
    }

    [Fact]
    public async Task Updating_changes_the_copy_and_its_edition_and_a_stale_version_is_a_conflict()
    {
        var client = await AdminClientAsync();
        var created = await CreateAsync(client, NewBook(isSigned: true, signedNotes: "Signed in 1970"));
        var id = created.GetProperty("id").GetString();
        var version = created.GetProperty("version").GetUInt32();
        var editionVersion = created.GetProperty("edition").GetProperty("version").GetUInt32();

        var update = new
        {
            version,
            editionVersion,
            edition = new { title = "The Hobbit, or There and Back Again", authors = new[] { new { name = "J. R. R. Tolkien" } } },
            copy = new { tags = new[] { "Favourites" }, isSigned = false, signedNotes = "dropped", readingStatus = "Reading" },
        };
        var response = await client.PutAsJsonAsync($"/api/copies/{id}", update);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await ReadJsonAsync(response);
        Assert.Equal("The Hobbit, or There and Back Again", updated.GetProperty("edition").GetProperty("title").GetString());
        Assert.False(updated.GetProperty("isSigned").GetBoolean());
        Assert.Equal(JsonValueKind.Null, updated.GetProperty("signedNotes").ValueKind);
        Assert.Equal(["Favourites"], updated.GetProperty("tags").EnumerateArray().Select(t => t.GetString()));
        Assert.NotEqual(version, updated.GetProperty("version").GetUInt32());

        // The same request again carries the old versions: someone else's change would be overwritten.
        var stale = await client.PutAsJsonAsync($"/api/copies/{id}", update);
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Equal("application/problem+json", stale.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Edition_changes_need_the_edition_version()
    {
        var client = await AdminClientAsync();
        var created = await CreateAsync(client, NewBook());

        var response = await client.PutAsJsonAsync($"/api/copies/{created.GetProperty("id").GetString()}", new
        {
            version = created.GetProperty("version").GetUInt32(),
            edition = new { title = "Changed", authors = new[] { new { name = "Someone" } } },
            copy = new { tags = Array.Empty<string>() },
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty("editionVersion", out _));
    }

    [Fact]
    public async Task A_stale_version_is_refused_even_when_the_save_would_change_nothing()
    {
        // A whole second, so the time stored in Postgres (microseconds) equals the clock exactly and a repeated
        // save really changes no value. That case once slipped through (EF Core sent no UPDATE to check).
        Time.Advance(TimeSpan.FromTicks(TimeSpan.TicksPerSecond - Time.GetUtcNow().Ticks % TimeSpan.TicksPerSecond));
        var client = await AdminClientAsync();
        var created = await CreateAsync(client, NewBook());
        var id = created.GetProperty("id").GetString();
        var same = new { version = created.GetProperty("version").GetUInt32(), copy = new { tags = Array.Empty<string>(), location = "Study" } };

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/copies/{id}", same)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/copies/{id}", same)).StatusCode);

        var edition = created.GetProperty("edition");
        var sameEdition = new
        {
            version = edition.GetProperty("version").GetUInt32(),
            edition = new { title = "The Hobbit", authors = new[] { new { name = "J. R. R. Tolkien" } }, publisher = "Allen & Unwin", publicationYear = 1937, format = "Hardcover" },
        };
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync($"/api/editions/{edition.GetProperty("id").GetString()}", sameEdition)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"/api/editions/{edition.GetProperty("id").GetString()}", sameEdition)).StatusCode);
    }

    [Fact]
    public async Task Correcting_an_existing_edition_while_adding_a_copy_needs_its_current_version()
    {
        var client = await AdminClientAsync();
        var first = await CreateAsync(client, NewBook());
        var edition = first.GetProperty("edition");
        var editionId = edition.GetProperty("id").GetString();
        var corrections = new { title = "The Hobbit (corrected)", authors = new[] { new { name = "J. R. R. Tolkien" } } };
        var noTags = new { tags = Array.Empty<string>() };

        var withoutVersion = await client.PostAsJsonAsync("/api/copies", new { editionId, edition = corrections, copy = noTags });
        Assert.Equal(HttpStatusCode.BadRequest, withoutVersion.StatusCode);
        Assert.True((await ReadJsonAsync(withoutVersion)).GetProperty("errors").TryGetProperty("editionVersion", out _));

        var stale = await client.PostAsJsonAsync("/api/copies",
            new { editionId, editionVersion = edition.GetProperty("version").GetUInt32() + 1, edition = corrections, copy = noTags });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);

        var second = await CreateAsync(client,
            new { editionId, editionVersion = edition.GetProperty("version").GetUInt32(), edition = corrections, copy = noTags });
        Assert.Equal("The Hobbit (corrected)", second.GetProperty("edition").GetProperty("title").GetString());
        Assert.Equal([2L], await QueryAsync<long>("SELECT count(*) FROM copies"));
    }

    [Fact]
    public async Task Deleting_removes_the_copy_but_keeps_the_shared_edition()
    {
        var client = await AdminClientAsync();
        var created = await CreateAsync(client, NewBook());
        var id = created.GetProperty("id").GetString();
        var editionId = created.GetProperty("edition").GetProperty("id").GetString();

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/copies/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/copies/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/copies/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/editions/{editionId}")).StatusCode);
    }

    [Fact]
    public async Task Editions_can_be_created_read_and_updated()
    {
        var client = await AdminClientAsync();
        var created = await client.PostAsJsonAsync("/api/editions", new { title = "Beowulf", hasUnknownAuthor = true, authors = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var edition = await ReadJsonAsync(created);
        var id = edition.GetProperty("id").GetString();
        Assert.True(edition.GetProperty("hasUnknownAuthor").GetBoolean());

        // Editing a shared edition needs a copy of it in your library.
        var update = new { version = edition.GetProperty("version").GetUInt32(), edition = new { title = "Beowulf (tr.)", hasUnknownAuthor = true, authors = Array.Empty<object>() } };
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync($"/api/editions/{id}", update)).StatusCode);

        await CreateAsync(client, new { editionId = id, copy = new { tags = Array.Empty<string>() } });
        var updated = await client.PutAsJsonAsync($"/api/editions/{id}", update);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal("Beowulf (tr.)", (await ReadJsonAsync(await client.GetAsync($"/api/editions/{id}"))).GetProperty("title").GetString());
    }

    [Fact]
    public async Task Paging_is_clamped_and_newest_books_come_first()
    {
        var client = await AdminClientAsync();
        for (var i = 1; i <= 3; i++)
        {
            await CreateAsync(client, NewBook(title: $"Book {i}"));
            Time.Advance(TimeSpan.FromMinutes(1));
        }

        var page = await ReadJsonAsync(await client.GetAsync("/api/copies?page=2&pageSize=2"));
        var huge = await ReadJsonAsync(await client.GetAsync("/api/copies?pageSize=10000"));

        Assert.Equal(3, page.GetProperty("total").GetInt32());
        Assert.Equal(["Book 1"], page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()));
        Assert.Equal(100, huge.GetProperty("pageSize").GetInt32());
    }
}

/// <summary>
/// docs/SPEC.md 17 and acceptance criterion 12, over HTTP: a second user can neither see nor change the first
/// user's copies or tags through any copy, edition or tag endpoint.
/// </summary>
public class BookIsolationApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    [Fact]
    public async Task Another_library_cannot_see_or_change_a_copy()
    {
        var admin = await AdminClientAsync();
        var member = await AcceptInviteAsync(await InviteAsync(admin, "reader@verso.test"));
        var copy = await BookApiTests.CreateAsync(admin, BookApiTests.NewBook(tags: ["Private tag"]));
        var id = copy.GetProperty("id").GetString();
        var editionId = copy.GetProperty("edition").GetProperty("id").GetString();
        var update = new { version = copy.GetProperty("version").GetUInt32(), copy = new { tags = Array.Empty<string>(), location = "Mine now" } };

        Assert.Equal(HttpStatusCode.NotFound, (await member.GetAsync($"/api/copies/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await member.PutAsJsonAsync($"/api/copies/{id}", update)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await member.DeleteAsync($"/api/copies/{id}")).StatusCode);
        Assert.Equal(0, (await ReadJsonAsync(await member.GetAsync("/api/copies"))).GetProperty("total").GetInt32());
        Assert.Equal(0, (await ReadJsonAsync(await member.GetAsync("/api/tags"))).GetArrayLength());
        var editionUpdate = new { version = copy.GetProperty("edition").GetProperty("version").GetUInt32(), edition = new { title = "Vandalized", authors = new[] { new { name = "X" } } } };
        Assert.Equal(HttpStatusCode.NotFound, (await member.PutAsJsonAsync($"/api/editions/{editionId}", editionUpdate)).StatusCode);

        // The edition is shared, so the member may add their own copy of it, with a tag of the same name.
        var own = await BookApiTests.CreateAsync(member, new { editionId, copy = new { tags = new[] { "Private tag" } } });
        Assert.Equal(1, (await ReadJsonAsync(await member.GetAsync("/api/copies"))).GetProperty("total").GetInt32());
        Assert.Equal(1, (await ReadJsonAsync(await admin.GetAsync("/api/copies"))).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/copies/{own.GetProperty("id").GetString()}")).StatusCode);
        Assert.Equal([2L], await QueryAsync<long>("SELECT count(*) FROM tags"));
    }
}
