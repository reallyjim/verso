using Verso.Domain.Common;

namespace Verso.Domain.Libraries;

/// <summary>The user-editable fields of a copy, validated by <see cref="Copy"/>.</summary>
public sealed record CopyDetails
{
    public CopyCondition? Condition { get; init; }
    public string? Location { get; init; }
    public bool IsSigned { get; init; }
    public string? SignedNotes { get; init; }
    public bool IsFirstEdition { get; init; }
    public bool IsRareCollectible { get; init; }
    public DateOnly? DateAcquired { get; init; }
    public Money? PurchasePrice { get; init; }
    public string? AcquisitionSource { get; init; }
    public ReadingStatus ReadingStatus { get; init; } = ReadingStatus.Unread;
    public int? PersonalRating { get; init; }
    public string? PersonalNotes { get; init; }
}
