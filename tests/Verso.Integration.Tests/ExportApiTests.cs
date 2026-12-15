using System.Net;
using System.Text;
using System.Text.Json;
using Verso.Application.Books;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// <c>GET /api/export</c> (docs/SPEC.md 13; acceptance criteria 11 and 12): all copy and edition fields, the
/// list's filters and sort, the current library only, and a download the browser saves as a file.
/// </summary>
public class ExportApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private static object Book(
        string title, string? subtitle = null, string? notes = null, string[]? tags = null, bool signed = false,
        string? format = null, string? location = null) => new
    {
        edition = new
        {
            title,
            subtitle,
            authors = new[] { new { name = "Ursula K. Le Guin", role = "Author" }, new { name = "Ruth Robbins", role = "Illustrator" } },
            isbn = (string?)null,
            editionStatement = "First edition",
            publisher = "Parnassus Press",
            publicationYear = 1968,
            pageCount = 205,
            language = "en",
            description = "A young wizard's journey.",
            format,
        },
        copy = new
        {
            tags = tags ?? [],
            readingStatus = "Read",
            isSigned = signed,
            signedNotes = signed ? "To Ged" : null,
            isFirstEdition = true,
            isRareCollectible = true,
            condition = "VeryGood",
            location,
            dateAcquired = "2021-05-04",
            purchasePrice = new { amount = 125.50m, currency = "EUR" },
            acquisitionSource = "Harbour Books",
            personalRating = 5,
            personalNotes = notes,
        },
    };

    private static async Task<HttpResponseMessage> ExportAsync(HttpClient client, string query = "")
    {
        var response = await client.GetAsync($"/api/export{(query.Length > 0 ? "?" + query : "")}");
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{query}: {response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return response;
    }

    private static async Task<string[]> ExportedTitlesAsync(HttpClient client, string query = "")
    {
        var json = await ReadJsonAsync(await ExportAsync(client, query));
        return [.. json.GetProperty("copies").EnumerateArray().Select(c => c.GetProperty("edition").GetProperty("title").GetString()!)];
    }

    private static string[] Names(JsonElement element) => [.. element.EnumerateObject().Select(p => p.Name).Order()];

    [Fact]
    public async Task Json_export_has_every_copy_and_edition_field()
    {
        var client = await AdminClientAsync();
        var created = await BookApiTests.CreateAsync(client, Book("A Wizard of Earthsea", "Earthsea 1", notes: "Read twice", tags: ["Fantasy", "Classics"], signed: true, format: "Hardcover", location: "Study"));
        var editionId = Guid.Parse(created.GetProperty("edition").GetProperty("id").GetString()!);
        // Only a provider lookup fills these; set them directly rather than calling a provider.
        await ExecuteAsync(
            "UPDATE editions SET subjects = ARRAY['Wizards','Magic'], source = 'OpenLibrary', source_key = '/books/OL1M', fetched_at = now() WHERE id = $1",
            editionId);

        var response = await ExportAsync(client);

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal($"verso-export-{Time.GetUtcNow():yyyy-MM-dd}.json", response.Content.Headers.ContentDisposition?.FileName);
        Assert.True(response.Headers.CacheControl?.NoStore);

        var json = await ReadJsonAsync(response);
        Assert.Equal(1, json.GetProperty("schemaVersion").GetInt32());
        Assert.Equal(Time.GetUtcNow(), json.GetProperty("exportedAt").GetDateTimeOffset(), TimeSpan.FromMilliseconds(1));
        var copy = Assert.Single(json.GetProperty("copies").EnumerateArray());

        // Every field of the copy and of its edition, and nothing else (versions are for editing only).
        Assert.Equal(
            ["acquisitionSource", "condition", "createdAt", "dateAcquired", "edition", "id", "isFirstEdition", "isRareCollectible",
             "isSigned", "location", "personalNotes", "personalRating", "purchasePrice", "readingStatus", "signatureImageId", "signedNotes", "tags",
             "updatedAt", "userCoverImageId"],
            Names(copy));
        var edition = copy.GetProperty("edition");
        Assert.Equal(
            ["authors", "coverImageId", "createdAt", "description", "editionStatement", "fetchedAt", "format", "hasUnknownAuthor",
             "id", "isbn10", "isbn13", "language", "pageCount", "publicationYear", "publisher", "source", "sourceKey", "subjects",
             "subtitle", "title", "updatedAt"],
            Names(edition));

        Assert.Equal(created.GetProperty("id").GetString(), copy.GetProperty("id").GetString());
        Assert.Equal("To Ged", copy.GetProperty("signedNotes").GetString());
        Assert.Equal(["Classics", "Fantasy"], copy.GetProperty("tags").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal(125.50m, copy.GetProperty("purchasePrice").GetProperty("amount").GetDecimal());
        Assert.Equal("EUR", copy.GetProperty("purchasePrice").GetProperty("currency").GetString());
        Assert.Equal("VeryGood", copy.GetProperty("condition").GetString());
        Assert.Equal("2021-05-04", copy.GetProperty("dateAcquired").GetString());
        Assert.Equal(5, copy.GetProperty("personalRating").GetInt32());
        Assert.Equal(
            [("Ursula K. Le Guin", "Author"), ("Ruth Robbins", "Illustrator")],
            edition.GetProperty("authors").EnumerateArray().Select(a => (a.GetProperty("name").GetString(), a.GetProperty("role").GetString())));
        Assert.Equal(["Wizards", "Magic"], edition.GetProperty("subjects").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal("OpenLibrary", edition.GetProperty("source").GetString());
        Assert.Equal("/books/OL1M", edition.GetProperty("sourceKey").GetString());
        Assert.NotEqual(JsonValueKind.Null, edition.GetProperty("fetchedAt").ValueKind);
        Assert.Equal("Hardcover", edition.GetProperty("format").GetString());
    }

    [Fact]
    public async Task Csv_export_is_utf8_with_bom_one_row_per_copy_and_escaped()
    {
        var client = await AdminClientAsync();
        await BookApiTests.CreateAsync(client, Book("Tales, \"Old\" and New", notes: "Line one\nLine two", tags: ["Fantasy", "Classics"]));
        await BookApiTests.CreateAsync(client, Book("Café Stories", notes: "=HYPERLINK(\"http://evil.test\")"));

        var response = await ExportAsync(client, "fileFormat=Csv&sort=Title");

        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal($"verso-export-{Time.GetUtcNow():yyyy-MM-dd}.csv", response.Content.Headers.ContentDisposition?.FileName);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes[3..]);

        Assert.StartsWith(string.Join(',', ExportCsv.Headers) + "\r\n", text);
        Assert.Contains("Café Stories,", text);
        Assert.Contains("\"Tales, \"\"Old\"\" and New\"", text);
        Assert.Contains("\"Line one\nLine two\"", text);
        Assert.Contains(",Classics; Fantasy,", text);
        Assert.Contains("Ursula K. Le Guin; Ruth Robbins (Illustrator)", text);
        Assert.Contains("\"'=HYPERLINK(\"\"http://evil.test\"\")\"", text);
        Assert.Contains(",125.50,EUR,", text);
        Assert.Equal(3, text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length); // header and two copies
    }

    [Fact]
    public async Task The_lists_filters_and_sort_choose_what_is_exported()
    {
        var client = await AdminClientAsync();
        await BookApiTests.CreateAsync(client, Book("The Tombs of Atuan", signed: true, format: "Hardcover"));
        await BookApiTests.CreateAsync(client, Book("The Farthest Shore", format: "Paperback"));
        await BookApiTests.CreateAsync(client, Book("Tehanu", signed: true, format: "Paperback", tags: ["Later"]));

        Assert.Equal(["Tehanu", "The Farthest Shore", "The Tombs of Atuan"], await ExportedTitlesAsync(client, "sort=Title"));
        Assert.Equal(["The Tombs of Atuan", "Tehanu"], await ExportedTitlesAsync(client, "signed=true&sort=Title&dir=Desc"));
        Assert.Equal(["Tehanu"], await ExportedTitlesAsync(client, "format=Paperback&tag=later"));
        Assert.Equal(["The Farthest Shore"], await ExportedTitlesAsync(client, "q=farthest"));

        // The book format filter and the file format together.
        var csv = Encoding.UTF8.GetString(await (await ExportAsync(client, "format=Hardcover&fileFormat=Csv")).Content.ReadAsByteArrayAsync());
        Assert.Contains("The Tombs of Atuan", csv);
        Assert.DoesNotContain("Tehanu", csv);
    }

    [Fact]
    public async Task An_empty_library_exports_an_empty_list_and_a_header_only_csv()
    {
        var client = await AdminClientAsync();

        Assert.Empty(await ExportedTitlesAsync(client));
        var csv = Encoding.UTF8.GetString(await (await ExportAsync(client, "fileFormat=Csv")).Content.ReadAsByteArrayAsync());
        Assert.Equal("﻿" + string.Join(',', ExportCsv.Headers) + "\r\n", csv);
    }

    [Fact]
    public async Task Each_library_exports_only_its_own_copies()
    {
        var admin = await AdminClientAsync();
        var member = await AcceptInviteInAnotherLibraryAsync(admin, "reader@verso.test");
        var created = await BookApiTests.CreateAsync(admin, Book("Admin's Book", tags: ["Private tag"]));
        await BookApiTests.CreateAsync(member, new { editionId = created.GetProperty("edition").GetProperty("id").GetString(), copy = new { tags = new[] { "Mine" } } });

        var memberExport = await ReadJsonAsync(await ExportAsync(member));
        var copy = Assert.Single(memberExport.GetProperty("copies").EnumerateArray());
        Assert.Equal(["Mine"], copy.GetProperty("tags").EnumerateArray().Select(t => t.GetString()));
        Assert.NotEqual(created.GetProperty("id").GetString(), copy.GetProperty("id").GetString());
        Assert.Single(await ExportedTitlesAsync(admin));
    }

    [Theory]
    [InlineData("fileFormat=xlsx", null)]
    [InlineData("format=Scroll", null)]
    [InlineData("yearFrom=2000&yearTo=1990", "yearTo")]
    public async Task Bad_parameters_are_bad_requests(string query, string? field)
    {
        var client = await AdminClientAsync();

        var response = await client.GetAsync($"/api/export?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        if (field is not null)
        {
            Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty(field, out _));
        }
    }

    [Fact]
    public async Task Export_needs_sign_in()
    {
        var anonymous = await AnonymousClientAsync();

        var response = await anonymous.GetAsync("/api/export");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location);
    }
}
