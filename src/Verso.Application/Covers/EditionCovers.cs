using Verso.Application.Activity;
using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Application.Lookup;
using Verso.Domain.Activity;
using Verso.Domain.Catalog;

namespace Verso.Application.Covers;

public static class CoverRetry
{
    /// <summary>An edition with no cover found is not looked up again on its own for this long (docs/SPEC.md 10.4).</summary>
    public static readonly TimeSpan NotFoundRetryAfter = TimeSpan.FromDays(7);
}

/// <summary>
/// Runs the cover chain for one queued edition and records the outcome (docs/SPEC.md 10.3). Called by the
/// background worker, so it never throws for a missing edition or a source that is down.
/// </summary>
public sealed class ResolveEditionCover(
    IEditionRepository editions, ICoverRecordSource records, CoverResolver resolver, ICoverStorage storage,
    IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task HandleAsync(Guid editionId, CancellationToken cancellationToken)
    {
        var edition = await editions.FindByIdAsync(editionId, cancellationToken);
        if (edition is not { CoverStatus: CoverStatus.Pending })
        {
            return; // deleted, or already settled by an earlier queue entry
        }

        var recordUnavailable = false;
        CoverRecord? record = null;
        if (edition is { Source: EditionSource.OpenLibrary, SourceKey: { } olid })
        {
            try
            {
                record = await records.FindAsync(olid, cancellationToken);
            }
            catch (BookProviderUnavailableException)
            {
                recordUnavailable = true; // the other steps can still run
            }
        }

        var query = new CoverQuery(
            edition.Isbn13, edition.Isbn10,
            record is null ? null : edition.SourceKey, record?.CoverIds ?? [], record?.WorkKey,
            edition.Language, edition.Format);
        var resolution = await resolver.ResolveAsync(query, edition.CoverSource, cancellationToken);
        if (resolution.Outcome == CoverResolutionOutcome.Unavailable || (recordUnavailable && resolution.Outcome == CoverResolutionOutcome.NotFound))
        {
            return; // stays Pending, so a restart or "Find missing covers" tries again: an outage is not "no cover"
        }

        Guid? stored = null;
        if (resolution is { Outcome: CoverResolutionOutcome.Found, Jpeg: { } jpeg })
        {
            // A random GUID: the ID is the only key to the image (see CoverImages).
            stored = Guid.NewGuid();
            await storage.SaveAsync(stored.Value, jpeg, cancellationToken);
        }

        // The lookup took seconds and the user may have edited the book meanwhile: apply the result to a fresh copy.
        unitOfWork.DiscardChanges();
        edition = await editions.FindByIdAsync(editionId, cancellationToken);
        if (edition is null)
        {
            await DeleteQuietlyAsync(stored);
            return;
        }

        var previous = edition.CoverImageId;
        if (stored is { } id && resolution.Source is { } source)
        {
            edition.SetCover(id, source, time.GetUtcNow());
        }
        else
        {
            edition.FinishCoverLookup(time.GetUtcNow());
        }

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await DeleteQuietlyAsync(stored); // don't leave an unreferenced file behind
            throw;
        }

        if (stored is not null && previous is { } old)
        {
            await DeleteQuietlyAsync(old);
        }

        async Task DeleteQuietlyAsync(Guid? coverId)
        {
            if (coverId is { } value)
            {
                await storage.DeleteAsync(value, CancellationToken.None);
            }
        }
    }
}

/// <summary>
/// "Refresh cover" on a book's detail page (docs/SPEC.md 10.4): looks for the edition's cover again. Only a
/// library that owns a copy may ask, like editing the edition.
/// </summary>
public sealed class RefreshEditionCover(
    IEditionRepository editions, ICopyRepository copies, ICoverQueue queue, IActivityLog activity, IUnitOfWork unitOfWork)
{
    public async Task<EditionDto> HandleAsync(Guid editionId, CancellationToken cancellationToken)
    {
        var edition = await editions.FindByIdAsync(editionId, cancellationToken);
        if (edition is null || !await copies.AnyOfEditionAsync(editionId, cancellationToken))
        {
            throw new NotFoundException("Edition not found.");
        }

        if (!edition.CanLookUpCover)
        {
            throw new ConflictException("This book has no ISBN to look a cover up with. Add one, or upload a photo.");
        }

        edition.RequestCoverLookup();
        await activity.RecordAsync(
            new ActivityRecord(ActivityAction.EditionCoverRefreshed, ActivityEntityType.Edition, edition.Id,
                $"Refreshed the cover of {ActivityText.Quote(edition.Title)}"), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        queue.Enqueue(edition.Id);
        return edition.ToDto();
    }
}

public sealed record FindMissingCoversResult(int Queued);

/// <summary>
/// "Find missing covers" on the library page (docs/SPEC.md 10.4): queues the current library's editions that
/// have no cover and either found none more than 7 days ago or never finished. Editions with a cover are untouched.
/// </summary>
public sealed class FindMissingCovers(IEditionRepository editions, ICoverQueue queue, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<FindMissingCoversResult> HandleAsync(CancellationToken cancellationToken)
    {
        var missing = await editions.ListWithMissingCoverInLibraryAsync(time.GetUtcNow() - CoverRetry.NotFoundRetryAfter, cancellationToken);
        foreach (var edition in missing)
        {
            edition.RequestCoverLookup();
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        foreach (var edition in missing)
        {
            queue.Enqueue(edition.Id);
        }

        return new FindMissingCoversResult(missing.Count);
    }
}

/// <summary>On startup: queues every edition still Pending, so a restart never strands one (docs/SPEC.md 10.3).</summary>
public sealed class RequeuePendingCovers(IEditionRepository editions, ICoverQueue queue)
{
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var ids = await editions.ListPendingCoverIdsAsync(cancellationToken);
        foreach (var id in ids)
        {
            queue.Enqueue(id);
        }

        return ids.Count;
    }
}
