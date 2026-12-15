using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests.Covers;

/// <summary>The optional picture of a signed book's signature page (docs/SPEC.md 10.6), over HTTP against real Postgres.</summary>
public class SignatureImageApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private static MultipartFormDataContent Upload(byte[] data, string fileName = "signature.jpg", string contentType = "image/jpeg")
    {
        var file = new ByteArrayContent(data);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        return new MultipartFormDataContent { { file, "file", fileName } };
    }

    private static string? SignatureOf(JsonElement copy) =>
        copy.GetProperty("signatureImageId").ValueKind == JsonValueKind.Null ? null : copy.GetProperty("signatureImageId").GetString();

    private string[] StoredFiles() =>
        Directory.Exists(Factory.CoversPath) ? Directory.GetFiles(Factory.CoversPath) : [];

    private static async Task<string> SignedBookAsync(HttpClient client, string title = "The Hobbit") =>
        (await BookApiTests.CreateAsync(client, BookApiTests.NewBook(title, isSigned: true, signedNotes: "To Jim"))).GetProperty("id").GetString()!;

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string id, byte[]? data = null) =>
        client.PostAsync($"/api/copies/{id}/signature-image", Upload(data ?? TestImages.Make(300, 400)));

    [Fact]
    public async Task A_signed_book_gets_a_signature_image_that_can_be_replaced_and_removed()
    {
        var client = await AdminClientAsync();
        var id = await SignedBookAsync(client);

        var first = await PostAsync(client, id);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var firstImage = SignatureOf(await ReadJsonAsync(first));
        Assert.NotNull(firstImage);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/covers/{firstImage}")).StatusCode);
        Assert.Equal(firstImage, SignatureOf(await ReadJsonAsync(await client.GetAsync($"/api/copies/{id}"))));

        // A PNG replaces it and the old file is deleted.
        var second = await client.PostAsync($"/api/copies/{id}/signature-image",
            Upload(TestImages.Make(300, 300, SkiaSharp.SKEncodedImageFormat.Png), "signature.png", "image/png"));
        var secondImage = SignatureOf(await ReadJsonAsync(second));
        Assert.NotEqual(firstImage, secondImage);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/covers/{firstImage}")).StatusCode);
        Assert.Single(StoredFiles());

        var removed = await client.DeleteAsync($"/api/copies/{id}/signature-image");
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Null(SignatureOf(await ReadJsonAsync(removed)));
        Assert.Empty(StoredFiles());
        // Removing when there is none is harmless.
        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"/api/copies/{id}/signature-image")).StatusCode);
    }

    [Fact]
    public async Task The_signature_image_is_separate_from_the_cover_photo()
    {
        var client = await AdminClientAsync();
        var id = await SignedBookAsync(client);
        await client.PostAsync($"/api/copies/{id}/cover", Upload(TestImages.Make(200, 300), "cover.jpg"));

        var copy = await ReadJsonAsync(await PostAsync(client, id));

        Assert.NotNull(SignatureOf(copy));
        Assert.NotEqual(SignatureOf(copy), copy.GetProperty("userCoverImageId").GetString());
        Assert.Equal(2, StoredFiles().Length);
        // The card still shows the cover photo, not the signature page.
        var card = (await ReadJsonAsync(await client.GetAsync("/api/copies"))).GetProperty("items")[0];
        Assert.Equal(copy.GetProperty("userCoverImageId").GetString(), card.GetProperty("coverImageId").GetString());
    }

    [Fact]
    public async Task A_book_that_is_not_signed_cannot_have_one_and_nothing_is_stored()
    {
        var client = await AdminClientAsync();
        var id = (await BookApiTests.CreateAsync(client, BookApiTests.NewBook())).GetProperty("id").GetString()!;

        var response = await PostAsync(client, id);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty("isSigned", out _));
        Assert.Empty(StoredFiles());
    }

    [Fact]
    public async Task A_book_with_a_signature_image_cannot_be_marked_not_signed_until_it_is_removed()
    {
        var client = await AdminClientAsync();
        var id = await SignedBookAsync(client);
        var withImage = await ReadJsonAsync(await PostAsync(client, id));

        var refused = await client.PutAsJsonAsync($"/api/copies/{id}", new
        {
            version = withImage.GetProperty("version").GetUInt32(),
            copy = new { isSigned = false, tags = Array.Empty<string>() },
        });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.True((await ReadJsonAsync(refused)).GetProperty("errors").TryGetProperty("isSigned", out _));
        Assert.Single(StoredFiles());

        var removed = await ReadJsonAsync(await client.DeleteAsync($"/api/copies/{id}/signature-image"));
        var allowed = await client.PutAsJsonAsync($"/api/copies/{id}", new
        {
            version = removed.GetProperty("version").GetUInt32(),
            copy = new { isSigned = false, tags = Array.Empty<string>() },
        });
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task Uploads_are_checked_by_content_and_size()
    {
        var client = await AdminClientAsync();
        var id = await SignedBookAsync(client);

        var fake = await PostAsync(client, id, "<script>alert(1)</script>"u8.ToArray());
        Assert.Equal(HttpStatusCode.BadRequest, fake.StatusCode);
        Assert.True((await ReadJsonAsync(fake)).GetProperty("errors").TryGetProperty("file", out _));
        var tooLarge = await PostAsync(client, id, new byte[6 * 1024 * 1024]);
        Assert.True(tooLarge.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.RequestEntityTooLarge);

        Assert.Empty(StoredFiles());
    }

    [Fact]
    public async Task The_image_stays_while_the_book_is_in_the_Trash_and_goes_when_it_is_deleted_forever()
    {
        var client = await AdminClientAsync();
        var id = await SignedBookAsync(client);
        var image = SignatureOf(await ReadJsonAsync(await PostAsync(client, id)));

        await client.DeleteAsync($"/api/copies/{id}");
        Assert.Single(StoredFiles());
        await client.PostAsync($"/api/trash/{id}/restore", null);
        Assert.Equal(image, SignatureOf(await ReadJsonAsync(await client.GetAsync($"/api/copies/{id}"))));

        await client.DeleteAsync($"/api/copies/{id}");
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/trash/{id}")).StatusCode);
        Assert.Empty(StoredFiles());
    }

    [Fact]
    public async Task The_image_is_in_the_export_and_needs_the_copys_own_library_to_change()
    {
        var admin = await AdminClientAsync();
        var id = await SignedBookAsync(admin);
        var image = SignatureOf(await ReadJsonAsync(await PostAsync(admin, id)));

        var json = await ReadJsonAsync(await admin.GetAsync("/api/export?fileFormat=Json"));
        Assert.Equal(image, json.GetProperty("copies")[0].GetProperty("signatureImageId").GetString());
        var csv = await (await admin.GetAsync("/api/export?fileFormat=Csv")).Content.ReadAsStringAsync();
        Assert.Contains("Signature image ID", csv);
        Assert.Contains(image!, csv);

        var other = await AcceptInviteInAnotherLibraryAsync(admin, "reader@verso.test");
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(other, id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/api/copies/{id}/signature-image")).StatusCode);
    }
}
