using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Verso.Application.Accounts;
using Verso.Application.Libraries;
using Verso.Infrastructure.Identity;
using Verso.Infrastructure.Persistence;

namespace Verso.Api.Auth;

/// <summary>ASP.NET Core Identity with cookie authentication, anti-forgery and authorization (docs/SPEC.md 7).</summary>
public static class AuthSetup
{
    public const string AuthCookieName = "verso.auth";

    /// <summary>Sign-in lasts this long without activity; each visit extends it.</summary>
    public static readonly TimeSpan SlidingExpiration = TimeSpan.FromDays(7);

    /// <summary>A session ends this long after the password was entered, however active it is.</summary>
    public static readonly TimeSpan AbsoluteExpiration = TimeSpan.FromDays(30);

    public static IServiceCollection AddVersoAuth(this IServiceCollection services)
    {
        services
            .AddIdentityCore<VersoUser>(options =>
            {
                // NIST-style: length matters, composition rules don't (docs/SPEC.md 7: 12 characters minimum).
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;
                options.User.RequireUniqueEmail = true;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<VersoDbContext>()
            .AddSignInManager()
            .AddClaimsPrincipalFactory<VersoClaimsPrincipalFactory>();

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
        services.ConfigureApplicationCookie(ConfigureCookie);

        // How often the cookie is checked against the security stamp. Changing a password changes the stamp,
        // which ends other sessions within this interval. Roles and disabled accounts are checked on every
        // request instead (see ConfigureCookie), as docs/SPEC.md 7 requires. Not zero: every re-validation
        // re-issues the cookie, and the cookie handler then marks the response no-cache, which would stop the
        // browser keeping cover images.
        services.Configure<SecurityStampValidatorOptions>(options =>
        {
            options.ValidationInterval = TimeSpan.FromMinutes(5);
            // Re-validation rebuilds the claims; keep the original sign-in time so the absolute limit holds.
            options.OnRefreshingPrincipal = context =>
            {
                var signedInAt = context.CurrentPrincipal?.FindFirst(VersoClaims.SignedInAt);
                if (signedInAt is not null && context.NewPrincipal?.Identity is ClaimsIdentity identity)
                {
                    identity.AddClaim(new Claim(VersoClaims.SignedInAt, signedInAt.Value));
                }

                return Task.CompletedTask;
            };
        });

        services.AddAntiforgery(options =>
        {
            options.HeaderName = Antiforgery.HeaderName;
            options.Cookie.Name = "verso.antiforgery";
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        });

        services.AddAuthorizationBuilder()
            // The default for RequireAuthorization(): signed in, and the password needs no change.
            .SetDefaultPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .RequireAssertion(c => !c.User.HasClaim(cl => cl.Type == VersoClaims.MustChangePassword))
                .Build())
            .AddPolicy(Policies.SignedIn, policy => policy.RequireAuthenticatedUser())
            .AddPolicy(Policies.CanEdit, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(nameof(Domain.Accounts.UserRole.Member), nameof(Domain.Accounts.UserRole.Admin))
                .RequireAssertion(c => !c.User.HasClaim(cl => cl.Type == VersoClaims.MustChangePassword)))
            .AddPolicy(Policies.CanAdmin, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(nameof(Domain.Accounts.UserRole.Admin))
                .RequireAssertion(c => !c.User.HasClaim(cl => cl.Type == VersoClaims.MustChangePassword)));

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentLibrary, HttpCurrentLibrary>();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        return services;
    }

    private static void ConfigureCookie(CookieAuthenticationOptions options)
    {
        options.Cookie.Name = AuthCookieName;
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest; // Secure whenever the request is HTTPS
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.ExpireTimeSpan = SlidingExpiration;
        options.SlidingExpiration = true;

        // An API answers with status codes; it never redirects to a login page (docs/SPEC.md 7).
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };

        // Identity's handler checks the security stamp; ours first enforces the absolute session limit.
        var checkSecurityStamp = options.Events.OnValidatePrincipal;
        options.Events.OnValidatePrincipal = async context =>
        {
            var now = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            var signedInAt = long.TryParse(context.Principal?.FindFirstValue(VersoClaims.SignedInAt), out var seconds)
                ? DateTimeOffset.FromUnixTimeSeconds(seconds)
                : (DateTimeOffset?)null;
            if (signedInAt is null || now - signedInAt.Value > AbsoluteExpiration)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                return;
            }

            // Roles and disabled accounts take effect on the next request (docs/SPEC.md 7): one small query
            // reads them from the database, and the cookie is only re-issued when something changed.
            var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (Guid.TryParse(userId, out var id) && context.Principal?.Identity is ClaimsIdentity current)
            {
                var db = context.HttpContext.RequestServices.GetRequiredService<VersoDbContext>();
                var account = await db.Users.AsNoTracking()
                    .Where(u => u.Id == id)
                    .Select(u => new
                    {
                        u.DisabledAt,
                        LibraryId = db.LibraryMemberships.Where(m => m.UserId == u.Id).Select(m => (Guid?)m.LibraryId).FirstOrDefault(),
                        Roles = (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id where ur.UserId == u.Id select r.Name!).ToList(),
                    })
                    .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
                if (account is null || account.DisabledAt is not null)
                {
                    context.RejectPrincipal();
                    await context.HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
                    return;
                }

                // The library works the same way: moving a user to another library (docs/SPEC.md 7) takes
                // effect on their next request, and they stay signed in.
                var inCookie = context.Principal.FindAll(ClaimTypes.Role).Select(c => c.Value).Order().ToList();
                var libraryInCookie = context.Principal.FindFirstValue(VersoClaims.LibraryId);
                var libraryInDatabase = account.LibraryId?.ToString();
                if (!inCookie.SequenceEqual(account.Roles.Order()) || libraryInCookie != libraryInDatabase)
                {
                    var identity = new ClaimsIdentity(current);
                    foreach (var claim in identity.FindAll(ClaimTypes.Role).Concat(identity.FindAll(VersoClaims.LibraryId)).ToList())
                    {
                        identity.RemoveClaim(claim);
                    }

                    identity.AddClaims(account.Roles.Select(role => new Claim(ClaimTypes.Role, role)));
                    if (libraryInDatabase is not null)
                    {
                        identity.AddClaim(new Claim(VersoClaims.LibraryId, libraryInDatabase));
                    }

                    context.ReplacePrincipal(new ClaimsPrincipal(identity));
                    context.ShouldRenew = true;
                }
            }

            await checkSecurityStamp(context);
        };
    }
}
