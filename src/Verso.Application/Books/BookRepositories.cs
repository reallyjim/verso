using Verso.Application.Common;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Application.Books;

/// <summary>The shared catalog. Not library-scoped.</summary>
public interface IEditionRepository
{
    void Add(Edition edition);

    /// <summary>Loads the edition with its contributors and their people.</summary>
    Task<Edition?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Loads the edition with this ISBN-13, with its contributors and their people.</summary>
    Task<Edition?> FindByIsbnAsync(string isbn13, CancellationToken cancellationToken);

    Task<bool> IsbnInUseAsync(string isbn13, Guid? exceptEditionId, CancellationToken cancellationToken);

    /// <summary>Loads these editions with their contributors and people, read-only. Unknown IDs are skipped.</summary>
    Task<IReadOnlyList<Edition>> FindByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>The IDs of every edition in the catalog whose cover lookup has not finished (docs/SPEC.md 10.3).</summary>
    Task<IReadOnlyList<Guid>> ListPendingCoverIdsAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Editions the current library owns that have no cover, can be looked up, and are Pending or found none
    /// before <paramref name="notFoundBefore"/>. Loaded for change.
    /// </summary>
    Task<IReadOnlyList<Edition>> ListWithMissingCoverInLibraryAsync(DateTimeOffset notFoundBefore, CancellationToken cancellationToken);
}

public interface IPersonRepository
{
    void Add(Person person);

    Task<IReadOnlyList<Person>> FindByNormalizedNamesAsync(IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken);

    Task<IReadOnlyList<Person>> FindByProviderKeysAsync(IReadOnlyCollection<string> providerKeys, CancellationToken cancellationToken);
}

/// <summary>Copies of the current library only; the library filter applies to every method.</summary>
public interface ICopyRepository
{
    void Add(Copy copy);

    void Remove(Copy copy);

    /// <summary>Loads the copy with its tag links.</summary>
    Task<Copy?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> AnyOfEditionAsync(Guid editionId, CancellationToken cancellationToken);

    Task<int> CountOfEditionAsync(Guid editionId, CancellationToken cancellationToken);

    /// <summary>The copies matching the filter, in the given order, one page at a time.</summary>
    Task<PagedResult<CopySummary>> ListAsync(CopyFilter filter, CopyOrder order, Paging paging, CancellationToken cancellationToken);

    /// <summary>Every copy matching the filter, in the given order, with its tag links, read-only (for export).</summary>
    Task<IReadOnlyList<Copy>> ListAllAsync(CopyFilter filter, CopyOrder order, CancellationToken cancellationToken);

    /// <summary>Authors, tags, locations and formats in use, with how many copies have each.</summary>
    Task<Facets> GetFacetsAsync(CancellationToken cancellationToken);
}

/// <summary>Tags of the current library only.</summary>
public interface ITagRepository
{
    void Add(Tag tag);

    Task<IReadOnlyList<Tag>> FindByNormalizedNamesAsync(IReadOnlyCollection<string> normalizedNames, CancellationToken cancellationToken);

    void Remove(Tag tag);

    Task<IReadOnlyList<Tag>> FindByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>All tag names, alphabetically.</summary>
    Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken);
}
