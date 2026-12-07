using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.HttpLogging;
using Microsoft.AspNetCore.Identity;
using Verso.Api.Auth;
using Verso.Application.Accounts;
using Verso.Application.Common;
using Verso.Domain.Accounts;
using Verso.Infrastructure.Identity;

namespace Verso.Api.Endpoints;

public sealed record LoginRequest(string Email, string Password);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record AcceptInviteRequest(string Token, string Password);

/// <summary>The signed-in user, as the SPA sees it (the ['auth', 'me'] query).</summary>
public sealed record MeResponse(Guid Id, string Email, IReadOnlyList<UserRole> Roles, bool MustChangePassword);

/// <summary>/api/auth (docs/SPEC.md 7 and 11.2).</summary>
public static class AuthEndpoints
{
    public static void Map(RouteGroupBuilder group)
    {
        group.WithTags("Auth").ProducesProblem(StatusCodes.Status400BadRequest); // e.g. a missing anti-forgery token

        group.MapGet("/antiforgery", IssueAntiforgeryToken).AllowAnonymous().WithName("GetAntiforgeryToken");
        group.MapPost("/login", Login).AllowAnonymous().WithName("Login").ProducesProblem(StatusCodes.Status401Unauthorized);
        // The token is in the path, so this request is never logged (Program.cs, HTTP logging).
        group.MapGet("/invitations/{token}", CheckInvitation).AllowAnonymous().WithName("CheckInvitation").WithHttpLogging(HttpLoggingFields.None);
        group.MapPost("/accept-invite", AcceptInvite).AllowAnonymous().WithName("AcceptInvite")
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict);

        // Allowed while a password change is pending, so the bootstrap admin can get through.
        var signedIn = group.MapGroup("").RequireAuthorization(Policies.SignedIn).ProducesProblem(StatusCodes.Status401Unauthorized);
        signedIn.MapGet("/me", Me).WithName("GetMe");
        signedIn.MapPost("/logout", Logout).WithName("Logout");
        signedIn.MapPost("/change-password", ChangePassword).WithName("ChangePassword");
    }

    /// <summary>Sets the XSRF-TOKEN cookie. The client calls this before its first state-changing request.</summary>
    private static NoContent IssueAntiforgeryToken(HttpContext http)
    {
        Antiforgery.IssueToken(http);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<MeResponse>, ProblemHttpResult, ValidationProblem>> Login(
        LoginRequest request, HttpContext http, UserManager<VersoUser> users, SignInManager<VersoUser> signIn, TimeProvider time)
    {
        if (new RequestValidation().Required("email", request.Email).Required("password", request.Password).Result() is ValidationProblem invalid)
        {
            return invalid;
        }

        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null)
        {
            return InvalidCredentials();
        }

        var result = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            return TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized,
                title: "Too many failed attempts.", detail: "This account is locked for 15 minutes. Try again later.");
        }

        // Disabled is checked only after the password, so it reveals nothing to someone guessing.
        if (!result.Succeeded || user.DisabledAt is not null)
        {
            return InvalidCredentials();
        }

        var principal = await SignInAsync(http, signIn, user, time.GetUtcNow());
        return TypedResults.Ok(ToMe(principal));
    }

    private static async Task<NoContent> Logout(HttpContext http, SignInManager<VersoUser> signIn)
    {
        await signIn.SignOutAsync();
        http.User = new ClaimsPrincipal(new ClaimsIdentity());
        Antiforgery.IssueToken(http);
        return TypedResults.NoContent();
    }

    private static Ok<MeResponse> Me(ClaimsPrincipal user) => TypedResults.Ok(ToMe(user));

    private static async Task<Results<Ok<MeResponse>, ValidationProblem>> ChangePassword(
        ChangePasswordRequest request, HttpContext http, UserManager<VersoUser> users, SignInManager<VersoUser> signIn)
    {
        if (new RequestValidation().Required("currentPassword", request.CurrentPassword).Required("newPassword", request.NewPassword)
                .Result() is ValidationProblem invalid)
        {
            return invalid;
        }

        var user = await users.GetUserAsync(http.User) ?? throw new InvalidOperationException("Signed-in user not found.");
        user.MustChangePassword = false;
        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            var mismatch = result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch));
            return TypedResults.ValidationProblem(mismatch
                ? new Dictionary<string, string[]> { ["currentPassword"] = ["The current password is incorrect."] }
                : new Dictionary<string, string[]> { ["newPassword"] = result.Errors.Select(e => e.Description).ToArray() });
        }

        // Changing the password changed the security stamp; sign in again so this session stays valid
        // (other sessions end) and the "must change password" claim goes away. Keep the original sign-in time.
        var signedInAt = DateTimeOffset.FromUnixTimeSeconds(long.Parse(http.User.FindFirstValue(VersoClaims.SignedInAt) ?? "0"));
        var principal = await SignInAsync(http, signIn, user, signedInAt);
        return TypedResults.Ok(ToMe(principal));
    }

    private static async Task<Results<Ok<InvitationPreview>, ProblemHttpResult>> CheckInvitation(
        string token, CheckInvitation checkInvitation, CancellationToken cancellationToken)
    {
        try
        {
            return TypedResults.Ok(await checkInvitation.HandleAsync(token, cancellationToken));
        }
        catch (Domain.Common.DomainRuleException e)
        {
            // Expired, used or revoked: say which, so the invitee knows to ask for a new link.
            return TypedResults.Problem(statusCode: StatusCodes.Status404NotFound, title: "Invitation not valid.", detail: e.Message);
        }
    }

    private static async Task<Results<Ok<MeResponse>, ValidationProblem>> AcceptInvite(
        AcceptInviteRequest request, HttpContext http, AcceptInvitation acceptInvitation,
        UserManager<VersoUser> users, SignInManager<VersoUser> signIn, TimeProvider time, CancellationToken cancellationToken)
    {
        if (new RequestValidation().Required("token", request.Token).Required("password", request.Password).Result() is ValidationProblem invalid)
        {
            return invalid;
        }

        var userId = await acceptInvitation.HandleAsync(request.Token, request.Password, cancellationToken);
        var user = await users.FindByIdAsync(userId.ToString()) ?? throw new NotFoundException("The new account was not found.");
        var principal = await SignInAsync(http, signIn, user, time.GetUtcNow());
        return TypedResults.Ok(ToMe(principal));
    }

    /// <summary>
    /// Issues the sign-in cookie, makes the new identity the current user for the rest of this request, and
    /// re-issues the anti-forgery token, which is bound to the user.
    /// </summary>
    private static async Task<ClaimsPrincipal> SignInAsync(HttpContext http, SignInManager<VersoUser> signIn, VersoUser user, DateTimeOffset signedInAt)
    {
        var principal = await signIn.CreateUserPrincipalAsync(user);
        ((ClaimsIdentity)principal.Identity!).AddClaim(new Claim(VersoClaims.SignedInAt, signedInAt.ToUnixTimeSeconds().ToString()));
        await http.SignInAsync(IdentityConstants.ApplicationScheme, principal, new AuthenticationProperties { IsPersistent = true });
        http.User = principal;
        Antiforgery.IssueToken(http);
        return principal;
    }

    private static MeResponse ToMe(ClaimsPrincipal user) => new(
        Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("No user ID claim.")),
        user.FindFirstValue(ClaimTypes.Email) ?? "",
        user.FindAll(ClaimTypes.Role).Select(c => Enum.Parse<UserRole>(c.Value)).Order().ToList(),
        user.HasClaim(c => c.Type == VersoClaims.MustChangePassword));

    // The same answer for an unknown email and a wrong password, so accounts cannot be discovered.
    private static ProblemHttpResult InvalidCredentials() =>
        TypedResults.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Invalid email or password.");
}
