using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Verso.Application.Covers;
using Verso.Application.Lookup;
using Verso.Domain.Catalog;
using Verso.Infrastructure.BookProviders;

namespace Verso.Infrastructure.Covers;

/// <summary>Open Library's cover service and the records the cover chain reads (docs/SPEC.md 10.1).</summary>
internal static partial class OpenLibraryCovers
{
    public const string ProviderName = "Open Library covers";

    /// <summary>
    /// A large cover. <c>default=false</c> makes a missing cover a 404 instead of a blank image, and the
    /// identifier is checked so data from the provider cannot steer the request elsewhere.
    /// </summary>
    public static Uri? Url(BookProviderOptions options, string kind, string identifier)
    {
        if (!IdentifierPattern().IsMatch(identifier))
        {
            return null;
        }

        var baseUrl = options.OpenLibraryCoversBaseUrl ?? BookProviderOptions.DefaultOpenLibraryCoversBaseUrl;
        return new Uri(baseUrl, $"b/{kind}/{identifier}-L.jpg?default=false");
    }

    [GeneratedRegex(@"^[A-Za-z0-9]{1,20}$")]
    private static partial Regex IdentifierPattern();
}

/// <summary>Step 1: by the cover ID in the edition's record. Not rate-limited like ISBN access.</summary>
public sealed class OpenLibraryCoverIdProvider(CoverFetchers fetchers, BookProviderOptions options) : ICoverProvider
{
    private readonly CoverFetcher _fetcher = fetchers.Create(CoverClients.OpenLibrary, OpenLibraryCovers.ProviderName);

    public string Name => "Open Library (cover ID)";

    public CoverSource Source => CoverSource.OpenLibraryCoverId;

    public async Task<CoverCandidate?> FindAsync(CoverQuery query, CancellationToken cancellationToken)
    {
        // Zero and negative IDs are Open Library's way of saying "no cover".
        var id = query.CoverIds.FirstOrDefault(i => i > 0);
        return id > 0 && OpenLibraryCovers.Url(options, "id", id.ToString(System.Globalization.CultureInfo.InvariantCulture)) is { } url
            ? await CoverCandidates.FromAsync(_fetcher, url, Source, cancellationToken)
            : null;
    }
}

/// <summary>Step 2: by the edition's Open Library key (OLID). Not rate-limited like ISBN access.</summary>
public sealed class OpenLibraryOlidProvider(CoverFetchers fetchers, BookProviderOptions options) : ICoverProvider
{
    private readonly CoverFetcher _fetcher = fetchers.Create(CoverClients.OpenLibrary, OpenLibraryCovers.ProviderName);

    public string Name => "Open Library (OLID)";

    public CoverSource Source => CoverSource.OpenLibraryOlid;

    public async Task<CoverCandidate?> FindAsync(CoverQuery query, CancellationToken cancellationToken) =>
        query.Olid is { } olid && OpenLibraryCovers.Url(options, "olid", olid) is { } url
            ? await CoverCandidates.FromAsync(_fetcher, url, Source, cancellationToken)
            : null;
}

/// <summary>
/// Step 3: by ISBN-13, then ISBN-10: at most two requests. Open Library limits access by identifiers other
/// than cover ID and OLID, so this comes after steps 1 and 2.
/// </summary>
public sealed class OpenLibraryIsbnProvider(CoverFetchers fetchers, BookProviderOptions options) : ICoverProvider
{
    private readonly CoverFetcher _fetcher = fetchers.Create(CoverClients.OpenLibrary, OpenLibraryCovers.ProviderName);

    public string Name => "Open Library (ISBN)";

    public CoverSource Source => CoverSource.OpenLibraryIsbn;

    public async Task<CoverCandidate?> FindAsync(CoverQuery query, CancellationToken cancellationToken)
    {
        foreach (var isbn in new[] { query.Isbn13, query.Isbn10 }.OfType<string>())
        {
            if (OpenLibraryCovers.Url(options, "isbn", isbn) is { } url
                && await CoverCandidates.FromAsync(_fetcher, url, Source, cancellationToken) is { } candidate)
            {
                return candidate;
            }
        }

        return null;
    }
}

/// <summary>
/// Step 5: another edition of the same work. One request for the work's editions (up to 50); the first with a
/// cover, preferring the same language and format, and not one whose covers step 1 already tried.
/// </summary>
public sealed partial class OpenLibraryOtherEditionProvider(
    IHttpClientFactory clients, CoverFetchers fetchers, CoverRequestSpacer spacer, BookProviderOptions options,
    ILogger<OpenLibraryOtherEditionProvider> logger) : ICoverProvider
{
    private const int MaxEditions = 50;

    private readonly CoverFetcher _fetcher = fetchers.Create(CoverClients.OpenLibrary, OpenLibraryCovers.ProviderName);

    public string Name => "Open Library (another edition)";

    public CoverSource Source => CoverSource.OtherEdition;

    public async Task<CoverCandidate?> FindAsync(CoverQuery query, CancellationToken cancellationToken)
    {
        if (query.WorkKey is not { } work || !WorkPattern().IsMatch(work))
        {
            return null;
        }

        await spacer.WaitTurnAsync(cancellationToken);
        using var document = await ProviderHttp.GetJsonAsync(
            clients.CreateClient(OpenLibraryProvider.ClientName), OpenLibraryProvider.ClientName,
            $"works/{work}/editions.json?limit={MaxEditions}", logger, cancellationToken);
        if (document is null)
        {
            return null;
        }

        var best = document.RootElement.Array("entries")
            .Select(entry => (Entry: entry, CoverId: entry.Array("covers").Where(c => c.ValueKind == JsonValueKind.Number)
                .Select(c => c.TryGetInt64(out var id) ? id : 0).FirstOrDefault(id => id > 0 && !query.CoverIds.Contains(id))))
            .Where(x => x.CoverId > 0)
            .Select(x => (x.CoverId, Score: Score(x.Entry, query)))
            .OrderByDescending(x => x.Score) // stable: ties keep Open Library's order
            .FirstOrDefault();
        return best.CoverId > 0 && OpenLibraryCovers.Url(options, "id", best.CoverId.ToString(System.Globalization.CultureInfo.InvariantCulture)) is { } url
            ? await CoverCandidates.FromAsync(_fetcher, url, Source, cancellationToken)
            : null;
    }

    /// <summary>The same language matters more than the same format: a cover in the wrong language is the wrong book to look at.</summary>
    private static int Score(JsonElement entry, CoverQuery query)
    {
        var language = entry.Array("languages").Select(l => l.String("key")?.Split('/').LastOrDefault()).FirstOrDefault();
        var sameLanguage = query.Language is { Length: > 0 } && string.Equals(language, query.Language, StringComparison.OrdinalIgnoreCase);
        var sameFormat = query.Format is { } format && ProviderHttp.Format(entry.String("physical_format")) == format;
        return (sameLanguage ? 2 : 0) + (sameFormat ? 1 : 0);
    }

    [GeneratedRegex(@"^OL\d+W$")]
    private static partial Regex WorkPattern();
}

/// <summary>Reads Open Library's record of an edition for the cover IDs and the work (docs/SPEC.md 10.2).</summary>
public sealed partial class OpenLibraryCoverRecords(
    IHttpClientFactory clients, CoverRequestSpacer spacer, ILogger<OpenLibraryCoverRecords> logger) : ICoverRecordSource
{
    public async Task<CoverRecord?> FindAsync(string olid, CancellationToken cancellationToken)
    {
        if (!EditionKeyPattern().IsMatch(olid))
        {
            return null;
        }

        await spacer.WaitTurnAsync(cancellationToken);
        using var document = await ProviderHttp.GetJsonAsync(
            clients.CreateClient(OpenLibraryProvider.ClientName), OpenLibraryProvider.ClientName, $"books/{olid}.json", logger, cancellationToken);
        if (document is null)
        {
            return null;
        }

        var root = document.RootElement;
        var coverIds = root.Array("covers")
            .Where(c => c.ValueKind == JsonValueKind.Number)
            .Select(c => c.TryGetInt64(out var id) ? id : 0)
            .ToList();
        var workKey = root.Array("works").Select(w => w.String("key")?.Split('/').LastOrDefault()).FirstOrDefault(k => k is not null);
        return new CoverRecord(coverIds, workKey);
    }

    [GeneratedRegex(@"^OL\d+M$")]
    private static partial Regex EditionKeyPattern();
}

internal static class CoverCandidates
{
    public static async Task<CoverCandidate?> FromAsync(CoverFetcher fetcher, Uri url, CoverSource source, CancellationToken cancellationToken) =>
        await fetcher.DownloadAsync(url, cancellationToken) is { } image ? new CoverCandidate(image.Data, image.ContentType, source) : null;
}
