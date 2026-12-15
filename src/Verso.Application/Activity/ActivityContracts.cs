using Verso.Application.Common;
using Verso.Domain.Activity;

namespace Verso.Application.Activity;

/// <summary>Who did it. <see cref="UserId"/> is null for System (an automatic action with nobody signed in).</summary>
public sealed record ActivityActor(Guid? UserId)
{
    public static readonly ActivityActor System = new((Guid?)null);

    /// <summary>A named user who is not the signed-in one, e.g. the invitee who has just accepted (they have no session yet).</summary>
    public static ActivityActor User(Guid userId) => new(userId);
}

/// <summary>What to write to the log. The writer fills in the time, the user's address and the library.</summary>
public sealed record ActivityRecord(ActivityAction Action, ActivityEntityType EntityType, Guid? EntityId, string Summary)
{
    public ActivityDetails? Details { get; init; }

    /// <summary>Null means the current library (the signed-in user's). Automatic actions say which library they ran for.</summary>
    public Guid? LibraryId { get; init; }

    /// <summary>Null means the signed-in user.</summary>
    public ActivityActor? Actor { get; init; }
}

/// <summary>
/// Writes one entry to the activity log (docs/SPEC.md 12.9). The entry is only added to the unit of work: it
/// is saved by the same <see cref="IUnitOfWork.SaveChangesAsync"/> (and so the same transaction) as the change
/// it describes, so a change can never be saved without its entry or the reverse.
/// </summary>
public interface IActivityLog
{
    Task RecordAsync(ActivityRecord record, CancellationToken cancellationToken);
}

/// <summary>The log's days of history (ACTIVITY_RETENTION_DAYS, docs/SPEC.md 14).</summary>
public sealed record ActivityOptions(int RetentionDays);

/// <summary>Where a copy that an entry is about is now, so the page can link to it.</summary>
public enum CopyPlace
{
    InLibrary,
    InTrash,
}

/// <summary>One entry as the activity page lists it.</summary>
public sealed record ActivityEntryDto(
    Guid Id,
    DateTimeOffset OccurredAt,
    Guid? UserId,
    string? UserEmail,
    ActivityAction Action,
    ActivityEntityType EntityType,
    Guid? EntityId,
    string Summary,
    ActivityDetails? Details,
    CopyPlace? CopyPlace);

/// <summary>The page's filters (docs/SPEC.md 12.9). All optional; they combine with AND.</summary>
public sealed record ActivityQuery
{
    /// <summary>A user's ID, or "system" for automatic actions.</summary>
    public string? User { get; init; }

    public ActivityAction? Action { get; init; }

    public ActivityEntityType? EntityType { get; init; }

    public Guid? EntityId { get; init; }

    /// <summary>First day to include (UTC).</summary>
    public DateOnly? From { get; init; }

    /// <summary>Last day to include (UTC).</summary>
    public DateOnly? To { get; init; }
}

/// <summary>A validated <see cref="ActivityQuery"/>.</summary>
public sealed record ActivityFilter(
    Guid? UserId, bool SystemOnly, ActivityAction? Action, ActivityEntityType? EntityType, Guid? EntityId,
    DateTimeOffset? FromInclusive, DateTimeOffset? ToExclusive);

/// <summary>How many entries a retention run removed from one library.</summary>
/// <param name="LibraryExists">False when the library was deleted since; its entries are removed, but there is no library to note it in.</param>
public sealed record ActivityRemoval(Guid LibraryId, int Count, bool LibraryExists = true);

/// <summary>
/// Reads the activity log. There is deliberately no update and no delete here, except
/// <see cref="RemoveOlderThanAsync"/> for the retention job: the log is append-only (docs/SPEC.md 12.9).
/// </summary>
public interface IActivityRepository
{
    /// <summary>The current library's entries, newest first.</summary>
    Task<PagedResult<ActivityEntryDto>> ListAsync(ActivityFilter filter, Paging paging, CancellationToken cancellationToken);

    /// <summary>Removes entries of every library older than <paramref name="cutoff"/> and says how many went from each library.</summary>
    Task<IReadOnlyList<ActivityRemoval>> RemoveOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);
}
