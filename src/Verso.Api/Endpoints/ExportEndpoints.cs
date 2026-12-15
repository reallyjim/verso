using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Verso.Application.Books;

namespace Verso.Api.Endpoints;

/// <summary>
/// <c>GET /api/export</c> (docs/SPEC.md 13): the current library as a JSON or CSV file. The response is an
/// attachment, so the browser saves it as a normal download.
/// </summary>
public static class ExportEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.WithTags("Export")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        // The OpenAPI document keeps one content type per status code, so it describes the JSON document;
        // with fileFormat=Csv the same 200 response is text/csv (ExportCsv).
        group.MapGet("/", Export).WithName("ExportCopies")
            .Produces<ExportDocument>(StatusCodes.Status200OK, "application/json");
    }

    /// <param name="fileFormat">
    /// Json (default) or Csv (docs/SPEC.md 11.2 and 13). Not called "format": that name is the book format
    /// filter, which export takes like the list does.
    /// </param>
    private static async Task<FileContentHttpResult> Export(
        [AsParameters] CopyListParameters parameters, ExportCopies exportCopies, IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions> jsonOptions,
        HttpContext context, CancellationToken cancellationToken,
        [FromQuery(Name = "fileFormat")] ExportFileFormat fileFormat = ExportFileFormat.Json)
    {
        var document = await exportCopies.HandleAsync(parameters.ToQuery(), fileFormat, cancellationToken);
        var fileName = ExportCopies.FileName(document.ExportedAt, fileFormat);

        // The export holds personal notes and prices: never keep a copy in a shared cache.
        context.Response.Headers.CacheControl = "no-store";

        if (fileFormat == ExportFileFormat.Csv)
        {
            return TypedResults.File(ExportCsv.Write(document), "text/csv; charset=utf-8", fileName);
        }

        // The API's own JSON settings (camelCase, enums as strings), indented so the file is readable.
        var options = new JsonSerializerOptions(jsonOptions.Value.SerializerOptions) { WriteIndented = true };
        return TypedResults.File(JsonSerializer.SerializeToUtf8Bytes(document, options), "application/json; charset=utf-8", fileName);
    }
}
