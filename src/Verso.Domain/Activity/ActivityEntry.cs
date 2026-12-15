using Verso.Domain.Common;

namespace Verso.Domain.Activity;

/// <summary>
/// One line of the activity log (docs/SPEC.md 12.9): who changed what, and when. Append-only: there are no
/// methods that change an entry after it is created, and nothing but the retention job removes one.
/// </summary>
public sealed class ActivityEntry
{
    public const int SummaryMaxLength = 300;
    public const int EmailMaxLength = 320;

    private ActivityEntry()
    {
        // For EF Core.
        Summary = null!;
    }

    public Guid Id { get; private set; }

    /// <summary>The library the event happened in (the signed-in user's, or the one an automatic action ran for).</summary>
    public Guid LibraryId { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    /// <summary>The user who did it. Null means System: an automatic action with nobody signed in.</summary>
    public Guid? UserId { get; private set; }

    /// <summary>The user's address when it happened, so the entry stays readable if the account changes. Null for System.</summary>
    public string? UserEmail { get; private set; }

    public ActivityAction Action { get; private set; }

    public ActivityEntityType EntityType { get; private set; }

    public Guid? EntityId { get; private set; }

    /// <summary>One readable line, for example "Edited copy 'Dune': Location, Tags".</summary>
    public string Summary { get; private set; }

    public ActivityDetails? Details { get; private set; }

    public static ActivityEntry Create(
        Guid libraryId, DateTimeOffset now, Guid? userId, string? userEmail, ActivityAction action,
        ActivityEntityType entityType, Guid? entityId, string summary, ActivityDetails? details = null)
    {
        if (libraryId == Guid.Empty)
        {
            throw new DomainRuleException("libraryId", "An activity entry must belong to a library.");
        }

        if (userId is null != userEmail is null)
        {
            throw new DomainRuleException("userId", "A user and their email go together; System has neither.");
        }

        var line = summary?.Trim();
        if (string.IsNullOrEmpty(line))
        {
            throw new DomainRuleException("summary", "An activity entry needs a summary.");
        }

        return new ActivityEntry
        {
            Id = Guid.CreateVersion7(now),
            LibraryId = libraryId,
            OccurredAt = now,
            UserId = userId,
            UserEmail = userEmail is null ? null : Clip(userEmail, EmailMaxLength),
            Action = action,
            EntityType = entityType,
            EntityId = entityId,
            Summary = Clip(line, SummaryMaxLength),
            Details = details,
        };
    }

    private static string Clip(string value, int maxLength) =>
        value.Length <= maxLength ? value : value[..(maxLength - 1)] + "…";
}
