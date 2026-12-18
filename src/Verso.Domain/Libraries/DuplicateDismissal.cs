namespace Verso.Domain.Libraries;

/// <summary>
/// A reviewed pair of copies that look like one book entered twice but are both real (docs/SPEC.md 12.7,
/// "Both are real"). One row per pair, with the smaller copy ID first so a pair has exactly one row whichever
/// way round it was recorded. It carries <see cref="LibraryId"/> like <see cref="CopyTag"/> does, so the
/// database requires both copies to be in that library and removes the row when either is deleted forever.
/// </summary>
public sealed class DuplicateDismissal
{
    private DuplicateDismissal()
    {
        // For EF Core.
    }

    public Guid LibraryId { get; private set; }

    /// <summary>The smaller of the two copy IDs.</summary>
    public Guid CopyAId { get; private set; }

    /// <summary>The larger of the two copy IDs.</summary>
    public Guid CopyBId { get; private set; }

    public Guid DismissedByUserId { get; private set; }

    public DateTimeOffset DismissedAt { get; private set; }

    /// <summary>The pair in its stored order (smaller ID first).</summary>
    public static (Guid A, Guid B) Order(Guid first, Guid second) => first.CompareTo(second) <= 0 ? (first, second) : (second, first);

    public static DuplicateDismissal Create(Guid libraryId, Guid first, Guid second, Guid userId, DateTimeOffset now)
    {
        if (first == second)
        {
            throw new ArgumentException("A pair needs two different copies.", nameof(second));
        }

        var (a, b) = Order(first, second);
        return new DuplicateDismissal { LibraryId = libraryId, CopyAId = a, CopyBId = b, DismissedByUserId = userId, DismissedAt = now };
    }
}
