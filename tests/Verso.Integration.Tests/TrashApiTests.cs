using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Verso.Application.Libraries;
using Verso.Application.Trash;
using Verso.Domain.Libraries;
using Verso.Infrastructure.Persistence;
using Verso.Integration.Tests.Covers;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// Trash and undo (docs/SPEC.md 12.8; acceptance criteria 39 and 40), against real Postgres so the query
/// filters are the real ones.
/// </summary>
public class TrashApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private static async Task<string> AddAsync(HttpClient client, string title = "The Hobbit", string[]? tags = null)
    {
        var copy = await BookApiTests.CreateAsync(client, BookApiTests.NewBook(title, tags: tags, isSigned: true, signedNotes: "To Jim"));
        return copy.GetProperty("id").GetString()!;
    }

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient client, string id) => client.DeleteAsync($"/api/copies/{id}");

    private static async Task<JsonElement> TrashAsync(HttpClient client, string query = "")
    {
        var response = await client.GetAsync($"/api/trash{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJsonAsync(response);
    }

    private static async Task<int> TotalAsync(HttpClient client, string path) =>
        (await ReadJsonAsync(await client.GetAsync(path))).GetProperty("total").GetInt32();

    private string[] StoredFiles() =>
        Directory.Exists(Factory.CoversPath) ? Directory.GetFiles(Factory.CoversPath) : [];

    private static MultipartFormDataContent Photo()
    {
        var file = new ByteArrayContent(TestImages.Make(200, 300));
        file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return new MultipartFormDataContent { { file, "file", "photo.jpg" } };
    }

    [Fact]
    public async Task Deleting_moves_the_copy_to_the_trash_and_removes_nothing()
    {
        var client = await AdminClientAsync();
        var id = await AddAsync(client);

        Assert.Equal(HttpStatusCode.NoContent, (await DeleteAsync(client, id)).StatusCode);

        var deletedAt = Assert.Single(await QueryAsync<DateTimeOffset>("SELECT deleted_at FROM copies WHERE id = $1", Guid.Parse(id)));
        Assert.Equal(Time.GetUtcNow(), deletedAt, TimeSpan.FromMilliseconds(1));
        Assert.Single(await QueryAsync<Guid>("SELECT deleted_by_user_id FROM copies WHERE id = $1", Guid.Parse(id)));
        Assert.Equal([1L], await QueryAsync<long>("SELECT count(*) FROM editions"));
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync(client, id)).StatusCode); // already in the Trash
    }

    [Fact]
    public async Task A_trashed_copy_disappears_from_the_list_search_facets_summary_and_export()
    {
        var client = await AdminClientAsync();
        var gone = await AddAsync(client, "The Hobbit", ["Fantasy"]);
        await AddAsync(client, "Dune");

        await DeleteAsync(client, gone);

        Assert.Equal(1, await TotalAsync(client, "/api/copies"));
        Assert.Equal(0, await TotalAsync(client, "/api/copies?q=hobbit"));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/copies/{gone}")).StatusCode);
        var facets = await ReadJsonAsync(await client.GetAsync("/api/facets"));
        Assert.DoesNotContain("Fantasy", facets.GetProperty("tags").EnumerateArray().Select(t => t.GetProperty("value").GetString()));
        var summary = await ReadJsonAsync(await client.GetAsync("/api/summary"));
        Assert.Equal(1, summary.GetProperty("totalCopies").GetInt32());
        Assert.Equal(1, summary.GetProperty("signed").GetProperty("count").GetInt32());
        var export = await ReadJsonAsync(await client.GetAsync("/api/export"));
        Assert.Equal(["Dune"], export.GetProperty("copies").EnumerateArray().Select(c => c.GetProperty("edition").GetProperty("title").GetString()));
    }

    [Fact]
    public async Task A_trashed_copy_cannot_be_edited_or_given_a_photo()
    {
        var client = await AdminClientAsync();
        var id = await AddAsync(client);
        await DeleteAsync(client, id);

        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/copies/{id}/cover", Photo())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await client.PutAsJsonAsync($"/api/copies/{id}", new { version = 1, copy = new { tags = Array.Empty<string>() } })).StatusCode);
    }

    [Fact]
    public async Task The_trash_lists_newest_first_with_who_deleted_it_when_and_the_days_left()
    {
        var client = await AdminClientAsync();
        var older = await AddAsync(client, "Dune");
        var newer = await AddAsync(client, "The Hobbit");
        await DeleteAsync(client, older);
        Time.Advance(TimeSpan.FromDays(2));
        await DeleteAsync(client, newer);
        Time.Advance(TimeSpan.FromHours(1));

        var trash = await TrashAsync(client);

        var items = trash.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["The Hobbit", "Dune"], items.Select(i => i.GetProperty("title").GetString()));
        Assert.Equal(2, trash.GetProperty("total").GetInt32());
        Assert.Equal("J. R. R. Tolkien", items[0].GetProperty("author").GetString());
        Assert.Equal(VersoApiFactory.AdminEmail, items[0].GetProperty("deletedByEmail").GetString());
        Assert.Equal(newer, items[0].GetProperty("copyId").GetString());
        Assert.Equal(30, items[0].GetProperty("daysLeft").GetInt32()); // 29 days and 23 hours, rounded up
        Assert.Equal(28, items[1].GetProperty("daysLeft").GetInt32()); // 27 days and 23 hours
    }

    [Fact]
    public async Task The_trash_is_paged()
    {
        var client = await AdminClientAsync();
        foreach (var title in new[] { "A", "B", "C" })
        {
            await DeleteAsync(client, await AddAsync(client, title));
            Time.Advance(TimeSpan.FromMinutes(1));
        }

        var second = await TrashAsync(client, "?page=2&pageSize=2");

        Assert.Equal(3, second.GetProperty("total").GetInt32());
        Assert.Equal(["A"], second.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()));
    }

    [Fact]
    public async Task Restoring_returns_the_copy_exactly_as_it_was_and_a_second_restore_is_404()
    {
        var client = await AdminClientAsync();
        var id = await AddAsync(client, "The Hobbit", ["Fantasy", "Classics"]);
        var photo = (await ReadJsonAsync(await client.PostAsync($"/api/copies/{id}/cover", Photo()))).GetProperty("userCoverImageId").GetString();
        var before = await ReadJsonAsync(await client.GetAsync($"/api/copies/{id}"));
        await DeleteAsync(client, id);

        var restored = await client.PostAsync($"/api/trash/{id}/restore", content: null);

        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        var after = await ReadJsonAsync(await client.GetAsync($"/api/copies/{id}"));
        Assert.Equal(photo, after.GetProperty("userCoverImageId").GetString());
        Assert.Equal(["Classics", "Fantasy"], after.GetProperty("tags").EnumerateArray().Select(t => t.GetString()).Order());
        Assert.Equal("To Jim", after.GetProperty("signedNotes").GetString());
        Assert.Equal(before.GetProperty("personalRating").GetInt32(), after.GetProperty("personalRating").GetInt32());
        Assert.Equal(before.GetProperty("edition").GetProperty("id").GetString(), after.GetProperty("edition").GetProperty("id").GetString());
        Assert.Equal(1, await TotalAsync(client, "/api/copies"));
        Assert.Equal(0, (await TrashAsync(client)).GetProperty("total").GetInt32());
        Assert.Single(StoredFiles());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/trash/{id}/restore", content: null)).StatusCode);
    }

    [Fact]
    public async Task Delete_forever_removes_the_copy_its_tag_links_and_photo_but_keeps_the_edition()
    {
        var client = await AdminClientAsync();
        var id = await AddAsync(client, tags: ["Fantasy"]);
        await client.PostAsync($"/api/copies/{id}/cover", Photo());
        await DeleteAsync(client, id);
        Assert.Single(StoredFiles());

        var response = await client.DeleteAsync($"/api/trash/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal([0L], await QueryAsync<long>("SELECT count(*) FROM copies"));
        Assert.Equal([0L], await QueryAsync<long>("SELECT count(*) FROM copy_tags"));
        Assert.Equal([1L], await QueryAsync<long>("SELECT count(*) FROM editions"));
        Assert.Empty(StoredFiles());
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/trash/{id}")).StatusCode);
    }

    [Fact]
    public async Task Delete_forever_only_works_on_a_copy_that_is_in_the_trash()
    {
        var client = await AdminClientAsync();
        var id = await AddAsync(client);

        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/trash/{id}")).StatusCode);
        Assert.Equal(1, await TotalAsync(client, "/api/copies"));
    }

    [Fact]
    public async Task Emptying_the_trash_removes_every_trashed_copy_and_photo_and_leaves_the_library_alone()
    {
        var client = await AdminClientAsync();
        var kept = await AddAsync(client, "Dune");
        foreach (var title in new[] { "A", "B" })
        {
            var id = await AddAsync(client, title);
            await client.PostAsync($"/api/copies/{id}/cover", Photo());
            await DeleteAsync(client, id);
        }

        var response = await client.PostAsync("/api/trash/empty", content: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, (await ReadJsonAsync(response)).GetProperty("deleted").GetInt32());
        Assert.Equal([1L], await QueryAsync<long>("SELECT count(*) FROM copies"));
        Assert.Equal(kept, (await ReadJsonAsync(await client.GetAsync("/api/copies"))).GetProperty("items")[0].GetProperty("id").GetString());
        Assert.Empty(StoredFiles());
        Assert.Equal(0, (await ReadJsonAsync(await client.PostAsync("/api/trash/empty", content: null))).GetProperty("deleted").GetInt32());
    }

    [Fact]
    public async Task The_purge_removes_only_copies_trashed_longer_ago_than_the_retention_period_and_their_photos()
    {
        var client = await AdminClientAsync();
        var old = await AddAsync(client, "Old");
        var recent = await AddAsync(client, "Recent");
        var inLibrary = await AddAsync(client, "In the library");
        await client.PostAsync($"/api/copies/{old}/cover", Photo());
        await DeleteAsync(client, old);
        await DeleteAsync(client, recent);
        // Make "Old" 31 days old (the default retention is 30) and "Recent" 29.
        await ExecuteAsync("UPDATE copies SET deleted_at = $1 WHERE id = $2", Time.GetUtcNow().AddDays(-31), Guid.Parse(old));
        await ExecuteAsync("UPDATE copies SET deleted_at = $1 WHERE id = $2", Time.GetUtcNow().AddDays(-29), Guid.Parse(recent));

        int purged;
        using (var scope = Factory.Services.CreateScope())
        {
            purged = await scope.ServiceProvider.GetRequiredService<PurgeExpiredTrash>().HandleAsync(CancellationToken.None);
        }

        Assert.Equal(1, purged);
        Assert.Equal(["Recent"], (await TrashAsync(client)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()));
        Assert.Equal([2L], await QueryAsync<long>("SELECT count(*) FROM copies"));
        Assert.Equal(inLibrary, (await ReadJsonAsync(await client.GetAsync("/api/copies"))).GetProperty("items")[0].GetProperty("id").GetString());
        Assert.Empty(StoredFiles());
    }

    [Fact]
    public async Task Another_librarys_trash_is_never_listed_restored_or_emptied()
    {
        var client = await AdminClientAsync();
        var edition = Seed.Edition("Not mine", "Someone Else");
        var (other, owner) = Seed.Library("Other library");
        var theirs = Copy.Create(other.Id, edition.Id, new CopyDetails(), Seed.Now);
        theirs.MoveToTrash(owner.Id, Seed.Now);
        var options = new DbContextOptionsBuilder<VersoDbContext>();
        PersistenceRegistration.Configure(options, ConnectionString);
        await using (var db = new VersoDbContext(options.Options, new FixedCurrentLibrary(null)))
        {
            db.AddRange(owner, edition, other, theirs);
            await db.SaveChangesAsync();
        }

        Assert.Equal(0, (await TrashAsync(client)).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/trash/{theirs.Id}/restore", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"/api/trash/{theirs.Id}")).StatusCode);
        Assert.Equal(0, (await ReadJsonAsync(await client.PostAsync("/api/trash/empty", content: null))).GetProperty("deleted").GetInt32());
        Assert.Equal([1L], await QueryAsync<long>("SELECT count(*) FROM copies"));
    }

    [Fact]
    public async Task A_trashed_copy_does_not_count_as_owned_so_adding_the_edition_again_is_fine()
    {
        var client = await AdminClientAsync();
        var id = await AddAsync(client);
        await DeleteAsync(client, id);

        var again = await BookApiTests.CreateAsync(client, BookApiTests.NewBook());

        Assert.NotEqual(id, again.GetProperty("id").GetString());
        Assert.Equal(1, await TotalAsync(client, "/api/copies"));
    }
}
