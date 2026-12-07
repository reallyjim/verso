using Verso.Api.Auth;

namespace Verso.Api.Endpoints;

public static class ApiRoutes
{
    /// <summary>
    /// Maps every /api endpoint. Each group states its own authorization: anonymous access is opt-in per
    /// endpoint, and an integration test checks that nothing else is reachable without signing in.
    /// </summary>
    public static void MapVersoApi(this WebApplication app)
    {
        var api = app.MapGroup("/api").AddEndpointFilter<AntiforgeryFilter>();

        AuthEndpoints.Map(api.MapGroup("/auth"));
        AdminInvitationEndpoints.Map(api.MapGroup("/admin/invitations").RequireAuthorization(Policies.Admin));
    }
}
