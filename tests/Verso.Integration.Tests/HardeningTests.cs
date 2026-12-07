using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Http;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// Running behind a reverse proxy (docs/SPEC.md 15.1) and request logging (docs/SPEC.md 16; CLAUDE.md:
/// never log secrets or invitation links).
/// </summary>
public class HardeningTests(PostgresDatabase database) : ApiTestBase(database)
{
    /// <summary>Requests the anti-forgery cookies as a proxy at <paramref name="from"/> would forward an HTTPS request.</summary>
    private Task<HttpContext> ForwardedHttpsRequestAsync(string from) =>
        Factory.Server.SendAsync(context =>
        {
            context.Request.Method = HttpMethods.Get;
            context.Request.Path = "/api/auth/antiforgery";
            context.Request.Host = new HostString("books.example.org");
            context.Request.Headers["X-Forwarded-Proto"] = "https";
            context.Request.Headers["X-Forwarded-For"] = "198.51.100.23";
            context.Connection.RemoteIpAddress = IPAddress.Parse(from);
        });

    [Theory]
    [InlineData("172.18.0.5")] // a Docker network
    [InlineData("192.168.1.10")] // the home LAN
    [InlineData("127.0.0.1")] // the same machine
    public async Task Https_through_a_proxy_on_a_private_network_gives_secure_cookies_and_hsts(string proxy)
    {
        var context = await ForwardedHttpsRequestAsync(proxy);

        Assert.True(context.Request.IsHttps);
        Assert.Equal("198.51.100.23", context.Connection.RemoteIpAddress?.ToString());
        Assert.All(context.Response.Headers.SetCookie, cookie => Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase));
        Assert.StartsWith("max-age=", context.Response.Headers.StrictTransportSecurity.ToString());
    }

    [Fact]
    public async Task Forwarded_headers_from_the_internet_are_ignored()
    {
        var context = await ForwardedHttpsRequestAsync("203.0.113.9");

        Assert.False(context.Request.IsHttps);
        Assert.Equal("203.0.113.9", context.Connection.RemoteIpAddress?.ToString());
        Assert.All(context.Response.Headers.SetCookie, cookie => Assert.DoesNotContain("secure", cookie, StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0, context.Response.Headers.StrictTransportSecurity.Count);
    }

    [Fact]
    public async Task Requests_are_logged_without_query_strings_or_invitation_tokens()
    {
        var admin = await AdminClientAsync();
        var token = await InviteAsync(admin, "friend@verso.test");
        var anonymous = await AnonymousClientAsync();

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/copies?q=privatesearchword")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync($"/api/auth/invitations/{Uri.EscapeDataString(token)}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,
            (await anonymous.PostAsJsonAsync("/api/auth/accept-invite", new { token, password = "friend-password-123" })).StatusCode);

        var logs = Factory.Logs.Messages.ToList();
        Assert.Contains(logs, line => line.Contains("/api/copies", StringComparison.Ordinal) && line.Contains("200", StringComparison.Ordinal));
        Assert.Contains(logs, line => line.Contains("/api/auth/accept-invite", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, line => line.Contains("privatesearchword", StringComparison.Ordinal));
        Assert.DoesNotContain(logs, line => line.Contains(token, StringComparison.Ordinal)
            || line.Contains(Uri.EscapeDataString(token), StringComparison.Ordinal));
        Assert.DoesNotContain(logs, line => line.Contains("friend-password-123", StringComparison.Ordinal)
            || line.Contains(AdminNewPassword, StringComparison.Ordinal));
    }
}
