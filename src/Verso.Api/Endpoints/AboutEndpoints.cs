using Microsoft.AspNetCore.Http.HttpResults;
using Verso.Infrastructure.BookProviders;

namespace Verso.Api.Endpoints;

/// <summary>Which book data sources this installation uses, for the attribution in the app's footer (docs/SPEC.md 10.5).</summary>
public sealed record AboutResponse(bool GoogleBooksEnabled);

/// <summary>GET /api/about. Needs a signed-in user like everything but login, accept-invite and /healthz.</summary>
public static class AboutEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.WithTags("About").ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapGet("/", (BookProviderOptions options) => TypedResults.Ok(new AboutResponse(options.GoogleBooksApiKey is not null)))
            .WithName("GetAbout");
    }
}
