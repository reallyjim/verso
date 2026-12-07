using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Verso.Application.Accounts;
using Verso.Application.Common;
using Verso.Domain.Accounts;

namespace Verso.Infrastructure.Identity;

internal sealed class UserAccounts(
    UserManager<VersoUser> userManager, RoleManager<IdentityRole<Guid>> roleManager, TimeProvider time) : IUserAccounts
{
    public async Task EnsureRolesExistAsync(CancellationToken cancellationToken)
    {
        foreach (var role in Enum.GetNames<UserRole>())
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                Check(await roleManager.CreateAsync(new IdentityRole<Guid>(role) { Id = Guid.CreateVersion7() }), "role");
            }
        }
    }

    public Task<bool> AnyUsersAsync(CancellationToken cancellationToken) => userManager.Users.AnyAsync(cancellationToken);

    public async Task<bool> EmailInUseAsync(string email, CancellationToken cancellationToken) =>
        await userManager.FindByEmailAsync(email) is not null;

    public async Task<Guid> CreateAsync(string email, string password, UserRole role, bool mustChangePassword, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var user = new VersoUser
        {
            Id = Guid.CreateVersion7(now),
            UserName = email,
            Email = email,
            // Invitation links are the proof of address in v1; there is no email confirmation step.
            EmailConfirmed = true,
            MustChangePassword = mustChangePassword,
            CreatedAt = now,
        };

        Check(await userManager.CreateAsync(user, password), "password");
        Check(await userManager.AddToRoleAsync(user, role.ToString()), "role");
        return user.Id;
    }

    /// <summary>Turns Identity's errors into field errors the client can show next to the right input.</summary>
    private static void Check(IdentityResult result, string field)
    {
        if (!result.Succeeded)
        {
            throw ValidationFailedException.For(field, result.Errors.Select(e => e.Description).ToArray());
        }
    }
}
