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

/// <summary>Where an edition stands in the cover lookup (docs/SPEC.md 5.1 and 10.3).</summary>
public enum CoverStatus
{
    /// <summary>Queued for, or in the middle of, a run of the cover chain.</summary>
    Pending,

    /// <summary>The edition has a stored cover.</summary>
    Found,

    /// <summary>The whole chain ran and no source had a cover.</summary>
    NotFound,
}

/// <summary>
/// Which step of the cover chain supplied an edition's cover (docs/SPEC.md 10.1). Stored as a name, so a
/// paid source added later is one more member.
/// </summary>
public enum CoverSource
{
    OpenLibraryCoverId,
    OpenLibraryOlid,
    OpenLibraryIsbn,
    GoogleBooks,
    OtherEdition,
    LibraryThing,
}

/// <summary>Where an edition's data came from.</summary>
public enum EditionSource
{
    Manual,
    OpenLibrary,
    GoogleBooks,
}
