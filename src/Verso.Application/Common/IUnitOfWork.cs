namespace Verso.Application.Common;

/// <summary>Commits changes made through repositories. Implemented with the EF Core context.</summary>
public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Runs <paramref name="work"/> in one database transaction: either everything it saves is committed,
    /// or nothing is (docs/SPEC.md 16, "all multi-step writes are transactional").
    /// </summary>
    Task<T> InTransactionAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken);
}
