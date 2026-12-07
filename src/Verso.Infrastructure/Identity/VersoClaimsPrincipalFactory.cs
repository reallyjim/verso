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

        // v1 has one library per user; the oldest one is the user's library.
        var libraryId = await db.Libraries
            .Where(l => l.OwnerUserId == user.Id)
            .OrderBy(l => l.CreatedAt)
            .Select(l => (Guid?)l.Id)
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
