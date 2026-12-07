using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Verso.Application.Lookup;
using Verso.Domain.Catalog;
using Verso.Domain.Common;

namespace Verso.Infrastructure.BookProviders;

/// <summary>
/// Open Library, the primary provider (docs/SPEC.md 8.2). Three steps, because the edition record alone has
/// neither author names nor a real synopsis:
/// 1. <c>/isbn/{isbn}.json</c>: the edition (Open Library redirects to <c>/books/{key}.json</c>);
/// 2. <c>/works/{key}.json</c>: the work, for the description, subjects and (usually) the author keys;
/// 3. <c>/authors/{key}.json</c> for each author, in parallel, for their names.
/// The cover is <c>covers.openlibrary.org/b/isbn/{isbn}-L.jpg?default=false</c> (404 when there is none),
/// downloaded later by the lookup.
/// Only step 1 must succeed; if 2 or 3 fail, the result is partial and the fallback provider fills the gaps.
/// The HttpClient is configured in <see cref="BookProviderRegistration"/> (base URL, User-Agent, resilience).
/// </summary>
public sealed partial class OpenLibraryProvider(HttpClient http, BookProviderOptions options, ILogger<OpenLibraryProvider> logger)
    : IBookMetadataProvider
{
    public const string ClientName = "OpenLibrary";
    private const int MaxAuthors = 10;

    public async Task<BookMetadata?> FindByIsbnAsync(Isbn isbn, CancellationToken cancellationToken)
    {
        using var editionDocument = await ProviderHttp.GetJsonAsync(http, ClientName, $"isbn/{isbn.Isbn13}.json", logger, cancellationToken);
        if (editionDocument is null)
        {
            return null;
        }

        var edition = editionDocument.RootElement;
        var workKey = edition.Array("works").Select(w => w.String("key")).FirstOrDefault(IsKey);
        using var workDocument = workKey is null
            ? null
            : await ProviderHttp.TryGetJsonAsync(http, ClientName, $"{workKey.TrimStart('/')}.json", logger, cancellationToken);
        var work = workDocument?.RootElement;

        // Author keys sit on the edition for some records and on the work for most.
        var authorKeys = edition.Array("authors").Select(a => a.String("key"))
            .Concat(work?.Array("authors").Select(a => a.TryGetProperty("author", out var author) ? author.String("key") : null) ?? [])
            .Where(IsKey)
            .Select(key => key!)
            .Distinct()
            .Take(MaxAuthors)
            .ToList();
        var authors = (await Task.WhenAll(authorKeys.Select(key => AuthorAsync(key, cancellationToken))))
            .OfType<ProviderAuthor>()
            .ToList();

        return new BookMetadata(
            EditionSource.OpenLibrary,
            SourceKey: LastSegment(edition.String("key")),
            Title: edition.String("title"),
            Authors: authors,
            Subtitle: edition.String("subtitle"),
            EditionStatement: edition.String("edition_name"),
            Publisher: edition.Strings("publishers").FirstOrDefault(),
            PublicationYear: ProviderHttp.Year(edition.String("publish_date")),
            PageCount: edition.Int("number_of_pages"),
            Language: LastSegment(edition.Array("languages").Select(l => l.String("key")).FirstOrDefault()),
            Description: Description(edition) ?? (work is { } w ? Description(w) : null),
            Format: ProviderHttp.Format(edition.String("physical_format")),
            Subjects: edition.Strings("subjects").Concat(work?.Strings("subjects") ?? []).ToList(),
            CoverUrl: new Uri(
                options.OpenLibraryCoversBaseUrl ?? BookProviderOptions.DefaultOpenLibraryCoversBaseUrl,
                $"b/isbn/{isbn.Isbn13}-L.jpg?default=false"));
    }

    private async Task<ProviderAuthor?> AuthorAsync(string key, CancellationToken cancellationToken)
    {
        using var document = await ProviderHttp.TryGetJsonAsync(http, ClientName, $"{key.TrimStart('/')}.json", logger, cancellationToken);
        var name = document?.RootElement.String("name") ?? document?.RootElement.String("personal_name");
        return string.IsNullOrWhiteSpace(name) ? null : new ProviderAuthor(name, LastSegment(key));
    }

    /// <summary>A description is either a plain string or an object such as { "type": "/type/text", "value": "..." }.</summary>
    private static string? Description(JsonElement record) =>
        record.TryGetProperty("description", out var description)
            ? description.ValueKind == JsonValueKind.String ? description.GetString() : description.String("value")
            : null;

    /// <summary>"/authors/OL26320A" becomes "OL26320A"; "/languages/eng" becomes "eng".</summary>
    private static string? LastSegment(string? key) => key?.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();

    /// <summary>Only well-formed keys are followed, so data from the provider cannot steer requests elsewhere.</summary>
    private static bool IsKey(string? key) => key is not null && KeyPattern().IsMatch(key);

    [GeneratedRegex(@"^/(works|authors)/OL\d+[WA]$")]
    private static partial Regex KeyPattern();
}
