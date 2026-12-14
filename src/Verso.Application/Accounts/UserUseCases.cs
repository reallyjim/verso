using Verso.Application.Common;
using Verso.Domain.Accounts;

namespace Verso.Application.Accounts;

// Admin user management (docs/SPEC.md 7): list users, disable and enable them. There is no delete or
// demote in v1; "the last remaining admin" is protected by never letting the last enabled admin be disabled.

public sealed class ListUsers(IUserAccounts accounts)
{
    public Task<PagedResult<UserSummary>> HandleAsync(Paging paging, CancellationToken cancellationToken) =>
        accounts.ListAsync(paging, cancellationToken);
}

/// <summary>
/// Stops a user from signing in, and ends their sessions. An admin cannot disable their own account (they
/// would lock themselves out mid-click) or the last admin who can still sign in. Disabling a disabled user
/// changes nothing.
/// </summary>
public sealed class DisableUser(IUserAccounts accounts, ICurrentUser currentUser, TimeProvider time)
{
    public async Task<UserSummary> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await accounts.FindAsync(id, cancellationToken) ?? throw new NotFoundException("User not found.");
        if (user.DisabledAt is not null)
        {
            return user;
        }

        if (user.Id == currentUser.UserId)
        {
            throw new ConflictException("You cannot disable your own account.");
        }

        if (user.Role == UserRole.Admin && await accounts.CountEnabledAdminsAsync(cancellationToken) <= 1)
        {
            throw new ConflictException("This is the last admin who can sign in, so it cannot be disabled.");
        }

        await accounts.SetDisabledAsync(id, time.GetUtcNow(), cancellationToken);
        return await accounts.FindAsync(id, cancellationToken) ?? throw new NotFoundException("User not found.");
    }
}

/// <summary>
/// Changes a user's role (docs/SPEC.md 7). The last admin who can sign in cannot be demoted, so the library
/// always has someone who can manage it. Choosing the role the user already has changes nothing.
/// </summary>
public sealed class ChangeUserRole(IUserAccounts accounts)
{
    public async Task<UserSummary> HandleAsync(Guid id, UserRole role, CancellationToken cancellationToken)
    {
        var user = await accounts.FindAsync(id, cancellationToken) ?? throw new NotFoundException("User not found.");
        if (user.Role == role)
        {
            return user;
        }

        if (user.Role == UserRole.Admin && user.DisabledAt is null
            && await accounts.CountEnabledAdminsAsync(cancellationToken) <= 1)
        {
            throw new ConflictException("This is the last admin who can sign in, so it cannot be demoted.");
        }

        await accounts.SetRoleAsync(id, role, cancellationToken);
        return user with { Role = role };
    }
}

/// <summary>Lets a disabled user sign in again. Enabling an enabled user changes nothing.</summary>
public sealed class EnableUser(IUserAccounts accounts)
{
    public async Task<UserSummary> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await accounts.FindAsync(id, cancellationToken) ?? throw new NotFoundException("User not found.");
        if (user.DisabledAt is null)
        {
            return user;
        }

        await accounts.SetDisabledAsync(id, null, cancellationToken);
        return user with { DisabledAt = null };
    }
}
