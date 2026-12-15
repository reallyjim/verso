using Verso.Application.Activity;
using Verso.Application.Common;
using Verso.Domain.Accounts;
using Verso.Domain.Activity;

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
public sealed class DisableUser(
    IUserAccounts accounts, ICurrentUser currentUser, IActivityLog activity, IUnitOfWork unitOfWork, TimeProvider time)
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

        // The account change is saved by Identity itself, so the entry is written in a transaction with it.
        await unitOfWork.InTransactionAsync(async ct =>
        {
            await accounts.SetDisabledAsync(id, time.GetUtcNow(), ct);
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.UserDisabled, ActivityEntityType.User, id, $"Disabled the account of {user.Email}"), ct);
            await unitOfWork.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);
        return await accounts.FindAsync(id, cancellationToken) ?? throw new NotFoundException("User not found.");
    }
}

/// <summary>
/// Changes a user's role (docs/SPEC.md 7). The last admin who can sign in cannot be demoted, so the library
/// always has someone who can manage it. Choosing the role the user already has changes nothing.
/// </summary>
public sealed class ChangeUserRole(IUserAccounts accounts, IActivityLog activity, IUnitOfWork unitOfWork)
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

        await unitOfWork.InTransactionAsync(async ct =>
        {
            await accounts.SetRoleAsync(id, role, ct);
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.UserRoleChanged, ActivityEntityType.User, id,
                    $"Changed the role of {user.Email} from {user.Role} to {role}")
                {
                    Details = ActivityDetails.OfChanges([FieldChange.WithValues("Role", user.Role.ToString(), role.ToString())]),
                }, ct);
            await unitOfWork.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);
        return user with { Role = role };
    }
}

/// <summary>Lets a disabled user sign in again. Enabling an enabled user changes nothing.</summary>
public sealed class EnableUser(IUserAccounts accounts, IActivityLog activity, IUnitOfWork unitOfWork)
{
    public async Task<UserSummary> HandleAsync(Guid id, CancellationToken cancellationToken)
    {
        var user = await accounts.FindAsync(id, cancellationToken) ?? throw new NotFoundException("User not found.");
        if (user.DisabledAt is null)
        {
            return user;
        }

        await unitOfWork.InTransactionAsync(async ct =>
        {
            await accounts.SetDisabledAsync(id, null, ct);
            await activity.RecordAsync(
                new ActivityRecord(ActivityAction.UserEnabled, ActivityEntityType.User, id, $"Enabled the account of {user.Email}"), ct);
            await unitOfWork.SaveChangesAsync(ct);
            return true;
        }, cancellationToken);
        return user with { DisabledAt = null };
    }
}
