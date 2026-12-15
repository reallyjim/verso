namespace Verso.Domain.Libraries;

/// <summary>
/// Which library a user belongs to (docs/SPEC.md 5.1). In v1 a user has exactly one membership, so
/// <see cref="UserId"/> is the key; moving a user to another library changes <see cref="LibraryId"/>. The
/// user's copies are not theirs, they belong to the library, so they stay where they are.
/// </summary>
public sealed class LibraryMembership
{
    private LibraryMembership()
    {
        // For EF Core.
    }

    public Guid UserId { get; private set; }

    public Guid LibraryId { get; private set; }

    public DateTimeOffset JoinedAt { get; private set; }

    public static LibraryMembership Create(Guid userId, Guid libraryId, DateTimeOffset now) =>
        new() { UserId = Required(userId, "userId"), LibraryId = Required(libraryId, "libraryId"), JoinedAt = now };

    /// <summary>Moves the user to another library. Returns false (and changes nothing) if they are already there.</summary>
    public bool MoveTo(Guid libraryId, DateTimeOffset now)
    {
        if (LibraryId == Required(libraryId, "libraryId"))
        {
            return false;
        }

        LibraryId = libraryId;
        JoinedAt = now;
        return true;
    }

    private static Guid Required(Guid id, string field) =>
        id == Guid.Empty ? throw new Common.DomainRuleException(field, "An ID is required.") : id;
}
