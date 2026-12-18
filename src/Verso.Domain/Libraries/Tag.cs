using Verso.Domain.Common;

namespace Verso.Domain.Libraries;

/// <summary>
/// A free-form label on copies, scoped to one library. Names are unique per library ignoring case and
/// extra spaces: "Sci-Fi", "sci-fi" and " sci-fi " are the same tag. The first spelling used is kept.
/// </summary>
public sealed class Tag
{
    public const int NameMaxLength = 50;

    private Tag()
    {
        // For EF Core.
        Name = null!;
        NormalizedName = null!;
    }

    public Guid Id { get; private set; }

    public Guid LibraryId { get; private set; }

    public string Name { get; private set; }

    /// <summary>The lower-cased, whitespace-collapsed name; unique per library.</summary>
    public string NormalizedName { get; private set; }

    public static Tag Create(Guid libraryId, string name, DateTimeOffset now)
    {
        var trimmed = Guard.Required(name, "tags", NameMaxLength);
        var collapsed = string.Join(' ', trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return new Tag
        {
            Id = Guid.CreateVersion7(now),
            LibraryId = libraryId,
            Name = collapsed,
            NormalizedName = NormalizeName(collapsed),
        };
    }

    /// <summary>
    /// Gives the tag a new name (same rules as when it was created). Returns false, changing nothing, when the
    /// name is already exactly this one. A change of case or spacing alone is a change: the normalized name
    /// stays the same, so it can never collide with another tag.
    /// </summary>
    public bool Rename(string name)
    {
        var trimmed = Guard.Required(name, "name", NameMaxLength);
        var collapsed = string.Join(' ', trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (collapsed == Name)
        {
            return false;
        }

        Name = collapsed;
        NormalizedName = NormalizeName(collapsed);
        return true;
    }

    public static string NormalizeName(string name) => Text.Normalize(name);
}
