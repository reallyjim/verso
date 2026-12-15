using Verso.Domain.Libraries;

namespace Verso.Application.Libraries;

public interface ILibraryRepository
{
    void Add(Library library);

    void AddMembership(LibraryMembership membership);

    Task<Library?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The user's membership, tracked so a change to it is saved. Null if they have none.</summary>
    Task<LibraryMembership?> FindMembershipAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Every library, ordered by name, with how many users and books each has.</summary>
    Task<IReadOnlyList<LibrarySummary>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Whether a library has this name (ignoring case), other than the one with <paramref name="exceptId"/>.</summary>
    /// <summary>One library with its counts, or null if there is none with this id.</summary>
    Task<LibrarySummary?> FindSummaryAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Removes an empty library together with what only exists for it: its tags (no copy uses them any more)
    /// and its invitations. Its activity entries stay (the log is append-only).
    /// </summary>
    Task RemoveAsync(Library library, CancellationToken cancellationToken);

    Task<bool> NameInUseAsync(string name, Guid? exceptId, CancellationToken cancellationToken);
}

/// <param name="Members">Users in the library, disabled ones included.</param>
/// <param name="Books">Copies in the library, including the ones in the Trash.</param>
public sealed record LibrarySummary(Guid Id, string Name, int Members, int Books, DateTimeOffset CreatedAt);
