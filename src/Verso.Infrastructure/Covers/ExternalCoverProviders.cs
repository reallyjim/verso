using System.Text.Json;
using Microsoft.Extensions.Logging;
using Verso.Application.Covers;
using Verso.Domain.Catalog;
using Verso.Infrastructure.BookProviders;

namespace Verso.Infrastructure.Covers;

/// <summary>
/// Step 4: Google Books. Only when GOOGLE_BOOKS_API_KEY is set. Searches the volume by ISBN-13 and takes the
/// largest picture it offers, which is often small.
/// </summary>
public sealed class GoogleBooksCoverProvider(
    IHttpClientFactory clients, CoverFetchers fetchers, CoverRequestSpacer spacer, BookProviderOptions options,
    ILogger<GoogleBooksCoverProvider> logger) : ICoverProvider
{
    private const string ProviderName = "Google Books covers";

    // Largest first.
    private static readonly string[] Sizes = ["extraLarge", "large", "medium", "small", "thumbnail", "smallThumbnail"];

    private readonly CoverFetcher _fetcher = fetchers.Create(CoverClients.GoogleBooks, ProviderName);

    public string Name => "Google Books";

    public CoverSource Source => CoverSource.GoogleBooks;

    public async Task<CoverCandidate?> FindAsync(CoverQuery query, CancellationToken cancellationToken)
    {
        if (options.GoogleBooksApiKey is null || query.Isbn13 is not { } isbn13)
        {
            return null; // the key travels in a header set on the client (see BookProviderRegistration)
        }

        await spacer.WaitTurnAsync(cancellationToken);
        using var document = await ProviderHttp.GetJsonAsync(
            clients.CreateClient(GoogleBooksProvider.ClientName), GoogleBooksProvider.ClientName,
            $"books/v1/volumes?q=isbn:{isbn13}", logger, cancellationToken);
        if (document is null)
        {
            return null;
        }

        var volume = GoogleBooksProvider.FindVolume(document, isbn13);
        return ImageUrl(volume) is { } url ? await CoverCandidates.FromAsync(_fetcher, url, Source, cancellationToken) : null;
    }

    /// <summary>
    /// The largest size present in <c>volumeInfo.imageLinks</c>, over https (Google lists http links), without
    /// the page-curl effect (<c>edge=curl</c>) it draws on thumbnails.
    /// </summary>
    internal static Uri? ImageUrl(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("volumeInfo", out var volume)
            || !volume.TryGetProperty("imageLinks", out var links))
        {
            return null;
        }

        var link = Sizes.Select(size => links.String(size)).FirstOrDefault(l => !string.IsNullOrWhiteSpace(l));
        if (link is null || !Uri.TryCreate(link.Replace("&edge=curl", "", StringComparison.Ordinal).Replace("edge=curl&", "", StringComparison.Ordinal),
                UriKind.Absolute, out var uri))
        {
            return null;
        }

        return new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
    }
}

/// <summary>
/// Step 6: LibraryThing, only when LIBRARYTHING_DEV_KEY is set. Its status is unverified (docs/SPEC.md 10.1): the
/// 1x1 transparent picture it returns for a missing cover is rejected like any picture under 100 pixels.
/// </summary>
public sealed class LibraryThingCoverProvider(CoverFetchers fetchers, BookProviderOptions options) : ICoverProvider
{
    private readonly CoverFetcher _fetcher = fetchers.Create(CoverClients.LibraryThing, "LibraryThing covers");

    public string Name => "LibraryThing";

    public CoverSource Source => CoverSource.LibraryThing;

    public async Task<CoverCandidate?> FindAsync(CoverQuery query, CancellationToken cancellationToken)
    {
        if (options.LibraryThingDevKey is not { Length: > 0 } key || (query.Isbn13 ?? query.Isbn10) is not { } isbn
            || !Uri.TryCreate($"https://covers.librarything.com/devkey/{Uri.EscapeDataString(key)}/large/isbn/{isbn}", UriKind.Absolute, out var url))
        {
            return null;
        }

        return await CoverCandidates.FromAsync(_fetcher, url, Source, cancellationToken);
    }
}
