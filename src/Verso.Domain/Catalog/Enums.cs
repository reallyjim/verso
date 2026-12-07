namespace Verso.Domain.Catalog;

// Stored as strings in the database and serialized as strings by the API (docs/SPEC.md 6 and 11.1),
// so renaming a member is a breaking change; adding one is not.

public enum BookFormat
{
    Hardcover,
    Paperback,
    MassMarketPaperback,
    Ebook,
    Audiobook,
}

public enum ContributorRole
{
    Author,
    Editor,
    Illustrator,
    Translator,
}

/// <summary>Where an edition's data came from.</summary>
public enum EditionSource
{
    Manual,
    OpenLibrary,
    GoogleBooks,
}
