using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests.Covers;

/// <summary>Covers over HTTP (docs/SPEC.md 10): provider covers from a lookup, and a copy's own photo.</summary>
public class CoverApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private static MultipartFormDataContent Upload(byte[] data, string fileName = "photo.jpg", string contentType = "image/jpeg")
    {
        var file = new ByteArrayContent(data);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { file, "file", fileName } };
    }

    private static string? CoverOf(JsonElement copy) =>
        copy.GetProperty("userCoverImageId").ValueKind == JsonValueKind.Null ? null : copy.GetProperty("userCoverImageId").GetString();

    private async Task<string?> ListedCoverAsync(HttpClient client) =>
        (await ReadJsonAsync(await client.GetAsync("/api/copies"))).GetProperty("items")[0].GetProperty("coverImageId").GetString();

    private string[] StoredFiles() =>
        Directory.Exists(Factory.CoversPath) ? Directory.GetFiles(Factory.CoversPath).Select(f => Path.GetFileName(f)).ToArray() : [];

    private static string EditionIdOf(JsonElement lookup) => lookup.GetProperty("edition").GetProperty("id").GetString()!;

    private async Task<JsonElement> LookupHobbitAsync(HttpClient client) =>
        await ReadJsonAsync(await client.PostAsJsonAsync("/api/lookup/isbn", new { isbn = "9780547928227" }));

    /// <summary>Answers 404 for the Open Library cover requests whose path starts with one of <paramref name="prefixes"/>.</summary>
    private void NoCoverAt(params string[] prefixes) =>
        Factory.BookApis.Respond = request => request.RequestUri!.Host == "covers.openlibrary.org"
            && prefixes.Any(prefix => request.RequestUri.AbsolutePath.StartsWith(prefix, StringComparison.Ordinal))
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : null;

    [Fact]
    public async Task A_lookup_answers_at_once_and_the_cover_arrives_in_the_background()
    {
        var client = await AdminClientAsync();

        var lookup = await LookupHobbitAsync(client);

        Assert.Equal("Found", lookup.GetProperty("outcome").GetString());
        var preview = lookup.GetProperty("edition");
        Assert.Equal("Pending", preview.GetProperty("coverStatus").GetString());
        Assert.Equal(JsonValueKind.Null, preview.GetProperty("coverImageId").ValueKind);

        var edition = await WaitForCoverAsync(client, EditionIdOf(lookup));

        Assert.Equal("Found", edition.GetProperty("coverStatus").GetString());
        Assert.Equal("OpenLibraryCoverId", edition.GetProperty("coverSource").GetString()); // the record's cover ID, step 1
        var coverId = edition.GetProperty("coverImageId").GetString();
        var response = await client.GetAsync($"/api/covers/{coverId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        var cache = response.Headers.CacheControl;
        Assert.True(cache is { Private: true, MaxAge.TotalDays: 365 });
        Assert.Contains(cache.Extensions, e => e.Name == "immutable");
        Assert.Equal([0xFF, 0xD8], (await response.Content.ReadAsByteArrayAsync())[..2]);
        Assert.Equal([$"{Guid.Parse(coverId!):N}.jpg"], StoredFiles()); // stored under the opaque ID, not the ISBN
        // The ISBN steps were never needed: the cover ID answered.
        Assert.Equal(0, Factory.BookApis.CountTo("/b/isbn/9780547928227-L.jpg?default=false"));
        Assert.Equal(1, Factory.BookApis.CountTo("/b/id/12003329-L.jpg?default=false"));

        await BookApiTests.CreateAsync(client, new { editionId = EditionIdOf(lookup), copy = new { tags = Array.Empty<string>() } });
        Assert.Equal(coverId, await ListedCoverAsync(client));
    }

    [Theory]
    [InlineData("OpenLibraryOlid", new[] { "/b/id/" })]
    [InlineData("OpenLibraryIsbn", new[] { "/b/id/", "/b/olid/" })]
    [InlineData("OtherEdition", new[] { "/b/id/12003329", "/b/olid/", "/b/isbn/" })]
    public async Task The_chain_falls_through_to_the_first_step_that_has_a_cover(string expectedSource, string[] missing)
    {
        var client = await AdminClientAsync();
        NoCoverAt(missing);

        var edition = await WaitForCoverAsync(client, EditionIdOf(await LookupHobbitAsync(client)));

        Assert.Equal("Found", edition.GetProperty("coverStatus").GetString());
        Assert.Equal(expectedSource, edition.GetProperty("coverSource").GetString());
    }

    [Fact]
    public async Task The_other_edition_step_takes_the_cover_of_an_edition_in_the_same_language_and_format()
    {
        var client = await AdminClientAsync();
        NoCoverAt("/b/id/12003329", "/b/olid/", "/b/isbn/");

        await WaitForCoverAsync(client, EditionIdOf(await LookupHobbitAsync(client)));

        Assert.Equal(1, Factory.BookApis.CountTo("/works/OL27482W/editions.json?limit=50"));
        Assert.Equal(1, Factory.BookApis.CountTo("/b/id/888-L.jpg?default=false")); // English paperback, not the French 777
        Assert.Equal(0, Factory.BookApis.CountTo("/b/id/777-L.jpg?default=false"));
    }

    [Fact]
    public async Task A_picture_under_100_pixels_is_never_stored_as_a_cover()
    {
        var client = await AdminClientAsync();
        var tiny = TestImages.Make(1, 1, SkiaSharp.SKEncodedImageFormat.Png);
        Factory.BookApis.Respond = request => request.RequestUri!.Host == "covers.openlibrary.org"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(tiny) }
            : null;

        var edition = await WaitForCoverAsync(client, EditionIdOf(await LookupHobbitAsync(client)));

        Assert.Equal("NotFound", edition.GetProperty("coverStatus").GetString());
        Assert.Equal(JsonValueKind.Null, edition.GetProperty("coverImageId").ValueKind);
        Assert.Empty(StoredFiles());
    }

    [Fact]
    public async Task A_book_no_source_has_a_cover_for_is_not_found_and_the_lookup_still_succeeds()
    {
        var client = await AdminClientAsync();
        NoCoverAt("/");

        var lookup = await LookupHobbitAsync(client);
        var edition = await WaitForCoverAsync(client, EditionIdOf(lookup));

        Assert.Equal("Found", lookup.GetProperty("outcome").GetString());
        Assert.Equal("NotFound", edition.GetProperty("coverStatus").GetString());
        Assert.Equal(JsonValueKind.Null, edition.GetProperty("coverImageId").ValueKind);
        Assert.Equal(JsonValueKind.Null, edition.GetProperty("coverSource").ValueKind);
    }

    [Fact]
    public async Task A_manual_book_without_an_isbn_skips_the_chain()
    {
        var client = await AdminClientAsync();

        var copy = await BookApiTests.CreateAsync(client, BookApiTests.NewBook());

        Assert.Equal("NotFound", copy.GetProperty("edition").GetProperty("coverStatus").GetString());
        Assert.Empty(Factory.BookApis.Requests); // no external request at all
    }

    [Fact]
    public async Task A_provider_outage_leaves_the_cover_pending_instead_of_not_found()
    {
        var client = await AdminClientAsync();
        Factory.BookApis.Respond = request => request.RequestUri!.Host == "covers.openlibrary.org"
            ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            : null;

        var lookup = await LookupHobbitAsync(client);
        await Task.Delay(1500); // long enough for the worker to have tried and given up
        var edition = await ReadJsonAsync(await client.GetAsync($"/api/editions/{EditionIdOf(lookup)}"));

        Assert.Equal("Pending", edition.GetProperty("coverStatus").GetString());
    }

    [Fact]
    public async Task Correcting_a_looked_up_edition_is_not_a_conflict_after_the_cover_arrived()
    {
        var client = await AdminClientAsync();
        var lookup = await LookupHobbitAsync(client);
        var versionWhenLoaded = lookup.GetProperty("edition").GetProperty("version").GetUInt32();
        await WaitForCoverAsync(client, EditionIdOf(lookup)); // the worker changes the edition after the user loaded it

        var response = await client.PostAsJsonAsync("/api/copies", new
        {
            editionId = EditionIdOf(lookup),
            editionVersion = versionWhenLoaded,
            edition = new { title = "The Hobbit, corrected", authors = new[] { new { name = "J. R. R. Tolkien" } } },
            copy = new { tags = Array.Empty<string>() },
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task Refreshing_replaces_a_cover_from_another_edition_with_a_better_one_and_deletes_the_old_file()
    {
        var client = await AdminClientAsync();
        NoCoverAt("/b/id/12003329", "/b/olid/", "/b/isbn/");
        var lookup = await LookupHobbitAsync(client);
        var editionId = EditionIdOf(lookup);
        var first = await WaitForCoverAsync(client, editionId);
        Assert.Equal("OtherEdition", first.GetProperty("coverSource").GetString());
        await BookApiTests.CreateAsync(client, new { editionId, copy = new { tags = Array.Empty<string>() } });

        Factory.BookApis.Respond = null; // Open Library has the cover now
        var refresh = await client.PostAsync($"/api/editions/{editionId}/cover/refresh", content: null);

        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
        Assert.Equal("Pending", (await ReadJsonAsync(refresh)).GetProperty("coverStatus").GetString());
        var second = await WaitForCoverAsync(client, editionId);
        Assert.Equal("OpenLibraryCoverId", second.GetProperty("coverSource").GetString());
        Assert.NotEqual(first.GetProperty("coverImageId").GetString(), second.GetProperty("coverImageId").GetString());
        Assert.Single(StoredFiles());
    }

    [Fact]
    public async Task Refreshing_with_nothing_better_keeps_the_current_cover()
    {
        var client = await AdminClientAsync();
        NoCoverAt("/b/id/12003329", "/b/olid/", "/b/isbn/");
        var editionId = EditionIdOf(await LookupHobbitAsync(client));
        var first = await WaitForCoverAsync(client, editionId);
        await BookApiTests.CreateAsync(client, new { editionId, copy = new { tags = Array.Empty<string>() } });

        await client.PostAsync($"/api/editions/{editionId}/cover/refresh", content: null);
        var second = await WaitForCoverAsync(client, editionId);

        Assert.Equal("Found", second.GetProperty("coverStatus").GetString());
        Assert.Equal(first.GetProperty("coverImageId").GetString(), second.GetProperty("coverImageId").GetString());
        Assert.Single(StoredFiles());
    }

    [Fact]
    public async Task Find_missing_queues_books_not_found_more_than_7_days_ago_and_nothing_with_a_cover()
    {
        var client = await AdminClientAsync();
        NoCoverAt("/");
        var missing = EditionIdOf(await LookupHobbitAsync(client));
        await WaitForCoverAsync(client, missing);
        await BookApiTests.CreateAsync(client, new { editionId = missing, copy = new { tags = Array.Empty<string>() } });
        Factory.BookApis.Respond = null;

        var tooSoonResponse = await client.PostAsync("/api/covers/find-missing", content: null);
        Assert.True(tooSoonResponse.IsSuccessStatusCode, await tooSoonResponse.Content.ReadAsStringAsync());
        var tooSoon = await ReadJsonAsync(tooSoonResponse);
        // Moving the clock would also end the signed-in session, so age the lookup in the database instead.
        await ExecuteAsync("UPDATE editions SET cover_checked_at = cover_checked_at - interval '8 days'");
        var due = await ReadJsonAsync(await client.PostAsync("/api/covers/find-missing", content: null));

        Assert.Equal(0, tooSoon.GetProperty("queued").GetInt32());
        Assert.Equal(1, due.GetProperty("queued").GetInt32());
        Assert.Equal("Found", (await WaitForCoverAsync(client, missing)).GetProperty("coverStatus").GetString());
        var again = await ReadJsonAsync(await client.PostAsync("/api/covers/find-missing", content: null));
        Assert.Equal(0, again.GetProperty("queued").GetInt32()); // it has a cover now
    }

    [Fact]
    public async Task Refresh_and_find_missing_need_sign_in_the_antiforgery_header_and_a_copy_of_the_edition()
    {
        var admin = await AdminClientAsync();
        var editionId = EditionIdOf(await LookupHobbitAsync(admin));
        await WaitForCoverAsync(admin, editionId);
        var member = await AcceptInviteAsync(await InviteAsync(admin, "reader@verso.test"));
        var anonymous = await AnonymousClientAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsync($"/api/editions/{editionId}/cover/refresh", content: null)).StatusCode); // no copy yet
        await BookApiTests.CreateAsync(admin, new { editionId, copy = new { tags = Array.Empty<string>() } });
        Assert.Equal(HttpStatusCode.NotFound, (await member.PostAsync($"/api/editions/{editionId}/cover/refresh", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync($"/api/editions/{editionId}/cover/refresh", content: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/covers/find-missing", content: null)).StatusCode);

        foreach (var path in new[] { $"/api/editions/{editionId}/cover/refresh", "/api/covers/find-missing" })
        {
            using var forged = new HttpRequestMessage(HttpMethod.Post, path);
            forged.Headers.Add("X-XSRF-TOKEN", "forged");
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.SendAsync(forged)).StatusCode);
        }
    }

    [Fact]
    public async Task The_library_list_says_what_cover_each_card_shows()
    {
        var client = await AdminClientAsync();
        NoCoverAt("/b/id/12003329", "/b/olid/", "/b/isbn/");
        var editionId = EditionIdOf(await LookupHobbitAsync(client));
        await WaitForCoverAsync(client, editionId);
        var copy = await BookApiTests.CreateAsync(client, new { editionId, copy = new { tags = Array.Empty<string>() } });

        var card = (await ReadJsonAsync(await client.GetAsync("/api/copies"))).GetProperty("items")[0];
        Assert.Equal(("Found", "OtherEdition"), (card.GetProperty("coverStatus").GetString(), card.GetProperty("coverSource").GetString()));

        // A photo of the copy replaces the cover on its card, so the card's status is Found with no source.
        await client.PostAsync($"/api/copies/{copy.GetProperty("id").GetString()}/cover", Upload(TestImages.Make(200, 300)));
        card = (await ReadJsonAsync(await client.GetAsync("/api/copies"))).GetProperty("items")[0];
        Assert.Equal("Found", card.GetProperty("coverStatus").GetString());
        Assert.Equal(JsonValueKind.Null, card.GetProperty("coverSource").ValueKind);
    }

    [Fact]
    public async Task A_users_photo_replaces_the_cover_until_removed_and_is_deleted_with_the_copy()
    {
        var client = await AdminClientAsync();
        var copy = await BookApiTests.CreateAsync(client, BookApiTests.NewBook());
        var id = copy.GetProperty("id").GetString();

        var first = await client.PostAsync($"/api/copies/{id}/cover", Upload(TestImages.WithExif(TestImages.Make(400, 600), 1)));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstPhoto = CoverOf(await ReadJsonAsync(first));
        Assert.NotNull(firstPhoto);
        Assert.Equal(firstPhoto, await ListedCoverAsync(client));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/covers/{firstPhoto}")).StatusCode);

        // A PNG replaces it; the old file is deleted.
        var second = await client.PostAsync($"/api/copies/{id}/cover",
            Upload(TestImages.Make(300, 300, SkiaSharp.SKEncodedImageFormat.Png), "photo.png", "image/png"));
        var secondPhoto = CoverOf(await ReadJsonAsync(second));
        Assert.NotEqual(firstPhoto, secondPhoto);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/covers/{firstPhoto}")).StatusCode);
        Assert.Single(StoredFiles());

        var removed = await client.DeleteAsync($"/api/copies/{id}/cover");
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Null(CoverOf(await ReadJsonAsync(removed)));
        Assert.Null(await ListedCoverAsync(client));
        Assert.Empty(StoredFiles());

        await client.PostAsync($"/api/copies/{id}/cover", Upload(TestImages.Make(100, 100)));
        Assert.Single(StoredFiles());
        // Deleting only moves the copy to the Trash, so its photo is kept until the copy is deleted for good.
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/copies/{id}")).StatusCode);
        Assert.Single(StoredFiles());
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/trash/{id}")).StatusCode);
        Assert.Empty(StoredFiles());
    }

    [Fact]
    public async Task Uploads_are_checked_by_content_and_size()
    {
        var client = await AdminClientAsync();
        var id = (await BookApiTests.CreateAsync(client, BookApiTests.NewBook())).GetProperty("id").GetString();

        // A text file named like a picture.
        var fake = await client.PostAsync($"/api/copies/{id}/cover", Upload("<script>alert(1)</script>"u8.ToArray()));
        Assert.Equal(HttpStatusCode.BadRequest, fake.StatusCode);
        Assert.True((await ReadJsonAsync(fake)).GetProperty("errors").TryGetProperty("file", out _));

        var tooLarge = await client.PostAsync($"/api/copies/{id}/cover", Upload(new byte[6 * 1024 * 1024]));
        Assert.True(tooLarge.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge);

        Assert.Empty(StoredFiles());
    }

    [Fact]
    public async Task Covers_need_sign_in_the_antiforgery_header_and_the_copys_own_library()
    {
        var admin = await AdminClientAsync();
        var id = (await BookApiTests.CreateAsync(admin, BookApiTests.NewBook())).GetProperty("id").GetString();
        var member = await AcceptInviteAsync(await InviteAsync(admin, "reader@verso.test"));

        Assert.Equal(HttpStatusCode.NotFound, (await member.PostAsync($"/api/copies/{id}/cover", Upload(TestImages.Make(50, 50)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await member.DeleteAsync($"/api/copies/{id}/cover")).StatusCode);

        using var forged = new HttpRequestMessage(HttpMethod.Post, $"/api/copies/{id}/cover") { Content = Upload(TestImages.Make(50, 50)) };
        forged.Headers.Add("X-XSRF-TOKEN", "forged");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.SendAsync(forged)).StatusCode);
        Assert.Empty(StoredFiles());

        var anonymous = await AnonymousClientAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync($"/api/covers/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/covers/{Guid.NewGuid()}")).StatusCode);
    }
}
