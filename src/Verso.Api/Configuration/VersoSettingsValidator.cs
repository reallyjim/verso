using Microsoft.Extensions.Options;

namespace Verso.Api.Configuration;

/// <summary>
/// Fails fast at startup, listing every missing or invalid variable by name.
/// It never includes values in its messages, so secrets cannot leak into logs.
/// </summary>
public sealed class VersoSettingsValidator : IValidateOptions<VersoSettings>
{
    public ValidateOptionsResult Validate(string? name, VersoSettings options)
    {
        var failures = new List<string>();

        if (options.DatabaseConnection is null)
        {
            Require(options.PostgresDb, VersoSettings.PostgresDbKey, failures, " (or set DATABASE_CONNECTION)");
            Require(options.PostgresUser, VersoSettings.PostgresUserKey, failures, " (or set DATABASE_CONNECTION)");
            Require(options.PostgresPassword, VersoSettings.PostgresPasswordKey, failures, " (or set DATABASE_CONNECTION)");
        }

        Require(options.AppBaseUrl, VersoSettings.AppBaseUrlKey, failures);
        Require(options.OpenLibraryUserAgent, VersoSettings.OpenLibraryUserAgentKey, failures);

        if (options.AppBaseUrl.Length > 0 && !IsHttpUrl(options.AppBaseUrl))
        {
            failures.Add($"{VersoSettings.AppBaseUrlKey} must be an absolute http(s) URL, for example http://localhost:8080.");
        }

        if (options.OpenLibraryBaseUrl is { } openLibrary && !IsHttpUrl(openLibrary))
        {
            failures.Add($"{VersoSettings.OpenLibraryBaseUrlKey} must be an absolute http(s) URL when set.");
        }

        if (options.OpenLibraryCoversBaseUrl is { } covers && !IsHttpUrl(covers))
        {
            failures.Add($"{VersoSettings.OpenLibraryCoversBaseUrlKey} must be an absolute http(s) URL when set.");
        }

        if (options.TrashRetentionDays < 1)
        {
            failures.Add($"{VersoSettings.TrashRetentionDaysKey} must be a whole number of days, 1 or more.");
        }

        if (options.ActivityRetentionDays < 1)
        {
            failures.Add($"{VersoSettings.ActivityRetentionDaysKey} must be a whole number of days, 1 or more.");
        }

        return failures.Count == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures.Select(f => $"Configuration error: {f}"));
    }

    private static bool IsHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static void Require(string? value, string key, List<string> failures, string hint = "")
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            failures.Add($"Required environment variable {key} is missing{hint}. See .env.example.");
        }
    }
}
