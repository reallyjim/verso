using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Application.Books;

// The shapes the API sends and receives for editions and copies (docs/SPEC.md 11). Explicit records, so
// the OpenAPI document and the generated client stay predictable; EF entities are never returned.

public sealed record ContributorDto(string Name, ContributorRole Role);

public sealed record MoneyDto(decimal Amount, string Currency);

/// <summary>An edition's bibliographic data. <see cref="Version"/> is sent back on update to detect stale edits.</summary>
public sealed record EditionDto(
    Guid Id,
    uint Version,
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
    EditionSource Source,
    Guid? CoverImageId,
    CoverStatus CoverStatus,
    CoverSource? CoverSource);

/// <summary>A copy with its edition, for the detail and edit screens.</summary>
public sealed record CopyDto(
    Guid Id,
    uint Version,
    EditionDto Edition,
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

/// <summary>
/// One card on the library page. <see cref="CoverImageId"/> is the user's photo if any, else the edition's cover;
/// <see cref="CoverStatus"/> and <see cref="CoverSource"/> describe the cover shown (a photo is always Found, with no source).
/// </summary>
public sealed record CopySummary(
    Guid Id,
    Guid EditionId,
    string Title,
    string? Subtitle,
    string Authors,
    int? PublicationYear,
    BookFormat? Format,
    bool IsSigned,
    bool IsFirstEdition,
    bool IsRareCollectible,
    ReadingStatus ReadingStatus,
    Guid? CoverImageId,
    CoverStatus CoverStatus,
    CoverSource? CoverSource,
    DateTimeOffset CreatedAt);

public sealed record ContributorInput(string Name, ContributorRole Role = ContributorRole.Author);

/// <summary>The editable fields of an edition. <see cref="Isbn"/> accepts ISBN-10 or ISBN-13, with or without hyphens.</summary>
public sealed record EditionInput(
    string Title,
    IReadOnlyList<ContributorInput> Authors,
    bool HasUnknownAuthor = false,
    string? Isbn = null,
    string? Subtitle = null,
    string? EditionStatement = null,
    string? Publisher = null,
    int? PublicationYear = null,
    int? PageCount = null,
    string? Language = null,
    string? Description = null,
    BookFormat? Format = null);

/// <summary>
/// The editable fields of a copy. <see cref="Tags"/> are names; new ones are created in the library on first
/// use. <see cref="SignedNotes"/> is dropped when <see cref="IsSigned"/> is false.
/// </summary>
public sealed record CopyInput(
    IReadOnlyList<string> Tags,
    ReadingStatus ReadingStatus = ReadingStatus.Unread,
    bool IsSigned = false,
    string? SignedNotes = null,
    bool IsFirstEdition = false,
    bool IsRareCollectible = false,
    CopyCondition? Condition = null,
    string? Location = null,
    DateOnly? DateAcquired = null,
    MoneyDto? PurchasePrice = null,
    string? AcquisitionSource = null,
    int? PersonalRating = null,
    string? PersonalNotes = null);

/// <summary>
/// Adds a copy of an existing edition (<see cref="EditionId"/>, e.g. from an ISBN lookup) or of a new,
/// manually entered one (<see cref="Edition"/>). With both, the existing edition is first updated with the
/// user's corrections, which needs <see cref="EditionVersion"/> to detect a stale edit. Everything is saved together.
/// </summary>
public sealed record CreateCopyCommand(CopyInput Copy, Guid? EditionId = null, EditionInput? Edition = null, uint? EditionVersion = null);

/// <summary>
/// Updates a copy and, when <see cref="Edition"/> is given, its edition too, in one save. Both versions must
/// match what the user loaded; otherwise the API answers 409.
/// </summary>
public sealed record UpdateCopyCommand(uint Version, CopyInput Copy, EditionInput? Edition = null, uint? EditionVersion = null);

public sealed record UpdateEditionCommand(uint Version, EditionInput Edition);
