using System.Globalization;
using Verso.Application.Books;
using Verso.Domain.Activity;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Application.Activity;

/// <summary>
/// Builds the readable summaries and the field-by-field changes for log entries. Long text (notes, the
/// description) is compared but never copied: the entry says only that it changed (docs/SPEC.md 12.9).
/// </summary>
public static class ActivityText
{
    /// <summary>A title in single quotes, cut so a long one cannot flood the line.</summary>
    public static string Quote(string title) => title.Length <= 80 ? $"'{title}'" : $"'{title[..79]}…'";

    /// <summary>The title of a copy's edition, or a placeholder if the edition cannot be found.</summary>
    public static async Task<string> TitleOfAsync(IEditionRepository editions, Copy copy, CancellationToken cancellationToken) =>
        (await editions.FindByIdAsync(copy.EditionId, cancellationToken))?.Title ?? "(unknown title)";

    public static string Plural(int count, string one, string many) => $"{count.ToString(CultureInfo.InvariantCulture)} {(count == 1 ? one : many)}";

    /// <summary>The changed field names as a short list for a summary: "Location, Tags".</summary>
    public static string FieldNames(IReadOnlyList<FieldChange> changes) => string.Join(", ", changes.Select(c => c.Field));

    /// <summary>A copy's editable fields before or after an edit, taken as plain text so two can be compared.</summary>
    public sealed record CopySnapshot(
        string? Condition, string? Location, bool IsSigned, string? SignedNotes, bool IsFirstEdition, bool IsRareCollectible,
        string? DateAcquired, string? Price, string? AcquiredFrom, string ReadingStatus, int? Rating, string? PersonalNotes, string Tags)
    {
        public static CopySnapshot Of(Copy copy, IEnumerable<string> tagNames) => new(
            copy.Condition?.ToString(), copy.Location, copy.IsSigned, copy.SignedNotes, copy.IsFirstEdition, copy.IsRareCollectible,
            copy.DateAcquired?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            copy.PurchasePrice is { } p ? $"{p.Amount.ToString("0.00", CultureInfo.InvariantCulture)} {p.Currency}" : null,
            copy.AcquisitionSource, copy.ReadingStatus.ToString(), copy.PersonalRating, copy.PersonalNotes,
            string.Join(", ", tagNames.Order(StringComparer.OrdinalIgnoreCase)));
    }

    public static IReadOnlyList<FieldChange> Diff(CopySnapshot before, CopySnapshot after)
    {
        var changes = new List<FieldChange>();
        Short(changes, "Condition", before.Condition, after.Condition);
        Short(changes, "Location", before.Location, after.Location);
        Short(changes, "Signed", Flag(before.IsSigned), Flag(after.IsSigned));
        Long(changes, "Signed notes", before.SignedNotes, after.SignedNotes);
        Short(changes, "First edition", Flag(before.IsFirstEdition), Flag(after.IsFirstEdition));
        Short(changes, "Rare or collectible", Flag(before.IsRareCollectible), Flag(after.IsRareCollectible));
        Short(changes, "Date acquired", before.DateAcquired, after.DateAcquired);
        Short(changes, "Price", before.Price, after.Price);
        Short(changes, "Acquired from", before.AcquiredFrom, after.AcquiredFrom);
        Short(changes, "Reading status", before.ReadingStatus, after.ReadingStatus);
        Short(changes, "Rating", before.Rating?.ToString(CultureInfo.InvariantCulture), after.Rating?.ToString(CultureInfo.InvariantCulture));
        Long(changes, "Personal notes", before.PersonalNotes, after.PersonalNotes);
        Short(changes, "Tags", before.Tags, after.Tags);
        return changes;
    }

    /// <summary>An edition's bibliographic fields before or after an edit.</summary>
    public sealed record EditionSnapshot(
        string Title, string? Subtitle, string? EditionStatement, string Authors, bool UnknownAuthor, string? Publisher, int? Year,
        int? Pages, string? Language, string? Description, string? Format, string? Isbn)
    {
        public static EditionSnapshot Of(Edition e) => new(
            e.Title, e.Subtitle, e.EditionStatement,
            string.Join(", ", e.Contributors.OrderBy(c => c.Position).Select(c => $"{c.Person.Name} ({c.Role})")),
            e.HasUnknownAuthor, e.Publisher, e.PublicationYear, e.PageCount, e.Language, e.Description, e.Format?.ToString(), e.Isbn13);
    }

    public static IReadOnlyList<FieldChange> Diff(EditionSnapshot before, EditionSnapshot after)
    {
        var changes = new List<FieldChange>();
        Short(changes, "Title", before.Title, after.Title);
        Short(changes, "Subtitle", before.Subtitle, after.Subtitle);
        Short(changes, "Edition statement", before.EditionStatement, after.EditionStatement);
        Short(changes, "Authors", before.Authors, after.Authors);
        Short(changes, "Author unknown", Flag(before.UnknownAuthor), Flag(after.UnknownAuthor));
        Short(changes, "Publisher", before.Publisher, after.Publisher);
        Short(changes, "Year", before.Year?.ToString(CultureInfo.InvariantCulture), after.Year?.ToString(CultureInfo.InvariantCulture));
        Short(changes, "Pages", before.Pages?.ToString(CultureInfo.InvariantCulture), after.Pages?.ToString(CultureInfo.InvariantCulture));
        Short(changes, "Language", before.Language, after.Language);
        Long(changes, "Description", before.Description, after.Description);
        Short(changes, "Format", before.Format, after.Format);
        Short(changes, "ISBN", before.Isbn, after.Isbn);
        return changes;
    }

    private static string Flag(bool value) => value ? "Yes" : "No";

    private static void Short(List<FieldChange> changes, string field, string? before, string? after)
    {
        if (!string.Equals(Blank(before), Blank(after), StringComparison.Ordinal))
        {
            changes.Add(FieldChange.WithValues(field, before, after));
        }
    }

    private static void Long(List<FieldChange> changes, string field, string? before, string? after)
    {
        if (!string.Equals(Blank(before), Blank(after), StringComparison.Ordinal))
        {
            changes.Add(FieldChange.NameOnly(field));
        }
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
