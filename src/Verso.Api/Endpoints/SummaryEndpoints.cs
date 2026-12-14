using Microsoft.AspNetCore.Http.HttpResults;
using Verso.Application.Summary;

namespace Verso.Api.Endpoints;

/// <summary>GET /api/summary: every section of the Summary page for the current library in one response (docs/SPEC.md 12.6).</summary>
public static class SummaryEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.WithTags("Summary").ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapGet("/", GetSummary).WithName("GetSummary");
    }

    private static async Task<Ok<SummaryDto>> GetSummary(GetSummary getSummary, CancellationToken cancellationToken) =>
        TypedResults.Ok(await getSummary.HandleAsync(cancellationToken));
}
