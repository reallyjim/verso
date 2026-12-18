using Verso.Application.Activity;
using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Domain.Activity;

namespace Verso.Application.Tags;

// Admin tag management (docs/SPEC.md 12.10): see every tag of the library with how many books use it, rename
// one, merge one into another, or delete one. Tags are created implicitly when a book uses them; this is how
// an admin tidies them up afterwards.

/// <summary>One tag with the number of books in the library (the Trash not counted) that carry it.</summary>
public sealed record TagSummary(Guid Id, string Name, int Books);

/// <summary>Tags of the current library, for the admin pages.</summary>
public interface ITagAdminRepository
{
    /// <summary>Every tag, alphabetically.</summary>
    Task<IReadOnlyList<TagSummary>> ListAsync(CancellationToken cancellationToken);

    Task<TagSummary?> FindSummaryAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>True if another tag (not <paramref name="exceptId"/>) has this normalized name.</summary>
    Task<bool> NameInUseAsync(string normalizedName, Guid exceptId, CancellationToken cancellationToken);

    /// <summary>
    /// Moves the books of <paramref name="fromId"/> to <paramref name="toId"/> (a book that already has both just
    /// keeps the second), then touches every book that had the first, the Trash included, so an edit form
    /// opened before the change is refused as stale instead of bringing the old tag back. The tag itself is
    /// removed by the caller; its remaining links go with it.
    /// </summary>
    Task MoveBooksAsync(Guid fromId, Guid toId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Touches every book that has the tag (see <see cref="MoveBooksAsync"/>) before it is deleted.</summary>
    Task TouchBooksAsync(Guid tagId, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class ListAdminTags(ITagAdminRepository tags)
{
    public Task<IReadOnlyList<TagSummary>> HandleAsync(CancellationToken cancellationToken) => tags.ListAsync(cancellationToken);
}

/// <summary>
/// Renames a tag. The new name may only differ from the old in case or spacing, or be unused: a name another
/// tag has is a 400 that points the admin to Merge. Saving the same name changes nothing and writes no entry.
/// </summary>
public sealed class RenameTag(ITagRepository tags, ITagAdminRepository admin, IActivityLog activity, IUnitOfWork unitOfWork)
{
    public async Task<TagSummary> HandleAsync(Guid id, string? name, CancellationToken cancellationToken)
    {
        var tag = (await tags.FindByIdsAsync([id], cancellationToken)).SingleOrDefault() ?? throw new NotFoundException("Tag not found.");
        var from = tag.Name;
        if (tag.Rename(name ?? string.Empty))
        {
            if (await admin.NameInUseAsync(tag.NormalizedName, tag.Id, cancellationToken))
            {
                throw ValidationFailedException.For("name", "A tag with this name already exists. Merge the two tags instead.");
            }

            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.TagRenamed, ActivityEntityType.Tag, tag.Id,
                    $"Renamed the tag {ActivityText.Quote(from)} to {ActivityText.Quote(tag.Name)}")
                {
                    Details = ActivityDetails.OfChanges([FieldChange.WithValues("Name", from, tag.Name)]),
                }, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return await admin.FindSummaryAsync(id, cancellationToken) ?? throw new NotFoundException("Tag not found.");
    }
}

/// <summary>
/// Merges one tag into another: every book that had the first now has the second, and the first is deleted.
/// Returns the tag that is left.
/// </summary>
public sealed class MergeTags(
    ITagRepository tags, ITagAdminRepository admin, IActivityLog activity, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<TagSummary> HandleAsync(Guid sourceId, Guid targetId, CancellationToken cancellationToken)
    {
        if (sourceId == targetId)
        {
            throw ValidationFailedException.For("targetId", "Choose a different tag to merge into.");
        }

        var found = await tags.FindByIdsAsync([sourceId, targetId], cancellationToken);
        var source = found.SingleOrDefault(t => t.Id == sourceId) ?? throw new NotFoundException("Tag not found.");
        var target = found.SingleOrDefault(t => t.Id == targetId)
            ?? throw ValidationFailedException.For("targetId", "The tag to merge into was not found.");
        var books = (await admin.FindSummaryAsync(sourceId, cancellationToken))?.Books ?? 0;

        await unitOfWork.InTransactionAsync(async ct =>
        {
            // The links are moved with set-based statements that run at once, so they share a transaction with the entry.
            await admin.MoveBooksAsync(source.Id, target.Id, time.GetUtcNow(), ct);
            tags.Remove(source);
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.TagsMerged, ActivityEntityType.Tag, target.Id,
                    $"Merged the tag {ActivityText.Quote(source.Name)} into {ActivityText.Quote(target.Name)} ({ActivityText.Plural(books, "book", "books")})")
                {
                    Details = ActivityDetails.OfCount(books),
                }, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);
        return await admin.FindSummaryAsync(targetId, cancellationToken) ?? throw new NotFoundException("Tag not found.");
    }
}

/// <summary>Deletes a tag and takes it off every book that has it. The books themselves are not touched otherwise.</summary>
public sealed class DeleteTag(
    ITagRepository tags, ITagAdminRepository admin, IActivityLog activity, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var tag = (await tags.FindByIdsAsync([id], cancellationToken)).SingleOrDefault() ?? throw new NotFoundException("Tag not found.");
        var books = (await admin.FindSummaryAsync(id, cancellationToken))?.Books ?? 0;

        await unitOfWork.InTransactionAsync(async ct =>
        {
            await admin.TouchBooksAsync(tag.Id, time.GetUtcNow(), ct);
            tags.Remove(tag); // the database removes the tag's links with it
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.TagDeleted, ActivityEntityType.Tag, tag.Id,
                    $"Deleted the tag {ActivityText.Quote(tag.Name)} (from {ActivityText.Plural(books, "book", "books")})")
                {
                    Details = ActivityDetails.OfCount(books),
                }, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);
    }
}
