using System.Net;
using Microsoft.Extensions.Options;

namespace Verso.Integration.Tests;

public class StartupTests
{
    [Fact]
    public async Task Healthz_is_reachable_without_authentication()
    {
        await using var factory = new VersoApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/healthz");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Unknown_api_route_is_a_404_not_the_spa_fallback()
    {
        await using var factory = new VersoApiFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Startup_fails_fast_and_names_every_missing_variable()
    {
        await using var factory = new VersoApiFactory(new Dictionary<string, string?>());

        var ex = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("POSTGRES_DB", ex.Message);
        Assert.Contains("POSTGRES_USER", ex.Message);
        Assert.Contains("POSTGRES_PASSWORD", ex.Message);
        Assert.Contains("APP_BASE_URL", ex.Message);
        Assert.Contains("OPENLIBRARY_USER_AGENT", ex.Message);
    }

    [Fact]
    public async Task Database_connection_override_replaces_the_postgres_variables()
    {
        var settings = VersoApiFactory.ValidSettings();
        settings.Remove("POSTGRES_DB");
        settings.Remove("POSTGRES_USER");
        settings.Remove("POSTGRES_PASSWORD");
        settings["DATABASE_CONNECTION"] = "Host=elsewhere;Database=verso";
        await using var factory = new VersoApiFactory(settings);

        using var client = factory.CreateClient();
        var response = await client.GetAsync("/healthz");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Startup_error_does_not_leak_secret_values()
    {
        var settings = VersoApiFactory.ValidSettings();
        settings["APP_BASE_URL"] = "not a url";
        await using var factory = new VersoApiFactory(settings);

        var ex = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("APP_BASE_URL", ex.Message);
        Assert.DoesNotContain("not-a-real-password", ex.Message);
    }
}
