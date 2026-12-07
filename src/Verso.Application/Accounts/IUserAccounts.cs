using Verso.Domain.Accounts;

namespace Verso.Application.Accounts;

/// <summary>
/// User accounts, implemented with ASP.NET Core Identity in Infrastructure. Use cases depend on this
/// interface so they can be tested without Identity or a database.
/// </summary>
public interface IUserAccounts
{
    /// <summary>Creates the Admin and Member roles if they don't exist yet. Safe to call on every start.</summary>
    Task EnsureRolesExistAsync(CancellationToken cancellationToken);

    Task<bool> AnyUsersAsync(CancellationToken cancellationToken);

    Task<bool> EmailInUseAsync(string email, CancellationToken cancellationToken);

    /// <summary>
    /// Creates an account. Throws <see cref="Common.ValidationFailedException"/> (field "password") when the
    /// password does not meet the policy. Saves immediately.
    /// </summary>
    Task<Guid> CreateAsync(string email, string password, UserRole role, bool mustChangePassword, CancellationToken cancellationToken);
}

/// <summary>The signed-in user, for use cases that record who did something.</summary>
public interface ICurrentUser
{
    /// <summary>The user's ID. Throws if nobody is signed in; endpoints that use it require authentication.</summary>
    Guid UserId { get; }
}
