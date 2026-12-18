using Microsoft.EntityFrameworkCore;
using Verso.Application.Attention;
using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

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
        foreach (var check in AttentionChecks.All.Where(c => c != AttentionCheck.PossibleDuplicates)) // duplicates: DuplicateGroups
        {
            counts[check] = await Matching(check, filter).CountAsync(cancellationToken);
        }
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

    public async Task<IReadOnlyList<DuplicateCandidate>> DuplicateCandidatesAsync(CopyFilter filter, CancellationToken cancellationToken) =>
        await CopySearchQuery.Apply(db, filter).Select(x => new DuplicateCandidate(
                x.Copy.Id, x.Edition.Id, x.Edition.Isbn13 != null,
                AttentionFunctions.MatchKey(x.Edition.Title, true), AttentionFunctions.MatchKey(x.Edition.PrimaryAuthorSortName, false),
                x.Edition.Format, x.Edition.Title, x.Edition.AuthorNames, x.Edition.PrimaryAuthorSortName,
                x.Edition.PublicationYear, x.Copy.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlySet<(Guid A, Guid B)>> DismissedPairsAsync(CancellationToken cancellationToken) =>
        (await db.DuplicateDismissals.Select(d => new { d.CopyAId, d.CopyBId }).ToListAsync(cancellationToken))
        .Select(d => (d.CopyAId, d.CopyBId)).ToHashSet();

    public async Task<IReadOnlyList<DuplicateCopy>> DuplicateCopiesAsync(IReadOnlyCollection<Guid> copyIds, CancellationToken cancellationToken)
    {
        var ids = copyIds.ToList();
        var rows = await db.Copies.Where(c => ids.Contains(c.Id))
            .Join(db.Editions, c => c.EditionId, e => e.Id, (c, e) => new
            {
                c.Id, e.Title, e.Isbn13, e.PublicationYear, e.Format, e.Publisher, c.Location, c.CreatedAt, e.CoverImageId,
                CoverImage = c.UserCoverImageId, e.CoverStatus, c.PersonalNotes, c.SignedNotes, EditionId = e.Id,
            })
            .ToListAsync(cancellationToken);
        var tags = (await db.CopyTags.Where(ct => ids.Contains(ct.CopyId))
                .Join(db.Tags, ct => ct.TagId, t => t.Id, (ct, t) => new { ct.CopyId, t.Name })
                .ToListAsync(cancellationToken))
            .ToLookup(x => x.CopyId, x => x.Name);
        return [.. rows.Select(r => new DuplicateCopy(
            r.Id, r.EditionId, r.Title, r.Isbn13, r.PublicationYear, r.Format, r.Publisher, r.Location,
            [.. tags[r.Id].Order(StringComparer.OrdinalIgnoreCase)], r.CreatedAt,
            r.PersonalNotes != null || r.SignedNotes != null,
            r.CoverImage ?? r.CoverImageId, r.CoverImage != null ? CoverStatus.Found : r.CoverStatus))];
    }

    public async Task<IReadOnlySet<Guid>> LiveCopyIdsAsync(IReadOnlyCollection<Guid> copyIds, CancellationToken cancellationToken)
    {
        var ids = copyIds.ToList();
        return (await db.Copies.Where(c => ids.Contains(c.Id)).Select(c => c.Id).ToListAsync(cancellationToken)).ToHashSet();
    }

    public async Task<int> AddDismissalsAsync(
        IReadOnlyCollection<(Guid A, Guid B)> pairs, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var libraryId = db.CurrentLibraryId ?? throw new InvalidOperationException("No current library.");
        var ids = pairs.SelectMany(p => new[] { p.A, p.B }).Distinct().ToList();
        var existing = (await db.DuplicateDismissals.Where(d => ids.Contains(d.CopyAId) && ids.Contains(d.CopyBId))
                .Select(d => new { d.CopyAId, d.CopyBId }).ToListAsync(cancellationToken))
            .Select(d => (d.CopyAId, d.CopyBId)).ToHashSet();
        var missing = pairs.Where(p => !existing.Contains(p)).ToList();
        db.DuplicateDismissals.AddRange(missing.Select(p => DuplicateDismissal.Create(libraryId, p.A, p.B, userId, now)));
        return missing.Count;
    }

    public async Task<int> RemoveDismissalsAsync(IReadOnlyCollection<(Guid A, Guid B)> pairs, CancellationToken cancellationToken)
    {
        var ids = pairs.SelectMany(p => new[] { p.A, p.B }).Distinct().ToList();
        var wanted = pairs.ToHashSet();
        var rows = (await db.DuplicateDismissals.Where(d => ids.Contains(d.CopyAId) && ids.Contains(d.CopyBId)).ToListAsync(cancellationToken))
            .Where(d => wanted.Contains((d.CopyAId, d.CopyBId))).ToList();
        db.DuplicateDismissals.RemoveRange(rows);
        return rows.Count;
    }
}
