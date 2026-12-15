using Microsoft.AspNetCore.Http.HttpResults;
using Verso.Application.Libraries;

namespace Verso.Api.Endpoints;

public sealed record CreateLibraryRequest(string Name);

public sealed record RenameLibraryRequest(string Name);

/// <summary>/api/admin/libraries: admins list, create, rename and delete (empty) libraries (docs/SPEC.md 5.1 and 11.2).</summary>
public static class AdminLibraryEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.WithTags("Admin")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapGet("/", List).WithName("ListLibraries");
        group.MapPost("/", Create).WithName("CreateLibrary")
            .ProducesValidationProblem();
        group.MapPut("/{id:guid}", Rename).WithName("RenameLibrary")
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapDelete("/{id:guid}", Delete).WithName("DeleteLibrary")
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static async Task<Ok<IReadOnlyList<LibrarySummary>>> List(ListLibraries listLibraries, CancellationToken cancellationToken) =>
        TypedResults.Ok(await listLibraries.HandleAsync(cancellationToken));

    private static async Task<Created<LibrarySummary>> Create(
        CreateLibraryRequest request, CreateLibrary createLibrary, CancellationToken cancellationToken)
    {
        var library = await createLibrary.HandleAsync(request.Name, cancellationToken);
        return TypedResults.Created($"/api/admin/libraries/{library.Id}", library);
    }

    private static async Task<NoContent> Delete(Guid id, DeleteLibrary deleteLibrary, CancellationToken cancellationToken)
    {
        await deleteLibrary.HandleAsync(id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<LibrarySummary>> Rename(
        Guid id, RenameLibraryRequest request, RenameLibrary renameLibrary, CancellationToken cancellationToken) =>
        TypedResults.Ok(await renameLibrary.HandleAsync(id, request.Name, cancellationToken));
}
