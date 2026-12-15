using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Verso.Application.Accounts;
using Verso.Application.Common;
using Verso.Domain.Accounts;
using Verso.Infrastructure.Persistence;

namespace Verso.Infrastructure.Identity;

internal sealed class UserAccounts(
    UserManager<VersoUser> userManager, RoleManager<IdentityRole<Guid>> roleManager, VersoDbContext db, TimeProvider time) : IUserAccounts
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

    public async Task<PagedResult<UserSummary>> ListAsync(Paging paging, CancellationToken cancellationToken)
    {
        var users = UsersWithRoles();
        var total = await users.CountAsync(cancellationToken);
        var rows = await users.OrderBy(u => u.Email).ThenBy(u => u.Id)
            .Skip(paging.Skip).Take(paging.PageSize)
            .ToListAsync(cancellationToken);
        return new PagedResult<UserSummary>(rows.Select(ToSummary).ToList(), total, paging.Page, paging.PageSize);
    }

    public async Task<UserSummary?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        await UsersWithRoles().SingleOrDefaultAsync(u => u.Id == id, cancellationToken) is { } row ? ToSummary(row) : null;

    public Task<int> CountEnabledAdminsAsync(CancellationToken cancellationToken) =>
        UsersWithRoles().CountAsync(u => u.Role == nameof(UserRole.Admin) && u.DisabledAt == null, cancellationToken);

    public async Task SetDisabledAsync(Guid id, DateTimeOffset? disabledAt, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(id.ToString())
            ?? throw new NotFoundException("User not found.");
        user.DisabledAt = disabledAt;
        // A new security stamp makes every existing sign-in cookie fail its next check (AuthSetup), so a
        // disabled user is signed out everywhere. UpdateSecurityStampAsync also saves the other change.
        Check(disabledAt is null ? await userManager.UpdateAsync(user) : await userManager.UpdateSecurityStampAsync(user), "user");
    }

    public async Task SetRoleAsync(Guid id, UserRole role, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(id.ToString())
            ?? throw new NotFoundException("User not found.");
        var current = await userManager.GetRolesAsync(user);
        Check(await userManager.RemoveFromRolesAsync(user, current), "role");
        Check(await userManager.AddToRoleAsync(user, role.ToString()), "role");
    }

    /// <summary>Each user with their role. Every account has exactly one role (Admin, Member or Viewer).</summary>
    private IQueryable<UserRow> UsersWithRoles() =>
        from user in db.Users
        join userRole in db.UserRoles on user.Id equals userRole.UserId
        join role in db.Roles on userRole.RoleId equals role.Id
        join membership in db.LibraryMemberships on user.Id equals membership.UserId into memberships
        from membership in memberships.DefaultIfEmpty()
        select new UserRow
        {
            Id = user.Id,
            Email = user.Email!,
            Role = role.Name!,
            CreatedAt = user.CreatedAt,
            DisabledAt = user.DisabledAt,
            MustChangePassword = user.MustChangePassword,
            LibraryId = membership == null ? null : membership.LibraryId,
            LibraryName = membership == null ? null : db.Libraries.Where(l => l.Id == membership.LibraryId).Select(l => l.Name).FirstOrDefault(),
        };

    /// <summary>
    /// Settable properties, not a constructor: EF Core can sort and filter on a projection built this way,
    /// but not on one built by calling a constructor.
    /// </summary>
    private sealed class UserRow
    {
        public required Guid Id { get; init; }
        public required string Email { get; init; }
        public required string Role { get; init; }
        public required DateTimeOffset CreatedAt { get; init; }
        public required DateTimeOffset? DisabledAt { get; init; }
        public required bool MustChangePassword { get; init; }
        public required Guid? LibraryId { get; init; }
        public required string? LibraryName { get; init; }
    }

    private static UserSummary ToSummary(UserRow row) => new(
        row.Id, row.Email, Enum.Parse<UserRole>(row.Role), row.CreatedAt, row.DisabledAt, row.MustChangePassword,
        row.LibraryId, row.LibraryName);

    /// <summary>Turns Identity's errors into field errors the client can show next to the right input.</summary>
    private static void Check(IdentityResult result, string field)
    {
        if (!result.Succeeded)
        {
            throw ValidationFailedException.For(field, result.Errors.Select(e => e.Description).ToArray());
        }
    }
}
