using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Time.Testing;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// Base for HTTP-level API tests: each test gets its own fresh database and API instance, a fake clock
/// starting now, and helpers that sign in the way the SPA does.
/// </summary>
[Collection(PostgresCollection.Name)]
public abstract class ApiTestBase(PostgresDatabase database) : IAsyncLifetime
{
    public const string AdminNewPassword = "admin-new-password-456";

    protected static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    private VersoApiFactory? _factory;

    protected PostgresDatabase Database { get; } = database;

    protected string ConnectionString { get; private set; } = "";

    protected FakeTimeProvider Time { get; } = new(DateTimeOffset.UtcNow);

    protected VersoApiFactory Factory => _factory ?? throw new InvalidOperationException("Not initialized.");

    public async Task InitializeAsync()
    {
        ConnectionString = await Database.CreateDatabaseAsync();
        _factory = new VersoApiFactory(VersoApiFactory.ValidSettings(ConnectionString), time: Time);
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        if (ConnectionString != "")
        {
            await Database.DropDatabaseAsync(ConnectionString);
        }
    }

    /// <summary>A new browser-like client holding the anti-forgery cookie, not signed in.</summary>
    protected async Task<HttpClient> AnonymousClientAsync()
    {
        var client = Factory.CreateBrowserLikeClient();
        (await client.GetAsync("/api/auth/antiforgery")).EnsureSuccessStatusCode();
        return client;
    }

    protected async Task<HttpClient> SignedInClientAsync(string email, string password)
    {
        var client = await AnonymousClientAsync();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    /// <summary>Signs in as the bootstrap admin and completes the required password change.</summary>
    protected async Task<HttpClient> AdminClientAsync()
    {
        var client = await SignedInClientAsync(VersoApiFactory.AdminEmail, VersoApiFactory.AdminInitialPassword);
        var response = await client.PostAsJsonAsync("/api/auth/change-password",
            new { currentPassword = VersoApiFactory.AdminInitialPassword, newPassword = AdminNewPassword });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    /// <summary>Creates an invitation as admin and returns the token from the link.</summary>
    protected async Task<string> InviteAsync(HttpClient admin, string email, string role = "Member")
    {
        var response = await admin.PostAsJsonAsync("/api/admin/invitations", new { email, role });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var link = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("link").GetString()!;
        return Uri.UnescapeDataString(new Uri(link).Query.Split("token=")[1]);
    }

    /// <summary>Accepts an invitation in a fresh client and returns that (now signed-in) client.</summary>
    protected async Task<HttpClient> AcceptInviteAsync(string token, string password = "member-password-789")
    {
        var client = await AnonymousClientAsync();
        var response = await client.PostAsJsonAsync("/api/auth/accept-invite", new { token, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return client;
    }

    /// <summary>
    /// Invites someone, who accepts and is then moved to a new library of their own, so tests can check that
    /// two libraries never see each other's data. (An invited user normally joins the admin's library.)
    /// </summary>
    protected async Task<HttpClient> AcceptInviteInAnotherLibraryAsync(HttpClient admin, string email, string password = "member-password-789")
    {
        var client = await AcceptInviteAsync(await InviteAsync(admin, email), password);
        var library = await ReadJsonAsync(await admin.PostAsJsonAsync("/api/admin/libraries", new { name = $"Library of {email}" }));
        var users = (await ReadJsonAsync(await admin.GetAsync("/api/admin/users"))).GetProperty("items").EnumerateArray();
        var id = users.Single(u => u.GetProperty("email").GetString() == email).GetProperty("id").GetString();
        var moved = await admin.PutAsJsonAsync($"/api/admin/users/{id}/library", new { libraryId = library.GetProperty("id").GetString() });
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        return client;
    }

    /// <summary>Runs SQL on this test's own database.</summary>
    /// <summary>
    /// The cover is looked up in the background (docs/SPEC.md 10.3), so a test waits for the edition to leave
    /// Pending, as the SPA does by polling. Returns the edition as the API sends it.
    /// </summary>
    protected static async Task<JsonElement> WaitForCoverAsync(HttpClient client, string editionId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (true)
        {
            var edition = await ReadJsonAsync(await client.GetAsync($"/api/editions/{editionId}"));
            if (edition.GetProperty("coverStatus").GetString() != "Pending" || DateTime.UtcNow > deadline)
            {
                return edition;
            }

            await Task.Delay(50);
        }
    }

    protected Task<List<T>> QueryAsync<T>(string sql, params object[] parameters) => Sql.QueryAsync<T>(ConnectionString, sql, parameters);

    protected Task<int> ExecuteAsync(string sql, params object[] parameters) => Sql.ExecuteAsync(ConnectionString, sql, parameters);

    protected static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Json);
}
