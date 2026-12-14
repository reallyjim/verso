using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NpgsqlTypes;
using Verso.Application.Books;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;
using Verso.Infrastructure.Persistence.Configurations;

namespace Verso.Infrastructure.Persistence.Repositories;

/// <summary>
/// Turns the library page's search, filters and sort (docs/SPEC.md 9) into one SQL query over copies joined to
/// their editions. Copies pass through the library query filter, so only the current library's books match.
/// Everything is parameterized: search terms reach SQL as parameters, never as SQL text.
/// </summary>
internal static class CopySearchQuery
{
    /// <summary>
    /// How alike a search word and a word in the title or author names must be (0 to 1, pg_trgm's
    /// word_similarity) to count as a typo match. 0.5 accepts a missing or doubled letter ("Hobit"), and in
    /// longer words a wrong or swapped one ("Tolkein", "Earthsae"), without matching unrelated words. A swap in
    /// a short word ("Reprot") changes too many of its trigrams and is not found.
    /// </summary>
    private const double TypoThreshold = 0.5;

    /// <summary>Shorter words have too few trigrams for similarity to mean anything, so they only match by prefix.</summary>
    private const int MinTypoLength = 4;

    /// <summary>
    /// Whether a word may match with a typo. Numbers may not: "1965" and "1966" are as alike as "Hobit" and
    /// "Hobbit" to trigrams, but a year or a number in a title is never a misspelling of a nearby one.
    /// </summary>
    private static bool AllowsTypos(string term) => term.Length >= MinTypoLength && term.Any(char.IsLetter);

    private const string Config = "simple"; // the same text search configuration as the generated column

    /// <summary>A copy and its edition, so filters and sorts can reach both.</summary>
    internal sealed class Row
    {
        public required Copy Copy { get; init; }

        public required Edition Edition { get; init; }
    }

    public static IQueryable<Row> Apply(VersoDbContext db, CopyFilter filter)
    {
        var rows = db.Copies.Join(db.Editions, c => c.EditionId, e => e.Id, (c, e) => new Row { Copy = c, Edition = e });

        if (filter.Search is { } search)
        {
            rows = Search(db, rows, search);
        }

        if (filter.Author is { } author)
        {
            rows = rows.Where(x => x.Edition.Contributors.Any(c => c.Person.NormalizedName == author));
        }

        if (filter.Tag is { } tag)
        {
            rows = rows.Where(x => x.Copy.Tags.Any(ct => db.Tags.Any(t => t.Id == ct.TagId && t.NormalizedName == tag)));
        }

        if (filter.Location is { } location)
        {
            var lowered = location.ToLowerInvariant();
            rows = rows.Where(x => x.Copy.Location != null && x.Copy.Location.ToLower() == lowered);
        }

        if (filter.Format is { } format)
        {
            rows = rows.Where(x => x.Edition.Format == format);
        }

        if (filter.Condition is { } condition)
        {
            rows = rows.Where(x => x.Copy.Condition == condition);
        }

        if (filter.ReadingStatus is { } readingStatus)
        {
            rows = rows.Where(x => x.Copy.ReadingStatus == readingStatus);
        }

        if (filter.Signed is { } signed)
        {
            rows = rows.Where(x => x.Copy.IsSigned == signed);
        }

        if (filter.FirstEdition is { } firstEdition)
        {
            rows = rows.Where(x => x.Copy.IsFirstEdition == firstEdition);
        }

        if (filter.Rare is { } rare)
        {
            rows = rows.Where(x => x.Copy.IsRareCollectible == rare);
        }

        if (filter.YearFrom is { } yearFrom)
        {
            rows = rows.Where(x => x.Edition.PublicationYear >= yearFrom);
        }

        if (filter.YearTo is { } yearTo)
        {
            rows = rows.Where(x => x.Edition.PublicationYear <= yearTo);
        }

        if (filter.AcquiredFrom is { } acquiredFrom)
        {
            rows = rows.Where(x => x.Copy.DateAcquired >= acquiredFrom);
        }

        if (filter.AcquiredTo is { } acquiredTo)
        {
            rows = rows.Where(x => x.Copy.DateAcquired <= acquiredTo);
        }

        return rows;
    }

    /// <summary>
    /// Every word must match somewhere: as the start of a word in the title, subtitle, author names or publisher
    /// (full-text index), as a near miss of a title or author word (trigrams), or inside a tag name or the
    /// personal notes. Text that looks like an ISBN also matches ISBNs that start with it.
    /// </summary>
    private static IQueryable<Row> Search(VersoDbContext db, IQueryable<Row> rows, SearchText search)
    {
        if (search.IsbnPrefix is { } prefix)
        {
            // Digits match an ISBN, or a title such as "1984" through the full-text index.
            var allWords = AllOf(search.Terms);
            var isbn13 = search.Isbn13;
            return rows.Where(x =>
                x.Edition.Isbn13!.StartsWith(prefix)
                || x.Edition.Isbn10!.StartsWith(prefix)
                || (isbn13 != null && x.Edition.Isbn13 == isbn13)
                || EF.Property<NpgsqlTsVector>(x.Edition, EditionConfiguration.SearchVector).Matches(EF.Functions.ToTsQuery(Config, allWords)));
        }

        foreach (var term in search.Terms)
        {
            var wordPrefix = term + ":*"; // safe: terms are letters and digits only (SearchText.Parse)
            var contains = "%" + term + "%";
            rows = AllowsTypos(term)
                ? rows.Where(x =>
                    EF.Property<NpgsqlTsVector>(x.Edition, EditionConfiguration.SearchVector).Matches(EF.Functions.ToTsQuery(Config, wordPrefix))
                    || EF.Functions.TrigramsWordSimilarity(term, x.Edition.Title) >= TypoThreshold
                    || EF.Functions.TrigramsWordSimilarity(term, x.Edition.AuthorNames) >= TypoThreshold
                    || EF.Functions.ILike(x.Copy.PersonalNotes ?? "", contains)
                    || x.Copy.Tags.Any(ct => db.Tags.Any(t => t.Id == ct.TagId && EF.Functions.ILike(t.Name, contains))))
                : rows.Where(x =>
                    EF.Property<NpgsqlTsVector>(x.Edition, EditionConfiguration.SearchVector).Matches(EF.Functions.ToTsQuery(Config, wordPrefix))
                    || EF.Functions.ILike(x.Copy.PersonalNotes ?? "", contains)
                    || x.Copy.Tags.Any(ct => db.Tags.Any(t => t.Id == ct.TagId && EF.Functions.ILike(t.Name, contains))));
        }

        return rows;
    }

    /// <summary>The list-row shape of a copy and its edition: what the library list and Needs attention show.</summary>
    public static IQueryable<CopySummary> ToSummaries(IQueryable<Row> rows) =>
        rows.Select(x => new CopySummary(
            x.Copy.Id, x.Edition.Id, x.Edition.Title, x.Edition.Subtitle, x.Edition.AuthorNames,
            x.Edition.PublicationYear, x.Edition.Format, x.Copy.IsSigned, x.Copy.IsFirstEdition,
            x.Copy.IsRareCollectible, x.Copy.ReadingStatus, x.Copy.UserCoverImageId ?? x.Edition.CoverImageId,
            x.Copy.UserCoverImageId != null ? CoverStatus.Found : x.Edition.CoverStatus,
            x.Copy.UserCoverImageId != null ? null : x.Edition.CoverSource,
            x.Copy.CreatedAt));

    public static IQueryable<Row> Sort(VersoDbContext db, IQueryable<Row> rows, SearchText? search, CopyOrder order)
    {
        var descending = order.Direction == SortDirection.Desc;
        var sorted = order.Sort switch
        {
            CopySort.Relevance when search is not null => ByRelevance(rows, search),
            CopySort.Title => By(rows, x => x.Edition.Title, descending),
            CopySort.Author => NullsLast(rows, x => x.Edition.PrimaryAuthorSortName, descending),
            // A copy can have many tags; the first by name stands for it. Untagged copies go last.
            CopySort.Tag => NullsLast(rows, x => db.Tags
                .Where(t => x.Copy.Tags.Any(ct => ct.TagId == t.Id))
                .Min(t => t.NormalizedName), descending),
            CopySort.PublicationYear => NullsLast(rows, x => x.Edition.PublicationYear, descending),
            CopySort.DateAcquired => NullsLast(rows, x => x.Copy.DateAcquired, descending),
            CopySort.PageCount => NullsLast(rows, x => x.Edition.PageCount, descending),
            _ => By(rows, x => x.Copy.CreatedAt, descending),
        };

        // Ties (same title, no year, ...) fall back to newest first, then the ID, so paging is stable.
        return sorted.ThenByDescending(x => x.Copy.CreatedAt).ThenByDescending(x => x.Copy.Id);
    }

    /// <summary>
    /// Best match first: the full-text rank (title words weigh most, then authors, subtitle, publisher; longer
    /// texts count a little less), plus how closely the whole title resembles the search, so "dune" puts
    /// "Dune" before "Children of Dune", plus how closely an author's name does, so a typo still ranks high.
    /// </summary>
    private static IOrderedQueryable<Row> ByRelevance(IQueryable<Row> rows, SearchText search)
    {
        var anyWord = string.Join(" | ", search.Terms.Select(t => t + ":*"));
        var text = string.Join(' ', search.Terms);
        return rows.OrderByDescending(x =>
            EF.Property<NpgsqlTsVector>(x.Edition, EditionConfiguration.SearchVector)
                .Rank(EF.Functions.ToTsQuery(Config, anyWord), NpgsqlTsRankingNormalization.DivideBy1PlusLogLength)
            + EF.Functions.TrigramsSimilarity(text, x.Edition.Title)
            + EF.Functions.TrigramsWordSimilarity(text, x.Edition.AuthorNames));
    }

    private static string AllOf(IEnumerable<string> terms) => string.Join(" & ", terms.Select(t => t + ":*"));

    private static IOrderedQueryable<Row> By<TKey>(IQueryable<Row> rows, Expression<Func<Row, TKey>> key, bool descending) =>
        descending ? rows.OrderByDescending(key) : rows.OrderBy(key);

    /// <summary>Books without the value (no year, no acquisition date, ...) go last in either direction.</summary>
    private static IOrderedQueryable<Row> NullsLast<TKey>(IQueryable<Row> rows, Expression<Func<Row, TKey>> key, bool descending)
    {
        var isMissing = Expression.Lambda<Func<Row, bool>>(
            Expression.Equal(key.Body, Expression.Constant(null, typeof(TKey))), key.Parameters);
        var withMissingLast = rows.OrderBy(isMissing);
        return descending ? withMissingLast.ThenByDescending(key) : withMissingLast.ThenBy(key);
    }
}
