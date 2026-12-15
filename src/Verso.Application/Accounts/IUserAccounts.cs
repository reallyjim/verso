using Verso.Application.Common;
using Verso.Domain.Accounts;

namespace Verso.Application.Accounts;

/// <summary>
/// User accounts, implemented with ASP.NET Core Identity in Infrastructure. Use cases depend on this
/// interface so they can be tested without Identity or a database.
/// </summary>
public interface IUserAccounts
{
    /// <summary>Creates the Admin, Member and Viewer roles if they don't exist yet. Safe to call on every start.</summary>
    Task EnsureRolesExistAsync(CancellationToken cancellationToken);

    Task<bool> AnyUsersAsync(CancellationToken cancellationToken);

    Task<bool> EmailInUseAsync(string email, CancellationToken cancellationToken);

    /// <summary>
    /// Creates an account. Throws <see cref="Common.ValidationFailedException"/> (field "password") when the
    /// password does not meet the policy. Saves immediately.
    /// </summary>
    Task<Guid> CreateAsync(string email, string password, UserRole role, bool mustChangePassword, CancellationToken cancellationToken);

    /// <summary>Every account, ordered by email address.</summary>
    Task<PagedResult<UserSummary>> ListAsync(Paging paging, CancellationToken cancellationToken);

    Task<UserSummary?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>How many admins can still sign in.</summary>
    Task<int> CountEnabledAdminsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Disables the account (<paramref name="disabledAt"/> set) or enables it (null). Disabling also changes
    /// the security stamp, which ends the user's sessions. Saves immediately.
    /// </summary>
    Task SetDisabledAsync(Guid id, DateTimeOffset? disabledAt, CancellationToken cancellationToken);

    /// <summary>
    /// Gives the user a different role. Each request reads the role from the database (AuthSetup), so the
    /// user's next request has the new role and they stay signed in. Saves immediately.
    /// </summary>
    Task SetRoleAsync(Guid id, UserRole role, CancellationToken cancellationToken);
}

/// <summary>An account as the admin pages list it. A disabled user cannot sign in.</summary>
public sealed record UserSummary(
    Guid Id, string Email, UserRole Role, DateTimeOffset CreatedAt, DateTimeOffset? DisabledAt, bool MustChangePassword,
    Guid? LibraryId, string? LibraryName);

/// <summary>The signed-in user, for use cases that record who did something.</summary>
public interface ICurrentUser
{
    /// <summary>The user's ID. Throws if nobody is signed in; endpoints that use it require authentication.</summary>
    Guid UserId { get; }
}
