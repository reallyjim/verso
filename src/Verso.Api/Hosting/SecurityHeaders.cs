namespace Verso.Api.Hosting;

/// <summary>
/// Security headers sent on every response (docs/SPEC.md section 16 and the CLAUDE.md security checklist).
/// </summary>
public static class SecurityHeaders
{
    /// <summary>
    /// Scripts, styles, fonts and API calls come only from this origin. Cover images are served by the API,
    /// so img-src also stays on 'self' (plus data: and blob: URLs for upload previews).
    /// style-src-attr allows inline style="" attributes, which Radix UI sets for positioning popovers;
    /// &lt;style&gt; elements and inline scripts remain blocked.
    /// </summary>
    public const string ContentSecurityPolicy =
        "default-src 'self'; " +
        "script-src 'self'; " +
        "style-src 'self'; " +
        "style-src-attr 'unsafe-inline'; " +
        "img-src 'self' data: blob:; " +
        "font-src 'self'; " +
        "connect-src 'self'; " +
        "object-src 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'; " +
        "frame-ancestors 'none'";

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) =>
        app.Use((context, next) =>
        {
            // OnStarting runs just before the headers are written, so this also covers responses
            // produced later in the pipeline (static files, the SPA fallback, error responses).
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.ContentSecurityPolicy = ContentSecurityPolicy;
                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers["Referrer-Policy"] = "same-origin";
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                return Task.CompletedTask;
            });
            return next(context);
        });
}
