using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>/api/admin/tags (docs/SPEC.md 12.10): list, rename, merge and delete the library's tags, against real Postgres.</summary>
public class AdminTagApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private static async Task<string> AddBookAsync(HttpClient client, string title, params string[] tags) =>
        (await BookApiTests.CreateAsync(client, BookApiTests.NewBook(title, tags: tags))).GetProperty("id").GetString()!;

    private static async Task<JsonElement> BookAsync(HttpClient client, string id) =>
        await ReadJsonAsync(await client.GetAsync($"/api/copies/{id}"));

    private static async Task<string[]> TagsOfAsync(HttpClient client, string id) =>
        [.. (await BookAsync(client, id)).GetProperty("tags").EnumerateArray().Select(t => t.GetString()!)];

    private static async Task<JsonElement[]> ListAsync(HttpClient admin) =>
        [.. (await ReadJsonAsync(await admin.GetAsync("/api/admin/tags"))).EnumerateArray()];

    private static async Task<string> IdOfAsync(HttpClient admin, string name) =>
        (await ListAsync(admin)).Single(t => t.GetProperty("name").GetString() == name).GetProperty("id").GetString()!;

    private static Task<HttpResponseMessage> RenameAsync(HttpClient admin, string id, string name) =>
        admin.PutAsJsonAsync($"/api/admin/tags/{id}", new { name });

    private static Task<HttpResponseMessage> MergeAsync(HttpClient admin, string id, string targetId) =>
        admin.PostAsJsonAsync($"/api/admin/tags/{id}/merge", new { targetId });

    [Fact]
    public async Task Tags_are_listed_alphabetically_with_the_number_of_books_the_Trash_not_counted()
    {
        var admin = await AdminClientAsync();
        await AddBookAsync(admin, "Dune", "Sci-Fi", "Classics");
        await AddBookAsync(admin, "Emma", "Classics");
        var gone = await AddBookAsync(admin, "Gone", "Classics", "Unused");
        await admin.DeleteAsync($"/api/copies/{gone}");

        var tags = await ListAsync(admin);

        Assert.Equal(
            [("Classics", 2), ("Sci-Fi", 1), ("Unused", 0)],
            tags.Select(t => (t.GetProperty("name").GetString(), t.GetProperty("books").GetInt32())));
    }

    [Fact]
    public async Task Renaming_a_tag_changes_it_on_every_book_and_a_case_only_change_is_allowed()
    {
        var admin = await AdminClientAsync();
        var dune = await AddBookAsync(admin, "Dune", "scifi");
        var emma = await AddBookAsync(admin, "Emma", "scifi", "Classics");

        var renamed = await RenameAsync(admin, await IdOfAsync(admin, "scifi"), "  Science   Fiction ");

        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var summary = await ReadJsonAsync(renamed);
        Assert.Equal(("Science Fiction", 2), (summary.GetProperty("name").GetString(), summary.GetProperty("books").GetInt32()));
        Assert.Equal(["Science Fiction"], await TagsOfAsync(admin, dune));
        Assert.Equal(["Classics", "Science Fiction"], await TagsOfAsync(admin, emma));
        Assert.Contains("Science Fiction", (await ReadJsonAsync(await admin.GetAsync("/api/tags"))).EnumerateArray().Select(t => t.GetString()));

        var id = await IdOfAsync(admin, "Classics");
        Assert.Equal(HttpStatusCode.OK, (await RenameAsync(admin, id, "CLASSICS")).StatusCode);
        Assert.Equal(["CLASSICS", "Science Fiction"], await TagsOfAsync(admin, emma));
    }

    [Fact]
    public async Task A_rename_needs_a_name_another_tag_does_not_have()
    {
        var admin = await AdminClientAsync();
        await AddBookAsync(admin, "Dune", "Sci-Fi", "Fantasy");
        var id = await IdOfAsync(admin, "Fantasy");

        var taken = await RenameAsync(admin, id, " sci-fi ");
        var blank = await RenameAsync(admin, id, " ");
        var tooLong = await RenameAsync(admin, id, new string('x', 51));
        var same = await RenameAsync(admin, id, "Fantasy");

        Assert.Equal(HttpStatusCode.BadRequest, taken.StatusCode);
        Assert.True((await ReadJsonAsync(taken)).GetProperty("errors").TryGetProperty("name", out _));
        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.OK, same.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await RenameAsync(admin, Guid.NewGuid().ToString(), "Anything")).StatusCode);
    }

    [Fact]
    public async Task Merging_moves_the_books_keeps_one_tag_on_a_book_that_had_both_and_removes_the_source()
    {
        var admin = await AdminClientAsync();
        var onlySource = await AddBookAsync(admin, "Dune", "scifi");
        var both = await AddBookAsync(admin, "Emma", "scifi", "Sci-Fi");
        var trashed = await AddBookAsync(admin, "Old", "scifi");
        await admin.DeleteAsync($"/api/copies/{trashed}");
        var sourceId = await IdOfAsync(admin, "scifi");
        var targetId = await IdOfAsync(admin, "Sci-Fi");
        var versionBefore = (await BookAsync(admin, onlySource)).GetProperty("version").GetUInt32();

        var response = await MergeAsync(admin, sourceId, targetId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var left = await ReadJsonAsync(response);
        Assert.Equal(("Sci-Fi", 2), (left.GetProperty("name").GetString(), left.GetProperty("books").GetInt32()));
        Assert.Equal(["Sci-Fi"], await TagsOfAsync(admin, onlySource));
        Assert.Equal(["Sci-Fi"], await TagsOfAsync(admin, both));
        Assert.Equal(["Sci-Fi"], (await ListAsync(admin)).Select(t => t.GetProperty("name").GetString()!));
        // The book in the Trash was moved too.
        await admin.PostAsync($"/api/trash/{trashed}/restore", null);
        Assert.Equal(["Sci-Fi"], await TagsOfAsync(admin, trashed));
        // A book that changed has a new version, so a form opened before the merge is refused as stale.
        Assert.NotEqual(versionBefore, (await BookAsync(admin, onlySource)).GetProperty("version").GetUInt32());
        var stale = await admin.PutAsJsonAsync($"/api/copies/{onlySource}", new { version = versionBefore, copy = new { tags = new[] { "scifi" } } });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
    }

    [Fact]
    public async Task A_merge_needs_two_different_tags_of_this_library()
    {
        var admin = await AdminClientAsync();
        await AddBookAsync(admin, "Dune", "Sci-Fi");
        var id = await IdOfAsync(admin, "Sci-Fi");

        var itself = await MergeAsync(admin, id, id);
        var unknownTarget = await MergeAsync(admin, id, Guid.NewGuid().ToString());
        var unknownSource = await MergeAsync(admin, Guid.NewGuid().ToString(), id);

        Assert.Equal(HttpStatusCode.BadRequest, itself.StatusCode);
        Assert.True((await ReadJsonAsync(itself)).GetProperty("errors").TryGetProperty("targetId", out _));
        Assert.Equal(HttpStatusCode.BadRequest, unknownTarget.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownSource.StatusCode);
        Assert.Equal(["Sci-Fi"], (await ListAsync(admin)).Select(t => t.GetProperty("name").GetString()!));
    }

    [Fact]
    public async Task Deleting_a_tag_takes_it_off_every_book_and_leaves_the_books()
    {
        var admin = await AdminClientAsync();
        var dune = await AddBookAsync(admin, "Dune", "Sci-Fi", "Classics");
        var trashed = await AddBookAsync(admin, "Old", "Sci-Fi");
        await admin.DeleteAsync($"/api/copies/{trashed}");
        var id = await IdOfAsync(admin, "Sci-Fi");
        var versionBefore = (await BookAsync(admin, dune)).GetProperty("version").GetUInt32();

        var response = await admin.DeleteAsync($"/api/admin/tags/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(["Classics"], await TagsOfAsync(admin, dune));
        Assert.Equal(["Classics"], (await ListAsync(admin)).Select(t => t.GetProperty("name").GetString()!));
        Assert.NotEqual(versionBefore, (await BookAsync(admin, dune)).GetProperty("version").GetUInt32());
        await admin.PostAsync($"/api/trash/{trashed}/restore", null);
        Assert.Empty(await TagsOfAsync(admin, trashed));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/admin/tags/{id}")).StatusCode);
        // The name is free again: a book can use it and it becomes a new tag.
        await AddBookAsync(admin, "New", "Sci-Fi");
        Assert.Contains("Sci-Fi", (await ListAsync(admin)).Select(t => t.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task Another_librarys_tags_are_not_listed_and_cannot_be_changed()
    {
        var admin = await AdminClientAsync();
        await AddBookAsync(admin, "Mine", "Mine");
        var other = await AcceptInviteInAnotherLibraryAsync(admin, "reader@verso.test");
        await AddBookAsync(other, "Theirs", "Secret");
        var secretId = (await QueryAsync<Guid>("SELECT id FROM tags WHERE name = 'Secret'")).Single().ToString();
        var mineId = await IdOfAsync(admin, "Mine");

        Assert.Equal(["Mine"], (await ListAsync(admin)).Select(t => t.GetProperty("name").GetString()!));
        Assert.Equal(HttpStatusCode.NotFound, (await RenameAsync(admin, secretId, "Public")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await MergeAsync(admin, secretId, mineId)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await MergeAsync(admin, mineId, secretId)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/admin/tags/{secretId}")).StatusCode);
        Assert.Equal([1L], await QueryAsync<long>("SELECT count(*) FROM copy_tags ct JOIN tags t ON t.id = ct.tag_id WHERE t.name = 'Secret'"));
    }

    [Fact]
    public async Task Tag_changes_are_recorded_and_a_rename_to_the_same_name_is_not()
    {
        var admin = await AdminClientAsync();
        await AddBookAsync(admin, "Dune", "scifi", "Sci-Fi", "Old");
        await AddBookAsync(admin, "Emma", "scifi");
        await RenameAsync(admin, await IdOfAsync(admin, "Old"), "Older");
        await RenameAsync(admin, await IdOfAsync(admin, "Older"), "Older");
        await MergeAsync(admin, await IdOfAsync(admin, "scifi"), await IdOfAsync(admin, "Sci-Fi"));
        await admin.DeleteAsync($"/api/admin/tags/{await IdOfAsync(admin, "Older")}");

        var entries = (await ReadJsonAsync(await admin.GetAsync("/api/admin/activity?pageSize=100&entityType=Tag"))).GetProperty("items")
            .EnumerateArray().ToDictionary(e => e.GetProperty("action").GetString()!, e => e.GetProperty("summary").GetString());

        Assert.Equal(3, entries.Count);
        Assert.Equal("Renamed the tag 'Old' to 'Older'", entries["TagRenamed"]);
        Assert.Equal("Merged the tag 'scifi' into 'Sci-Fi' (2 books)", entries["TagsMerged"]);
        Assert.Equal("Deleted the tag 'Older' (from 1 book)", entries["TagDeleted"]);
    }
}
