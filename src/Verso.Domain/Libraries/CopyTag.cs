namespace Verso.Domain.Libraries;

/// <summary>
/// Links a copy to a tag. It carries <see cref="LibraryId"/> so the database can require the copy and the
/// tag to belong to the same library, and so it is covered by the same library filter (docs/SPEC.md 6).
/// </summary>
public sealed class CopyTag
{
    private CopyTag()
    {
        // For EF Core.
    }

    internal CopyTag(Guid libraryId, Guid copyId, Guid tagId)
    {
        LibraryId = libraryId;
        CopyId = copyId;
        TagId = tagId;
    }

    public Guid LibraryId { get; private set; }

    public Guid CopyId { get; private set; }

    public Guid TagId { get; private set; }
}
