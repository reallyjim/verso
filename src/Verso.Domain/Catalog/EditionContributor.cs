namespace Verso.Domain.Catalog;

/// <summary>One entry in an edition's ordered list of contributors. Owned by <see cref="Edition"/>.</summary>
public sealed class EditionContributor
{
    private EditionContributor()
    {
        // For EF Core.
        Person = null!;
    }

    internal EditionContributor(Guid editionId, Person person, ContributorRole role, int position)
    {
        EditionId = editionId;
        PersonId = person.Id;
        Person = person;
        Role = role;
        Position = position;
    }

    public Guid EditionId { get; private set; }

    /// <summary>Zero-based order in which contributors are listed.</summary>
    public int Position { get; private set; }

    public Guid PersonId { get; private set; }

    public Person Person { get; private set; }

    public ContributorRole Role { get; private set; }
}

/// <summary>Input for <see cref="Edition.Create"/> and <see cref="Edition.Update"/>: a person and the part they played.</summary>
public sealed record Contribution(Person Person, ContributorRole Role = ContributorRole.Author);
