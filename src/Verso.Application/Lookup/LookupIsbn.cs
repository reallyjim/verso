using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Application.Covers;
using Verso.Domain.Catalog;
using Verso.Domain.Common;

namespace Verso.Application.Lookup;

public sealed record LookupIsbnRequest(string Isbn);

/// <summary>How a lookup ended. Not finding a book is an ordinary answer, not an error.</summary>
public enum LookupOutcome
{
    /// <summary><see cref="IsbnLookupResult.Edition"/> holds the edition, from the catalog or a provider.</summary>
    Found,

    /// <summary>No provider knows this ISBN. The user can enter the book by hand.</summary>
    NotFound,

    /// <summary>A provider could not be reached and none had the book. The user can enter it by hand or retry later.</summary>
    ProviderUnavailable,
}

/// <summary>
/// The answer to an ISBN lookup (docs/SPEC.md 8.1 and 11.2). <see cref="OwnedCopies"/> counts the current
/// library's copies of the edition, so the UI can warn "You already own this edition".
/// <see cref="FromCatalog"/> is true when the edition was already in the shared catalog (no provider was asked).
/// </summary>
public sealed record IsbnLookupResult(
    LookupOutcome Outcome,
    string Isbn13,
    EditionDto? Edition,
    int OwnedCopies,
    bool FromCatalog);

/// <summary>
/// Looks up an ISBN (docs/SPEC.md 8.1): the shared catalog first, then each provider in order until one has
/// a complete record. A new result is saved to the catalog, so the next lookup of the same ISBN, by anyone,
/// makes no external calls. A provider failure never blocks the user: it becomes an outcome they can act on.
/// </summary>
public sealed class LookupIsbn(
    IEditionRepository editions,
    ICopyRepository copies,
    IEnumerable<IBookMetadataProvider> providers,
    EditionWriter editionWriter,
    CoverImages coverImages,
    LookupMissCache misses,
    IUnitOfWork unitOfWork,
    TimeProvider time)
{
    public async Task<IsbnLookupResult> HandleAsync(LookupIsbnRequest request, CancellationToken cancellationToken)
    {
        var isbn = Isbn.Parse(request.Isbn); // an invalid ISBN is a 400 on the "isbn" field

        var known = await editions.FindByIsbnAsync(isbn.Isbn13, cancellationToken);
        if (known is not null)
        {
            return await FoundAsync(known, isbn, fromCatalog: true, cancellationToken);
        }

        var now = time.GetUtcNow();
        if (misses.IsRecentMiss(isbn.Isbn13, now))
        {
            return Empty(LookupOutcome.NotFound, isbn);
        }

        var results = new List<BookMetadata>();
        var anyUnavailable = false;
        foreach (var provider in providers)
        {
            try
            {
                if (await provider.FindByIsbnAsync(isbn, cancellationToken) is { } result)
                {
                    results.Add(result);
                    if (result.IsComplete)
                    {
                        break; // the fallback is only for missing or incomplete results (docs/SPEC.md 8.3)
                    }
                }
            }
            catch (BookProviderUnavailableException)
            {
                anyUnavailable = true; // the provider logged the cause; try the next one
            }
        }

        if (BookMetadata.Merge(results) is not { } data)
        {
            if (anyUnavailable)
            {
                return Empty(LookupOutcome.ProviderUnavailable, isbn); // not cached: it may work next time
            }

            misses.Remember(isbn.Isbn13, now);
            return Empty(LookupOutcome.NotFound, isbn);
        }

        var edition = await editionWriter.CreateFromProviderAsync(data, isbn, now, cancellationToken);
        if (data.CoverUrl is { } coverUrl)
        {
            // Downloaded once, when the edition enters the catalog (docs/SPEC.md 10). No cover is no problem.
            edition.SetCover(await coverImages.TryStoreDownloadAsync(coverUrl, cancellationToken));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await FoundAsync(edition, isbn, fromCatalog: false, cancellationToken);
    }

    private async Task<IsbnLookupResult> FoundAsync(Edition edition, Isbn isbn, bool fromCatalog, CancellationToken cancellationToken) =>
        new(LookupOutcome.Found, isbn.Isbn13, edition.ToDto(), await copies.CountOfEditionAsync(edition.Id, cancellationToken), fromCatalog);

    private static IsbnLookupResult Empty(LookupOutcome outcome, Isbn isbn) => new(outcome, isbn.Isbn13, null, 0, false);
}
