using Microsoft.EntityFrameworkCore;
using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Infrastructure.Persistence.Repositories;

internal sealed class EditionRepository(VersoDbContext db) : IEditionRepository
{
    public void Add(Edition edition) => db.Editions.Add(edition);

    public Task<Edition?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Editions
            .Include(e => e.Contributors).ThenInclude(c => c.Person)
            .SingleOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<Edition?> FindByIsbnAsync(string isbn13, CancellationToken cancellationToken) =>
        db.Editions
            .Include(e => e.Contributors).ThenInclude(c => c.Person)
            .SingleOrDefaultAsync(e => e.Isbn13 == isbn13, cancellationToken);

    public Task<bool> IsbnInUseAsync(string isbn13, Guid? exceptEditionId, CancellationToken cancellationToken) =>
        db.Editions.AnyAsync(e => e.Isbn13 == isbn13 && e.Id != exceptEditionId, cancellationToken);
}

internal sealed class PersonRepository(VersoDbContext db) : IPersonRepository
{
    public void Add(Person person) => db.People.Add(person);

    public async Task<IReadOnlyList<Person>> FindByNormalizedNamesAsync(
        IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken) =>
        normalizedNames.Count == 0
            ? []
            : await db.People.Where(p => normalizedNames.Contains(p.NormalizedName)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Person>> FindByProviderKeysAsync(
        IReadOnlyCollection<string> providerKeys, CancellationToken cancellationToken) =>
        providerKeys.Count == 0
            ? []
            : await db.People.Where(p => p.ProviderKey != null && providerKeys.Contains(p.ProviderKey)).ToListAsync(cancellationToken);
}

/// <summary>Every query here passes through the library query filter on copies (docs/SPEC.md 6).</summary>
internal sealed class CopyRepository(VersoDbContext db) : ICopyRepository
{
    public void Add(Copy copy) => db.Copies.Add(copy);

    public void Remove(Copy copy) => db.Copies.Remove(copy);

    public Task<Copy?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Copies.Include(c => c.Tags).SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<bool> AnyOfEditionAsync(Guid editionId, CancellationToken cancellationToken) =>
        db.Copies.AnyAsync(c => c.EditionId == editionId, cancellationToken);

    public Task<int> CountOfEditionAsync(Guid editionId, CancellationToken cancellationToken) =>
        db.Copies.CountAsync(c => c.EditionId == editionId, cancellationToken);

    public async Task<PagedResult<CopySummary>> ListAsync(Paging paging, CancellationToken cancellationToken)
    {
        var total = await db.Copies.CountAsync(cancellationToken);
        var items = await db.Copies
            .Join(db.Editions, c => c.EditionId, e => e.Id, (c, e) => new { Copy = c, Edition = e })
            .OrderByDescending(x => x.Copy.CreatedAt).ThenByDescending(x => x.Copy.Id)
            .Skip(paging.Skip).Take(paging.PageSize)
            .Select(x => new CopySummary(
                x.Copy.Id, x.Edition.Id, x.Edition.Title, x.Edition.Subtitle, x.Edition.AuthorNames,
                x.Edition.PublicationYear, x.Edition.Format, x.Copy.IsSigned, x.Copy.IsFirstEdition,
                x.Copy.IsRareCollectible, x.Copy.ReadingStatus, x.Copy.UserCoverImageId ?? x.Edition.CoverImageId,
                x.Copy.CreatedAt))
            .ToListAsync(cancellationToken);
        return new PagedResult<CopySummary>(items, total, paging.Page, paging.PageSize);
    }
}

/// <summary>Every query here passes through the library query filter on tags.</summary>
internal sealed class TagRepository(VersoDbContext db) : ITagRepository
{
    public void Add(Tag tag) => db.Tags.Add(tag);

    public async Task<IReadOnlyList<Tag>> FindByNormalizedNamesAsync(
        IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken) =>
        normalizedNames.Count == 0
            ? []
            : await db.Tags.Where(t => normalizedNames.Contains(t.NormalizedName)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Tag>> FindByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 ? [] : await db.Tags.Where(t => ids.Contains(t.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken) =>
        await db.Tags.OrderBy(t => t.NormalizedName).Select(t => t.Name).ToListAsync(cancellationToken);
}
