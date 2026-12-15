using Verso.Application.Accounts;
using Verso.Application.Activity;
using Verso.Application.Common;
using Verso.Application.Covers;
using Verso.Application.Libraries;
using Verso.Domain.Activity;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Application.Books;

/// <summary>Loads a copy of the current library with its edition and tag names. Another library's copy is "not found".</summary>
public sealed class GetCopy(ICopyRepository copies, IEditionRepository editions, ITagRepository tags)
{
    public async Task<CopyDto> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var copy = await copies.FindByIdAsync(id, cancellationToken) ?? throw new NotFoundException("Book not found.");
        return await ToDtoAsync(copy, editions, tags, cancellationToken);
    }

    internal static async Task<CopyDto> ToDtoAsync(
        Copy copy, IEditionRepository editions, ITagRepository tags, CancellationToken cancellationToken)
    {
        var edition = await editions.FindByIdAsync(copy.EditionId, cancellationToken)
            ?? throw new InvalidOperationException($"Copy {copy.Id} refers to a missing edition.");
        var tagNames = (await tags.FindByIdsAsync(copy.Tags.Select(t => t.TagId).ToList(), cancellationToken)).Select(t => t.Name);
        return copy.ToDto(edition, tagNames);
    }
}

public sealed class CreateCopy(
    ICopyRepository copies, IEditionRepository editions, ITagRepository tags, EditionWriter editionWriter,
    TagResolver tagResolver, ICurrentLibrary currentLibrary, ICoverQueue coverQueue, IActivityLog activity,
    IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<CopyDto> HandleAsync(CreateCopyCommand command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var libraryId = currentLibrary.RequireId();

        var createdEdition = false;
        var edition = command switch
        {
            { EditionId: { } editionId } => await editions.FindByIdAsync(editionId, cancellationToken)
                ?? throw ValidationFailedException.For("editionId", "This edition does not exist."),
            { Edition: { } input } => await editionWriter.CreateAsync(input, now, cancellationToken),
            _ => throw ValidationFailedException.For("edition", "Give an existing edition, a new one, or both to correct an existing one."),
        };
        if (command.EditionId is null)
        {
            createdEdition = true;
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.EditionCreated, ActivityEntityType.Edition, edition.Id,
                    $"Created edition {ActivityText.Quote(edition.Title)}"), cancellationToken);
        }

        if (command is { EditionId: not null, Edition: { } corrections })
        {
            // Corrections to a looked-up edition before saving the copy. docs/SPEC.md 5.4: in v1 this edits
            // the shared catalog record directly.
            if (command.EditionVersion is not { } editionVersion)
            {
                throw ValidationFailedException.For("editionVersion", "Send the edition's version with edition changes.");
            }

            unitOfWork.ExpectVersion(edition, editionVersion);
            var before = ActivityText.EditionSnapshot.Of(edition);
            await editionWriter.UpdateAsync(edition, corrections, now, cancellationToken);
            await RecordEditionEditAsync(activity, edition, before, cancellationToken);
        }

        var copy = Copy.Create(libraryId, edition.Id, command.Copy.ToDetails(), now);
        copy.SetTags(await tagResolver.ResolveAsync(libraryId, command.Copy.Tags, now, cancellationToken), now);
        copies.Add(copy);
        await activity.RecordAsync(
            new ActivityRecord(ActivityAction.CopyAdded, ActivityEntityType.Copy, copy.Id,
                $"Added copy {ActivityText.Quote(edition.Title)}"), cancellationToken);

        // One SaveChanges: a new edition, its people, new tags and the copy are stored together or not at all.
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (createdEdition)
        {
            CreateEdition.QueueCover(coverQueue, edition); // a new manual edition; a looked-up one was queued by the lookup
        }

        return await GetCopy.ToDtoAsync(copy, editions, tags, cancellationToken);
    }

    /// <summary>Records an edit to a shared edition, if it changed anything (used by the copy forms that correct an edition too).</summary>
    internal static async Task RecordEditionEditAsync(
        IActivityLog activity, Edition edition, ActivityText.EditionSnapshot before, CancellationToken cancellationToken)
    {
        var changes = ActivityText.Diff(before, ActivityText.EditionSnapshot.Of(edition));
        if (changes.Count > 0)
        {
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.EditionEdited, ActivityEntityType.Edition, edition.Id,
                    $"Edited edition {ActivityText.Quote(edition.Title)}: {ActivityText.FieldNames(changes)}")
                {
                    Details = ActivityDetails.OfChanges(changes),
                }, cancellationToken);
        }
    }
}

public sealed class UpdateCopy(
    ICopyRepository copies, IEditionRepository editions, ITagRepository tags, EditionWriter editionWriter,
    TagResolver tagResolver, ICurrentLibrary currentLibrary, IActivityLog activity, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<CopyDto> HandleAsync(Guid id, UpdateCopyCommand command, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var libraryId = currentLibrary.RequireId();
        var copy = await copies.FindByIdAsync(id, cancellationToken) ?? throw new NotFoundException("Book not found.");
        unitOfWork.ExpectVersion(copy, command.Version);
        var edition = await editions.FindByIdAsync(copy.EditionId, cancellationToken)
            ?? throw new InvalidOperationException($"Copy {copy.Id} refers to a missing edition.");

        if (command.Edition is { } editionInput)
        {
            if (command.EditionVersion is not { } editionVersion)
            {
                throw ValidationFailedException.For("editionVersion", "Send the edition's version with edition changes.");
            }

            // docs/SPEC.md 5.4: in v1 this edits the shared catalog record directly.
            unitOfWork.ExpectVersion(edition, editionVersion);
            var editionBefore = ActivityText.EditionSnapshot.Of(edition);
            await editionWriter.UpdateAsync(edition, editionInput, now, cancellationToken);
            await CreateCopy.RecordEditionEditAsync(activity, edition, editionBefore, cancellationToken);
        }

        // What the activity log needs to say what changed: the copy's fields and tag names before and after.
        var before = ActivityText.CopySnapshot.Of(
            copy, (await tags.FindByIdsAsync(copy.Tags.Select(t => t.TagId).ToList(), cancellationToken)).Select(t => t.Name));
        copy.Update(command.Copy.ToDetails(), now);
        var newTags = await tagResolver.ResolveAsync(libraryId, command.Copy.Tags, now, cancellationToken);
        copy.SetTags(newTags, now);
        var changes = ActivityText.Diff(before, ActivityText.CopySnapshot.Of(copy, newTags.Select(t => t.Name)));
        if (changes.Count > 0)
        {
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.CopyEdited, ActivityEntityType.Copy, copy.Id,
                    $"Edited copy {ActivityText.Quote(edition.Title)}: {ActivityText.FieldNames(changes)}")
                {
                    Details = ActivityDetails.OfChanges(changes),
                }, cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await GetCopy.ToDtoAsync(copy, editions, tags, cancellationToken);
    }
}

/// <summary>
/// Moves a copy to the Trash (docs/SPEC.md 12.8). Nothing is removed: the copy keeps its tags, notes, flags
/// and photo, and can be restored until the Trash is emptied or the retention period ends.
/// </summary>
public sealed class DeleteCopy(
    ICopyRepository copies, IEditionRepository editions, ICurrentUser currentUser, IActivityLog activity,
    IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var copy = await copies.FindByIdAsync(id, cancellationToken) ?? throw new NotFoundException("Book not found.");
        copy.MoveToTrash(currentUser.UserId, time.GetUtcNow());
        await activity.RecordAsync(
            new ActivityRecord(ActivityAction.CopyTrashed, ActivityEntityType.Copy, copy.Id,
                $"Moved copy {ActivityText.Quote(await ActivityText.TitleOfAsync(editions, copy, cancellationToken))} to the Trash"), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}

/// <summary>The current library's tag names, for suggestions in the tag editor.</summary>
public sealed class ListTags(ITagRepository tags)
{
    public Task<IReadOnlyList<string>> HandleAsync(CancellationToken cancellationToken) => tags.ListNamesAsync(cancellationToken);
}
