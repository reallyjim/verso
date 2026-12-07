using System.Net;
using System.Net.Http.Json;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>Acceptance criterion 14: state-changing requests without a valid anti-forgery header are rejected.</summary>
public class AntiforgeryTests(PostgresDatabase database) : ApiTestBase(database)
{
    private static readonly object AdminLogin = new { email = VersoApiFactory.AdminEmail, password = VersoApiFactory.AdminInitialPassword };

    [Fact]
    public async Task A_post_without_the_header_is_rejected()
    {
        using var client = Factory.CreateClient(); // keeps cookies, but never sends the header

        await client.GetAsync("/api/auth/antiforgery");
        var response = await client.PostAsJsonAsync("/api/auth/login", AdminLogin);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Missing or invalid anti-forgery token.", (await ReadJsonAsync(response)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task A_post_with_a_made_up_token_is_rejected()
    {
        using var client = Factory.CreateClient();
        await client.GetAsync("/api/auth/antiforgery");

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(AdminLogin) };
        request.Headers.Add("X-XSRF-TOKEN", "CfDJ8-not-a-real-token");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_token_issued_to_someone_else_is_rejected()
    {
        // An attacker can get a valid token for their own browser, but not one that matches the victim's cookie.
        var attacker = await AnonymousClientAsync();
        var token = await TokenOf(attacker);
        using var victim = Factory.CreateClient();
        await victim.GetAsync("/api/auth/antiforgery");

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(AdminLogin) };
        request.Headers.Add("X-XSRF-TOKEN", token);
        var response = await victim.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_token_from_before_sign_in_is_rejected_after_sign_in()
    {
        using var client = Factory.CreateClient();
        var before = await TokenOf(client);
        using (var login = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(AdminLogin) })
        {
            login.Headers.Add("X-XSRF-TOKEN", before);
            Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(login)).StatusCode);
        }

        // Tokens are bound to the user; the SPA must use the one re-issued by the login response.
        using var logout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        logout.Headers.Add("X-XSRF-TOKEN", before);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(logout)).StatusCode);
    }

    [Fact]
    public async Task Get_requests_need_no_token()
    {
        var admin = await AdminClientAsync();
        using var noHeader = new HttpRequestMessage(HttpMethod.Get, "/api/admin/invitations");

        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(noHeader)).StatusCode);
    }

    [Fact]
    public async Task Delete_requests_need_the_token_too()
    {
        var admin = await AdminClientAsync();
        var created = await ReadJsonAsync(await admin.PostAsJsonAsync("/api/admin/invitations", new { email = "friend@verso.test" }));
        var id = created.GetProperty("invitation").GetProperty("id").GetString();

        // The admin's own cookies, but an empty header instead of the token.
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/admin/invitations/{id}");
        request.Headers.Add("X-XSRF-TOKEN", ""); // the browser-like client only adds the header when it is absent
        var response = await admin.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<string> TokenOf(HttpClient client)
    {
        var response = await client.GetAsync("/api/auth/antiforgery");
        var cookie = response.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal));
        return Uri.UnescapeDataString(cookie["XSRF-TOKEN=".Length..].Split(';')[0]);
    }
}
