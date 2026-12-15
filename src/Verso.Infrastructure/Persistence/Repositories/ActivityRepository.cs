using Microsoft.EntityFrameworkCore;
using Verso.Application.Accounts;
using Verso.Application.Activity;
using Verso.Application.Common;
using Verso.Domain.Activity;

namespace Verso.Infrastructure.Persistence.Repositories;

/// <summary>
/// Writes entries into the unit of work (they are saved by the use case's own SaveChanges, in its transaction).
/// The signed-in user's address is looked up once per request, so an entry stays readable if the account changes.
/// </summary>
internal sealed class ActivityLog(VersoDbContext db, Verso.Application.Libraries.ICurrentLibrary currentLibrary, ICurrentUser currentUser, TimeProvider time)
    : IActivityLog
{
    public async Task RecordAsync(ActivityRecord record, CancellationToken cancellationToken)
    {
        var libraryId = record.LibraryId ?? currentLibrary.LibraryId
            ?? throw new InvalidOperationException("An activity entry needs a library, and nobody with a library is signed in.");

        Guid? userId;
        string? email = null;
        if (record.Actor is { } actor)
        {
            userId = actor.UserId;
        }
        else
        {
            userId = currentUser.UserId;
        }

        if (userId is { } id)
        {
            email = await db.Users.Where(u => u.Id == id).Select(u => u.Email).SingleOrDefaultAsync(cancellationToken)
                ?? throw new InvalidOperationException("The user for an activity entry does not exist.");
        }

        db.ActivityEntries.Add(ActivityEntry.Create(
            libraryId, time.GetUtcNow(), userId, email, record.Action, record.EntityType, record.EntityId, record.Summary, record.Details));
    }
}

internal sealed class ActivityRepository(VersoDbContext db) : IActivityRepository
{
    private static readonly string[] NotTrashed = [VersoDbContext.NotTrashedFilter];

    public async Task<PagedResult<ActivityEntryDto>> ListAsync(ActivityFilter filter, Paging paging, CancellationToken cancellationToken)
    {
        var query = db.ActivityEntries.AsNoTracking();
        if (filter.SystemOnly)
        {
            query = query.Where(a => a.UserId == null);
        }
        else if (filter.UserId is { } user)
        {
            query = query.Where(a => a.UserId == user);
        }

        if (filter.Action is { } action)
        {
            query = query.Where(a => a.Action == action);
        }

        if (filter.EntityType is { } type)
        {
            query = query.Where(a => a.EntityType == type);
        }

        if (filter.EntityId is { } entityId)
        {
            query = query.Where(a => a.EntityId == entityId);
        }

        if (filter.FromInclusive is { } from)
        {
            query = query.Where(a => a.OccurredAt >= from);
        }

        if (filter.ToExclusive is { } to)
        {
            query = query.Where(a => a.OccurredAt < to);
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id)
            .Skip(paging.Skip).Take(paging.PageSize)
            .ToListAsync(cancellationToken);

        // Where each copy named on this page is now: still in the library, in the Trash, or gone. The library
        // filter still applies; only the "not trashed" one is off.
        var copyIds = rows.Where(r => r.EntityType == ActivityEntityType.Copy && r.EntityId != null).Select(r => r.EntityId!.Value).Distinct().ToList();
        var places = (await db.Copies.IgnoreQueryFilters(NotTrashed)
                .Where(c => copyIds.Contains(c.Id))
                .Select(c => new { c.Id, Trashed = c.DeletedAt != null })
                .ToListAsync(cancellationToken))
            .ToDictionary(c => c.Id, c => c.Trashed ? CopyPlace.InTrash : CopyPlace.InLibrary);

        return new PagedResult<ActivityEntryDto>(
            [.. rows.Select(r => new ActivityEntryDto(
                r.Id, r.OccurredAt, r.UserId, r.UserEmail, r.Action, r.EntityType, r.EntityId, r.Summary, r.Details,
                r.EntityType == ActivityEntityType.Copy && r.EntityId is { } id && places.TryGetValue(id, out var place) ? place : null))],
            total, paging.Page, paging.PageSize);
    }

    public async Task<IReadOnlyList<ActivityRemoval>> RemoveOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        // The retention job has no signed-in library, so it reads every library's entries (the one query that does).
        var old = db.ActivityEntries.IgnoreQueryFilters().Where(a => a.OccurredAt < cutoff);
        var counts = await old.GroupBy(a => a.LibraryId)
            .Select(g => new ActivityRemoval(g.Key, g.Count(), db.Libraries.Any(l => l.Id == g.Key)))
            .ToListAsync(cancellationToken);
        if (counts.Count > 0)
        {
            await old.ExecuteDeleteAsync(cancellationToken);
        }

        return counts;
    }
}
