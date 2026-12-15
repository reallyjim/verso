using Verso.Api.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Verso.Application.Books;
using Verso.Application.Covers;

namespace Verso.Api.Endpoints;

/// <summary>Cover images (docs/SPEC.md 10 and 11.2): GET /api/covers/{id}, and a copy's own photo.</summary>
public static class CoverEndpoints
{
    // Room for the multipart envelope around a file of the maximum size.
    private const long MaxUploadRequestBytes = CoverLimits.MaxBytes + 64 * 1024;

    public static void MapCovers(RouteGroupBuilder group)
    {
        group.WithTags("Covers").ProducesProblem(StatusCodes.Status401Unauthorized);
        group.MapGet("/{id:guid}", GetCover).WithName("GetCover")
            .Produces(StatusCodes.Status200OK, typeof(Stream), "image/jpeg")
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/find-missing", FindMissingCovers).WithName("FindMissingCovers").RequireAuthorization(Policies.CanEdit);
    }

    public static void MapCopyCovers(RouteGroupBuilder group)
    {
        group.WithTags("Covers")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        group.MapPost("/{id:guid}/cover", SetCopyCover).WithName("SetCopyCover").RequireAuthorization(Policies.CanEdit)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            // Form binding would add ASP.NET Core's built-in anti-forgery check, which expects its middleware.
            // Verso's AntiforgeryFilter on the /api group already checks the X-XSRF-TOKEN header (tested).
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(MaxUploadRequestBytes));
        group.MapDelete("/{id:guid}/cover", RemoveCopyCover).WithName("RemoveCopyCover").RequireAuthorization(Policies.CanEdit);
        // The signature page of a signed book (docs/SPEC.md 10.6): same upload rules, but 400 for a book that is not signed.
        group.MapPost("/{id:guid}/signature-image", SetCopySignatureImage).WithName("SetCopySignatureImage").RequireAuthorization(Policies.CanEdit)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .DisableAntiforgery()
            .WithMetadata(new RequestSizeLimitAttribute(MaxUploadRequestBytes));
        group.MapDelete("/{id:guid}/signature-image", RemoveCopySignatureImage).WithName("RemoveCopySignatureImage").RequireAuthorization(Policies.CanEdit);
    }

    /// <summary>
    /// Covers never change (a new picture gets a new ID), so the browser may keep them for a year without
    /// asking again. "private": they are only for the signed-in user, never for shared caches.
    /// </summary>
    private static async Task<FileStreamHttpResult> GetCover(
        Guid id, GetCover getCover, HttpContext context, CancellationToken cancellationToken)
    {
        var stream = await getCover.HandleAsync(id, cancellationToken);
        context.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
        return TypedResults.Stream(stream, "image/jpeg");
    }

    /// <summary>Queues the current library's editions without a cover and answers with how many (docs/SPEC.md 10.4).</summary>
    private static async Task<Ok<FindMissingCoversResult>> FindMissingCovers(FindMissingCovers findMissing, CancellationToken cancellationToken) =>
        TypedResults.Ok(await findMissing.HandleAsync(cancellationToken));

    private static async Task<Ok<CopyDto>> SetCopyCover(
        Guid id, IFormFile file, SetCopyCover setCopyCover, CancellationToken cancellationToken)
    {
        var data = new byte[Math.Min(file.Length, CoverLimits.MaxBytes + 1)];
        await using (var stream = file.OpenReadStream())
        {
            await stream.ReadAtLeastAsync(data, data.Length, throwOnEndOfStream: false, cancellationToken);
        }

        return TypedResults.Ok(await setCopyCover.HandleAsync(id, data, cancellationToken));
    }

    private static async Task<Ok<CopyDto>> SetCopySignatureImage(
        Guid id, IFormFile file, SetCopySignatureImage setImage, CancellationToken cancellationToken)
    {
        var data = new byte[Math.Min(file.Length, CoverLimits.MaxBytes + 1)];
        await using (var stream = file.OpenReadStream())
        {
            await stream.ReadAtLeastAsync(data, data.Length, throwOnEndOfStream: false, cancellationToken);
        }

        return TypedResults.Ok(await setImage.HandleAsync(id, data, cancellationToken));
    }

    private static async Task<Ok<CopyDto>> RemoveCopySignatureImage(Guid id, RemoveCopySignatureImage removeImage, CancellationToken cancellationToken) =>
        TypedResults.Ok(await removeImage.HandleAsync(id, cancellationToken));

    private static async Task<Ok<CopyDto>> RemoveCopyCover(Guid id, RemoveCopyCover removeCopyCover, CancellationToken cancellationToken) =>
        TypedResults.Ok(await removeCopyCover.HandleAsync(id, cancellationToken));
}
