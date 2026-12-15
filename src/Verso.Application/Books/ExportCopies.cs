using Verso.Application.Activity;
using Verso.Application.Common;
using Verso.Domain.Activity;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Application.Books;

// Export (docs/SPEC.md 13): every copy of the current library, or those matching the list's filters, with
// all copy and edition fields (acceptance criterion 11). The JSON document is the faithful, complete
// export; the CSV flattens the same data into one row per copy (ExportCsv).

public enum ExportFileFormat
{
    Json,
    Csv,
}

/// <summary>An edition as exported: every bibliographic field, including where the data came from.</summary>
public sealed record ExportedEdition(
    Guid Id,
    string? Isbn13,
    string? Isbn10,
    string Title,
    string? Subtitle,
    string? EditionStatement,
    IReadOnlyList<ContributorDto> Authors,
    bool HasUnknownAuthor,
    string? Publisher,
    int? PublicationYear,
    int? PageCount,
    string? Language,
    string? Description,
    BookFormat? Format,
    IReadOnlyList<string> Subjects,
    EditionSource Source,
    string? SourceKey,
    DateTimeOffset? FetchedAt,
    Guid? CoverImageId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>A copy as exported, with its edition embedded. Versions are left out: they only matter for editing.</summary>
public sealed record ExportedCopy(
    Guid Id,
    ExportedEdition Edition,
    CopyCondition? Condition,
    string? Location,
    bool IsSigned,
    string? SignedNotes,
    bool IsFirstEdition,
    bool IsRareCollectible,
    IReadOnlyList<string> Tags,
    DateOnly? DateAcquired,
    MoneyDto? PurchasePrice,
    string? AcquisitionSource,
    ReadingStatus ReadingStatus,
    int? PersonalRating,
    string? PersonalNotes,
    Guid? UserCoverImageId,
    Guid? SignatureImageId,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>The JSON export document. <see cref="SchemaVersion"/> changes when the shape changes incompatibly.</summary>
public sealed record ExportDocument(DateTimeOffset ExportedAt, int SchemaVersion, IReadOnlyList<ExportedCopy> Copies)
{
    public const int CurrentSchemaVersion = 1;
}

/// <summary>
/// Builds the export of the current library. Takes the list's filter and sort parameters, so "current
/// filters only" exports exactly what the library page shows, in the same order; with none, everything.
/// </summary>
public sealed class ExportCopies(
    ICopyRepository copies, IEditionRepository editions, ITagRepository tags, IActivityLog activity,
    IUnitOfWork unitOfWork, TimeProvider time)
{
    public async Task<ExportDocument> HandleAsync(CopyListQuery query, ExportFileFormat format, CancellationToken cancellationToken)
    {
        var (filter, order) = ListCopies.Validate(query);
        var exportedAt = time.GetUtcNow();

        var copyList = await copies.ListAllAsync(filter, order, cancellationToken);
        var editionsById = (await editions.FindByIdsAsync(copyList.Select(c => c.EditionId).Distinct().ToList(), cancellationToken))
            .ToDictionary(e => e.Id);
        var tagNames = (await tags.FindByIdsAsync(copyList.SelectMany(c => c.Tags).Select(t => t.TagId).Distinct().ToList(), cancellationToken))
            .ToDictionary(t => t.Id, t => t.Name);

        var exported = copyList.Select(copy =>
        {
            var edition = editionsById.TryGetValue(copy.EditionId, out var found)
                ? found
                : throw new InvalidOperationException($"Copy {copy.Id} refers to a missing edition.");
            var names = copy.Tags.Select(t => tagNames.GetValueOrDefault(t.TagId)).OfType<string>();
            return ToExported(copy, edition, names);
        }).ToList();

        // Who exported, in which format, and how many rows (docs/SPEC.md 12.9). Never the data itself.
        await activity.RecordAsync(
            new ActivityRecord(ActivityAction.Exported, ActivityEntityType.Library, null,
                $"Exported {ActivityText.Plural(exported.Count, "copy", "copies")} as {format.ToString().ToUpperInvariant()}")
            {
                Details = new ActivityDetails { Count = exported.Count, Format = format.ToString() },
            }, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ExportDocument(exportedAt, ExportDocument.CurrentSchemaVersion, exported);
    }

    private static ExportedCopy ToExported(Copy c, Edition e, IEnumerable<string> tagNames) => new(
        c.Id,
        new ExportedEdition(
            e.Id, e.Isbn13, e.Isbn10, e.Title, e.Subtitle, e.EditionStatement,
            e.Contributors.OrderBy(x => x.Position).Select(x => new ContributorDto(x.Person.Name, x.Role)).ToList(),
            e.HasUnknownAuthor, e.Publisher, e.PublicationYear, e.PageCount, e.Language, e.Description, e.Format,
            e.Subjects.ToList(), e.Source, e.SourceKey, e.FetchedAt, e.CoverImageId, e.CreatedAt, e.UpdatedAt),
        c.Condition, c.Location, c.IsSigned, c.SignedNotes, c.IsFirstEdition, c.IsRareCollectible,
        tagNames.Order(StringComparer.OrdinalIgnoreCase).ToList(), c.DateAcquired,
        c.PurchasePrice is { } price ? new MoneyDto(price.Amount, price.Currency) : null,
        c.AcquisitionSource, c.ReadingStatus, c.PersonalRating, c.PersonalNotes, c.UserCoverImageId, c.SignatureImageId, c.CreatedAt, c.UpdatedAt);

    /// <summary>The download's file name, e.g. <c>verso-export-2026-12-07.csv</c> (the date is UTC).</summary>
    public static string FileName(DateTimeOffset exportedAt, ExportFileFormat format) =>
        $"verso-export-{exportedAt.UtcDateTime:yyyy-MM-dd}.{(format == ExportFileFormat.Csv ? "csv" : "json")}";
}
