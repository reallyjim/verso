using System.Reflection;
using System.Text.Json.Serialization;
using DotNetEnv;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.Extensions.Options;
using Verso.Api.Auth;
using Verso.Api.Configuration;
using Verso.Api.Endpoints;
using Verso.Api.Hosting;
using Verso.Application;
using Verso.Application.Activity;
using Verso.Application.Trash;
using Verso.Infrastructure.BookProviders;
using Verso.Infrastructure.Covers;
using Verso.Infrastructure.Persistence;

// `dotnet Verso.Api.dll migrate` applies database migrations and exits (docs/SPEC.md 6). Docker Compose
// runs it as a one-off service before the app starts.
// The build writes the OpenAPI document by starting this program inside a tool called GetDocument.Insider.
// That run must not need configuration or touch a database, so the startup steps below skip it.
var generatingOpenApiDocument = Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

var migrateOnly = args.Contains("migrate", StringComparer.OrdinalIgnoreCase);
args = args.Where(a => !a.Equals("migrate", StringComparison.OrdinalIgnoreCase)).ToArray();

// Local development: load variables from a git-ignored .env file found by walking up from the
// working directory. This must run before the builder reads the environment. Other environments
// (Docker Compose, tests) supply real environment variables or their own configuration.
if (string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase))
{
    try
    {
        Env.TraversePath().Load();
    }
    catch (FileNotFoundException)
    {
        // No .env file: fall through. Validation below reports anything that is missing.
    }
}

var builder = WebApplication.CreateBuilder(args);

// No "Server: Kestrel" header: it tells an attacker what to probe for and helps no one else.
builder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);

var settingsOptions = builder.Services
    .AddOptions<VersoSettings>()
    .Configure<IConfiguration>((settings, configuration) => settings.Load(configuration));
if (!generatingOpenApiDocument)
{
    settingsOptions.ValidateOnStart();
    builder.Services.AddHostedService<CoversDirectoryCheck>();
    builder.Services.AddHostedService<CoverWorker>();
    builder.Services.AddHostedService<TrashPurgeWorker>();
    builder.Services.AddHostedService<ActivityRetentionWorker>();
    builder.Services.AddHostedService<AdminBootstrapper>();
}

builder.Services.AddSingleton<IValidateOptions<VersoSettings>, VersoSettingsValidator>();

static VersoSettings Settings(IServiceProvider provider) => provider.GetRequiredService<IOptions<VersoSettings>>().Value;

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddVersoPersistence(provider => Settings(provider).ConnectionString());
builder.Services.AddVersoApplication(provider => new Uri(Settings(provider).AppBaseUrl));
builder.Services.AddSingleton(provider => new TrashOptions(Settings(provider).TrashRetentionDays));
builder.Services.AddSingleton(provider => new ActivityOptions(Settings(provider).ActivityRetentionDays));
builder.Services.AddVersoAuth();
builder.Services.AddVersoBookProviders(provider =>
{
    var settings = Settings(provider);
    return new BookProviderOptions(
        settings.OpenLibraryUserAgent,
        settings.GoogleBooksApiKey,
        settings.OpenLibraryBaseUrl is { } url ? new Uri(url) : null,
        OpenLibraryCoversBaseUrl: settings.OpenLibraryCoversBaseUrl is { } coversUrl ? new Uri(coversUrl) : null,
        LibraryThingDevKey: settings.LibraryThingDevKey);
});
builder.Services.AddVersoCovers(provider => Settings(provider).CoversPath);

// Enums travel as strings ("Admin", not 1), in JSON and in the OpenAPI document (docs/SPEC.md 11.1).
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    // The web defaults also accept numbers written as strings ("12"), which makes the OpenAPI document
    // type every number as "number | string" in the generated client. Numbers are numbers.
    options.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});

// Errors are RFC 7807 problem details, including bare 401/403/404 responses.
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

// The OpenAPI document the client is generated from. Served at /openapi/v1.json in Development and
// written to openapi/Verso.Api.json on every build (see Verso.Api.csproj).
builder.Services.AddOpenApi();

builder.Services.AddHealthChecks();
builder.Services.AddVersoReverseProxySupport();

// One log line per request: method, path, status and time taken. Not the query string, headers or bodies,
// which can hold tokens, passwords and personal data. Endpoints with a secret in the path opt out.
builder.Services.AddHttpLogging(options =>
{
    options.LoggingFields = HttpLoggingFields.RequestMethod | HttpLoggingFields.RequestPath |
        HttpLoggingFields.ResponseStatusCode | HttpLoggingFields.Duration;
    options.CombineLogs = true;
});

var app = builder.Build();

if (migrateOnly)
{
    await app.Services.MigrateDatabaseAsync(CancellationToken.None);
    app.Logger.LogInformation("Database migrations applied");
    return;
}

// Development applies migrations at startup for convenience; other environments use the migrate command.
if (app.Environment.IsDevelopment() && !generatingOpenApiDocument)
{
    await app.Services.MigrateDatabaseAsync(CancellationToken.None);
}

// First, so everything after it sees the scheme and client address the browser used (ReverseProxy).
app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    // Strict-Transport-Security on HTTPS responses (never on plain HTTP, nor for localhost).
    app.UseHsts();
}

app.UseSecurityHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();

// The compiled SPA is copied into wwwroot by the Docker build and served from the same origin as the API.
app.UseSpaStaticFiles();

// Routing must come after the static files. Otherwise the SPA fallback endpoint matches every path first
// and the static file middleware, which skips requests that already have an endpoint, never serves /assets.
app.UseRouting();
// After routing, so it sees each endpoint's own logging settings (the invitation check opts out).
app.UseHttpLogging();
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/healthz").AllowAnonymous().WithHttpLogging(HttpLoggingFields.None); // polled often; not worth a line each time
app.MapVersoApi();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapSpaFallback();

await app.RunAsync();

public partial class Program;
