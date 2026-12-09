using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Verso.Infrastructure.BookProviders;
using Verso.Infrastructure.Covers;
using Verso.Integration.Tests.BookProviders;

namespace Verso.Integration.Tests;

/// <summary>
/// Starts the real API in-process against a test database. Configuration is supplied here instead of
/// from a .env file or the machine's environment, so tests behave the same everywhere. The "Testing"
/// environment also keeps Program.cs from loading a developer's .env or applying migrations.
/// The book providers always talk to <see cref="BookApis"/> (recorded responses), never to the internet.
/// </summary>
public sealed class VersoApiFactory(
    Dictionary<string, string?> settings, string? webRoot = null, TimeProvider? time = null) : WebApplicationFactory<Program>
{
    public const string AdminEmail = "admin@verso.test";
    public const string AdminInitialPassword = "initial-password-123";

    /// <summary>The stand-in for Open Library and Google Books that every provider HttpClient uses.</summary>
    public RecordedBookApis BookApis { get; } = new();

    /// <summary>Everything the app logged, so tests can check that secrets never reach the logs.</summary>
    public CapturedLogs Logs { get; } = new();

    public static Dictionary<string, string?> ValidSettings(string connectionString) => new()
    {
        ["DATABASE_CONNECTION"] = connectionString,
        ["APP_BASE_URL"] = "http://localhost:8080",
        ["OPENLIBRARY_USER_AGENT"] = "VersoTests/1.0 (tests@example.invalid)",
        ["ADMIN_EMAIL"] = AdminEmail,
        ["ADMIN_INITIAL_PASSWORD"] = AdminInitialPassword,
        ["COVERS_PATH"] = Path.Combine(Path.GetTempPath(), "verso-test-covers", Guid.NewGuid().ToString("N")),
    };

    /// <summary>Where this instance stores cover images (a fresh temporary directory per test).</summary>
    public string CoversPath => settings.GetValueOrDefault("COVERS_PATH") ?? "";

    /// <summary>
    /// A client that behaves like the SPA in a browser: it keeps cookies and sends the XSRF-TOKEN cookie
    /// back in the X-XSRF-TOKEN header on state-changing requests. It never follows redirects, so a test
    /// would notice one.
    /// </summary>
    public HttpClient CreateBrowserLikeClient() =>
        CreateDefaultClient(new Uri("http://localhost"), new AntiforgeryHeaderHandler(), new CookieContainerHandler());

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (CoversPath.StartsWith(Path.GetTempPath(), StringComparison.Ordinal) && Directory.Exists(CoversPath))
        {
            Directory.Delete(CoversPath, recursive: true);
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        if (webRoot is not null)
        {
            // Serve a stand-in SPA build instead of the (usually absent) src/Verso.Api/wwwroot.
            builder.UseWebRoot(webRoot);
        }

        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(settings));
        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        builder.ConfigureTestServices(services =>
        {
            if (time is not null)
            {
                services.AddSingleton(time);
            }

            // Registered after the app's own configuration, so these primary handlers win.
            services.AddHttpClient(OpenLibraryProvider.ClientName).ConfigurePrimaryHttpMessageHandler(() => BookApis);
            services.AddHttpClient(GoogleBooksProvider.ClientName).ConfigurePrimaryHttpMessageHandler(() => BookApis);
            services.AddHttpClient(CoverClients.OpenLibrary).ConfigurePrimaryHttpMessageHandler(() => BookApis);
            services.AddHttpClient(CoverClients.GoogleBooks).ConfigurePrimaryHttpMessageHandler(() => BookApis);
            services.AddHttpClient(CoverClients.LibraryThing).ConfigurePrimaryHttpMessageHandler(() => BookApis);

            // No pause between the cover chain's requests: the recorded APIs answer at once (docs/SPEC.md 10.3).
            services.AddSingleton(new CoverSpacingOptions(TimeSpan.Zero));
        });
    }
}

/// <summary>Copies the XSRF-TOKEN cookie into the X-XSRF-TOKEN header, as the SPA's API client does.</summary>
internal sealed class AntiforgeryHeaderHandler : DelegatingHandler
{
    private string? _token;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (_token is not null && request.Method != HttpMethod.Get && !request.Headers.Contains("X-XSRF-TOKEN"))
        {
            request.Headers.Add("X-XSRF-TOKEN", _token);
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (response.Headers.TryGetValues("Set-Cookie", out var cookies))
        {
            foreach (var cookie in cookies.Where(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal)))
            {
                _token = Uri.UnescapeDataString(cookie["XSRF-TOKEN=".Length..].Split(';')[0]);
            }
        }

        return response;
    }
}
