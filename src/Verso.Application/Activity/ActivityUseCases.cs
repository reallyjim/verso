using Verso.Application.Common;
using Verso.Domain.Activity;

namespace Verso.Application.Activity;

/// <summary>Lists the current library's activity, newest first (docs/SPEC.md 12.9). Admins only; the endpoint enforces that.</summary>
public sealed class ListActivity(IActivityRepository activity)
{
    public const string SystemUser = "system";

    public Task<PagedResult<ActivityEntryDto>> HandleAsync(ActivityQuery query, Paging paging, CancellationToken cancellationToken)
    {
        Guid? userId = null;
        var systemOnly = false;
        if (!string.IsNullOrWhiteSpace(query.User))
        {
            if (string.Equals(query.User.Trim(), SystemUser, StringComparison.OrdinalIgnoreCase))
            {
                systemOnly = true;
            }
            else if (Guid.TryParse(query.User, out var id))
            {
                userId = id;
            }
            else
            {
                throw ValidationFailedException.For("user", "Use a user's ID or \"system\".");
            }
        }

        if (query is { From: { } from, To: { } to } && to < from)
        {
            throw ValidationFailedException.For("to", "The end date cannot be before the start date.");
        }

        var filter = new ActivityFilter(
            userId, systemOnly, query.Action, query.EntityType, query.EntityId,
            query.From is { } f ? new DateTimeOffset(f.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null,
            query.To is { } t ? new DateTimeOffset(t.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : null);
        return activity.ListAsync(filter, paging, cancellationToken);
    }
}

/// <summary>
/// The daily retention job (docs/SPEC.md 12.9): removes entries older than ACTIVITY_RETENTION_DAYS, and records
/// the removal as System in each library it touched. This is the only code that deletes entries.
/// </summary>
public sealed class PurgeOldActivity(
    IActivityRepository activity, IActivityLog log, IUnitOfWork unitOfWork, ActivityOptions options, TimeProvider time)
{
    public Task<int> HandleAsync(CancellationToken cancellationToken) =>
        unitOfWork.InTransactionAsync(async ct =>
        {
            var removed = await activity.RemoveOlderThanAsync(time.GetUtcNow().AddDays(-options.RetentionDays), ct);
            foreach (var (libraryId, count, libraryExists) in removed)
            {
                if (!libraryExists)
                {
                    continue;
                }

                await log.RecordAsync(
                    new ActivityRecord(
                        ActivityAction.ActivityPurged, ActivityEntityType.Library, libraryId,
                        $"Removed {count} activity {(count == 1 ? "entry" : "entries")} older than {options.RetentionDays} days")
                    {
                        LibraryId = libraryId,
                        Actor = ActivityActor.System,
                        Details = ActivityDetails.OfCount(count),
                    }, ct);
            }

            await unitOfWork.SaveChangesAsync(ct);
            return removed.Sum(r => r.Count);
        }, cancellationToken);
}
