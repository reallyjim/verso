using Microsoft.EntityFrameworkCore;
using Verso.Application.Books;
using Verso.Application.Common;
using Verso.Application.Tags;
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

    public async Task<IReadOnlyList<Guid>> ListPendingCoverIdsAsync(CancellationToken cancellationToken) =>
        await db.Editions.Where(e => e.CoverStatus == CoverStatus.Pending).Select(e => e.Id).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Edition>> ListWithMissingCoverInLibraryAsync(
        DateTimeOffset notFoundBefore, CancellationToken cancellationToken) =>
        // db.Copies passes through the library query filter: only the current library's editions.
        await db.Editions
            .Where(e => e.CoverImageId == null
                && (e.Isbn13 != null || (e.Source != EditionSource.Manual && e.SourceKey != null))
                && (e.CoverStatus == CoverStatus.Pending
                    || (e.CoverStatus == CoverStatus.NotFound && e.CoverCheckedAt != null && e.CoverCheckedAt < notFoundBefore))
                && db.Copies.Any(c => c.EditionId == e.Id))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Edition>> FindByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0
            ? []
            : await db.Editions.AsNoTracking()
                .Include(e => e.Contributors).ThenInclude(c => c.Person)
                .Where(e => ids.Contains(e.Id))
                .ToListAsync(cancellationToken);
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

    public async Task<PagedResult<CopySummary>> ListAsync(
        CopyFilter filter, CopyOrder order, Paging paging, CancellationToken cancellationToken)
    {
        var rows = CopySearchQuery.Apply(db, filter);
        var total = await rows.CountAsync(cancellationToken);
        var items = await CopySearchQuery.ToSummaries(
                CopySearchQuery.Sort(db, rows, filter.Search, order).Skip(paging.Skip).Take(paging.PageSize))
            .ToListAsync(cancellationToken);
        return new PagedResult<CopySummary>(items, total, paging.Page, paging.PageSize);
    }

    public async Task<IReadOnlyList<Copy>> ListAllAsync(CopyFilter filter, CopyOrder order, CancellationToken cancellationToken)
    {
        // Two steps: the search query (a join with editions, ranked and sorted) gives the IDs in order, then
        // the copies are loaded with their tags. Include cannot follow a join projection, and sorting by
        // relevance needs the join.
        var ids = await CopySearchQuery.Sort(db, CopySearchQuery.Apply(db, filter), filter.Search, order)
            .Select(x => x.Copy.Id)
            .ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return [];
        }

        var copies = await db.Copies.AsNoTracking()
            .Include(c => c.Tags)
            .Where(c => ids.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, cancellationToken);
        // A copy deleted between the two queries is simply left out.
        return [.. ids.Where(copies.ContainsKey).Select(id => copies[id])];
    }

    public async Task<Facets> GetFacetsAsync(CancellationToken cancellationToken)
    {
        var owned = db.Copies.Join(db.Editions, c => c.EditionId, e => e.Id, (c, e) => new { CopyId = c.Id, Edition = e });

        // A person can appear twice on one edition (author and illustrator), so copies are counted once each.
        var authors = await owned
            .SelectMany(x => x.Edition.Contributors.Select(c => new { x.CopyId, c.Person.NormalizedName, c.Person.Name, c.Person.SortName }))
            .GroupBy(x => x.NormalizedName)
            .Select(g => new { Name = g.Min(x => x.Name)!, SortName = g.Min(x => x.SortName)!, Count = g.Select(x => x.CopyId).Distinct().Count() })
            .ToListAsync(cancellationToken);
        // Tag links of copies in the Trash do not count (the link has no filter of its own for that).
        var tags = await db.CopyTags
            .Where(ct => db.Copies.Any(c => c.Id == ct.CopyId))
            .Join(db.Tags, ct => ct.TagId, t => t.Id, (ct, t) => t)
            .GroupBy(t => new { t.Id, t.Name })
            .Select(g => new FacetValue(g.Key.Name, g.Count()))
            .ToListAsync(cancellationToken);
        // Locations are typed freely, so "Study" and "study" are one place; the filter ignores case too.
        var locations = await db.Copies
            .Where(c => c.Location != null)
            .GroupBy(c => c.Location!.ToLower())
            .Select(g => new FacetValue(g.Min(c => c.Location)!, g.Count()))
            .ToListAsync(cancellationToken);
        var formats = await owned
            .Where(x => x.Edition.Format != null)
            .GroupBy(x => x.Edition.Format!.Value)
            .Select(g => new FormatFacet(g.Key, g.Count()))
            .ToListAsync(cancellationToken);

        return new Facets(
            authors.OrderBy(a => a.SortName, StringComparer.CurrentCultureIgnoreCase).Select(a => new FacetValue(a.Name, a.Count)).ToList(),
            tags.OrderBy(t => t.Value, StringComparer.CurrentCultureIgnoreCase).ToList(),
            locations.OrderBy(l => l.Value, StringComparer.CurrentCultureIgnoreCase).ToList(),
            formats.OrderBy(f => f.Value).ToList());
    }
}

/// <summary>Every query here passes through the library query filter on tags.</summary>
internal sealed class TagRepository(VersoDbContext db) : ITagRepository
{
    public void Add(Tag tag) => db.Tags.Add(tag);

    public void Remove(Tag tag) => db.Tags.Remove(tag);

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

internal sealed class TagAdminRepository(VersoDbContext db) : ITagAdminRepository
{
    // The books of a tag are counted through db.Copies, whose query filters leave out the Trash and other
    // libraries; db.CopyTags and db.Tags are filtered to the current library as well.
    private IQueryable<TagSummary> Summaries(IQueryable<Tag> tags) =>
        tags.Select(t => new TagSummary(
            t.Id, t.Name, db.CopyTags.Count(ct => ct.TagId == t.Id && db.Copies.Any(c => c.Id == ct.CopyId))));

    public async Task<IReadOnlyList<TagSummary>> ListAsync(CancellationToken cancellationToken) =>
        await Summaries(db.Tags.OrderBy(t => t.NormalizedName)).ToListAsync(cancellationToken);

    public Task<TagSummary?> FindSummaryAsync(Guid id, CancellationToken cancellationToken) =>
        Summaries(db.Tags.Where(t => t.Id == id)).SingleOrDefaultAsync(cancellationToken);

    public Task<bool> NameInUseAsync(string normalizedName, Guid exceptId, CancellationToken cancellationToken) =>
        db.Tags.AnyAsync(t => t.NormalizedName == normalizedName && t.Id != exceptId, cancellationToken);

    public async Task MoveBooksAsync(Guid fromId, Guid toId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var copyIds = await db.CopyTags.Where(ct => ct.TagId == fromId).Select(ct => ct.CopyId).ToListAsync(cancellationToken);
        var alreadyHaveTarget = db.CopyTags.Where(ct => ct.TagId == toId).Select(ct => ct.CopyId);
        await db.CopyTags.Where(ct => ct.TagId == fromId && !alreadyHaveTarget.Contains(ct.CopyId))
            .ExecuteUpdateAsync(s => s.SetProperty(ct => ct.TagId, toId), cancellationToken);
        await TouchAsync(copyIds, now, cancellationToken);
    }

    public async Task TouchBooksAsync(Guid tagId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await TouchAsync(await db.CopyTags.Where(ct => ct.TagId == tagId).Select(ct => ct.CopyId).ToListAsync(cancellationToken), now, cancellationToken);

    // Trashed copies change too; IgnoreQueryFilters with the name keeps the library filter on.
    private async Task TouchAsync(List<Guid> copyIds, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (copyIds.Count > 0)
        {
            await db.Copies.IgnoreQueryFilters([VersoDbContext.NotTrashedFilter]).Where(c => copyIds.Contains(c.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.UpdatedAt, now), cancellationToken);
        }
    }
}
