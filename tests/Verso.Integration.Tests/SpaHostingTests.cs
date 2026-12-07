using System.Net;
using Verso.Api.Hosting;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

/// <summary>
/// The API serves the compiled SPA (docs/SPEC.md 2 and 15.1). These tests use a tiny stand-in build in a
/// temporary folder, so they don't depend on the client having been built.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SpaHostingTests(PostgresDatabase database) : IAsyncLifetime
{
    private const string IndexHtml = "<!doctype html><title>Verso</title><div id=\"root\"></div>";
    private readonly string _webRoot = Directory.CreateTempSubdirectory("verso-wwwroot-").FullName;

    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "index.html"), IndexHtml);
        Directory.CreateDirectory(Path.Combine(_webRoot, "assets"));
        await File.WriteAllTextAsync(Path.Combine(_webRoot, "assets", "index-abc123.js"), "console.log('verso')");
        _connectionString = await database.CreateDatabaseAsync();
    }

    public Task DisposeAsync()
    {
        Directory.Delete(_webRoot, recursive: true);
        return Task.CompletedTask;
    }

    private VersoApiFactory CreateFactory() => new(VersoApiFactory.ValidSettings(_connectionString), webRoot: _webRoot);

    [Fact]
    public async Task Root_url_serves_index_html_without_long_term_caching()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(IndexHtml, await response.Content.ReadAsStringAsync());
        Assert.Equal("no-cache", response.Headers.CacheControl?.ToString());
    }

    [Theory]
    [InlineData("/books/123")]
    [InlineData("/admin/invitations")]
    [InlineData("/accept-invite?token=abc")]
    public async Task Deep_links_fall_back_to_index_html(string path)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(IndexHtml, await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("/api")]
    [InlineData("/api/does-not-exist")]
    [InlineData("/assets/missing-file.js")]
    public async Task Unknown_api_paths_and_missing_assets_are_404_not_the_spa(string path)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Hashed_assets_are_served_as_files_and_cached_for_a_year()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/assets/index-abc123.js");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("console.log('verso')", await response.Content.ReadAsStringAsync());
        Assert.Equal("public, max-age=31536000, immutable", response.Headers.CacheControl?.ToString());
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/books/123")]
    [InlineData("/healthz")]
    [InlineData("/api/does-not-exist")]
    public async Task Every_response_carries_the_security_headers(string path)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(path);

        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, Header(response, "Content-Security-Policy"));
        Assert.Equal("nosniff", Header(response, "X-Content-Type-Options"));
        Assert.Equal("DENY", Header(response, "X-Frame-Options"));
        Assert.Equal("same-origin", Header(response, "Referrer-Policy"));
        Assert.Contains("camera=()", Header(response, "Permissions-Policy"));
    }

    [Fact]
    public void Content_security_policy_blocks_inline_and_third_party_scripts()
    {
        var directives = SecurityHeaders.ContentSecurityPolicy.Split(';', StringSplitOptions.TrimEntries);

        Assert.Contains("script-src 'self'", directives);
        Assert.Contains("object-src 'none'", directives);
        Assert.Contains("frame-ancestors 'none'", directives);
    }

    private static string Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? string.Join(",", values) : "";
}
