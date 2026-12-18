using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Domain.Catalog;

namespace Verso.Application.Attention;

/// <summary>The checks of the Needs attention page (docs/SPEC.md 12.7). The API names each by a kebab-case key.</summary>
public enum AttentionCheck
{
    NoCover,
    NoYear,
    NoFormat,
    SignedNoNotes,
    PossibleDuplicates,
}

public static class AttentionChecks
{
    public static readonly IReadOnlyList<AttentionCheck> All = Enum.GetValues<AttentionCheck>();

    /// <summary>The key used in URLs and API paths: <c>no-cover</c>, <c>no-year</c>, <c>no-format</c>, <c>signed-no-notes</c>, <c>possible-duplicates</c>.</summary>
    public static string Key(AttentionCheck check) => check switch
    {
        AttentionCheck.NoCover => "no-cover",
        AttentionCheck.NoYear => "no-year",
        AttentionCheck.NoFormat => "no-format",
        AttentionCheck.SignedNoNotes => "signed-no-notes",
        AttentionCheck.PossibleDuplicates => "possible-duplicates",
        _ => throw new ArgumentOutOfRangeException(nameof(check)),
    };

    public static bool TryParse(string? key, out AttentionCheck check)
    {
        check = All.FirstOrDefault(c => Key(c) == key);
        return key is not null && Key(check) == key;
    }
}

/// <summary>How many copies (or, for duplicates, groups) a check finds under the current filters.</summary>
public sealed record AttentionCount(string Check, int Count);

public sealed record AttentionCounts(IReadOnlyList<AttentionCount> Checks);

/// <summary>One copy inside a group of possible duplicates, with what you compare to decide which to keep.</summary>
public sealed record DuplicateCopy(
    Guid CopyId, Guid EditionId, string Title, string? Isbn13, int? PublicationYear, BookFormat? Format, string? Publisher,
    string? Location, IReadOnlyList<string> Tags, DateTimeOffset CreatedAt, bool HasNotes, Guid? CoverImageId, CoverStatus CoverStatus);

/// <summary>Copies that look like one book entered twice (docs/SPEC.md 12.7), oldest first.</summary>
public sealed record DuplicateGroup(string Title, string Authors, IReadOnlyList<DuplicateCopy> Copies);

/// <summary>
/// One page of one check. Every check except <c>possible-duplicates</c> fills <see cref="Copies"/>; that one
/// fills <see cref="Groups"/>. <see cref="Total"/> counts what the check lists: copies, or groups.
/// </summary>
public sealed record AttentionPage(
    string Check, int Total, int Page, int PageSize, IReadOnlyList<CopySummary> Copies, IReadOnlyList<DuplicateGroup> Groups);

/// <summary>Needs attention queries (docs/SPEC.md 12.7), over the current library's copies that are not in the Trash.</summary>
public interface IAttentionRepository
{
    /// <summary>The count of every check except <see cref="AttentionCheck.PossibleDuplicates"/>, which <see cref="DuplicateGroups"/> counts.</summary>
    Task<IReadOnlyDictionary<AttentionCheck, int>> CountAsync(CopyFilter filter, CancellationToken cancellationToken);

    /// <summary>The copies a check lists (any check but <see cref="AttentionCheck.PossibleDuplicates"/>), in the given order.</summary>
    Task<PagedResult<CopySummary>> ListCopiesAsync(
        AttentionCheck check, CopyFilter filter, CopyOrder order, Paging paging, CancellationToken cancellationToken);

    /// <summary>
    /// One light row per copy matching the filters, with the keys the duplicate match uses. Grouping is done by
    /// <see cref="DuplicateDetection"/> in memory: a library holds thousands of copies at most, and the rule
    /// ("same edition, or at least one has no ISBN and title, author and format agree") links copies through
    /// pairs, which SQL cannot group.
    /// </summary>
    Task<IReadOnlyList<DuplicateCandidate>> DuplicateCandidatesAsync(CopyFilter filter, CancellationToken cancellationToken);

    /// <summary>The pairs already marked "Both are real", copy IDs in stored order (smaller first).</summary>
    Task<IReadOnlySet<(Guid A, Guid B)>> DismissedPairsAsync(CancellationToken cancellationToken);

    /// <summary>What the page shows for each of these copies.</summary>
    Task<IReadOnlyList<DuplicateCopy>> DuplicateCopiesAsync(IReadOnlyCollection<Guid> copyIds, CancellationToken cancellationToken);

    /// <summary>Which of these IDs are live copies (not in the Trash) of the current library.</summary>
    Task<IReadOnlySet<Guid>> LiveCopyIdsAsync(IReadOnlyCollection<Guid> copyIds, CancellationToken cancellationToken);

    /// <summary>Adds a row for each pair that has none. Returns how many were added. Saved with the unit of work.</summary>
    Task<int> AddDismissalsAsync(IReadOnlyCollection<(Guid A, Guid B)> pairs, Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Removes the rows of these pairs. Returns how many existed. Saved with the unit of work.</summary>
    Task<int> RemoveDismissalsAsync(IReadOnlyCollection<(Guid A, Guid B)> pairs, CancellationToken cancellationToken);
}

/// <summary>The sorts and filters of the page (docs/SPEC.md 12.7), checked and normalized like the library list's.</summary>
internal static class AttentionQuery
{
    private static readonly CopySort[] Sorts = [CopySort.Title, CopySort.Author, CopySort.PublicationYear, CopySort.DateAdded];

    public static (CopyFilter Filter, CopyOrder Order) Validate(CopyListQuery query)
    {
        if (query.Sort is { } sort && sort != CopySort.Relevance && !Sorts.Contains(sort))
        {
            throw ValidationFailedException.For("sort", "Sort by title, author, publicationYear or dateAdded.");
        }

        // Search text does not mean "best match first" here: the default is the newest additions.
        var chosen = query.Sort is null or CopySort.Relevance ? CopySort.DateAdded : query.Sort.Value;
        var (filter, _) = ListCopies.Validate(query with { Sort = chosen });
        return (filter, new CopyOrder(chosen, query.Dir ?? ListCopies.DefaultDirection(chosen)));
    }
}

/// <summary>The count of every check in one request, all under the same filters.</summary>
public sealed class GetAttentionCounts(IAttentionRepository attention, DuplicateGroups duplicates)
{
    public async Task<AttentionCounts> HandleAsync(CopyListQuery query, CancellationToken cancellationToken)
    {
        var (filter, _) = AttentionQuery.Validate(query);
        var counts = new Dictionary<AttentionCheck, int>(await attention.CountAsync(filter, cancellationToken))
        {
            [AttentionCheck.PossibleDuplicates] = await duplicates.CountAsync(filter, cancellationToken),
        };
        return new AttentionCounts([.. AttentionChecks.All.Select(c => new AttentionCount(AttentionChecks.Key(c), counts.GetValueOrDefault(c)))]);
    }
}

/// <summary>One check's rows, paged. An unknown key is "not found".</summary>
public sealed class GetAttentionCheck(IAttentionRepository attention, DuplicateGroups duplicates)
{
    public async Task<AttentionPage> HandleAsync(string key, CopyListQuery query, Paging paging, CancellationToken cancellationToken)
    {
        if (!AttentionChecks.TryParse(key, out var check))
        {
            throw new NotFoundException("There is no such check.");
        }

        var (filter, order) = AttentionQuery.Validate(query);
        if (check == AttentionCheck.PossibleDuplicates)
        {
            var groups = await duplicates.ListAsync(filter, order, paging, cancellationToken);
            return new AttentionPage(key, groups.Total, groups.Page, groups.PageSize, [], groups.Items);
        }

        var copies = await attention.ListCopiesAsync(check, filter, order, paging, cancellationToken);
        return new AttentionPage(key, copies.Total, copies.Page, copies.PageSize, copies.Items, []);
    }
}
