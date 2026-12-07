using Microsoft.AspNetCore.Http.HttpResults;
using Verso.Application.Accounts;
using Verso.Application.Common;
using Verso.Domain.Accounts;

namespace Verso.Api.Endpoints;

public sealed record CreateInvitationRequest(string Email, UserRole Role = UserRole.Member);

/// <summary>/api/admin/invitations: admins create, list and revoke invitations (docs/SPEC.md 7 and 11.2).</summary>
public static class AdminInvitationEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.WithTags("Admin")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapGet("/", List).WithName("ListInvitations");
        group.MapPost("/", Create).WithName("CreateInvitation");
        group.MapDelete("/{id:guid}", Revoke).WithName("RevokeInvitation").ProducesProblem(StatusCodes.Status404NotFound);
    }

    private static async Task<Ok<PagedResult<InvitationSummary>>> List(
        ListInvitations listInvitations, CancellationToken cancellationToken, int? page = null, int? pageSize = null) =>
        TypedResults.Ok(await listInvitations.HandleAsync(new Paging(page, pageSize), cancellationToken));

    private static async Task<Results<Created<CreatedInvitation>, ValidationProblem>> Create(
        CreateInvitationRequest request, CreateInvitation createInvitation, CancellationToken cancellationToken)
    {
        if (new RequestValidation().Required("email", request.Email).Result() is ValidationProblem invalid)
        {
            return invalid;
        }

        var created = await createInvitation.HandleAsync(request.Email, request.Role, cancellationToken);
        return TypedResults.Created($"/api/admin/invitations/{created.Invitation.Id}", created);
    }

    private static async Task<NoContent> Revoke(Guid id, RevokeInvitation revokeInvitation, CancellationToken cancellationToken)
    {
        await revokeInvitation.HandleAsync(id, cancellationToken);
        return TypedResults.NoContent();
    }
}
