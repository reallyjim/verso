using Verso.Domain.Common;

namespace Verso.Domain.Libraries;

/// <summary>
/// A library. Copies and tags belong to exactly one library. Users belong to a library through a
/// <see cref="LibraryMembership"/>; bootstrap creates the first library and admins can add more
/// (docs/SPEC.md 5.1).
/// </summary>
public sealed class Library
{
    public const int NameMaxLength = 100;

    private Library()
    {
        // For EF Core.
        Name = null!;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public Guid OwnerUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public static Library Create(string name, Guid ownerUserId, DateTimeOffset now)
    {
        if (ownerUserId == Guid.Empty)
        {
            throw new DomainRuleException("ownerUserId", "A library needs an owner.");
        }

        return new Library
        {
            Id = Guid.CreateVersion7(now),
            Name = Guard.Required(name, "name", NameMaxLength),
            OwnerUserId = ownerUserId,
            CreatedAt = now,
        };
    }

    /// <summary>Gives the library a new name. Returns false, changing nothing, when the name is already this one exactly.</summary>
    public bool Rename(string name)
    {
        var trimmed = Guard.Required(name, "name", NameMaxLength);
        if (trimmed == Name)
        {
            return false;
        }

        Name = trimmed;
        return true;
    }
}
