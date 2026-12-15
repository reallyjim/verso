using Microsoft.AspNetCore.Http.HttpResults;
using Verso.Application.Libraries;

namespace Verso.Api.Endpoints;

public sealed record CreateLibraryRequest(string Name);

/// <summary>/api/admin/libraries: admins list libraries and create new ones (docs/SPEC.md 5.1 and 11.2).</summary>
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
    }

    private static async Task<Ok<IReadOnlyList<LibrarySummary>>> List(ListLibraries listLibraries, CancellationToken cancellationToken) =>
        TypedResults.Ok(await listLibraries.HandleAsync(cancellationToken));

    private static async Task<Created<LibrarySummary>> Create(
        CreateLibraryRequest request, CreateLibrary createLibrary, CancellationToken cancellationToken)
    {
        var library = await createLibrary.HandleAsync(request.Name, cancellationToken);
        return TypedResults.Created($"/api/admin/libraries/{library.Id}", library);
    }
}
