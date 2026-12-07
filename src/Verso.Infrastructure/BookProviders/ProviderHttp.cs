using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Polly.CircuitBreaker;
using Polly.Timeout;
using Verso.Application.Lookup;
using Verso.Domain.Catalog;

namespace Verso.Infrastructure.BookProviders;

/// <summary>Shared HTTP and JSON helpers for the book providers.</summary>
internal static partial class ProviderHttp
{
    /// <summary>
    /// GETs a JSON document. Returns null for 404 (the provider has no such record). Any other failure (an
    /// error status, a timeout after the retry, an open circuit breaker, a body that is not JSON) is logged and
    /// thrown as <see cref="BookProviderUnavailableException"/>. The caller's own cancellation passes through.
    /// Paths are logged without query strings, which may carry an API key.
    /// </summary>
    public static async Task<JsonDocument?> GetJsonAsync(
        HttpClient http, string provider, string path, ILogger logger, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("{Provider} answered {StatusCode} for {Path}", provider, (int)response.StatusCode, WithoutQuery(path));
                throw new BookProviderUnavailableException(provider);
            }

            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TimeoutRejectedException
                                              or BrokenCircuitException or JsonException
                                          || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(exception, "{Provider} could not be reached for {Path}", provider, WithoutQuery(path));
            throw new BookProviderUnavailableException(provider, exception);
        }
    }

    /// <summary>Like <see cref="GetJsonAsync"/>, for optional extra data: a failure is logged and treated as "none".</summary>
    public static async Task<JsonDocument?> TryGetJsonAsync(
        HttpClient http, string provider, string path, ILogger logger, CancellationToken cancellationToken)
    {
        try
        {
            return await GetJsonAsync(http, provider, path, logger, cancellationToken);
        }
        catch (BookProviderUnavailableException)
        {
            return null;
        }
    }

    public static string? String(this JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    public static int? Int(this JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.Number
        && value.TryGetInt32(out var number)
            ? number
            : null;

    public static IEnumerable<JsonElement> Array(this JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(property, out var value)
        && value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray()
            : [];

    public static IEnumerable<string> Strings(this JsonElement element, string property) =>
        element.Array(property).Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!);

    /// <summary>The first four-digit year in a free-form date such as "2012", "January 1938" or "2005-10-01".</summary>
    public static int? Year(string? date) =>
        date is not null && YearPattern().Match(date) is { Success: true } match ? int.Parse(match.Value) : null;

    /// <summary>Maps a provider's format description ("Mass Market Paperback", "hardback", ...) to a <see cref="BookFormat"/>.</summary>
    public static BookFormat? Format(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        null => null,
        var t when t.Contains("mass market", StringComparison.Ordinal) => BookFormat.MassMarketPaperback,
        var t when t.Contains("hardcover", StringComparison.Ordinal) || t.Contains("hardback", StringComparison.Ordinal)
                   || t.Contains("hard cover", StringComparison.Ordinal) || t == "library binding" => BookFormat.Hardcover,
        var t when t.Contains("paperback", StringComparison.Ordinal) || t.Contains("softcover", StringComparison.Ordinal)
                   || t.Contains("soft cover", StringComparison.Ordinal) => BookFormat.Paperback,
        var t when t.Contains("ebook", StringComparison.Ordinal) || t.Contains("e-book", StringComparison.Ordinal)
                   || t.Contains("kindle", StringComparison.Ordinal) => BookFormat.Ebook,
        var t when t.Contains("audio", StringComparison.Ordinal) => BookFormat.Audiobook,
        _ => null,
    };

    private static string WithoutQuery(string path) => path.Split('?')[0];

    [GeneratedRegex(@"(?<!\d)\d{4}(?!\d)")]
    private static partial Regex YearPattern();
}
