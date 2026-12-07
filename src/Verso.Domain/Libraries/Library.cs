using Verso.Domain.Common;

namespace Verso.Domain.Libraries;

/// <summary>
/// A user's library. Copies and tags belong to exactly one library. v1 creates one library per user;
/// the model allows more so family members can have their own later (docs/SPEC.md 5.1).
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

    public void Rename(string name) => Name = Guard.Required(name, "name", NameMaxLength);
}
