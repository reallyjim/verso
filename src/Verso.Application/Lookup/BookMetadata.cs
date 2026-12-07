using Verso.Domain.Catalog;
using Verso.Domain.Common;

namespace Verso.Application.Lookup;

/// <summary>
/// An external book database, such as Open Library or Google Books (docs/SPEC.md 8). Implementations live in
/// Infrastructure; the lookup use case tries them in registration order.
/// </summary>
public interface IBookMetadataProvider
{
    /// <summary>
    /// The provider's data for this ISBN, or null when it has none (or is switched off, e.g. no API key).
    /// Throws <see cref="BookProviderUnavailableException"/> when the provider cannot be reached or answers
    /// with an error, so "not found" is never confused with "couldn't ask".
    /// </summary>
    Task<BookMetadata?> FindByIsbnAsync(Isbn isbn, CancellationToken cancellationToken);
}

/// <summary>The provider timed out, failed, or its circuit breaker is open.</summary>
public sealed class BookProviderUnavailableException(string provider, Exception? innerException = null)
    : Exception($"The book provider {provider} is unavailable.", innerException)
{
    public string Provider { get; } = provider;
}

public sealed record ProviderAuthor(string Name, string? ProviderKey = null);

/// <summary>
/// What a provider knows about an edition, already mapped to the edition's fields but not yet validated:
/// providers return partial and sometimes odd data (docs/SPEC.md 8.4), which <see cref="EditionFromProvider"/>
/// cleans up before an <see cref="Edition"/> is created.
/// </summary>
public sealed record BookMetadata(
    EditionSource Source,
    string? SourceKey,
    string? Title,
    IReadOnlyList<ProviderAuthor> Authors,
    string? Subtitle = null,
    string? EditionStatement = null,
    string? Publisher = null,
    int? PublicationYear = null,
    int? PageCount = null,
    string? Language = null,
    string? Description = null,
    BookFormat? Format = null,
    IReadOnlyList<string>? Subjects = null,
    Uri? CoverUrl = null)
{
    public bool HasTitle => !string.IsNullOrWhiteSpace(Title);

    /// <summary>Good enough to stop asking other providers: a title and at least one author (docs/SPEC.md 8.3).</summary>
    public bool IsComplete => HasTitle && Authors.Any(a => !string.IsNullOrWhiteSpace(a.Name));

    /// <summary>
    /// Combines results in provider order: each field comes from the first provider that has it, so a
    /// fallback only fills the primary's gaps. Source and key belong to the provider that supplied the title.
    /// Null when no result has a title, which counts as "not found".
    /// </summary>
    public static BookMetadata? Merge(IReadOnlyList<BookMetadata> results)
    {
        var lead = results.FirstOrDefault(r => r.HasTitle);
        if (lead is null)
        {
            return null;
        }

        T? First<T>(Func<BookMetadata, T?> field) where T : class =>
            results.Select(field).FirstOrDefault(v => v is not null && (v is not string s || !string.IsNullOrWhiteSpace(s)));
        TValue? FirstValue<TValue>(Func<BookMetadata, TValue?> field) where TValue : struct =>
            results.Select(field).FirstOrDefault(v => v.HasValue);

        return lead with
        {
            Authors = results.Select(r => r.Authors).FirstOrDefault(a => a.Count > 0) ?? [],
            Subtitle = First(r => r.Subtitle),
            EditionStatement = First(r => r.EditionStatement),
            Publisher = First(r => r.Publisher),
            PublicationYear = FirstValue(r => r.PublicationYear),
            PageCount = FirstValue(r => r.PageCount),
            Language = First(r => r.Language),
            Description = First(r => r.Description),
            Format = FirstValue(r => r.Format),
            Subjects = results.Select(r => r.Subjects).FirstOrDefault(s => s is { Count: > 0 }) ?? [],
            CoverUrl = First(r => r.CoverUrl),
        };
    }
}
