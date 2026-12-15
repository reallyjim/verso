using Verso.Application.Activity;
using Verso.Application.Common;
using Verso.Application.Covers;
using Verso.Domain.Activity;
using Verso.Domain.Catalog;

namespace Verso.Application.Books;

/// <summary>Reads an edition from the shared catalog.</summary>
public sealed class GetEdition(IEditionRepository editions)
{
    public async Task<EditionDto> HandleAsync(Guid id, CancellationToken cancellationToken) =>
        (await editions.FindByIdAsync(id, cancellationToken) ?? throw new NotFoundException("Edition not found.")).ToDto();
}

/// <summary>Adds a manually entered edition to the shared catalog, without a copy.</summary>
public sealed class CreateEdition(
    EditionWriter editionWriter, ICoverQueue coverQueue, IActivityLog activity, IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<EditionDto> HandleAsync(EditionInput input, CancellationToken cancellationToken)
    {
        var edition = await editionWriter.CreateAsync(input, time.GetUtcNow(), cancellationToken);
        await activity.RecordAsync(
            new ActivityRecord(ActivityAction.EditionCreated, ActivityEntityType.Edition, edition.Id,
                $"Created edition {ActivityText.Quote(edition.Title)}"), cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        QueueCover(coverQueue, edition);
        return edition.ToDto();
    }

    /// <summary>A new edition with an ISBN waits for its cover in the background (docs/SPEC.md 10.3).</summary>
    internal static void QueueCover(ICoverQueue coverQueue, Edition edition)
    {
        if (edition.CoverStatus == CoverStatus.Pending)
        {
            coverQueue.Enqueue(edition.Id);
        }
    }
}

/// <summary>
/// Edits a shared edition (docs/SPEC.md 5.4). Only a library that owns a copy of the edition may change it,
/// so one user cannot rewrite books they do not have. To anyone else it is "not found" for writing.
/// </summary>
public sealed class UpdateEdition(
    IEditionRepository editions, ICopyRepository copies, EditionWriter editionWriter, IActivityLog activity,
    IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<EditionDto> HandleAsync(Guid id, UpdateEditionCommand command, CancellationToken cancellationToken)
    {
        var edition = await editions.FindByIdAsync(id, cancellationToken);
        if (edition is null || !await copies.AnyOfEditionAsync(id, cancellationToken))
        {
            throw new NotFoundException("Edition not found.");
        }

        unitOfWork.ExpectVersion(edition, command.Version);
        var before = ActivityText.EditionSnapshot.Of(edition);
        await editionWriter.UpdateAsync(edition, command.Edition, time.GetUtcNow(), cancellationToken);
        await CreateCopy.RecordEditionEditAsync(activity, edition, before, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return edition.ToDto();
    }
}
