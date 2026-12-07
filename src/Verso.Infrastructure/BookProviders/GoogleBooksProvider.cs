using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Verso.Application.Lookup;
using Verso.Domain.Catalog;
using Verso.Domain.Common;

namespace Verso.Infrastructure.BookProviders;

/// <summary>
/// Google Books, the optional fallback (docs/SPEC.md 8.3): <c>/books/v1/volumes?q=isbn:{isbn}</c>. Switched off
/// (returns null without calling anything) unless GOOGLE_BOOKS_API_KEY is set. The key travels in the
/// X-Goog-Api-Key header, configured in <see cref="BookProviderRegistration"/>, so it never appears in a URL or log.
/// </summary>
public sealed partial class GoogleBooksProvider(HttpClient http, BookProviderOptions options, ILogger<GoogleBooksProvider> logger)
    : IBookMetadataProvider
{
    public const string ClientName = "GoogleBooks";

    /// <summary>Where Google Books serves cover images.</summary>
    public const string CoverHost = "books.google.com";

    public async Task<BookMetadata?> FindByIsbnAsync(Isbn isbn, CancellationToken cancellationToken)
    {
        if (options.GoogleBooksApiKey is null)
        {
            return null;
        }

        using var document = await ProviderHttp.GetJsonAsync(
            http, ClientName, $"books/v1/volumes?q=isbn:{isbn.Isbn13}", logger, cancellationToken);
        if (document is null)
        {
            return null;
        }

        // Prefer the volume that lists this exact ISBN; the search can return near matches.
        var items = document.RootElement.Array("items").ToList();
        var item = items.FirstOrDefault(i => Identifiers(i).Contains(isbn.Isbn13))
            is { ValueKind: JsonValueKind.Object } exact ? exact : items.FirstOrDefault();
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("volumeInfo", out var volume))
        {
            return null;
        }

        return new BookMetadata(
            EditionSource.GoogleBooks,
            SourceKey: item.String("id"),
            Title: volume.String("title"),
            Authors: volume.Strings("authors").Select(name => new ProviderAuthor(name)).ToList(),
            Subtitle: volume.String("subtitle"),
            Publisher: volume.String("publisher"),
            PublicationYear: ProviderHttp.Year(volume.String("publishedDate")),
            PageCount: volume.Int("pageCount"),
            Language: volume.String("language"),
            Description: PlainText(volume.String("description")),
            Subjects: volume.Strings("categories").ToList(),
            CoverUrl: CoverUrl(volume));
    }

    /// <summary>
    /// The largest image link offered, over HTTPS (Google lists http:// links), without the page-curl effect
    /// Google draws on thumbnails.
    /// </summary>
    private static Uri? CoverUrl(JsonElement volume)
    {
        if (!volume.TryGetProperty("imageLinks", out var links))
        {
            return null;
        }

        var link = new[] { "large", "medium", "small", "thumbnail", "smallThumbnail" }
            .Select(size => links.String(size))
            .FirstOrDefault(l => l is not null);
        if (link is null || !Uri.TryCreate(link.Replace("&edge=curl", "", StringComparison.Ordinal), UriKind.Absolute, out var uri)
            || uri.Host != CoverHost)
        {
            return null;
        }

        return new UriBuilder(uri) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
    }

    private static IEnumerable<string?> Identifiers(JsonElement item) =>
        item.TryGetProperty("volumeInfo", out var volume)
            ? volume.Array("industryIdentifiers").Select(i => i.String("identifier"))
            : [];

    /// <summary>
    /// Google's descriptions may contain simple HTML (&lt;p&gt;, &lt;br&gt;, &lt;b&gt;). The app shows text, never HTML, so
    /// line breaks are kept and every other tag is removed.
    /// </summary>
    private static string? PlainText(string? html)
    {
        if (html is null)
        {
            return null;
        }

        var withBreaks = LineBreakTags().Replace(html, "\n");
        return WebUtility.HtmlDecode(AnyTag().Replace(withBreaks, "")).Trim();
    }

    [GeneratedRegex(@"<\s*(br|/p)\s*/?\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreakTags();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex AnyTag();
}
