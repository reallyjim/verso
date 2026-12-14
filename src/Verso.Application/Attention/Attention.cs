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

/// <summary>One edition inside a group of possible duplicates, with how many copies of it match the filters.</summary>
public sealed record DuplicateEdition(
    Guid EditionId, string Title, string? Isbn13, int? PublicationYear, BookFormat? Format, string? Publisher, int Copies, Guid FirstCopyId);

/// <summary>Editions of this library that share a normalized title and first author.</summary>
public sealed record DuplicateGroup(string Title, string Authors, IReadOnlyList<DuplicateEdition> Editions);

/// <summary>
/// One page of one check. Every check except <c>possible-duplicates</c> fills <see cref="Copies"/>; that one
/// fills <see cref="Groups"/>. <see cref="Total"/> counts what the check lists: copies, or groups.
/// </summary>
public sealed record AttentionPage(
    string Check, int Total, int Page, int PageSize, IReadOnlyList<CopySummary> Copies, IReadOnlyList<DuplicateGroup> Groups);

/// <summary>Needs attention queries (docs/SPEC.md 12.7), over the current library's copies that are not in the Trash.</summary>
public interface IAttentionRepository
{
    Task<IReadOnlyDictionary<AttentionCheck, int>> CountAsync(CopyFilter filter, CancellationToken cancellationToken);

    /// <summary>The copies a check lists (any check but <see cref="AttentionCheck.PossibleDuplicates"/>), in the given order.</summary>
    Task<PagedResult<CopySummary>> ListCopiesAsync(
        AttentionCheck check, CopyFilter filter, CopyOrder order, Paging paging, CancellationToken cancellationToken);

    /// <summary>Groups of possible duplicates, each placed by its first member in the given order.</summary>
    Task<PagedResult<DuplicateGroup>> ListDuplicatesAsync(
        CopyFilter filter, CopyOrder order, Paging paging, CancellationToken cancellationToken);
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
public sealed class GetAttentionCounts(IAttentionRepository attention)
{
    public async Task<AttentionCounts> HandleAsync(CopyListQuery query, CancellationToken cancellationToken)
    {
        var (filter, _) = AttentionQuery.Validate(query);
        var counts = await attention.CountAsync(filter, cancellationToken);
        return new AttentionCounts([.. AttentionChecks.All.Select(c => new AttentionCount(AttentionChecks.Key(c), counts.GetValueOrDefault(c)))]);
    }
}

/// <summary>One check's rows, paged. An unknown key is "not found".</summary>
public sealed class GetAttentionCheck(IAttentionRepository attention)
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
            var groups = await attention.ListDuplicatesAsync(filter, order, paging, cancellationToken);
            return new AttentionPage(key, groups.Total, groups.Page, groups.PageSize, [], groups.Items);
        }

        var copies = await attention.ListCopiesAsync(check, filter, order, paging, cancellationToken);
        return new AttentionPage(key, copies.Total, copies.Page, copies.PageSize, copies.Items, []);
    }
}
