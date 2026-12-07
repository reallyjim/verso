using DotNetEnv;
using Microsoft.Extensions.Options;
using Verso.Api.Configuration;
using Verso.Api.Hosting;
using Verso.Application.Libraries;
using Verso.Infrastructure.Persistence;

// `dotnet Verso.Api.dll migrate` applies database migrations and exits (docs/SPEC.md 6). Docker Compose
// runs it as a one-off service before the app starts.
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

builder.Services
    .AddOptions<VersoSettings>()
    .Configure<IConfiguration>((settings, configuration) => settings.Load(configuration))
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<VersoSettings>, VersoSettingsValidator>();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddVersoPersistence(provider => provider.GetRequiredService<IOptions<VersoSettings>>().Value.ConnectionString());

// No user is signed in yet, so no library is current and library-scoped data is invisible.
// Slice (c) replaces this with the signed-in user's library.
builder.Services.AddScoped<ICurrentLibrary>(_ => new FixedCurrentLibrary(null));

builder.Services.AddHealthChecks();

var app = builder.Build();

if (migrateOnly)
{
    await app.Services.MigrateDatabaseAsync(CancellationToken.None);
    app.Logger.LogInformation("Database migrations applied");
    return;
}

// Development applies migrations at startup for convenience; other environments use the migrate command.
if (app.Environment.IsDevelopment())
{
    await app.Services.MigrateDatabaseAsync(CancellationToken.None);
}

app.UseSecurityHeaders();

// The compiled SPA is copied into wwwroot by the Docker build and served from the same origin as the API.
app.UseSpaStaticFiles();

// Routing must come after the static files. Otherwise the SPA fallback endpoint matches every path first
// and the static file middleware, which skips requests that already have an endpoint, never serves /assets.
app.UseRouting();

app.MapHealthChecks("/healthz").AllowAnonymous();

app.MapSpaFallback();

await app.RunAsync();

public partial class Program;
