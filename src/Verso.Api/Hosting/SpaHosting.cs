using Microsoft.AspNetCore.StaticFiles;

namespace Verso.Api.Hosting;

/// <summary>
/// Serves the compiled React SPA from wwwroot (copied there by the Docker build) on the same origin as the API.
/// </summary>
public static class SpaHosting
{
    public static WebApplication UseSpaStaticFiles(this WebApplication app)
    {
        app.UseDefaultFiles();
        app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = SetCacheHeaders });
        return app;
    }

    /// <summary>
    /// Client-side routes (deep links, reloads) fall back to index.html. Anything under /api that does not
    /// match an endpoint, and any missing file under /assets, stays a real 404 instead of returning the SPA.
    /// </summary>
    public static WebApplication MapSpaFallback(this WebApplication app)
    {
        app.MapFallbackToFile("{*path:regex(^(?!(api|assets)(/|$)).*$)}", "index.html",
            new StaticFileOptions { OnPrepareResponse = SetCacheHeaders });
        return app;
    }

    // Vite puts a content hash in every file name under /assets, so those files never change and can be
    // cached for a year. index.html must always be revalidated so a new deployment is picked up at once.
    private static void SetCacheHeaders(StaticFileResponseContext context)
    {
        var isHashedAsset = context.Context.Request.Path.StartsWithSegments("/assets", StringComparison.Ordinal);
        context.Context.Response.Headers.CacheControl = isHashedAsset
            ? "public, max-age=31536000, immutable"
            : "no-cache";
    }
}
