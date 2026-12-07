using System.Net;
using System.Net.Http.Json;
using Verso.Integration.Tests.BookProviders;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// POST /api/lookup/isbn end to end: real providers, resilience pipeline and Postgres, with Open Library
/// answered from recorded responses (docs/SPEC.md 8, 18.3-18.5).
/// </summary>
public class LookupApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private const string Hobbit = "9780547928227";
    private const string Unknown = "9798999999993";

    private RecordedBookApis Apis => Factory.BookApis;

    private static Task<HttpResponseMessage> LookupAsync(HttpClient client, string isbn) =>
        client.PostAsJsonAsync("/api/lookup/isbn", new { isbn });

    [Fact]
    public async Task A_new_isbn_is_fetched_saved_to_the_catalog_and_then_served_without_external_calls()
    {
        var client = await AdminClientAsync();

        var first = await ReadJsonAsync(await LookupAsync(client, "978-0-547-92822-7"));

        Assert.Equal("Found", first.GetProperty("outcome").GetString());
        Assert.False(first.GetProperty("fromCatalog").GetBoolean());
        Assert.Equal(0, first.GetProperty("ownedCopies").GetInt32());
        var edition = first.GetProperty("edition");
        Assert.Equal("The Hobbit", edition.GetProperty("title").GetString());
        Assert.Equal("J.R.R. Tolkien", edition.GetProperty("authors")[0].GetProperty("name").GetString());
        Assert.Equal("Mariner Books", edition.GetProperty("publisher").GetString());
        Assert.Equal(2012, edition.GetProperty("publicationYear").GetInt32());
        Assert.Equal(300, edition.GetProperty("pageCount").GetInt32());
        Assert.Equal("OpenLibrary", edition.GetProperty("source").GetString());
        Assert.Equal("054792822X", edition.GetProperty("isbn10").GetString());
        Assert.Equal(["OpenLibrary"], await QueryAsync<string>("SELECT source FROM editions"));
        Assert.Equal(["OL26320A"], await QueryAsync<string>("SELECT provider_key FROM people"));
        var calls = Apis.Requests.Count;

        var second = await ReadJsonAsync(await LookupAsync(client, "054792822X"));

        Assert.Equal("Found", second.GetProperty("outcome").GetString());
        Assert.True(second.GetProperty("fromCatalog").GetBoolean());
        Assert.Equal(edition.GetProperty("id").GetString(), second.GetProperty("edition").GetProperty("id").GetString());
        Assert.Equal(calls, Apis.Requests.Count); // docs/SPEC.md 18.5: a catalog hit makes no external calls
    }

    [Fact]
    public async Task The_looked_up_edition_is_saved_as_a_copy_and_counted_as_owned()
    {
        var client = await AdminClientAsync();
        var lookup = await ReadJsonAsync(await LookupAsync(client, Hobbit));
        var edition = lookup.GetProperty("edition");

        // The user corrects the looked-up author's name while adding the copy.
        await BookApiTests.CreateAsync(client, new
        {
            editionId = edition.GetProperty("id").GetString(),
            editionVersion = edition.GetProperty("version").GetUInt32(),
            edition = new { title = "The Hobbit", authors = new[] { new { name = "J. R. R. Tolkien" } }, isbn = Hobbit },
            copy = new { tags = Array.Empty<string>() },
        });

        var again = await ReadJsonAsync(await LookupAsync(client, Hobbit));
        Assert.Equal(1, again.GetProperty("ownedCopies").GetInt32());
        Assert.Equal("J. R. R. Tolkien", again.GetProperty("edition").GetProperty("authors")[0].GetProperty("name").GetString());

        // Another library sees the shared edition but owns none of it.
        var member = await AcceptInviteAsync(await InviteAsync(client, "reader@verso.test"));
        var theirs = await ReadJsonAsync(await LookupAsync(member, Hobbit));
        Assert.Equal(0, theirs.GetProperty("ownedCopies").GetInt32());
    }

    [Fact]
    public async Task An_unknown_isbn_is_not_found_and_the_answer_is_remembered()
    {
        var client = await AdminClientAsync();

        var first = await ReadJsonAsync(await LookupAsync(client, Unknown));
        Assert.Equal("NotFound", first.GetProperty("outcome").GetString());
        Assert.Equal(Unknown, first.GetProperty("isbn13").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, first.GetProperty("edition").ValueKind);
        Assert.Equal(1, Apis.CountTo($"/isbn/{Unknown}.json"));

        await LookupAsync(client, Unknown);
        Assert.Equal(1, Apis.CountTo($"/isbn/{Unknown}.json")); // cached for 24 hours

        Time.Advance(TimeSpan.FromHours(24) + TimeSpan.FromMinutes(1));
        await LookupAsync(client, Unknown);
        Assert.Equal(2, Apis.CountTo($"/isbn/{Unknown}.json"));
    }

    [Fact]
    public async Task A_provider_outage_is_reported_retried_once_and_not_cached()
    {
        var client = await AdminClientAsync();
        Apis.Respond = _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

        var result = await ReadJsonAsync(await LookupAsync(client, Hobbit));

        Assert.Equal("ProviderUnavailable", result.GetProperty("outcome").GetString());
        Assert.Equal(2, Apis.CountTo($"/isbn/{Hobbit}.json")); // the first attempt and one retry

        Apis.Respond = null;
        var later = await ReadJsonAsync(await LookupAsync(client, Hobbit));
        Assert.Equal("Found", later.GetProperty("outcome").GetString());
    }

    [Fact]
    public async Task An_invalid_isbn_is_a_validation_error_on_the_isbn_field()
    {
        var client = await AdminClientAsync();

        var response = await LookupAsync(client, "9780547928228");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await ReadJsonAsync(response);
        Assert.True(problem.GetProperty("errors").TryGetProperty("isbn", out _));
        Assert.Empty(Apis.Requests);
    }

    [Fact]
    public async Task Lookup_requires_sign_in_and_the_antiforgery_header()
    {
        var anonymous = await AnonymousClientAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await LookupAsync(anonymous, Hobbit)).StatusCode);

        var client = await AdminClientAsync();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/lookup/isbn")
        {
            Content = JsonContent.Create(new { isbn = Hobbit }),
        };
        request.Headers.Add("X-XSRF-TOKEN", "forged");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(request)).StatusCode);
        Assert.Empty(Apis.Requests);
    }

}
