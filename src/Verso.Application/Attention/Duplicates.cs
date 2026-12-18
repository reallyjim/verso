using Verso.Application.Accounts;
using Verso.Application.Activity;
using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Domain.Activity;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Application.Attention;

// Possible duplicates (docs/SPEC.md 12.7): which copies look like one book entered twice, and the two ways to
// resolve a group. "Both are real" records a DuplicateDismissal per pair; "Delete" is the ordinary delete. There
// is no merge.

/// <summary>
/// One copy with the keys the duplicate match compares. <see cref="TitleKey"/> and <see cref="AuthorKey"/> are
/// normalized by the database (<c>verso_match_key</c>): case, punctuation and a leading "The" ignored.
/// </summary>
public sealed record DuplicateCandidate(
    Guid CopyId, Guid EditionId, bool HasIsbn, string TitleKey, string AuthorKey, BookFormat? Format,
    string Title, string Authors, string? SortName, int? PublicationYear, DateTimeOffset CreatedAt);

/// <summary>The duplicate rule, as pure functions so it can be unit-tested without a database.</summary>
public static class DuplicateDetection
{
    /// <summary>
    /// Whether two copies are a possible duplicate: the same edition (so the same ISBN), or two edition records
    /// of which at least one has no ISBN and which share title key, first-author key and format (a missing format
    /// matches only a missing format). Two ISBNs that differ never match, so a hardcover and a paperback, or two
    /// printings, are not flagged.
    /// </summary>
    public static bool Matches(DuplicateCandidate a, DuplicateCandidate b) =>
        a.CopyId != b.CopyId
        && (a.EditionId == b.EditionId
            || ((!a.HasIsbn || !b.HasIsbn) && a.TitleKey == b.TitleKey && a.AuthorKey == b.AuthorKey && a.Format == b.Format));

    /// <summary>
    /// The groups: copies linked by <see cref="Matches"/>, directly or through another copy. With
    /// <paramref name="dismissed"/>, a group is kept only while at least one matching pair in it is not marked
    /// "Both are real"; without it, every group is returned.
    /// </summary>
    public static IReadOnlyList<IReadOnlyList<DuplicateCandidate>> Groups(
        IReadOnlyList<DuplicateCandidate> candidates, IReadOnlySet<(Guid A, Guid B)>? dismissed = null)
    {
        var parent = Enumerable.Range(0, candidates.Count).ToArray();
        int Find(int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }

            return i;
        }

        // Only copies with the same title, author and format key can match, except two copies of one edition,
        // and those share the keys too. So comparing inside these buckets finds every pair.
        var open = new HashSet<int>();
        foreach (var bucket in candidates.Select((c, i) => (c, i)).GroupBy(x => (x.c.TitleKey, x.c.AuthorKey, x.c.Format)))
        {
            var members = bucket.ToList();
            for (var i = 0; i < members.Count; i++)
            {
                for (var j = i + 1; j < members.Count; j++)
                {
                    if (!Matches(members[i].c, members[j].c))
                    {
                        continue;
                    }

                    var root = Find(members[i].i);
                    parent[Find(members[j].i)] = root;
                    if (dismissed is null || !dismissed.Contains(DuplicateDismissal.Order(members[i].c.CopyId, members[j].c.CopyId)))
                    {
                        open.Add(members[i].i); // some pair in this group is still unreviewed
                    }
                }
            }
        }

        var openRoots = open.Select(Find).ToHashSet();
        return [.. candidates.Select((c, i) => (c, root: Find(i)))
            .GroupBy(x => x.root)
            .Where(g => g.Count() > 1 && openRoots.Contains(g.Key))
            .Select(g => (IReadOnlyList<DuplicateCandidate>)[.. g.Select(x => x.c).OrderBy(c => c.CreatedAt).ThenBy(c => c.CopyId)])];
    }

    /// <summary>Every pair of the given copies, smaller ID first.</summary>
    public static IReadOnlyList<(Guid A, Guid B)> Pairs(IReadOnlyList<Guid> copyIds) =>
        [.. copyIds.SelectMany((a, i) => copyIds.Skip(i + 1).Select(b => DuplicateDismissal.Order(a, b)))];
}

/// <summary>The groups of possible duplicates for the Needs attention page, sorted and paged.</summary>
public sealed class DuplicateGroups(IAttentionRepository attention)
{
    public async Task<int> CountAsync(CopyFilter filter, CancellationToken cancellationToken) =>
        (await OpenGroupsAsync(filter, cancellationToken)).Count;

    public async Task<PagedResult<DuplicateGroup>> ListAsync(
        CopyFilter filter, CopyOrder order, Paging paging, CancellationToken cancellationToken)
    {
        var groups = await OpenGroupsAsync(filter, cancellationToken);
        var sorted = Sort(groups, order).ToList();
        var page = sorted.Skip(paging.Skip).Take(paging.PageSize).ToList();
        if (page.Count == 0)
        {
            return new PagedResult<DuplicateGroup>([], sorted.Count, paging.Page, paging.PageSize);
        }

        var details = (await attention.DuplicateCopiesAsync([.. page.SelectMany(g => g.Select(c => c.CopyId))], cancellationToken))
            .ToDictionary(c => c.CopyId);
        var items = page.Select(group => new DuplicateGroup(
            group[0].Title, group[0].Authors, [.. group.Where(c => details.ContainsKey(c.CopyId)).Select(c => details[c.CopyId])])).ToList();
        return new PagedResult<DuplicateGroup>(items, sorted.Count, paging.Page, paging.PageSize);
    }

    private async Task<IReadOnlyList<IReadOnlyList<DuplicateCandidate>>> OpenGroupsAsync(CopyFilter filter, CancellationToken cancellationToken)
    {
        var candidates = await attention.DuplicateCandidatesAsync(filter, cancellationToken);
        return DuplicateDetection.Groups(candidates, await attention.DismissedPairsAsync(cancellationToken));
    }

    /// <summary>
    /// A group is placed by its first member in the chosen order: the smallest value ascending, the largest
    /// descending. A group with no value (no year, no author) goes last either way.
    /// </summary>
    private static IEnumerable<IReadOnlyList<DuplicateCandidate>> Sort(IReadOnlyList<IReadOnlyList<DuplicateCandidate>> groups, CopyOrder order)
    {
        var desc = order.Direction == SortDirection.Desc;
        var ordered = order.Sort switch
        {
            CopySort.Title => By(groups, g => g.Select(c => c.Title), StringComparer.OrdinalIgnoreCase, string.Empty, desc),
            CopySort.Author => By(groups, g => g.Select(c => c.SortName).OfType<string>(), StringComparer.OrdinalIgnoreCase, string.Empty, desc),
            CopySort.PublicationYear => By(groups, g => g.Select(c => c.PublicationYear).OfType<int>(), Comparer<int>.Default, 0, desc),
            _ => By(groups, g => g.Select(c => c.CreatedAt), Comparer<DateTimeOffset>.Default, DateTimeOffset.MinValue, desc),
        };
        return ordered.ThenBy(g => g[0].TitleKey, StringComparer.Ordinal).ThenBy(g => g[0].AuthorKey, StringComparer.Ordinal).ThenBy(g => g[0].CopyId);
    }

    private static IOrderedEnumerable<IReadOnlyList<DuplicateCandidate>> By<T>(
        IReadOnlyList<IReadOnlyList<DuplicateCandidate>> groups, Func<IReadOnlyList<DuplicateCandidate>, IEnumerable<T>> values,
        IComparer<T> comparer, T none, bool desc)
    {
        T Pick(IReadOnlyList<DuplicateCandidate> g) => (desc ? values(g).Max(comparer) : values(g).Min(comparer)) ?? none;
        var withValueFirst = groups.OrderBy(g => !values(g).Any());
        return desc ? withValueFirst.ThenByDescending(Pick, comparer) : withValueFirst.ThenBy(Pick, comparer);
    }
}

/// <summary>
/// "Both are real": records that every pair among these copies was reviewed. The copies must all be live copies
/// of this library (404 otherwise) and currently be one possible-duplicates group (400 otherwise). Idempotent: a
/// repeat adds nothing and writes no entry.
/// </summary>
public sealed class DismissDuplicates(
    IAttentionRepository attention, ICurrentUser currentUser, IActivityLog activity, IUnitOfWork unitOfWork, TimeProvider time)
{
    public const int MinCopies = 2;
    public const int MaxCopies = 20;

    public async Task HandleAsync(IReadOnlyList<Guid>? copyIds, CancellationToken cancellationToken)
    {
        var ids = Validate(copyIds);
        var live = await attention.LiveCopyIdsAsync(ids, cancellationToken);
        if (ids.Any(id => !live.Contains(id)))
        {
            throw new NotFoundException("Copy not found.");
        }

        // The whole library, not the page's filters: the group is the same whatever the page is narrowed to.
        var candidates = await attention.DuplicateCandidatesAsync(CopyFilter.None, cancellationToken);
        var group = DuplicateDetection.Groups(candidates).FirstOrDefault(g => ids.All(id => g.Any(c => c.CopyId == id)))
            ?? throw ValidationFailedException.For("copyIds", "These copies are not one group of possible duplicates.");

        var added = await attention.AddDismissalsAsync(DuplicateDetection.Pairs(ids), currentUser.UserId, time.GetUtcNow(), cancellationToken);
        if (added > 0)
        {
            var first = group.Where(c => ids.Contains(c.CopyId)).OrderBy(c => c.CreatedAt).ThenBy(c => c.CopyId).First();
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.DuplicatesDismissed, ActivityEntityType.Copy, first.CopyId,
                    $"Marked {ActivityText.Quote(first.Title)} as not duplicates ({ActivityText.Plural(ids.Count, "copy", "copies")})")
                {
                    Details = ActivityDetails.OfCount(ids.Count),
                }, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    internal static IReadOnlyList<Guid> Validate(IReadOnlyList<Guid>? copyIds)
    {
        var ids = copyIds?.Distinct().ToList() ?? [];
        if (ids.Count < MinCopies || ids.Count > MaxCopies)
        {
            throw ValidationFailedException.For("copyIds", $"Choose {MinCopies} to {MaxCopies} different copies.");
        }

        return ids;
    }
}

/// <summary>The toast's Undo: removes the decision about these copies. Idempotent: nothing to remove writes no entry.</summary>
public sealed class UndoDuplicateDismissal(IAttentionRepository attention, IActivityLog activity, IUnitOfWork unitOfWork)
{
    public async Task HandleAsync(IReadOnlyList<Guid>? copyIds, CancellationToken cancellationToken)
    {
        var ids = DismissDuplicates.Validate(copyIds);
        var removed = await attention.RemoveDismissalsAsync(DuplicateDetection.Pairs(ids), cancellationToken);
        if (removed > 0)
        {
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.DuplicateDismissalUndone, ActivityEntityType.Copy, ids[0],
                    $"Undid 'not duplicates' for {ActivityText.Plural(ids.Count, "copy", "copies")}")
                {
                    Details = ActivityDetails.OfCount(ids.Count),
                }, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }
}
