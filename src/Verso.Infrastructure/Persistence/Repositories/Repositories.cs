using Microsoft.EntityFrameworkCore;
using Verso.Application.Accounts;
using Verso.Application.Common;
using Verso.Application.Libraries;
using Verso.Domain.Accounts;
using Verso.Domain.Libraries;

namespace Verso.Infrastructure.Persistence.Repositories;

internal sealed class InvitationRepository(VersoDbContext db) : IInvitationRepository
{
    public void Add(Invitation invitation) => db.Invitations.Add(invitation);

    public Task<Invitation?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Invitations.SingleOrDefaultAsync(i => i.Id == id, cancellationToken);

    public Task<Invitation?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        db.Invitations.SingleOrDefaultAsync(i => i.TokenHash == tokenHash, cancellationToken);

    public async Task<IReadOnlyList<Invitation>> ListOpenForEmailAsync(string email, CancellationToken cancellationToken) =>
        await db.Invitations
            .Where(i => i.Email == email && i.AcceptedAt == null && i.RevokedAt == null)
            .ToListAsync(cancellationToken);

    public async Task<(IReadOnlyList<Invitation> Items, int Total)> ListAsync(Paging paging, CancellationToken cancellationToken)
    {
        var total = await db.Invitations.CountAsync(cancellationToken);
        var items = await db.Invitations
            .OrderByDescending(i => i.CreatedAt).ThenByDescending(i => i.Id)
            .Skip(paging.Skip).Take(paging.PageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }
}

internal sealed class LibraryRepository(VersoDbContext db) : ILibraryRepository
{
    public void Add(Library library) => db.Libraries.Add(library);
}

internal sealed class UnitOfWork(VersoDbContext db) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    // EF Core compares the row's current xmin with the property's *original* value in the UPDATE's WHERE
    // clause, so setting the original value to what the client loaded turns a stale write into a conflict.
    public void ExpectVersion(object entity, uint version) =>
        db.Entry(entity).Property(nameof(Domain.Libraries.Copy.Version)).OriginalValue = version;

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var result = await work(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
