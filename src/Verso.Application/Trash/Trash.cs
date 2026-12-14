using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Application.Covers;
using Verso.Application.Libraries;
using Verso.Domain.Libraries;

namespace Verso.Application.Trash;

/// <summary>How long a deleted copy stays in the Trash (TRASH_RETENTION_DAYS, docs/SPEC.md 14).</summary>
public sealed record TrashOptions(int RetentionDays);

/// <summary>One trashed copy as the Trash page lists it.</summary>
public sealed record TrashItem(
    Guid CopyId, Guid EditionId, string Title, string? Author, string? DeletedByEmail, DateTimeOffset DeletedAt, int DaysLeft);

/// <summary>A trashed copy as the database returns it, before the days left are worked out.</summary>
public sealed record TrashRow(
    Guid CopyId, Guid EditionId, string Title, string? Author, string? DeletedByEmail, DateTimeOffset DeletedAt);

/// <summary>
/// The Trash (docs/SPEC.md 12.8). Every other repository sees only copies that are not trashed; this one
/// sees only the trashed ones, and still only in the current library, except <see cref="ListExpiredAsync"/>,
/// which the automatic purge uses across all libraries.
/// </summary>
public interface ITrashRepository
{
    /// <summary>The current library's trashed copies, newest first.</summary>
    Task<PagedResult<TrashRow>> ListAsync(Paging paging, CancellationToken cancellationToken);

    /// <summary>A trashed copy of the current library with its tag links, loaded for change. Null if it is not in the Trash.</summary>
    Task<Copy?> FindAsync(Guid copyId, CancellationToken cancellationToken);

    /// <summary>Every trashed copy of the current library, loaded for change.</summary>
    Task<IReadOnlyList<Copy>> ListAllAsync(CancellationToken cancellationToken);

    /// <summary>Trashed copies of any library that were trashed before <paramref name="cutoff"/>, loaded for change.</summary>
    Task<IReadOnlyList<Copy>> ListExpiredAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}

public sealed class ListTrash(ITrashRepository trash, TrashOptions options, TimeProvider time)
{
    public async Task<PagedResult<TrashItem>> HandleAsync(Paging paging, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var page = await trash.ListAsync(paging, cancellationToken);
        return new PagedResult<TrashItem>(
            [.. page.Items.Select(r => new TrashItem(
                r.CopyId, r.EditionId, r.Title, r.Author, r.DeletedByEmail, r.DeletedAt, DaysLeft(r.DeletedAt, options.RetentionDays, now)))],
            page.Total, page.Page, page.PageSize);
    }

    /// <summary>Whole days (rounded up) until the copy is purged, never below 0.</summary>
    public static int DaysLeft(DateTimeOffset deletedAt, int retentionDays, DateTimeOffset now) =>
        Math.Max(0, (int)Math.Ceiling((deletedAt.AddDays(retentionDays) - now).TotalDays));
}

/// <summary>Takes a copy out of the Trash, exactly as it was. A copy that is not there (restored or purged already) is "not found".</summary>
public sealed class RestoreCopy(
    ITrashRepository trash, IEditionRepository editions, ITagRepository tags, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<CopyDto> HandleAsync(Guid copyId, CancellationToken cancellationToken)
    {
        var copy = await trash.FindAsync(copyId, cancellationToken) ?? throw new NotFoundException("This book is not in the Trash.");
        copy.Restore(time.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetCopy.ToDtoAsync(copy, editions, tags, cancellationToken);
    }
}

/// <summary>Removes copies for good: the copy, its tag links and its photo file. The edition and its shared cover stay.</summary>
internal static class Purge
{
    public static async Task<int> RemoveAsync(
        IReadOnlyList<Copy> doomed, ICopyRepository copies, ICoverStorage covers, IUnitOfWork unitOfWork, CancellationToken cancellationToken)
    {
        if (doomed.Count == 0)
        {
            return 0;
        }

        foreach (var copy in doomed)
        {
            copies.Remove(copy);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        // After the database commit: a failed file delete leaves an orphan file, never a copy without its photo.
        foreach (var photo in doomed.Select(c => c.UserCoverImageId).OfType<Guid>())
        {
            await covers.DeleteAsync(photo, CancellationToken.None);
        }

        return doomed.Count;
    }
}

public sealed class DeleteCopyForever(ITrashRepository trash, ICopyRepository copies, ICoverStorage covers, IUnitOfWork unitOfWork)
{
    public async Task HandleAsync(Guid copyId, CancellationToken cancellationToken)
    {
        var copy = await trash.FindAsync(copyId, cancellationToken) ?? throw new NotFoundException("This book is not in the Trash.");
        await Purge.RemoveAsync([copy], copies, covers, unitOfWork, cancellationToken);
    }
}

/// <summary>Deletes everything in the current library's Trash for good and says how many copies that was.</summary>
public sealed class EmptyTrash(ITrashRepository trash, ICopyRepository copies, ICoverStorage covers, IUnitOfWork unitOfWork)
{
    public async Task<int> HandleAsync(CancellationToken cancellationToken) =>
        await Purge.RemoveAsync(await trash.ListAllAsync(cancellationToken), copies, covers, unitOfWork, cancellationToken);
}

/// <summary>
/// The daily clean-up: permanently deletes copies that have been in the Trash longer than the retention
/// period, in every library. It runs with no signed-in user (docs/SPEC.md 12.8).
/// </summary>
public sealed class PurgeExpiredTrash(
    ITrashRepository trash, ICopyRepository copies, ICoverStorage covers, IUnitOfWork unitOfWork, TrashOptions options, TimeProvider time)
{
    public async Task<int> HandleAsync(CancellationToken cancellationToken)
    {
        var cutoff = time.GetUtcNow().AddDays(-options.RetentionDays);
        return await Purge.RemoveAsync(await trash.ListExpiredAsync(cutoff, cancellationToken), copies, covers, unitOfWork, cancellationToken);
    }
}
