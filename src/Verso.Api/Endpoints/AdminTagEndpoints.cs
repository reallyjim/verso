using Microsoft.AspNetCore.Http.HttpResults;
using Verso.Application.Tags;

namespace Verso.Api.Endpoints;

public sealed record RenameTagRequest(string Name);

public sealed record MergeTagRequest(Guid TargetId);

/// <summary>
/// /api/admin/tags (docs/SPEC.md 11.2 and 12.10): an admin tidies the current library's tags. Tags are scoped to
/// a library, so an id from another library is a 404.
/// </summary>
public static class AdminTagEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.WithTags("Admin")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapGet("/", List).WithName("ListAdminTags");
        group.MapPut("/{id:guid}", Rename).WithName("RenameTag")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/{id:guid}/merge", Merge).WithName("MergeTag")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapDelete("/{id:guid}", Delete).WithName("DeleteTag")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Ok<IReadOnlyList<TagSummary>>> List(ListAdminTags listTags, CancellationToken cancellationToken) =>
        TypedResults.Ok(await listTags.HandleAsync(cancellationToken));

    private static async Task<Ok<TagSummary>> Rename(
        Guid id, RenameTagRequest request, RenameTag renameTag, CancellationToken cancellationToken) =>
        TypedResults.Ok(await renameTag.HandleAsync(id, request.Name, cancellationToken));

    /// <summary>Merges this tag into <c>targetId</c>; answers with the tag that is left.</summary>
    private static async Task<Ok<TagSummary>> Merge(
        Guid id, MergeTagRequest request, MergeTags mergeTags, CancellationToken cancellationToken) =>
        TypedResults.Ok(await mergeTags.HandleAsync(id, request.TargetId, cancellationToken));

    private static async Task<NoContent> Delete(Guid id, DeleteTag deleteTag, CancellationToken cancellationToken)
    {
        await deleteTag.HandleAsync(id, cancellationToken);
        return TypedResults.NoContent();
    }
}
