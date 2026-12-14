using Microsoft.AspNetCore.Http.HttpResults;
using Verso.Api.Auth;
using Verso.Application.Books;
using Verso.Application.Covers;
using Verso.Application.Common;

namespace Verso.Api.Endpoints;

/// <summary>
/// /api/copies, /api/editions, /api/facets and /api/tags (docs/SPEC.md 11.2). Each handler binds the request, calls one use
/// case and returns its DTO; rules live in the domain and use cases. Errors become problem details in
/// <see cref="ApiExceptionHandler"/>.
/// </summary>
public static class BookEndpoints
{
    public static void MapCopies(RouteGroupBuilder group)
    {
        group.WithTags("Copies")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapGet("/", ListCopies).WithName("ListCopies");
        group.MapGet("/{id:guid}", GetCopy).WithName("GetCopy").ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/", CreateCopy).WithName("CreateCopy").RequireAuthorization(Policies.CanEdit).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPost("/batch", CreateCopiesBatch).WithName("CreateCopiesBatch").RequireAuthorization(Policies.CanEdit);
        group.MapPut("/{id:guid}", UpdateCopy).WithName("UpdateCopy").RequireAuthorization(Policies.CanEdit)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapDelete("/{id:guid}", DeleteCopy).WithName("DeleteCopy").RequireAuthorization(Policies.CanEdit).ProducesProblem(StatusCodes.Status404NotFound);
    }

    public static void MapEditions(RouteGroupBuilder group)
    {
        group.WithTags("Editions")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapGet("/{id:guid}", GetEdition).WithName("GetEdition").ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/{id:guid}/cover/refresh", RefreshEditionCover).WithName("RefreshEditionCover").RequireAuthorization(Policies.CanEdit)
            .ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPost("/", CreateEdition).WithName("CreateEdition").RequireAuthorization(Policies.CanEdit).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPut("/{id:guid}", UpdateEdition).WithName("UpdateEdition").RequireAuthorization(Policies.CanEdit)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
    }

    public static void MapFacets(RouteGroupBuilder group)
    {
        group.WithTags("Facets").ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapGet("/", GetFacets).WithName("GetFacets");
    }

    public static void MapTags(RouteGroupBuilder group)
    {
        group.WithTags("Tags").ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapGet("/", ListTags).WithName("ListTags");
    }

    private static async Task<Ok<PagedResult<CopySummary>>> ListCopies(
        [AsParameters] CopyListParameters parameters, ListCopies listCopies, CancellationToken cancellationToken,
        int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await listCopies.HandleAsync(parameters.ToQuery(), new Paging(page, pageSize), cancellationToken));

    private static async Task<Ok<CopyDto>> GetCopy(Guid id, GetCopy getCopy, CancellationToken cancellationToken) =>
        TypedResults.Ok(await getCopy.HandleAsync(id, cancellationToken));

    private static async Task<Created<CopyDto>> CreateCopy(
        CreateCopyCommand command, CreateCopy createCopy, CancellationToken cancellationToken)
    {
        var copy = await createCopy.HandleAsync(command, cancellationToken);
        return TypedResults.Created($"/api/copies/{copy.Id}", copy);
    }

    private static async Task<Ok<CreateCopiesBatchResult>> CreateCopiesBatch(
        CreateCopiesBatchCommand command, CreateCopiesBatch createCopiesBatch, CancellationToken cancellationToken) =>
        TypedResults.Ok(await createCopiesBatch.HandleAsync(command, cancellationToken));

    private static async Task<Ok<CopyDto>> UpdateCopy(
        Guid id, UpdateCopyCommand command, UpdateCopy updateCopy, CancellationToken cancellationToken) =>
        TypedResults.Ok(await updateCopy.HandleAsync(id, command, cancellationToken));

    private static async Task<NoContent> DeleteCopy(Guid id, DeleteCopy deleteCopy, CancellationToken cancellationToken)
    {
        await deleteCopy.HandleAsync(id, cancellationToken);
        return TypedResults.NoContent();
    }

    private static async Task<Ok<EditionDto>> GetEdition(Guid id, GetEdition getEdition, CancellationToken cancellationToken) =>
        TypedResults.Ok(await getEdition.HandleAsync(id, cancellationToken));

    /// <summary>Looks the edition's cover up again in the background (docs/SPEC.md 10.4). Returns the edition, now Pending.</summary>
    private static async Task<Ok<EditionDto>> RefreshEditionCover(Guid id, RefreshEditionCover refresh, CancellationToken cancellationToken) =>
        TypedResults.Ok(await refresh.HandleAsync(id, cancellationToken));

    private static async Task<Created<EditionDto>> CreateEdition(
        EditionInput input, CreateEdition createEdition, CancellationToken cancellationToken)
    {
        var edition = await createEdition.HandleAsync(input, cancellationToken);
        return TypedResults.Created($"/api/editions/{edition.Id}", edition);
    }

    private static async Task<Ok<EditionDto>> UpdateEdition(
        Guid id, UpdateEditionCommand command, UpdateEdition updateEdition, CancellationToken cancellationToken) =>
        TypedResults.Ok(await updateEdition.HandleAsync(id, command, cancellationToken));

    private static async Task<Ok<Facets>> GetFacets(GetFacets getFacets, CancellationToken cancellationToken) =>
        TypedResults.Ok(await getFacets.HandleAsync(cancellationToken));

    private static async Task<Ok<IReadOnlyList<string>>> ListTags(ListTags listTags, CancellationToken cancellationToken) =>
        TypedResults.Ok(await listTags.HandleAsync(cancellationToken));
}
