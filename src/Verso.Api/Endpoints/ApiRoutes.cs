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
        AboutEndpoints.Map(api.MapGroup("/about").RequireAuthorization());
        BookEndpoints.MapCopies(api.MapGroup("/copies").RequireAuthorization());
        BookEndpoints.MapEditions(api.MapGroup("/editions").RequireAuthorization());
        BookEndpoints.MapFacets(api.MapGroup("/facets").RequireAuthorization());
        SummaryEndpoints.Map(api.MapGroup("/summary").RequireAuthorization());
        BookEndpoints.MapTags(api.MapGroup("/tags").RequireAuthorization());
        AttentionEndpoints.Map(api.MapGroup("/attention").RequireAuthorization(Policies.CanEdit));
        TrashEndpoints.Map(api.MapGroup("/trash").RequireAuthorization(Policies.CanEdit));
        ExportEndpoints.Map(api.MapGroup("/export").RequireAuthorization(Policies.CanEdit));
        LookupEndpoints.Map(api.MapGroup("/lookup").RequireAuthorization(Policies.CanEdit));
        CoverEndpoints.MapCovers(api.MapGroup("/covers").RequireAuthorization());
        CoverEndpoints.MapCopyCovers(api.MapGroup("/copies").RequireAuthorization());
        AdminActivityEndpoints.Map(api.MapGroup("/admin/activity").RequireAuthorization(Policies.CanAdmin));
        AdminInvitationEndpoints.Map(api.MapGroup("/admin/invitations").RequireAuthorization(Policies.CanAdmin));
        AdminLibraryEndpoints.Map(api.MapGroup("/admin/libraries").RequireAuthorization(Policies.CanAdmin));
        AdminTagEndpoints.Map(api.MapGroup("/admin/tags").RequireAuthorization(Policies.CanAdmin));
        AdminUserEndpoints.Map(api.MapGroup("/admin/users").RequireAuthorization(Policies.CanAdmin));
    }
}
