using Verso.Domain.Common;

namespace Verso.Domain.Catalog;

/// <summary>
/// An author, editor, illustrator or translator. Shared across the catalog, not library-scoped.
/// De-duplicated by <see cref="NormalizedName"/>, and by <see cref="ProviderKey"/> when a provider supplied one.
/// </summary>
public sealed class Person
{
    public const int NameMaxLength = 200;
    public const int ProviderKeyMaxLength = 100;

    private Person()
    {
        // For EF Core.
        Name = null!;
        SortName = null!;
        NormalizedName = null!;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    /// <summary>The name as it sorts in a library, e.g. "Tolkien, J. R. R.".</summary>
    public string SortName { get; private set; }

    public string NormalizedName { get; private set; }

    /// <summary>The provider's identifier, e.g. an Open Library author key such as "OL26320A".</summary>
    public string? ProviderKey { get; private set; }

    public static Person Create(string name, DateTimeOffset now, string? sortName = null, string? providerKey = null)
    {
        var cleanName = Guard.Required(name, "authors", NameMaxLength);
        return new Person
        {
            Id = Guid.CreateVersion7(now),
            Name = cleanName,
            SortName = Guard.Optional(sortName, "authors", NameMaxLength) ?? DeriveSortName(cleanName),
            NormalizedName = NormalizeName(cleanName),
            ProviderKey = Guard.Optional(providerKey, "authors", ProviderKeyMaxLength),
        };
    }

    public static string NormalizeName(string name) => Text.Normalize(name);

    /// <summary>
    /// "J. R. R. Tolkien" becomes "Tolkien, J. R. R.". Names that already contain a comma, or are a single
    /// word, are kept as they are. This is a best guess; the sort name can be supplied explicitly.
    /// </summary>
    public static string DeriveSortName(string name)
    {
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (name.Contains(',', StringComparison.Ordinal) || parts.Length < 2)
        {
            return string.Join(' ', parts);
        }

        return $"{parts[^1]}, {string.Join(' ', parts[..^1])}";
    }
}
