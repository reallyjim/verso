using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Verso.Integration.Tests;

/// <summary>
/// Starts the real API in-process. Configuration is supplied here instead of from a .env file or the
/// machine's environment, so tests behave the same everywhere. The "Testing" environment also keeps
/// Program.cs from loading a developer's local .env.
/// </summary>
public sealed class VersoApiFactory(Dictionary<string, string?>? settings = null, string? webRoot = null)
    : WebApplicationFactory<Program>
{
    public static Dictionary<string, string?> ValidSettings() => new()
    {
        ["POSTGRES_DB"] = "verso_test",
        ["POSTGRES_USER"] = "verso",
        ["POSTGRES_PASSWORD"] = "not-a-real-password",
        ["APP_BASE_URL"] = "http://localhost:8080",
        ["OPENLIBRARY_USER_AGENT"] = "VersoTests/1.0 (tests@example.invalid)",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        if (webRoot is not null)
        {
            // Serve a stand-in SPA build instead of the (usually absent) src/Verso.Api/wwwroot.
            builder.UseWebRoot(webRoot);
        }
        builder.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(settings ?? ValidSettings()));
    }
}
