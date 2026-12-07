using Microsoft.AspNetCore.Antiforgery;

namespace Verso.Api.Auth;

/// <summary>
/// Anti-forgery for a cookie-authenticated SPA (docs/SPEC.md 7). The API issues a token in a readable
/// XSRF-TOKEN cookie; the client copies it into the X-XSRF-TOKEN header on every state-changing request.
/// Another site can make the browser send our cookies, but it cannot read them, so it cannot set the header.
/// </summary>
public static class Antiforgery
{
    public const string HeaderName = "X-XSRF-TOKEN";
    public const string RequestTokenCookie = "XSRF-TOKEN";

    /// <summary>
    /// Issues a fresh token for the current <see cref="HttpContext.User"/>. Tokens are bound to the user, so
    /// call this again after signing in or out.
    /// </summary>
    public static void IssueToken(HttpContext context)
    {
        var tokens = context.RequestServices.GetRequiredService<IAntiforgery>().GetAndStoreTokens(context);
        context.Response.Cookies.Append(RequestTokenCookie, tokens.RequestToken ?? "", new CookieOptions
        {
            HttpOnly = false, // the SPA must read it
            Secure = context.Request.IsHttps,
            SameSite = SameSiteMode.Strict,
            Path = "/",
        });
    }
}

/// <summary>Rejects POST, PUT, PATCH and DELETE requests that lack a valid anti-forgery token, with 400.</summary>
public sealed class AntiforgeryFilter(IAntiforgery antiforgery) : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method))
        {
            return await next(context);
        }

        if (!await antiforgery.IsRequestValidAsync(context.HttpContext))
        {
            return TypedResults.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "Missing or invalid anti-forgery token.",
                detail: "Reload the page and try again.");
        }

        return await next(context);
    }
}
