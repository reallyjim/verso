namespace Verso.Application.Common;

/// <summary>Commits changes made through repositories. Implemented with the EF Core context.</summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Optimistic concurrency (docs/SPEC.md 11.1): the next save fails with a conflict unless the entity's
    /// stored version still equals <paramref name="version"/>, the one the user loaded.
    /// </summary>
    void ExpectVersion(object entity, uint version);

    /// <summary>
    /// Runs <paramref name="work"/> in one database transaction: either everything it saves is committed,
    /// or nothing is (docs/SPEC.md 16, "all multi-step writes are transactional").
    /// </summary>
    Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}
