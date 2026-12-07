using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>POST /api/copies/batch, the save step of bulk add (docs/SPEC.md 8.5.6; acceptance criteria 10 and 20).</summary>
public class BatchApiTests(PostgresDatabase database) : ApiTestBase(database)
{
    private static async Task<string> EditionAsync(HttpClient client, string title)
    {
        var response = await client.PostAsJsonAsync("/api/editions", new
        {
            title,
            authors = new[] { new { name = "Ursula K. Le Guin", role = "Author" } },
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadJsonAsync(response)).GetProperty("id").GetString()!;
    }

    /// <summary>The session defaults of docs/SPEC.md 8.5.4.</summary>
    private static readonly object Defaults = new
    {
        tags = new[] { "Box 3", "Estate sale" },
        location = "Garage",
        condition = "Good",
        readingStatus = "Unread",
        acquisitionSource = "Estate sale on Elm St",
        dateAcquired = "2026-11-28",
    };

    private static async Task<JsonElement> SaveAsync(HttpClient client, params object[] items)
    {
        var response = await client.PostAsJsonAsync("/api/copies/batch", new { items });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadJsonAsync(response);
    }

    private static async Task<JsonElement> ListAsync(HttpClient client) =>
        (await ReadJsonAsync(await client.GetAsync("/api/copies?pageSize=100"))).GetProperty("items");

    [Fact]
    public async Task Each_unit_of_quantity_becomes_its_own_copy_with_the_session_defaults()
    {
        var client = await AdminClientAsync();
        var earthsea = await EditionAsync(client, "A Wizard of Earthsea");
        var lathe = await EditionAsync(client, "The Lathe of Heaven");

        var result = await SaveAsync(client,
            new { editionId = earthsea, quantity = 2, copy = Defaults },
            new { editionId = lathe, quantity = 1, copy = Defaults });

        Assert.Equal(3, result.GetProperty("copiesCreated").GetInt32());
        var items = result.GetProperty("items").EnumerateArray().ToList();
        Assert.All(items, i => Assert.Equal("Created", i.GetProperty("status").GetString()));
        Assert.Equal([0, 1], items.Select(i => i.GetProperty("index").GetInt32()));
        var earthseaCopies = items[0].GetProperty("copyIds").EnumerateArray().Select(c => c.GetString()).ToList();
        Assert.Equal(2, earthseaCopies.Distinct().Count());

        var copy = await ReadJsonAsync(await client.GetAsync($"/api/copies/{earthseaCopies[0]}"));
        Assert.Equal("Garage", copy.GetProperty("location").GetString());
        Assert.Equal("Good", copy.GetProperty("condition").GetString());
        Assert.Equal("Estate sale on Elm St", copy.GetProperty("acquisitionSource").GetString());
        Assert.Equal("2026-11-28", copy.GetProperty("dateAcquired").GetString());
        Assert.Equal(["Box 3", "Estate sale"], copy.GetProperty("tags").EnumerateArray().Select(t => t.GetString()));
        Assert.Equal(3, (await ListAsync(client)).GetArrayLength());
        Assert.Equal(["Box 3", "Estate sale"], (await ReadJsonAsync(await client.GetAsync("/api/tags"))).EnumerateArray().Select(t => t.GetString()));
    }

    [Fact]
    public async Task A_bad_item_fails_alone_and_leaves_nothing_behind()
    {
        var client = await AdminClientAsync();
        var earthsea = await EditionAsync(client, "A Wizard of Earthsea");
        var badCopy = new { tags = new[] { "Only on the bad item" }, personalRating = 9 };

        var result = await SaveAsync(client,
            new { editionId = Guid.NewGuid(), quantity = 1, copy = Defaults },
            new { editionId = earthsea, quantity = 0, copy = Defaults },
            new { editionId = earthsea, quantity = 21, copy = Defaults },
            new { editionId = earthsea, quantity = 1, copy = badCopy },
            new { editionId = earthsea, quantity = 1, copy = Defaults });

        var items = result.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["Failed", "Failed", "Failed", "Failed", "Created"], items.Select(i => i.GetProperty("status").GetString()));
        string[] fields = ["editionId", "quantity", "quantity", "personalRating"];
        for (var i = 0; i < fields.Length; i++)
        {
            Assert.True(items[i].GetProperty("errors").TryGetProperty(fields[i], out _), $"item {i}: {items[i]}");
            Assert.Empty(items[i].GetProperty("copyIds").EnumerateArray());
        }

        Assert.Equal(1, result.GetProperty("copiesCreated").GetInt32());
        Assert.Equal(1, (await ListAsync(client)).GetArrayLength());
        // The failed item's new tag was discarded with it.
        Assert.DoesNotContain("Only on the bad item",
            (await ReadJsonAsync(await client.GetAsync("/api/tags"))).EnumerateArray().Select(t => t.GetString()));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task A_batch_holds_from_1_to_100_items(int count)
    {
        var client = await AdminClientAsync();
        var items = Enumerable.Range(0, count).Select(_ => new { editionId = Guid.NewGuid(), quantity = 1, copy = Defaults });

        var response = await client.PostAsJsonAsync("/api/copies/batch", new { items });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.True((await ReadJsonAsync(response)).GetProperty("errors").TryGetProperty("items", out _));
        Assert.Equal(0, (await ListAsync(client)).GetArrayLength());
    }

    [Fact]
    public async Task Copies_go_to_the_callers_library_and_need_sign_in_and_the_antiforgery_header()
    {
        var admin = await AdminClientAsync();
        var earthsea = await EditionAsync(admin, "A Wizard of Earthsea");
        var member = await AcceptInviteAsync(await InviteAsync(admin, "reader@verso.test"));

        await SaveAsync(member, new { editionId = earthsea, quantity = 1, copy = Defaults });

        Assert.Equal(1, (await ListAsync(member)).GetArrayLength());
        Assert.Equal(0, (await ListAsync(admin)).GetArrayLength());

        using var forged = new HttpRequestMessage(HttpMethod.Post, "/api/copies/batch")
        {
            Content = JsonContent.Create(new { items = new[] { new { editionId = earthsea, quantity = 1, copy = Defaults } } }),
        };
        forged.Headers.Add("X-XSRF-TOKEN", "forged");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.SendAsync(forged)).StatusCode);
        var anonymous = await AnonymousClientAsync();
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await anonymous.PostAsJsonAsync("/api/copies/batch", new { items = Array.Empty<object>() })).StatusCode);
        Assert.Equal(0, (await ListAsync(admin)).GetArrayLength());
    }
}
