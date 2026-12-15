using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Verso.Application.Activity;
using Verso.Application.Common;
using Verso.Domain.Activity;

namespace Verso.Api.Endpoints;

/// <summary>
/// <c>GET /api/admin/activity</c> (docs/SPEC.md 11.2 and 12.9): the current library's activity log, newest
/// first. Read-only on purpose: the log is append-only, so there is no endpoint that edits or deletes an entry.
/// </summary>
public static class AdminActivityEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.WithTags("Admin")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapGet("/", List).WithName("ListActivity");
    }

    /// <param name="user">A user's ID, or "system" for automatic actions.</param>
    /// <param name="from">First day to include (UTC), as yyyy-MM-dd.</param>
    /// <param name="to">Last day to include (UTC), as yyyy-MM-dd.</param>
    private static async Task<Ok<PagedResult<ActivityEntryDto>>> List(
        ListActivity listActivity, CancellationToken cancellationToken,
        string? user = null, ActivityAction? action = null, ActivityEntityType? entityType = null, Guid? entityId = null,
        DateOnly? from = null, DateOnly? to = null, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await listActivity.HandleAsync(
            new ActivityQuery { User = user, Action = action, EntityType = entityType, EntityId = entityId, From = from, To = to },
            new Paging(page, pageSize), cancellationToken));
}
