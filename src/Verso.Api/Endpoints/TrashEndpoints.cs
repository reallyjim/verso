using Microsoft.AspNetCore.Http.HttpResults;
using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Application.Trash;

namespace Verso.Api.Endpoints;

public sealed record EmptyTrashResult(int Deleted);

/// <summary>/api/trash: the deleted copies, and restoring or removing them for good (docs/SPEC.md 11.2 and 12.8). Members and Admins only.</summary>
public static class TrashEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.WithTags("Trash")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapGet("/", List).WithName("ListTrash");
        group.MapPost("/{copyId:guid}/restore", Restore).WithName("RestoreCopy").ProducesProblem(StatusCodes.Status404NotFound);
        group.MapDelete("/{copyId:guid}", DeleteForever).WithName("DeleteCopyForever").ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/empty", Empty).WithName("EmptyTrash");
    }

    private static async Task<Ok<PagedResult<TrashItem>>> List(
        ListTrash listTrash, CancellationToken cancellationToken, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await listTrash.HandleAsync(new Paging(page, pageSize), cancellationToken));

    private static async Task<Ok<CopyDto>> Restore(Guid copyId, RestoreCopy restoreCopy, CancellationToken cancellationToken) =>
        TypedResults.Ok(await restoreCopy.HandleAsync(copyId, cancellationToken));

    private static async Task<NoContent> DeleteForever(Guid copyId, DeleteCopyForever deleteForever, CancellationToken cancellationToken)
    {
        await deleteForever.HandleAsync(copyId, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<EmptyTrashResult>> Empty(EmptyTrash emptyTrash, CancellationToken cancellationToken) =>
        TypedResults.Ok(new EmptyTrashResult(await emptyTrash.HandleAsync(cancellationToken)));
}
