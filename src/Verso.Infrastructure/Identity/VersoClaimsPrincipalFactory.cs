using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verso.Infrastructure.Persistence;

namespace Verso.Infrastructure.Identity;

/// <summary>
/// Builds the claims stored in the sign-in cookie. Besides Identity's own (user ID, email, roles, security
/// stamp) it adds the user's library, so each request knows its library without a database query, and a
/// flag when the password must be changed.
/// </summary>
public sealed class VersoClaimsPrincipalFactory(
    UserManager<VersoUser> userManager,
    RoleManager<IdentityRole<Guid>> roleManager,
    IOptions<IdentityOptions> options,
    VersoDbContext db)
    : UserClaimsPrincipalFactory<VersoUser, IdentityRole<Guid>>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(VersoUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        // The user's library comes from their membership (docs/SPEC.md 5.1).
        var libraryId = await db.LibraryMemberships
            .Where(m => m.UserId == user.Id)
            .Select(m => (Guid?)m.LibraryId)
            .FirstOrDefaultAsync();
        if (libraryId is not null)
        {
            identity.AddClaim(new Claim(VersoClaims.LibraryId, libraryId.Value.ToString()));
        }

        if (user.MustChangePassword)
        {
            identity.AddClaim(new Claim(VersoClaims.MustChangePassword, "true"));
        }

        return identity;
    }
}
