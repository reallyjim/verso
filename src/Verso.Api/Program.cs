using DotNetEnv;
using Microsoft.Extensions.Options;
using Verso.Api.Configuration;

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

builder.Services.AddHealthChecks();

var app = builder.Build();

// The compiled SPA is copied into wwwroot by the Docker build and served from the same origin as the API.
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapHealthChecks("/healthz").AllowAnonymous();

// Client-side routes fall back to the SPA. Anything under /api that does not match stays a real 404.
app.MapFallbackToFile("{*path:regex(^(?!api(/|$)).*$)}", "index.html");

app.Run();

public partial class Program;
