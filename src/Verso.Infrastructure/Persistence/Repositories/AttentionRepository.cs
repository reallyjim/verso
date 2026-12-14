using Microsoft.EntityFrameworkCore;
using Verso.Application.Attention;
using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Domain.Catalog;

namespace Verso.Infrastructure.Persistence.Repositories;

/// <summary>
/// The Needs attention queries (docs/SPEC.md 12.7). Every one starts from <see cref="CopySearchQuery.Apply"/>,
/// so the library list's filters mean exactly the same here, copies in the Trash and other libraries are
/// excluded by the query filters, and all counting and sorting happens in Postgres.
/// </summary>
internal sealed class AttentionRepository(VersoDbContext db) : IAttentionRepository
{
    private IQueryable<CopySearchQuery.Row> Matching(AttentionCheck check, CopyFilter filter)
    {
        var rows = CopySearchQuery.Apply(db, filter);
        return check switch
        {
            // A copy's own photo is a cover too.
            AttentionCheck.NoCover => rows.Where(x => x.Edition.CoverStatus == CoverStatus.NotFound && x.Copy.UserCoverImageId == null),
            AttentionCheck.NoYear => rows.Where(x => x.Edition.PublicationYear == null),
            AttentionCheck.NoFormat => rows.Where(x => x.Edition.Format == null),
            // Update() stores blank notes as null, so "empty" is null.
            AttentionCheck.SignedNoNotes => rows.Where(x => x.Copy.IsSigned && x.Copy.SignedNotes == null),
            _ => throw new ArgumentOutOfRangeException(nameof(check), check, "Duplicates are grouped by ListDuplicatesAsync."),
        };
    }

    public async Task<IReadOnlyDictionary<AttentionCheck, int>> CountAsync(CopyFilter filter, CancellationToken cancellationToken)
    {
        // One context cannot run two queries at once, so the counts are awaited one after the other.
        var counts = new Dictionary<AttentionCheck, int>();
        foreach (var check in AttentionChecks.All.Where(c => c != AttentionCheck.PossibleDuplicates))
        {
            counts[check] = await Matching(check, filter).CountAsync(cancellationToken);
        }

        counts[AttentionCheck.PossibleDuplicates] = await DuplicateGroups(filter).CountAsync(cancellationToken);
        return counts;
    }

    public async Task<PagedResult<CopySummary>> ListCopiesAsync(
        AttentionCheck check, CopyFilter filter, CopyOrder order, Paging paging, CancellationToken cancellationToken)
    {
        var rows = Matching(check, filter);
        var total = await rows.CountAsync(cancellationToken);
        var items = await CopySearchQuery.ToSummaries(
                CopySearchQuery.Sort(db, rows, filter.Search, order).Skip(paging.Skip).Take(paging.PageSize))
            .ToListAsync(cancellationToken);
        return new PagedResult<CopySummary>(items, total, paging.Page, paging.PageSize);
    }

    /// <summary>One row per matching copy with the keys that make two editions "the same book".</summary>
    private IQueryable<DuplicateRow> DuplicateRows(CopyFilter filter) =>
        CopySearchQuery.Apply(db, filter).Select(x => new DuplicateRow
        {
            CopyId = x.Copy.Id,
            CreatedAt = x.Copy.CreatedAt,
            EditionId = x.Edition.Id,
            Title = x.Edition.Title,
            AuthorNames = x.Edition.AuthorNames,
            SortName = x.Edition.PrimaryAuthorSortName,
            Isbn13 = x.Edition.Isbn13,
            Publisher = x.Edition.Publisher,
            Year = x.Edition.PublicationYear,
            Format = x.Edition.Format,
            TitleKey = AttentionFunctions.MatchKey(x.Edition.Title, true),
            AuthorKey = AttentionFunctions.MatchKey(x.Edition.PrimaryAuthorSortName, false),
        });

    /// <summary>
    /// Two or more different editions with the same title key and first-author key. Editions are different
    /// rows, so they have different ISBNs (or none): a copy-level duplicate of one edition is not listed.
    /// </summary>
    private IQueryable<IGrouping<DuplicateKey, DuplicateRow>> DuplicateGroups(CopyFilter filter) =>
        DuplicateRows(filter)
            .GroupBy(r => new DuplicateKey { TitleKey = r.TitleKey, AuthorKey = r.AuthorKey })
            .Where(g => g.Select(r => r.EditionId).Distinct().Count() > 1);

    public async Task<PagedResult<DuplicateGroup>> ListDuplicatesAsync(
        CopyFilter filter, CopyOrder order, Paging paging, CancellationToken cancellationToken)
    {
        var groups = DuplicateGroups(filter);
        var total = await groups.CountAsync(cancellationToken);

        // A group is placed by its first member in the chosen order: the smallest value ascending, the
        // largest descending. Groups without a value (no year, no author) go last either way.
        var desc = order.Direction == SortDirection.Desc;
        var ordered = order.Sort switch
        {
            CopySort.Title => desc ? groups.OrderByDescending(g => g.Max(r => r.Title)) : groups.OrderBy(g => g.Min(r => r.Title)),
            CopySort.Author => desc
                ? groups.OrderBy(g => g.Max(r => r.SortName) == null).ThenByDescending(g => g.Max(r => r.SortName))
                : groups.OrderBy(g => g.Min(r => r.SortName) == null).ThenBy(g => g.Min(r => r.SortName)),
            CopySort.PublicationYear => desc
                ? groups.OrderBy(g => g.Max(r => r.Year) == null).ThenByDescending(g => g.Max(r => r.Year))
                : groups.OrderBy(g => g.Min(r => r.Year) == null).ThenBy(g => g.Min(r => r.Year)),
            _ => desc ? groups.OrderByDescending(g => g.Max(r => r.CreatedAt)) : groups.OrderBy(g => g.Min(r => r.CreatedAt)),
        };
        var keys = await ordered.ThenBy(g => g.Key.TitleKey).ThenBy(g => g.Key.AuthorKey)
            .Skip(paging.Skip).Take(paging.PageSize)
            .Select(g => g.Key)
            .ToListAsync(cancellationToken);
        if (keys.Count == 0)
        {
            return new PagedResult<DuplicateGroup>([], total, paging.Page, paging.PageSize);
        }

        // The members of just these groups. Composite keys cannot be matched in SQL with Contains, so the
        // title keys narrow the query and the author key is checked here.
        var titleKeys = keys.Select(k => k.TitleKey).Distinct().ToList();
        var members = (await DuplicateRows(filter).Where(r => titleKeys.Contains(r.TitleKey)).ToListAsync(cancellationToken))
            .ToLookup(r => (r.TitleKey, r.AuthorKey));

        var items = keys.Select(key =>
        {
            var editions = members[(key.TitleKey, key.AuthorKey)]
                .GroupBy(r => r.EditionId)
                .Select(g =>
                {
                    var first = g.OrderBy(r => r.CreatedAt).ThenBy(r => r.CopyId).First();
                    return new DuplicateEdition(
                        g.Key, first.Title, first.Isbn13, first.Year, first.Format, first.Publisher, g.Count(), first.CopyId);
                })
                .OrderBy(e => e.PublicationYear is null).ThenBy(e => e.PublicationYear).ThenBy(e => e.Title).ThenBy(e => e.EditionId)
                .ToList();
            var named = members[(key.TitleKey, key.AuthorKey)].First();
            return new DuplicateGroup(editions[0].Title, named.AuthorNames, editions);
        }).ToList();
        return new PagedResult<DuplicateGroup>(items, total, paging.Page, paging.PageSize);
    }

    /// <summary>Settable properties (not a constructor), so EF Core can group, sort and project over it.</summary>
    private sealed class DuplicateRow
    {
        public required Guid CopyId { get; init; }
        public required DateTimeOffset CreatedAt { get; init; }
        public required Guid EditionId { get; init; }
        public required string Title { get; init; }
        public required string AuthorNames { get; init; }
        public required string? SortName { get; init; }
        public required string? Isbn13 { get; init; }
        public required string? Publisher { get; init; }
        public required int? Year { get; init; }
        public required BookFormat? Format { get; init; }
        public required string TitleKey { get; init; }
        public required string AuthorKey { get; init; }
    }

    private sealed class DuplicateKey
    {
        public required string TitleKey { get; init; }
        public required string AuthorKey { get; init; }
    }
}
