using Microsoft.AspNetCore.Http.HttpResults;
using Verso.Application.Lookup;

namespace Verso.Api.Endpoints;

/// <summary>
/// POST /api/lookup/isbn (docs/SPEC.md 11.2). A POST because a new result is saved to the shared catalog.
/// "Not found" and "provider unavailable" are normal answers (200 with an outcome), not errors: the client
/// shows the manual form in both cases. Only an invalid ISBN is a 400.
/// </summary>
public static class LookupEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.WithTags("Lookup")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapPost("/isbn", LookupIsbn).WithName("LookupIsbn");
    }

    private static async Task<Ok<IsbnLookupResult>> LookupIsbn(
        LookupIsbnRequest request, LookupIsbn lookupIsbn, CancellationToken cancellationToken) =>
        TypedResults.Ok(await lookupIsbn.HandleAsync(request, cancellationToken));
}
