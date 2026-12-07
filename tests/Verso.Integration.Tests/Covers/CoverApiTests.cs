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

    [Fact]
    public async Task A_lookup_stores_the_providers_cover_which_is_served_with_long_cache_headers()
    {
        var client = await AdminClientAsync();

        var lookup = await ReadJsonAsync(await client.PostAsJsonAsync("/api/lookup/isbn", new { isbn = "9780547928227" }));
        var coverId = lookup.GetProperty("edition").GetProperty("coverImageId").GetString();

        Assert.NotNull(coverId);
        Assert.Equal(1, Factory.BookApis.CountTo("/b/isbn/9780547928227-L.jpg?default=false"));
        var response = await client.GetAsync($"/api/covers/{coverId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("image/jpeg", response.Content.Headers.ContentType?.MediaType);
        var cache = response.Headers.CacheControl;
        Assert.True(cache is { Private: true, MaxAge.TotalDays: 365 });
        Assert.Contains(cache.Extensions, e => e.Name == "immutable");
        Assert.Equal([0xFF, 0xD8], (await response.Content.ReadAsByteArrayAsync())[..2]);
        Assert.Equal([$"{Guid.Parse(coverId):N}.jpg"], StoredFiles()); // stored under the opaque ID, not the ISBN

        await BookApiTests.CreateAsync(client, new { editionId = lookup.GetProperty("edition").GetProperty("id").GetString(), copy = new { tags = Array.Empty<string>() } });
        Assert.Equal(coverId, await ListedCoverAsync(client));
    }

    [Fact]
    public async Task A_book_without_a_provider_cover_has_none()
    {
        var client = await AdminClientAsync();
        Factory.BookApis.Respond = request => request.RequestUri!.Host == "covers.openlibrary.org"
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : null;

        var lookup = await ReadJsonAsync(await client.PostAsJsonAsync("/api/lookup/isbn", new { isbn = "9780547928227" }));

        Assert.Equal("Found", lookup.GetProperty("outcome").GetString());
        Assert.Equal(JsonValueKind.Null, lookup.GetProperty("edition").GetProperty("coverImageId").ValueKind);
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
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/copies/{id}")).StatusCode);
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
