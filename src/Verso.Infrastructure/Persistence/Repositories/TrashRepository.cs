using Microsoft.EntityFrameworkCore;
using Verso.Application.Common;
using Verso.Application.Trash;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Infrastructure.Persistence.Repositories;

/// <summary>
/// The Trash queries (docs/SPEC.md 12.8). They switch off only the "not trashed" filter, so the library
/// filter still applies, except for the automatic purge, which has no signed-in library and says so.
/// </summary>
internal sealed class TrashRepository(VersoDbContext db) : ITrashRepository
{
    private static readonly string[] NotTrashed = [VersoDbContext.NotTrashedFilter];

    /// <summary>The current library's copies that are in the Trash.</summary>
    private IQueryable<Copy> Trashed() => db.Copies.IgnoreQueryFilters(NotTrashed).Where(c => c.DeletedAt != null);

    public async Task<PagedResult<TrashRow>> ListAsync(Paging paging, CancellationToken cancellationToken)
    {
        var total = await Trashed().CountAsync(cancellationToken);
        var items = await Trashed()
            .OrderByDescending(c => c.DeletedAt).ThenBy(c => c.Id)
            .Skip(paging.Skip).Take(paging.PageSize)
            .Select(c => new
            {
                c.Id,
                c.EditionId,
                c.DeletedAt,
                Edition = db.Editions.Where(e => e.Id == c.EditionId).Select(e => new
                {
                    e.Title,
                    Author = e.Contributors.Where(x => x.Role == ContributorRole.Author).OrderBy(x => x.Position).Select(x => x.Person.Name).FirstOrDefault(),
                }).First(),
                DeletedByEmail = db.Users.Where(u => u.Id == c.DeletedByUserId).Select(u => u.Email).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        return new PagedResult<TrashRow>(
            [.. items.Select(i => new TrashRow(i.Id, i.EditionId, i.Edition.Title, i.Edition.Author, i.DeletedByEmail, i.DeletedAt!.Value))],
            total, paging.Page, paging.PageSize);
    }

    public Task<Copy?> FindAsync(Guid copyId, CancellationToken cancellationToken) =>
        Trashed().Include(c => c.Tags).SingleOrDefaultAsync(c => c.Id == copyId, cancellationToken);

    public async Task<IReadOnlyList<Copy>> ListAllAsync(CancellationToken cancellationToken) =>
        await Trashed().Include(c => c.Tags).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Copy>> ListExpiredAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
        // The one query that spans libraries: the purge runs with no signed-in user, so it switches every
        // filter off and states what it wants (trashed before the cutoff) itself.
        await db.Copies.IgnoreQueryFilters()
            .Where(c => c.DeletedAt != null && c.DeletedAt < cutoff)
            .ToListAsync(cancellationToken);
}
