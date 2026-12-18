using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Verso.Application.Attention;
using Verso.Application.Common;

namespace Verso.Api.Endpoints;

/// <summary>
/// /api/attention: the Needs attention page's counts and, per check, its rows (docs/SPEC.md 11.2 and 12.7).
/// Members and Admins only. Both take the library list's filters; the second also takes the sort.
/// </summary>
public static class AttentionEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.WithTags("Attention")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapGet("/", Counts).WithName("GetAttentionCounts");
        group.MapGet("/{check}", Check).WithName("GetAttentionCheck").ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/duplicate-dismissals", Dismiss).WithName("DismissDuplicates").ProducesProblem(StatusCodes.Status404NotFound);
        group.MapDelete("/duplicate-dismissals", Undo).WithName("UndoDuplicateDismissal");
    }

    private static async Task<Ok<AttentionCounts>> Counts(
        [AsParameters] CopyListParameters parameters, GetAttentionCounts getCounts, CancellationToken cancellationToken) =>
        TypedResults.Ok(await getCounts.HandleAsync(parameters.ToQuery(), cancellationToken));

    /// <param name="check">no-cover, no-year, no-format, signed-no-notes or possible-duplicates.</param>
    private static async Task<Ok<AttentionPage>> Check(
        string check, [AsParameters] CopyListParameters parameters, GetAttentionCheck getCheck, CancellationToken cancellationToken,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await getCheck.HandleAsync(check, parameters.ToQuery(), new Paging(page, pageSize), cancellationToken));

    /// <summary>
    /// "Both are real": marks every pair among these copies as reviewed. The copies must be live copies of the
    /// signed-in user's library and together one group of possible duplicates. Repeating it changes nothing.
    /// </summary>
    private static async Task<NoContent> Dismiss(
        DuplicateDismissalRequest request, DismissDuplicates dismiss, CancellationToken cancellationToken)
    {
        await dismiss.HandleAsync(request.CopyIds, cancellationToken);
        return TypedResults.NoContent();
    }

    /// <summary>Undo of "Both are real": removes the reviewed marks between these copies. Repeating it changes nothing.</summary>
    private static async Task<NoContent> Undo(
        [FromQuery(Name = "copyIds")] Guid[] copyIds, UndoDuplicateDismissal undo, CancellationToken cancellationToken)
    {
        await undo.HandleAsync(copyIds, cancellationToken);
        return TypedResults.NoContent();
    }
}

/// <summary>The copies of one duplicate group (2 to 20).</summary>
public sealed record DuplicateDismissalRequest(IReadOnlyList<Guid> CopyIds);
