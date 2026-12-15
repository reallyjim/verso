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

    public void AddMembership(LibraryMembership membership) => db.LibraryMemberships.Add(membership);

    public Task<Library?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Libraries.SingleOrDefaultAsync(l => l.Id == id, cancellationToken);

    public Task<LibraryMembership?> FindMembershipAsync(Guid userId, CancellationToken cancellationToken) =>
        db.LibraryMemberships.SingleOrDefaultAsync(m => m.UserId == userId, cancellationToken);

    // Admin pages are not scoped to one library, so the book count reads copies across libraries (still
    // keyed by library) and includes the ones in the Trash: a library is only empty when nothing is left to lose.
    private IQueryable<LibrarySummary> Summaries(IQueryable<Library> libraries) =>
        libraries.Select(l => new LibrarySummary(
            l.Id, l.Name,
            db.LibraryMemberships.Count(m => m.LibraryId == l.Id),
            db.Copies.IgnoreQueryFilters().Count(c => c.LibraryId == l.Id),
            l.CreatedAt));

    public async Task<IReadOnlyList<LibrarySummary>> ListAsync(CancellationToken cancellationToken) =>
        await Summaries(db.Libraries.OrderBy(l => l.Name).ThenBy(l => l.Id)).ToListAsync(cancellationToken);

    public Task<LibrarySummary?> FindSummaryAsync(Guid id, CancellationToken cancellationToken) =>
        Summaries(db.Libraries.Where(l => l.Id == id)).SingleOrDefaultAsync(cancellationToken);

    public async Task RemoveAsync(Library library, CancellationToken cancellationToken)
    {
        // Tags are library-scoped by a query filter that follows the signed-in admin's library, not this one.
        db.Tags.RemoveRange(await db.Tags.IgnoreQueryFilters().Where(t => t.LibraryId == library.Id).ToListAsync(cancellationToken));
        db.Invitations.RemoveRange(await db.Invitations.Where(i => i.LibraryId == library.Id).ToListAsync(cancellationToken));
        db.Libraries.Remove(library);
    }

    public Task<bool> NameInUseAsync(string name, Guid? exceptId, CancellationToken cancellationToken) =>
        db.Libraries.AnyAsync(l => l.Name.ToLower() == name.ToLower() && l.Id != exceptId, cancellationToken);
}

internal sealed class UnitOfWork(VersoDbContext db) : IUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    // EF Core compares the row's current xmin with the property's *original* value in the UPDATE's WHERE
    // clause, so setting the original value to what the client loaded turns a stale write into a conflict.
    // That check only runs if EF Core sends an UPDATE, and it sends none when no value changed (say, the same
    // form submitted twice). Marking UpdatedAt as modified forces the UPDATE, so a stale version is always
    // refused, even for a save that would change nothing.
    public void ExpectVersion(object entity, uint version)
    {
        var entry = db.Entry(entity);
        entry.Property(nameof(Domain.Libraries.Copy.Version)).OriginalValue = version;
        entry.Property(nameof(Domain.Libraries.Copy.UpdatedAt)).IsModified = true;
    }

    public void DiscardChanges() => db.ChangeTracker.Clear();

    public async Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var result = await work(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
