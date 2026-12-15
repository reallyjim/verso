using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// /api/admin/libraries and moving a user between libraries (docs/SPEC.md 5.1 and 7), against real Postgres
/// so the per-request library check and the library query filter are the real ones.
/// </summary>
public class LibraryApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private const string MemberEmail = "reader@verso.test";

    private static object Book(string title) => new
    {
        edition = new { title, authors = new[] { new { name = "Ursula K. Le Guin", role = "Author" } }, publicationYear = 1990, format = "Paperback" },
        copy = new { tags = Array.Empty<string>() },
    };

    private static async Task<string[]> TitlesAsync(HttpClient client) =>
        [.. (await ReadJsonAsync(await client.GetAsync("/api/copies"))).GetProperty("items").EnumerateArray()
            .Select(c => c.GetProperty("title").GetString()!)];

    private static async Task<string> CreateLibraryAsync(HttpClient admin, string name)
    {
        var response = await admin.PostAsJsonAsync("/api/admin/libraries", new { name });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadJsonAsync(response)).GetProperty("id").GetString()!;
    }

    private static async Task<string> IdOfAsync(HttpClient admin, string email) =>
        (await ReadJsonAsync(await admin.GetAsync("/api/admin/users"))).GetProperty("items").EnumerateArray()
            .Single(u => u.GetProperty("email").GetString() == email).GetProperty("id").GetString()!;

    private static Task<HttpResponseMessage> MoveAsync(HttpClient admin, string userId, string libraryId) =>
        admin.PutAsJsonAsync($"/api/admin/users/{userId}/library", new { libraryId });

    [Fact]
    public async Task Libraries_are_listed_with_their_member_counts()
    {
        var admin = await AdminClientAsync();
        await AcceptInviteAsync(await InviteAsync(admin, MemberEmail));
        await CreateLibraryAsync(admin, "Office");

        var libraries = (await ReadJsonAsync(await admin.GetAsync("/api/admin/libraries"))).EnumerateArray().ToArray();

        Assert.Equal([("My library", 2), ("Office", 0)], libraries.Select(l => (l.GetProperty("name").GetString(), l.GetProperty("members").GetInt32())));
    }

    [Fact]
    public async Task A_library_needs_a_name_that_is_not_taken()
    {
        var admin = await AdminClientAsync();
        await CreateLibraryAsync(admin, "Office");

        var blank = await admin.PostAsJsonAsync("/api/admin/libraries", new { name = " " });
        var duplicate = await admin.PostAsJsonAsync("/api/admin/libraries", new { name = "office" });

        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.True((await ReadJsonAsync(duplicate)).GetProperty("errors").TryGetProperty("name", out _));
    }

    private static Task<HttpResponseMessage> RenameAsync(HttpClient admin, string libraryId, string name) =>
        admin.PutAsJsonAsync($"/api/admin/libraries/{libraryId}", new { name });

    [Fact]
    public async Task An_admin_can_rename_a_library_and_the_new_name_shows_in_both_lists()
    {
        var admin = await AdminClientAsync();
        var member = await AcceptInviteAsync(await InviteAsync(admin, MemberEmail));
        var libraryId = (await ReadJsonAsync(await admin.GetAsync("/api/admin/libraries"))).EnumerateArray().Single().GetProperty("id").GetString()!;

        var response = await RenameAsync(admin, libraryId, "  Family  ");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var renamed = await ReadJsonAsync(response);
        Assert.Equal("Family", renamed.GetProperty("name").GetString());
        Assert.Equal(2, renamed.GetProperty("members").GetInt32());
        var libraries = (await ReadJsonAsync(await admin.GetAsync("/api/admin/libraries"))).EnumerateArray().ToArray();
        Assert.Equal(["Family"], libraries.Select(l => l.GetProperty("name").GetString()));
        var users = (await ReadJsonAsync(await admin.GetAsync("/api/admin/users"))).GetProperty("items").EnumerateArray().ToArray();
        Assert.All(users, u => Assert.Equal("Family", u.GetProperty("libraryName").GetString()));
        // Members stay signed in and keep working.
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync("/api/copies")).StatusCode);
    }

    [Fact]
    public async Task A_rename_needs_a_name_that_is_not_taken_by_another_library()
    {
        var admin = await AdminClientAsync();
        await CreateLibraryAsync(admin, "Office");
        var homeId = (await ReadJsonAsync(await admin.GetAsync("/api/admin/libraries"))).EnumerateArray()
            .Single(l => l.GetProperty("name").GetString() == "My library").GetProperty("id").GetString()!;

        var blank = await RenameAsync(admin, homeId, " ");
        var tooLong = await RenameAsync(admin, homeId, new string('x', 101));
        var duplicate = await RenameAsync(admin, homeId, "OFFICE");
        var sameNameOtherCase = await RenameAsync(admin, homeId, "MY LIBRARY");
        var unchanged = await RenameAsync(admin, homeId, "MY LIBRARY");

        Assert.Equal(HttpStatusCode.BadRequest, blank.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        Assert.True((await ReadJsonAsync(duplicate)).GetProperty("errors").TryGetProperty("name", out _));
        Assert.Equal(HttpStatusCode.OK, sameNameOtherCase.StatusCode);
        Assert.Equal(HttpStatusCode.OK, unchanged.StatusCode);
    }

    [Fact]
    public async Task Renaming_an_unknown_library_is_not_found()
    {
        var admin = await AdminClientAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await RenameAsync(admin, Guid.NewGuid().ToString(), "Family")).StatusCode);
    }

    [Fact]
    public async Task An_invited_user_joins_the_admins_library_and_sees_its_books()
    {
        var admin = await AdminClientAsync();
        await BookApiTests.CreateAsync(admin, Book("Shared book"));

        var member = await AcceptInviteAsync(await InviteAsync(admin, MemberEmail));

        Assert.Equal(["Shared book"], await TitlesAsync(member));
        var users = (await ReadJsonAsync(await admin.GetAsync("/api/admin/users"))).GetProperty("items").EnumerateArray().ToArray();
        Assert.All(users, u => Assert.Equal("My library", u.GetProperty("libraryName").GetString()));
    }

    [Fact]
    public async Task Moving_a_user_takes_effect_on_their_next_request_without_signing_them_out()
    {
        var admin = await AdminClientAsync();
        await BookApiTests.CreateAsync(admin, Book("Home book"));
        var member = await AcceptInviteAsync(await InviteAsync(admin, MemberEmail));
        Assert.Equal(["Home book"], await TitlesAsync(member));
        var office = await CreateLibraryAsync(admin, "Office");

        var moved = await MoveAsync(admin, await IdOfAsync(admin, MemberEmail), office);

        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        Assert.Equal("Office", (await ReadJsonAsync(moved)).GetProperty("libraryName").GetString());
        Assert.Empty(await TitlesAsync(member)); // the old library's books are not visible any more
        await BookApiTests.CreateAsync(member, Book("Office book"));
        Assert.Equal(["Office book"], await TitlesAsync(member));
        Assert.Equal(["Home book"], await TitlesAsync(admin)); // and the admin's library never saw it
    }

    [Fact]
    public async Task A_moved_user_stays_in_the_new_library_when_they_sign_in_again()
    {
        var admin = await AdminClientAsync();
        await AcceptInviteAsync(await InviteAsync(admin, MemberEmail), "member-password-789");
        var office = await CreateLibraryAsync(admin, "Office");
        await MoveAsync(admin, await IdOfAsync(admin, MemberEmail), office);
        var book = await BookApiTests.CreateAsync(await SignedInClientAsync(MemberEmail, "member-password-789"), Book("Office book"));

        Assert.Equal(office, (await QueryAsync<Guid>("SELECT library_id FROM copies WHERE id = $1", Guid.Parse(book.GetProperty("id").GetString()!))).Single().ToString());
    }

    [Fact]
    public async Task Moving_to_the_same_library_or_to_nowhere_is_harmless_or_not_found()
    {
        var admin = await AdminClientAsync();
        await AcceptInviteAsync(await InviteAsync(admin, MemberEmail));
        var id = await IdOfAsync(admin, MemberEmail);
        var home = (await ReadJsonAsync(await admin.GetAsync("/api/admin/libraries"))).EnumerateArray().Single().GetProperty("id").GetString()!;

        Assert.Equal(HttpStatusCode.OK, (await MoveAsync(admin, id, home)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await MoveAsync(admin, id, Guid.NewGuid().ToString())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await MoveAsync(admin, Guid.NewGuid().ToString(), home)).StatusCode);
    }
}
