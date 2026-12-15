using Verso.Domain.Common;

namespace Verso.Domain.Libraries;

/// <summary>
/// A physical book the user owns: one copy of a catalog <see cref="Catalog.Edition"/>, in exactly one
/// library. Owning two copies of the same edition is allowed (docs/SPEC.md 5.1 and 5.3).
/// </summary>
public sealed class Copy
{
    public const int LocationMaxLength = 200;
    public const int SignedNotesMaxLength = 2_000;
    public const int AcquisitionSourceMaxLength = 200;
    public const int PersonalNotesMaxLength = 10_000;
    public const int MaxTags = 50;

    private readonly List<CopyTag> _tags = [];

    private Copy()
    {
        // For EF Core.
    }

    public Guid Id { get; private set; }

    public Guid LibraryId { get; private set; }

    public Guid EditionId { get; private set; }

    public CopyCondition? Condition { get; private set; }

    /// <summary>Free text: room, shelf.</summary>
    public string? Location { get; private set; }

    public bool IsSigned { get; private set; }

    /// <summary>Who signed it and where. Always null when <see cref="IsSigned"/> is false.</summary>
    public string? SignedNotes { get; private set; }

    public bool IsFirstEdition { get; private set; }

    public bool IsRareCollectible { get; private set; }

    public IReadOnlyCollection<CopyTag> Tags => _tags;

    public DateOnly? DateAcquired { get; private set; }

    public Money? PurchasePrice { get; private set; }

    public string? AcquisitionSource { get; private set; }

    public ReadingStatus ReadingStatus { get; private set; }

    /// <summary>1 to 5, or null when not rated.</summary>
    public int? PersonalRating { get; private set; }

    public string? PersonalNotes { get; private set; }

    /// <summary>The user's own photo; shown instead of the edition cover when set.</summary>
    public Guid? UserCoverImageId { get; private set; }

    /// <summary>An optional picture of the signature page. Only a signed copy can have one (docs/SPEC.md 10.6).</summary>
    public Guid? SignatureImageId { get; private set; }

    /// <summary>When the copy was moved to the Trash; null for a copy in the library (docs/SPEC.md 12.8).</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>Who moved it to the Trash. Null while it is in the library.</summary>
    public Guid? DeletedByUserId { get; private set; }

    public bool IsInTrash => DeletedAt is not null;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Concurrency token (Postgres xmin). A stale update fails instead of overwriting newer data.</summary>
    public uint Version { get; private set; }

    public static Copy Create(Guid libraryId, Guid editionId, CopyDetails details, DateTimeOffset now)
    {
        if (libraryId == Guid.Empty)
        {
            throw new DomainRuleException("libraryId", "A copy must belong to a library.");
        }

        if (editionId == Guid.Empty)
        {
            throw new DomainRuleException("editionId", "A copy must refer to an edition.");
        }

        var copy = new Copy
        {
            Id = Guid.CreateVersion7(now),
            LibraryId = libraryId,
            EditionId = editionId,
            CreatedAt = now,
        };
        copy.Update(details, now);
        return copy;
    }

    public void Update(CopyDetails details, DateTimeOffset now)
    {
        if (details.PersonalRating is { } rating && rating is < 1 or > 5)
        {
            throw new DomainRuleException("personalRating", "The rating must be between 1 and 5.");
        }

        // The picture would have nothing to belong to; the owner removes it first, so a file is never dropped by a checkbox.
        if (!details.IsSigned && SignatureImageId is not null)
        {
            throw new DomainRuleException("isSigned", "Remove the signature image before marking this book as not signed.");
        }

        Condition = details.Condition;
        Location = Guard.Optional(details.Location, "location", LocationMaxLength);
        IsSigned = details.IsSigned;
        // Notes only mean something for a signed copy, so unchecking "signed" clears them (docs/SPEC.md 5.3).
        SignedNotes = details.IsSigned ? Guard.Optional(details.SignedNotes, "signedNotes", SignedNotesMaxLength) : null;
        IsFirstEdition = details.IsFirstEdition;
        IsRareCollectible = details.IsRareCollectible;
        DateAcquired = details.DateAcquired;
        PurchasePrice = details.PurchasePrice;
        AcquisitionSource = Guard.Optional(details.AcquisitionSource, "acquisitionSource", AcquisitionSourceMaxLength);
        ReadingStatus = details.ReadingStatus;
        PersonalRating = details.PersonalRating;
        PersonalNotes = Guard.Optional(details.PersonalNotes, "personalNotes", PersonalNotesMaxLength);
        UpdatedAt = now;
    }

    /// <summary>Replaces the copy's tags. Every tag must belong to the copy's library.</summary>
    public void SetTags(IEnumerable<Tag> tags, DateTimeOffset now)
    {
        var wanted = tags.DistinctBy(t => t.Id).ToList();
        if (wanted.Count > MaxTags)
        {
            throw new DomainRuleException("tags", $"A copy can have at most {MaxTags} tags.");
        }

        if (wanted.Any(t => t.LibraryId != LibraryId))
        {
            throw new DomainRuleException("tags", "A tag from another library cannot be used.");
        }

        var wantedIds = wanted.Select(t => t.Id).ToHashSet();
        _tags.RemoveAll(ct => !wantedIds.Contains(ct.TagId));
        foreach (var tag in wanted.Where(t => _tags.TrueForAll(ct => ct.TagId != t.Id)))
        {
            _tags.Add(new CopyTag(LibraryId, Id, tag.Id));
        }

        UpdatedAt = now;
    }

    /// <summary>Soft delete: the copy keeps everything it has, and the library query filter hides it.</summary>
    public void MoveToTrash(Guid userId, DateTimeOffset now)
    {
        if (IsInTrash)
        {
            throw new DomainRuleException("copy", "This copy is already in the Trash.");
        }

        DeletedAt = now;
        DeletedByUserId = userId;
        UpdatedAt = now;
    }

    /// <summary>Takes the copy out of the Trash, exactly as it was.</summary>
    public void Restore(DateTimeOffset now)
    {
        if (!IsInTrash)
        {
            throw new DomainRuleException("copy", "This copy is not in the Trash.");
        }

        DeletedAt = null;
        DeletedByUserId = null;
        UpdatedAt = now;
    }

    /// <summary>Throws if the copy is not signed. Lets a caller refuse before it stores a file.</summary>
    public void EnsureCanHaveSignatureImage()
    {
        if (!IsSigned)
        {
            throw new DomainRuleException("isSigned", "Only a signed book can have a signature image.");
        }
    }

    /// <summary>Sets or (with null) clears the signature image. Setting one needs <see cref="IsSigned"/>.</summary>
    public void SetSignatureImage(Guid? imageId, DateTimeOffset now)
    {
        if (imageId is not null)
        {
            EnsureCanHaveSignatureImage();
        }

        SignatureImageId = imageId;
        UpdatedAt = now;
    }

    public void SetUserCover(Guid? coverImageId, DateTimeOffset now)
    {
        UserCoverImageId = coverImageId;
        UpdatedAt = now;
    }
}
