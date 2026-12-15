using Verso.Domain.Libraries;

namespace Verso.Application.Libraries;

public interface ILibraryRepository
{
    void Add(Library library);

    void AddMembership(LibraryMembership membership);

    Task<Library?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The user's membership, tracked so a change to it is saved. Null if they have none.</summary>
    Task<LibraryMembership?> FindMembershipAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Every library, ordered by name, with how many users belong to each.</summary>
    Task<IReadOnlyList<LibrarySummary>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Whether a library has this name (ignoring case), other than the one with <paramref name="exceptId"/>.</summary>
    Task<bool> NameInUseAsync(string name, Guid? exceptId, CancellationToken cancellationToken);
}

public sealed record LibrarySummary(Guid Id, string Name, int Members, DateTimeOffset CreatedAt);
