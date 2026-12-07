namespace Verso.Domain.Catalog;

/// <summary>The descriptive fields of an edition, validated by <see cref="Edition"/>.</summary>
public sealed record EditionDetails(
    string Title,
    string? Subtitle = null,
    string? EditionStatement = null,
    string? Publisher = null,
    int? PublicationYear = null,
    int? PageCount = null,
    string? Language = null,
    string? Description = null,
    BookFormat? Format = null);
