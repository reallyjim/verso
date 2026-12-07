using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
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

        // How often the cookie is checked against the database. Changing a password or disabling a user
        // changes the security stamp, which ends other sessions within this interval.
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
            .AddPolicy(Policies.Admin, policy => policy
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

            await checkSecurityStamp(context);
        };
    }
}
