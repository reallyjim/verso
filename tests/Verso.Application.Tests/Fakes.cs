using Verso.Application.Accounts;
using Verso.Application.Common;
using Verso.Application.Libraries;
using Verso.Domain.Accounts;
using Verso.Domain.Libraries;

namespace Verso.Application.Tests;

/// <summary>In-memory stand-ins for Identity and the database, so use cases can be tested on their own.</summary>
internal sealed class FakeInvitations : IInvitationRepository
{
    public List<Invitation> All { get; } = [];

    public void Add(Invitation invitation) => All.Add(invitation);

    public Task<Invitation?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult(All.SingleOrDefault(i => i.Id == id));

    public Task<Invitation?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        Task.FromResult(All.SingleOrDefault(i => i.TokenHash == tokenHash));

    public Task<IReadOnlyList<Invitation>> ListOpenForEmailAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<Invitation>>(All.Where(i => i.Email == email && i.AcceptedAt is null && i.RevokedAt is null).ToList());

    public Task<(IReadOnlyList<Invitation> Items, int Total)> ListAsync(Paging paging, CancellationToken cancellationToken) =>
        Task.FromResult<(IReadOnlyList<Invitation>, int)>((All.Skip(paging.Skip).Take(paging.PageSize).ToList(), All.Count));
}

internal sealed class FakeUserAccounts : IUserAccounts
{
    public List<(Guid Id, string Email, UserRole Role, bool MustChangePassword)> Users { get; } = [];

    public bool RolesEnsured { get; private set; }

    public Task EnsureRolesExistAsync(CancellationToken cancellationToken)
    {
        RolesEnsured = true;
        return Task.CompletedTask;
    }

    public Task<bool> AnyUsersAsync(CancellationToken cancellationToken) => Task.FromResult(Users.Count > 0);

    public Task<bool> EmailInUseAsync(string email, CancellationToken cancellationToken) =>
        Task.FromResult(Users.Any(u => u.Email == email));

    public Task<Guid> CreateAsync(string email, string password, UserRole role, bool mustChangePassword, CancellationToken cancellationToken)
    {
        if (password.Length < 12)
        {
            throw ValidationFailedException.For("password", "Passwords must be at least 12 characters.");
        }

        var id = Guid.CreateVersion7();
        Users.Add((id, email, role, mustChangePassword));
        return Task.FromResult(id);
    }
}

internal sealed class FakeLibraries : ILibraryRepository
{
    public List<Library> All { get; } = [];

    public void Add(Library library) => All.Add(library);
}

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        Saves++;
        return Task.CompletedTask;
    }

    // Concurrency checks are the database's job too; BookApiTests covers stale writes against Postgres.
    public void ExpectVersion(object entity, uint version)
    {
    }

    // Transactions are the database's job; the integration tests check that a failure rolls back.
    public Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken) => work(cancellationToken);
}

internal sealed class FakeCurrentUser : ICurrentUser
{
    public Guid UserId { get; } = Guid.CreateVersion7();
}
