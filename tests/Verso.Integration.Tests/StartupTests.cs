using System.Net;
using Microsoft.Extensions.Options;
using Verso.Integration.Tests.Persistence;

namespace Verso.Integration.Tests;

public class StartupTests(PostgresDatabase database) : ApiTestBase(database)
{
    [Fact]
    public async Task Healthz_is_reachable_without_authentication()
    {
        using var client = Factory.CreateClient();

        var response = await client.GetAsync("/healthz");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Unknown_api_route_is_a_problem_details_404_not_the_spa_fallback()
    {
        using var client = Factory.CreateClient();

        var response = await client.GetAsync("/api/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Startup_fails_fast_and_names_every_missing_variable()
    {
        await using var factory = new VersoApiFactory([]);

        var ex = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("POSTGRES_DB", ex.Message);
        Assert.Contains("POSTGRES_USER", ex.Message);
        Assert.Contains("POSTGRES_PASSWORD", ex.Message);
        Assert.Contains("APP_BASE_URL", ex.Message);
        Assert.Contains("OPENLIBRARY_USER_AGENT", ex.Message);
    }

    [Fact]
    public async Task Startup_fails_fast_when_the_covers_folder_cannot_be_written()
    {
        // A path below a regular file can never be created, whoever runs the tests.
        var file = Path.GetTempFileName();
        try
        {
            var settings = VersoApiFactory.ValidSettings(ConnectionString);
            settings["COVERS_PATH"] = Path.Combine(file, "covers");
            await using var factory = new VersoApiFactory(settings);

            var ex = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

            Assert.Contains("COVERS_PATH", ex.Message);
            Assert.Contains(Path.Combine(file, "covers"), ex.Message);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public async Task Startup_error_does_not_leak_secret_values()
    {
        var settings = VersoApiFactory.ValidSettings(ConnectionString);
        settings.Remove("DATABASE_CONNECTION");
        settings["POSTGRES_DB"] = "verso";
        settings["POSTGRES_USER"] = "verso";
        settings["POSTGRES_PASSWORD"] = "not-a-real-password";
        settings["APP_BASE_URL"] = "not a url";
        await using var factory = new VersoApiFactory(settings);

        var ex = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("APP_BASE_URL", ex.Message);
        Assert.DoesNotContain("not-a-real-password", ex.Message);
    }
}
