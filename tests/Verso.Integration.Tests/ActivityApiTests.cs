using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Verso.Application.Activity;
using Verso.Application.Trash;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// The activity log (docs/SPEC.md 12.9; acceptance criteria 42 and 43), against real Postgres so the
/// transactions and the library filter are the real ones.
/// </summary>
public class ActivityApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private static async Task<JsonElement[]> EntriesAsync(HttpClient admin, string query = "")
    {
        var response = await admin.GetAsync($"/api/admin/activity?pageSize=100{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. (await ReadJsonAsync(response)).GetProperty("items").EnumerateArray()];
    }

    // The tests' fake clock does not move, so entries made in one test share a timestamp and their order is
    // not defined; actions are compared as sets. (Real entries are ordered by time, then by ID.)
    private static string[] Actions(IEnumerable<JsonElement> entries) => [.. entries.Select(e => e.GetProperty("action").GetString()!).Order(StringComparer.Ordinal)];

    private static string[] Sorted(params string[] actions) => [.. actions.Order(StringComparer.Ordinal)];

    private static JsonElement Single(IEnumerable<JsonElement> entries, string action) =>
        entries.Single(e => e.GetProperty("action").GetString() == action);

    private static async Task<JsonElement> AddAsync(HttpClient client, string title = "The Hobbit") =>
        await BookApiTests.CreateAsync(client, BookApiTests.NewBook(title));

    private async Task<string> IdOfUserAsync(string email) =>
        (await QueryAsync<Guid>("SELECT id FROM users WHERE email = $1", email)).Single().ToString();

    [Fact]
    public async Task The_first_admin_is_recorded_at_bootstrap_as_System()
    {
        var admin = await AdminClientAsync();

        var entry = Single(await EntriesAsync(admin), "AdminBootstrapped");

        Assert.Equal(JsonValueKind.Null, entry.GetProperty("userId").ValueKind);
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("userEmail").ValueKind);
        Assert.Equal("User", entry.GetProperty("entityType").GetString());
        Assert.Contains(VersoApiFactory.AdminEmail, entry.GetProperty("summary").GetString());
    }

    [Fact]
    public async Task Adding_editing_trashing_restoring_and_deleting_a_copy_each_write_one_entry_by_the_user()
    {
        var admin = await AdminClientAsync();
        var created = await AddAsync(admin);
        var id = created.GetProperty("id").GetString()!;
        var update = new
        {
            version = created.GetProperty("version").GetUInt32(),
            copy = new { tags = new[] { "Favourites" }, location = "Attic", readingStatus = "Read", personalNotes = "A very private long note." },
        };
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/copies/{id}", update)).StatusCode);
        await admin.DeleteAsync($"/api/copies/{id}");
        await admin.PostAsync($"/api/trash/{id}/restore", null);
        await admin.DeleteAsync($"/api/copies/{id}");
        await admin.DeleteAsync($"/api/trash/{id}");

        var entries = await EntriesAsync(admin, $"&entityId={id}");

        Assert.Equal(
            Sorted("CopyDeletedForever", "CopyTrashed", "CopyRestored", "CopyTrashed", "CopyEdited", "CopyAdded"),
            Actions(entries));
        Assert.All(entries, e => Assert.Equal(VersoApiFactory.AdminEmail, e.GetProperty("userEmail").GetString()));
        Assert.Equal("Added copy 'The Hobbit'", Single(entries, "CopyAdded").GetProperty("summary").GetString());
        Assert.Equal("Deleted copy 'The Hobbit' forever", Single(entries, "CopyDeletedForever").GetProperty("summary").GetString());
    }

    [Fact]
    public async Task An_edit_lists_the_changed_fields_with_values_for_short_ones_and_never_the_text_of_long_ones()
    {
        var admin = await AdminClientAsync();
        var created = await BookApiTests.CreateAsync(admin, BookApiTests.NewBook(isSigned: true, signedNotes: "Signed by a famous hand"));
        var id = created.GetProperty("id").GetString()!;
        var update = new
        {
            version = created.GetProperty("version").GetUInt32(),
            copy = new
            {
                tags = new[] { "Favourites" }, isSigned = true, signedNotes = "A different secret signature note",
                location = "Attic", readingStatus = "Read", personalNotes = "A very private note that must stay out of the log.",
                purchasePrice = new { amount = 12.50m, currency = "USD" }, dateAcquired = "2024-05-01", personalRating = 5,
            },
        };
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/copies/{id}", update)).StatusCode);

        var edit = Single(await EntriesAsync(admin, $"&entityId={id}"), "CopyEdited");

        Assert.Equal("Edited copy 'The Hobbit': Location, Signed notes, Personal notes, Tags", edit.GetProperty("summary").GetString());
        var changes = edit.GetProperty("details").GetProperty("changes").EnumerateArray().ToDictionary(c => c.GetProperty("field").GetString()!);
        Assert.Equal("Study", changes["Location"].GetProperty("old").GetString());
        Assert.Equal("Attic", changes["Location"].GetProperty("new").GetString());
        Assert.Equal("Favourites", changes["Tags"].GetProperty("new").GetString());
        Assert.Equal(JsonValueKind.Null, changes["Personal notes"].GetProperty("new").ValueKind);
        Assert.Equal(JsonValueKind.Null, changes["Signed notes"].GetProperty("old").ValueKind);
        var stored = (await QueryAsync<string>("SELECT summary || coalesce(details::text, '') FROM activity_log")).Aggregate("", (a, b) => a + b);
        Assert.DoesNotContain("private note", stored);
        Assert.DoesNotContain("secret signature", stored);
        Assert.DoesNotContain("famous hand", stored);
    }

    [Fact]
    public async Task A_save_that_changes_nothing_writes_no_edit_entry()
    {
        var admin = await AdminClientAsync();
        var created = await AddAsync(admin);
        var id = created.GetProperty("id").GetString()!;
        var same = new
        {
            version = created.GetProperty("version").GetUInt32(),
            copy = new
            {
                tags = Array.Empty<string>(), isSigned = false, location = "Study", readingStatus = "Read",
                purchasePrice = new { amount = 12.50m, currency = "usd" }, dateAcquired = "2024-05-01", personalRating = 5,
            },
        };
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/copies/{id}", same)).StatusCode);

        Assert.DoesNotContain("CopyEdited", Actions(await EntriesAsync(admin, $"&entityId={id}")));
    }

    [Fact]
    public async Task A_change_that_fails_leaves_no_entry()
    {
        var admin = await AdminClientAsync();
        var created = await AddAsync(admin);
        var id = created.GetProperty("id").GetString()!;
        var before = (await EntriesAsync(admin)).Length;
        var stale = new { version = created.GetProperty("version").GetUInt32() + 99, copy = new { location = "Attic", readingStatus = "Read", tags = Array.Empty<string>() } };

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/copies/{id}", stale)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await admin.PostAsJsonAsync("/api/copies", new { edition = new { title = "" }, copy = new { } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/copies/{Guid.NewGuid()}")).StatusCode);

        Assert.Equal(before, (await EntriesAsync(admin)).Length);
    }

    [Fact]
    public async Task A_bulk_add_writes_one_entry_for_the_whole_batch()
    {
        var admin = await AdminClientAsync();
        var edition = await ReadJsonAsync(await admin.PostAsJsonAsync("/api/editions", new { title = "Dune", authors = new[] { new { name = "Frank Herbert", role = "Author" } } }));
        var items = new[]
        {
            new { editionId = edition.GetProperty("id").GetString(), quantity = 3, copy = new { readingStatus = "Unread" } },
            new { editionId = edition.GetProperty("id").GetString(), quantity = 2, copy = new { readingStatus = "Unread" } },
        };

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync("/api/copies/batch", new { items })).StatusCode);

        var entry = Single(await EntriesAsync(admin), "CopiesAddedInBulk");
        Assert.Equal("Added 5 copies in a bulk add", entry.GetProperty("summary").GetString());
        Assert.Equal(5, entry.GetProperty("details").GetProperty("count").GetInt32());
        Assert.DoesNotContain("CopyAdded", Actions(await EntriesAsync(admin)));
    }

    [Fact]
    public async Task Editions_are_recorded_when_created_edited_and_when_a_cover_is_refreshed()
    {
        var admin = await AdminClientAsync();
        var created = await BookApiTests.CreateAsync(admin, BookApiTests.NewBook("Emma", isbn: "9780141439587"));
        var edition = created.GetProperty("edition");
        var editionId = edition.GetProperty("id").GetString();
        await WaitForCoverAsync(admin, editionId!);
        var update = new
        {
            version = edition.GetProperty("version").GetUInt32(),
            edition = new { title = "Emma (Penguin Classics)", isbn = "9780141439587", authors = new[] { new { name = "Jane Austen", role = "Author" } } },
        };
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/editions/{editionId}", update)).StatusCode);
        await admin.PostAsync($"/api/editions/{editionId}/cover/refresh", null);

        var entries = await EntriesAsync(admin, $"&entityId={editionId}");

        Assert.Equal(Sorted("EditionCoverRefreshed", "EditionEdited", "EditionCreated"), Actions(entries).Where(a => a.StartsWith("Edition", StringComparison.Ordinal)));
        var edit = Single(entries, "EditionEdited");
        Assert.Contains("Title", edit.GetProperty("summary").GetString());
        Assert.Equal("Emma", edit.GetProperty("details").GetProperty("changes")[0].GetProperty("old").GetString());
    }

    [Fact]
    public async Task Exporting_records_the_format_and_row_count_but_not_the_data()
    {
        var admin = await AdminClientAsync();
        await AddAsync(admin);
        await AddAsync(admin, "Dune");

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/export?fileFormat=Csv")).StatusCode);

        var entry = Single(await EntriesAsync(admin), "Exported");
        Assert.Equal("Exported 2 copies as CSV", entry.GetProperty("summary").GetString());
        Assert.Equal("Csv", entry.GetProperty("details").GetProperty("format").GetString());
        Assert.Equal(2, entry.GetProperty("details").GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task Photo_uploads_and_removals_are_recorded()
    {
        var admin = await AdminClientAsync();
        var id = (await AddAsync(admin)).GetProperty("id").GetString()!;
        var file = new ByteArrayContent(Covers.TestImages.Make(200, 300));
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/copies/{id}/cover", new MultipartFormDataContent { { file, "file", "p.jpg" } })).StatusCode);
        await admin.DeleteAsync($"/api/copies/{id}/cover");

        var actions = Actions(await EntriesAsync(admin, $"&entityId={id}"));

        Assert.Equal(Sorted("CopyPhotoRemoved", "CopyPhotoSet", "CopyAdded"), actions);
    }

    [Fact]
    public async Task Signature_image_uploads_replacements_and_removals_are_recorded()
    {
        var admin = await AdminClientAsync();
        var created = await BookApiTests.CreateAsync(admin, BookApiTests.NewBook(isSigned: true, signedNotes: "To Jim"));
        var id = created.GetProperty("id").GetString()!;
        foreach (var _ in new[] { 1, 2 })
        {
            var file = new ByteArrayContent(Covers.TestImages.Make(200, 300));
            file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
            Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/copies/{id}/signature-image", new MultipartFormDataContent { { file, "file", "s.jpg" } })).StatusCode);
        }

        await admin.DeleteAsync($"/api/copies/{id}/signature-image");

        var entries = await EntriesAsync(admin, $"&entityId={id}");
        Assert.Equal(Sorted("CopyAdded", "CopySignatureImageRemoved", "CopySignatureImageSet", "CopySignatureImageSet"), Actions(entries));
        Assert.Equal(
            ["Added the signature image of copy 'The Hobbit'", "Replaced the signature image of copy 'The Hobbit'"],
            entries.Where(e => e.GetProperty("action").GetString() == "CopySignatureImageSet").Select(e => e.GetProperty("summary").GetString()!).Order().ToArray());
    }

    [Fact]
    public async Task Emptying_the_trash_writes_one_entry_with_the_count()
    {
        var admin = await AdminClientAsync();
        foreach (var title in new[] { "A", "B", "C" })
        {
            await admin.DeleteAsync($"/api/copies/{(await AddAsync(admin, title)).GetProperty("id").GetString()}");
        }

        await admin.PostAsync("/api/trash/empty", null);

        var entries = await EntriesAsync(admin);
        Assert.Equal("Emptied the Trash: deleted 3 copies forever", Single(entries, "TrashEmptied").GetProperty("summary").GetString());
        Assert.DoesNotContain("CopyDeletedForever", Actions(entries));
    }

    [Fact]
    public async Task Invitations_roles_and_accounts_are_recorded_without_tokens_or_passwords()
    {
        var admin = await AdminClientAsync();
        var token = await InviteAsync(admin, "reader@verso.test");
        await InviteAsync(admin, "second@verso.test");
        var invitations = (await ReadJsonAsync(await admin.GetAsync("/api/admin/invitations"))).GetProperty("items").EnumerateArray().ToList();
        var secondInvitation = invitations.Single(i => i.GetProperty("email").GetString() == "second@verso.test").GetProperty("id").GetString();
        await admin.DeleteAsync($"/api/admin/invitations/{secondInvitation}");
        await AcceptInviteAsync(token, "reader-secret-password-1");
        var readerId = await IdOfUserAsync("reader@verso.test");
        await admin.PutAsJsonAsync($"/api/admin/users/{readerId}/role", new { role = "Viewer" });
        await admin.PostAsync($"/api/admin/users/{readerId}/disable", null);
        await admin.PostAsync($"/api/admin/users/{readerId}/enable", null);

        var entries = await EntriesAsync(admin);

        Assert.Equal(
            Sorted("UserEnabled", "UserDisabled", "UserRoleChanged", "InvitationAccepted", "InvitationRevoked", "InvitationCreated", "InvitationCreated", "AdminBootstrapped"),
            Actions(entries));
        Assert.Equal("Changed the role of reader@verso.test from Member to Viewer", Single(entries, "UserRoleChanged").GetProperty("summary").GetString());
        var accepted = Single(entries, "InvitationAccepted");
        Assert.Equal("reader@verso.test", accepted.GetProperty("userEmail").GetString());
        Assert.Equal(readerId, accepted.GetProperty("userId").GetString());
        Assert.Equal(VersoApiFactory.AdminEmail, Single(entries, "UserDisabled").GetProperty("userEmail").GetString());
        var stored = (await QueryAsync<string>("SELECT summary || coalesce(details::text, '') FROM activity_log")).Aggregate("", (a, b) => a + b);
        Assert.DoesNotContain(token, stored);
        Assert.DoesNotContain("reader-secret-password-1", stored);
        Assert.DoesNotContain("accept-invite", stored);
    }

    [Fact]
    public async Task Creating_a_library_and_moving_a_user_are_recorded()
    {
        var admin = await AdminClientAsync();
        await AcceptInviteAsync(await InviteAsync(admin, "reader@verso.test"));
        var library = await ReadJsonAsync(await admin.PostAsJsonAsync("/api/admin/libraries", new { name = "Office" }));
        await admin.PutAsJsonAsync($"/api/admin/users/{await IdOfUserAsync("reader@verso.test")}/library", new { libraryId = library.GetProperty("id").GetString() });

        var entries = await EntriesAsync(admin);

        Assert.Equal("Created the library 'Office'", Single(entries, "LibraryCreated").GetProperty("summary").GetString());
        Assert.Equal("Moved reader@verso.test from 'My library' to 'Office'", Single(entries, "UserMovedToLibrary").GetProperty("summary").GetString());
    }

    [Fact]
    public async Task Renaming_a_library_is_recorded_with_the_old_and_new_name_but_a_no_op_is_not()
    {
        var admin = await AdminClientAsync();
        var library = await ReadJsonAsync(await admin.PostAsJsonAsync("/api/admin/libraries", new { name = "Office" }));
        var url = $"/api/admin/libraries/{library.GetProperty("id").GetString()}";
        await admin.PutAsJsonAsync(url, new { name = "Studio" });
        await admin.PutAsJsonAsync(url, new { name = "Studio" });
        await admin.PutAsJsonAsync(url, new { name = "Studio" });

        var renamed = (await EntriesAsync(admin)).Where(e => e.GetProperty("action").GetString() == "LibraryRenamed").ToArray();

        var entry = Assert.Single(renamed);
        Assert.Equal("Renamed the library 'Office' to 'Studio'", entry.GetProperty("summary").GetString());
        Assert.Equal("Library", entry.GetProperty("entityType").GetString());
    }

    [Fact]
    public async Task The_automatic_purge_is_recorded_as_System_with_one_entry_per_library()
    {
        var admin = await AdminClientAsync();
        var id = (await AddAsync(admin)).GetProperty("id").GetString()!;
        await admin.DeleteAsync($"/api/copies/{id}");
        await ExecuteAsync("UPDATE copies SET deleted_at = $1", Time.GetUtcNow().AddDays(-31));

        using (var scope = Factory.Services.CreateScope())
        {
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<PurgeExpiredTrash>().HandleAsync(CancellationToken.None));
        }

        var entry = Single(await EntriesAsync(admin), "TrashPurged");
        Assert.Equal("Purged 1 copy from the Trash", entry.GetProperty("summary").GetString());
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("userId").ValueKind);
        Assert.Equal(JsonValueKind.Null, entry.GetProperty("userEmail").ValueKind);
    }

    [Fact]
    public async Task Deleting_a_library_is_recorded_in_the_admins_library_and_the_deleted_librarys_entries_survive_until_retention()
    {
        var admin = await AdminClientAsync();
        var member = await AcceptInviteAsync(await InviteAsync(admin, "member@verso.test"));
        var library = await ReadJsonAsync(await admin.PostAsJsonAsync("/api/admin/libraries", new { name = "Office" }));
        var id = library.GetProperty("id").GetString()!;
        var memberId = await IdOfUserAsync("member@verso.test");
        var home = (await ReadJsonAsync(await admin.GetAsync("/api/admin/users"))).GetProperty("items").EnumerateArray()
            .Single(u => u.GetProperty("email").GetString() == "member@verso.test").GetProperty("libraryId").GetString();
        // The member works in Office for a while, then everything is cleared out so the library is empty.
        await admin.PutAsJsonAsync($"/api/admin/users/{memberId}/library", new { libraryId = id });
        var bookId = (await ReadJsonAsync(await member.PostAsJsonAsync("/api/copies", new
        {
            edition = new { title = "Passing through", authors = new[] { new { name = "Anon", role = "Author" } }, publicationYear = 2000, format = "Paperback" },
            copy = new { tags = Array.Empty<string>() },
        }))).GetProperty("id").GetString();
        await member.DeleteAsync($"/api/copies/{bookId}");
        await member.DeleteAsync($"/api/trash/{bookId}");
        await admin.PutAsJsonAsync($"/api/admin/users/{memberId}/library", new { libraryId = home });
        var before = (await QueryAsync<long>("SELECT count(*) FROM activity_log WHERE library_id = $1", Guid.Parse(id))).Single();
        Assert.True(before > 0);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/libraries/{id}")).StatusCode);

        var entry = Single(await EntriesAsync(admin), "LibraryDeleted");
        Assert.Equal("Deleted the library 'Office'", entry.GetProperty("summary").GetString());
        Assert.Equal(id, entry.GetProperty("entityId").GetString());
        Assert.Equal([before], await QueryAsync<long>("SELECT count(*) FROM activity_log WHERE library_id = $1", Guid.Parse(id)));

        await ExecuteAsync("UPDATE activity_log SET occurred_at = $1 WHERE library_id = $2", Time.GetUtcNow().AddDays(-366), Guid.Parse(id));
        using (var scope = Factory.Services.CreateScope())
        {
            Assert.Equal((int)before, await scope.ServiceProvider.GetRequiredService<PurgeOldActivity>().HandleAsync(CancellationToken.None));
        }

        Assert.Equal([0L], await QueryAsync<long>("SELECT count(*) FROM activity_log WHERE library_id = $1", Guid.Parse(id)));
        Assert.DoesNotContain(await EntriesAsync(admin), e => e.GetProperty("action").GetString() == "ActivityPurged" && e.GetProperty("entityId").GetString() == id);
    }

    [Fact]
    public async Task The_retention_job_removes_only_old_entries_and_records_itself_as_System()
    {
        var admin = await AdminClientAsync();
        await AddAsync(admin, "Old news");
        await AddAsync(admin, "Fresh");
        await ExecuteAsync(
            "UPDATE activity_log SET occurred_at = $1 WHERE summary = $2", Time.GetUtcNow().AddDays(-366), "Added copy 'Old news'");

        using (var scope = Factory.Services.CreateScope())
        {
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<PurgeOldActivity>().HandleAsync(CancellationToken.None));
        }

        var entries = await EntriesAsync(admin);
        var summaries = entries.Select(e => e.GetProperty("summary").GetString()).ToList();
        Assert.DoesNotContain("Added copy 'Old news'", summaries);
        Assert.Contains("Added copy 'Fresh'", summaries);
        var purge = Single(entries, "ActivityPurged");
        Assert.Equal("Removed 1 activity entry older than 365 days", purge.GetProperty("summary").GetString());
        Assert.Equal(JsonValueKind.Null, purge.GetProperty("userId").ValueKind);
    }

    [Fact]
    public async Task The_page_filters_by_user_system_action_entity_type_and_dates()
    {
        var admin = await AdminClientAsync();
        var token = await InviteAsync(admin, "member@verso.test");
        var member = await AcceptInviteAsync(token);
        await AddAsync(member, "By the member");
        await AddAsync(admin, "By the admin");
        var memberId = await IdOfUserAsync("member@verso.test");

        Assert.Equal(["CopyAdded"], Actions(await EntriesAsync(admin, $"&user={memberId}&action=CopyAdded")));
        Assert.Equal(["AdminBootstrapped"], Actions(await EntriesAsync(admin, "&user=system")));
        Assert.All(await EntriesAsync(admin, "&entityType=Copy"), e => Assert.Equal("Copy", e.GetProperty("entityType").GetString()));
        Assert.Equal(2, (await EntriesAsync(admin, "&action=CopyAdded")).Length);
        var today = Time.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd");
        var yesterday = Time.GetUtcNow().UtcDateTime.AddDays(-1).ToString("yyyy-MM-dd");
        Assert.NotEmpty(await EntriesAsync(admin, $"&from={today}&to={today}"));
        Assert.Empty(await EntriesAsync(admin, $"&to={yesterday}"));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/admin/activity?user=nobody")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync($"/api/admin/activity?from={today}&to={yesterday}")).StatusCode);
    }

    [Fact]
    public async Task A_copy_entry_says_whether_the_copy_is_in_the_library_in_the_trash_or_gone()
    {
        var admin = await AdminClientAsync();
        var kept = (await AddAsync(admin, "Kept")).GetProperty("id").GetString()!;
        var trashed = (await AddAsync(admin, "Trashed")).GetProperty("id").GetString()!;
        var gone = (await AddAsync(admin, "Gone")).GetProperty("id").GetString()!;
        await admin.DeleteAsync($"/api/copies/{trashed}");
        await admin.DeleteAsync($"/api/copies/{gone}");
        await admin.DeleteAsync($"/api/trash/{gone}");

        string? PlaceOf(JsonElement[] entries, string id) =>
            entries.First(e => e.GetProperty("entityId").GetString() == id).GetProperty("copyPlace").GetString();
        var entries = await EntriesAsync(admin, "&entityType=Copy");

        Assert.Equal("InLibrary", PlaceOf(entries, kept));
        Assert.Equal("InTrash", PlaceOf(entries, trashed));
        Assert.Null(PlaceOf(entries, gone));
    }

    [Fact]
    public async Task One_librarys_log_is_never_shown_in_another()
    {
        var admin = await AdminClientAsync();
        await AddAsync(admin, "Private to the first library");
        var otherAdmin = await AcceptInviteInAnotherLibraryAsync(admin, "other@verso.test");
        await admin.PutAsJsonAsync($"/api/admin/users/{await IdOfUserAsync("other@verso.test")}/role", new { role = "Admin" });
        await AddAsync(otherAdmin, "Second library book");

        var theirs = await EntriesAsync(otherAdmin);

        Assert.DoesNotContain(theirs, e => e.GetProperty("summary").GetString()!.Contains("Private to the first library", StringComparison.Ordinal));
        Assert.Contains(theirs, e => e.GetProperty("summary").GetString() == "Added copy 'Second library book'");
        Assert.DoesNotContain(await EntriesAsync(admin), e => e.GetProperty("summary").GetString()!.Contains("Second library book", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    [InlineData("POST")]
    public async Task There_is_no_way_to_edit_or_delete_an_entry_through_the_api(string method)
    {
        var admin = await AdminClientAsync();
        var id = (await EntriesAsync(admin))[0].GetProperty("id").GetString();

        foreach (var path in new[] { "/api/admin/activity", $"/api/admin/activity/{id}" })
        {
            var response = await admin.SendAsync(new HttpRequestMessage(new HttpMethod(method), path) { Content = JsonContent.Create(new { summary = "tampered" }) });

            Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, $"{method} {path} answered {response.StatusCode}");
        }

        Assert.Single(await QueryAsync<string>("SELECT summary FROM activity_log WHERE id = $1", Guid.Parse(id!)));
    }
}
