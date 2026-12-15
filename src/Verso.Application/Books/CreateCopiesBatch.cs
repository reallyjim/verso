using Verso.Application.Activity;
using Verso.Application.Common;
using Verso.Application.Libraries;
using Verso.Domain.Activity;
using Verso.Domain.Common;
using Verso.Domain.Libraries;

namespace Verso.Application.Books;

/// <summary>
/// One line of a bulk-add session (docs/SPEC.md 8.5.6): an edition from the catalog, how many copies of it
/// to create, and the copy details (the session defaults) every one of those copies gets.
/// </summary>
public sealed record BatchCopyItem(Guid EditionId, int Quantity, CopyInput Copy);

public sealed record CreateCopiesBatchCommand(IReadOnlyList<BatchCopyItem> Items);

public enum BatchItemStatus
{
    Created,
    Failed,
}

/// <summary>
/// What happened to one item. <see cref="CopyIds"/> lists the copies created (one per unit of quantity);
/// <see cref="Errors"/> says why a failed item was not saved, keyed by field like problem details.
/// </summary>
public sealed record BatchItemResult(
    int Index,
    Guid EditionId,
    BatchItemStatus Status,
    IReadOnlyList<Guid> CopyIds,
    IReadOnlyDictionary<string, string[]>? Errors);

public sealed record CreateCopiesBatchResult(IReadOnlyList<BatchItemResult> Items, int CopiesCreated);

/// <summary>
/// Saves a bulk-add session: each item is saved on its own, so one bad item (an edition that no longer exists,
/// an invalid detail) fails alone and the others are still created. The response reports every item, and
/// the client keeps the failed ones in its queue with the reason shown.
/// </summary>
public sealed class CreateCopiesBatch(
    ICopyRepository copies, IEditionRepository editions, TagResolver tagResolver, ICurrentLibrary currentLibrary,
    IActivityLog activity, IUnitOfWork unitOfWork, TimeProvider time)
{
    public const int MaxItems = 100;
    public const int MaxQuantity = 20;

    public async Task<CreateCopiesBatchResult> HandleAsync(CreateCopiesBatchCommand command, CancellationToken cancellationToken)
    {
        if (command.Items is not { Count: > 0 and <= MaxItems })
        {
            throw ValidationFailedException.For("items", $"Send from 1 to {MaxItems} items.");
        }

        var libraryId = currentLibrary.RequireId();
        var results = new List<BatchItemResult>(command.Items.Count);
        for (var index = 0; index < command.Items.Count; index++)
        {
            var item = command.Items[index];
            try
            {
                var ids = await SaveAsync(libraryId, item, cancellationToken);
                results.Add(new BatchItemResult(index, item.EditionId, BatchItemStatus.Created, ids, null));
            }
            catch (Exception e) when (ErrorsOf(e) is { } errors)
            {
                // Drop whatever this item added (new tags, copies) so the next item's save does not carry it.
                unitOfWork.DiscardChanges();
                results.Add(new BatchItemResult(index, item.EditionId, BatchItemStatus.Failed, [], errors));
            }
        }

        var created = results.Sum(r => r.CopyIds.Count);
        if (created > 0)
        {
            // One entry for the whole batch, not one per copy (docs/SPEC.md 12.9). Items are saved one by one
            // (above), so this entry is the one thing saved last.
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.CopiesAddedInBulk, ActivityEntityType.Copy, null,
                    $"Added {ActivityText.Plural(created, "copy", "copies")} in a bulk add")
                {
                    Details = ActivityDetails.OfCount(created),
                }, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new CreateCopiesBatchResult(results, created);
    }

    private async Task<IReadOnlyList<Guid>> SaveAsync(Guid libraryId, BatchCopyItem item, CancellationToken cancellationToken)
    {
        if (item.Quantity is < 1 or > MaxQuantity)
        {
            throw ValidationFailedException.For("quantity", $"The quantity must be from 1 to {MaxQuantity}.");
        }

        if (item.Copy is null)
        {
            throw ValidationFailedException.For("copy", "Send the copy details.");
        }

        var edition = await editions.FindByIdAsync(item.EditionId, cancellationToken)
            ?? throw ValidationFailedException.For("editionId", "This edition does not exist.");

        var now = time.GetUtcNow();
        var details = item.Copy.ToDetails();
        var newCopies = Enumerable.Range(0, item.Quantity)
            .Select(_ => Copy.Create(libraryId, edition.Id, details, now)) // validates the details
            .ToList();
        var itemTags = await tagResolver.ResolveAsync(libraryId, item.Copy.Tags, now, cancellationToken);
        foreach (var copy in newCopies)
        {
            copy.SetTags(itemTags, now);
            copies.Add(copy);
        }

        // One save per item: its copies and any new tags are stored together or not at all.
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return newCopies.Select(c => c.Id).ToList();
    }

    /// <summary>The field errors of an expected failure; null for anything else, which is not caught.</summary>
    private static IReadOnlyDictionary<string, string[]>? ErrorsOf(Exception exception) => exception switch
    {
        DomainRuleException e => new Dictionary<string, string[]> { [e.Field] = [e.Message] },
        ValidationFailedException e => e.Errors,
        _ => null,
    };
}
