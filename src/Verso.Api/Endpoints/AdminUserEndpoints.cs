using Microsoft.AspNetCore.Http.HttpResults;
using Verso.Application.Accounts;
using Verso.Application.Common;
using Verso.Application.Libraries;
using Verso.Domain.Accounts;

namespace Verso.Api.Endpoints;

public sealed record ChangeUserRoleRequest(UserRole Role);

public sealed record MoveUserRequest(Guid LibraryId);

/// <summary>/api/admin/users: admins list users, change roles, move them between libraries, and disable or enable them (docs/SPEC.md 7 and 11.2).</summary>
public static class AdminUserEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.WithTags("Admin")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapGet("/", List).WithName("ListUsers");
        group.MapPost("/{id:guid}/disable", Disable).WithName("DisableUser")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPut("/{id:guid}/role", ChangeRole).WithName("ChangeUserRole")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);
        group.MapPut("/{id:guid}/library", MoveToLibrary).WithName("MoveUserToLibrary")
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/{id:guid}/enable", Enable).WithName("EnableUser")
            .ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Ok<PagedResult<UserSummary>>> List(
        ListUsers listUsers, CancellationToken cancellationToken, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await listUsers.HandleAsync(new Paging(page, pageSize), cancellationToken));

    private static async Task<Ok<UserSummary>> Disable(Guid id, DisableUser disableUser, CancellationToken cancellationToken) =>
        TypedResults.Ok(await disableUser.HandleAsync(id, cancellationToken));

    private static async Task<Ok<UserSummary>> ChangeRole(
        Guid id, ChangeUserRoleRequest request, ChangeUserRole changeUserRole, CancellationToken cancellationToken) =>
        TypedResults.Ok(await changeUserRole.HandleAsync(id, request.Role, cancellationToken));

    private static async Task<Ok<UserSummary>> MoveToLibrary(
        Guid id, MoveUserRequest request, MoveUserToLibrary moveUser, CancellationToken cancellationToken) =>
        TypedResults.Ok(await moveUser.HandleAsync(id, request.LibraryId, cancellationToken));

    private static async Task<Ok<UserSummary>> Enable(Guid id, EnableUser enableUser, CancellationToken cancellationToken) =>
        TypedResults.Ok(await enableUser.HandleAsync(id, cancellationToken));
}
