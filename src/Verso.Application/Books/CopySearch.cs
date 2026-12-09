using System.Text;
using Verso.Application.Common;
using Verso.Domain.Catalog;
using Verso.Domain.Common;
using Verso.Domain.Libraries;

namespace Verso.Application.Books;

/// <summary>
/// What the library page can sort by (docs/SPEC.md 9). <see cref="Relevance"/> only applies to a search.
/// <see cref="Tag"/> orders by a copy's alphabetically first tag: tags replace a genre field (docs/SPEC.md 3).
/// </summary>
public enum CopySort
{
    Relevance,
    Title,
    Author,
    Tag,
    PublicationYear,
    DateAdded,
    DateAcquired,
    PageCount,
}

public enum SortDirection
{
    Asc,
    Desc,
}

/// <summary>
/// The search box, filters and sort of the library page as they arrive from the query string (docs/SPEC.md 9).
/// Everything is optional; <see cref="ListCopies"/> validates and normalizes it into a <see cref="CopyFilter"/>.
/// </summary>
public sealed record CopyListQuery(
    string? Q = null,
    string? Author = null,
    string? Tag = null,
    BookFormat? Format = null,
    CopyCondition? Condition = null,
    ReadingStatus? ReadingStatus = null,
    bool? Signed = null,
    bool? FirstEdition = null,
    bool? Rare = null,
    string? Location = null,
    int? YearFrom = null,
    int? YearTo = null,
    DateOnly? AcquiredFrom = null,
    DateOnly? AcquiredTo = null,
    CopySort? Sort = null,
    SortDirection? Dir = null);

/// <summary>
/// A validated filter, ready for the repository. Text values are trimmed; <see cref="Author"/> and
/// <see cref="Tag"/> are normalized the way people and tags store their names, so they compare exactly.
/// </summary>
public sealed record CopyFilter(
    SearchText? Search,
    string? Author,
    string? Tag,
    BookFormat? Format,
    CopyCondition? Condition,
    ReadingStatus? ReadingStatus,
    bool? Signed,
    bool? FirstEdition,
    bool? Rare,
    string? Location,
    int? YearFrom,
    int? YearTo,
    DateOnly? AcquiredFrom,
    DateOnly? AcquiredTo)
{
    public static readonly CopyFilter None = new(null, null, null, null, null, null, null, null, null, null, null, null, null, null);
}

public sealed record CopyOrder(CopySort Sort, SortDirection Direction);

/// <summary>
/// The search box text split into what the database can match safely (docs/SPEC.md 9). <see cref="Terms"/> are
/// lower-case runs of letters and digits, so they can go into a full-text prefix query or a LIKE pattern without
/// escaping. <see cref="IsbnPrefix"/> is set when the text looks like (the start of) an ISBN, and
/// <see cref="Isbn13"/> when it is a complete, valid ISBN-10 or ISBN-13.
/// </summary>
public sealed record SearchText(string Text, IReadOnlyList<string> Terms, string? IsbnPrefix, string? Isbn13)
{
    public const int MaxLength = 200;
    public const int MaxTerms = 8;

    /// <summary>The shortest ISBN fragment worth searching; shorter digit runs match too many books.</summary>
    public const int MinIsbnPrefixLength = 4;

    /// <summary>Null when the text holds nothing to search for (only spaces or punctuation).</summary>
    public static SearchText? Parse(string? input)
    {
        var text = input?.Trim() ?? "";
        var terms = Words(text).Distinct().Take(MaxTerms).ToList();
        if (terms.Count == 0)
        {
            return null;
        }

        // An ISBN is typed or pasted with or without hyphens and spaces; X can only be the last character.
        var compact = string.Concat(text.Where(c => c is not ('-' or ' '))).ToUpperInvariant();
        var looksLikeIsbn = compact.Length is >= MinIsbnPrefixLength and <= 13
            && compact[..^1].All(char.IsAsciiDigit)
            && (char.IsAsciiDigit(compact[^1]) || compact[^1] == 'X');
        var isbn13 = Isbn.TryParse(text, out var isbn) ? isbn.Isbn13 : null;

        return new SearchText(text, terms, looksLikeIsbn ? compact : null, isbn13);
    }

    private static IEnumerable<string> Words(string text)
    {
        var word = new StringBuilder();
        foreach (var c in text)
        {
            if (char.IsLetterOrDigit(c))
            {
                word.Append(char.ToLowerInvariant(c));
            }
            else if (word.Length > 0)
            {
                yield return word.ToString();
                word.Clear();
            }
        }

        if (word.Length > 0)
        {
            yield return word.ToString();
        }
    }
}

/// <summary>
/// The library page: the current library's copies matching a search and filters, sorted and paged
/// (docs/SPEC.md 9). Without a search the default order is newest first; with one, best match first.
/// </summary>
public sealed class ListCopies(ICopyRepository copies)
{
    public Task<PagedResult<CopySummary>> HandleAsync(CopyListQuery query, Paging paging, CancellationToken cancellationToken)
    {
        var (filter, order) = Validate(query);
        return copies.ListAsync(filter, order, paging, cancellationToken);
    }

    /// <summary>Checks and normalizes the query; shared with export, which takes the same filter parameters.</summary>
    public static (CopyFilter Filter, CopyOrder Order) Validate(CopyListQuery query)
    {
        var errors = new Dictionary<string, string[]>();
        if (query.Q is { Length: > SearchText.MaxLength })
        {
            errors["q"] = [$"Search for at most {SearchText.MaxLength} characters."];
        }

        if (query is { YearFrom: { } yearFrom, YearTo: { } yearTo } && yearFrom > yearTo)
        {
            errors["yearTo"] = ["The end year is before the start year."];
        }

        if (query is { AcquiredFrom: { } acquiredFrom, AcquiredTo: { } acquiredTo } && acquiredFrom > acquiredTo)
        {
            errors["acquiredTo"] = ["The end date is before the start date."];
        }

        if (errors.Count > 0)
        {
            throw new ValidationFailedException(errors);
        }

        var search = SearchText.Parse(query.Q);
        var filter = new CopyFilter(
            search,
            NormalizedOrNull(query.Author, Person.NormalizeName),
            NormalizedOrNull(query.Tag, Tag.NormalizeName),
            query.Format,
            query.Condition,
            query.ReadingStatus,
            query.Signed,
            query.FirstEdition,
            query.Rare,
            string.IsNullOrWhiteSpace(query.Location) ? null : query.Location.Trim(),
            query.YearFrom,
            query.YearTo,
            query.AcquiredFrom,
            query.AcquiredTo);

        // Relevance means nothing without a search, so it falls back to the default order.
        var sort = query.Sort is null or CopySort.Relevance
            ? search is null ? CopySort.DateAdded : CopySort.Relevance
            : query.Sort.Value;
        return (filter, new CopyOrder(sort, query.Dir ?? DefaultDirection(sort)));
    }

    /// <summary>Text sorts read A to Z; numbers and dates show the largest or newest first.</summary>
    public static SortDirection DefaultDirection(CopySort sort) =>
        sort is CopySort.Title or CopySort.Author or CopySort.Tag ? SortDirection.Asc : SortDirection.Desc;

    private static string? NormalizedOrNull(string? value, Func<string, string> normalize) =>
        string.IsNullOrWhiteSpace(value) ? null : normalize(value);
}

/// <summary>One value of a filter control with the number of the library's books that have it.</summary>
public sealed record FacetValue(string Value, int Count);

public sealed record FormatFacet(BookFormat Value, int Count);

/// <summary>The values the library page's filter controls offer, from the current library's books only.</summary>
public sealed record Facets(
    IReadOnlyList<FacetValue> Authors,
    IReadOnlyList<FacetValue> Tags,
    IReadOnlyList<FacetValue> Locations,
    IReadOnlyList<FormatFacet> Formats);

public sealed class GetFacets(ICopyRepository copies)
{
    public Task<Facets> HandleAsync(CancellationToken cancellationToken) => copies.GetFacetsAsync(cancellationToken);
}
