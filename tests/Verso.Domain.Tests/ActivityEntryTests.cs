using Verso.Domain.Activity;
using Verso.Domain.Common;

namespace Verso.Domain.Tests;

public class ActivityEntryTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    private static ActivityEntry Entry(Guid? userId = null, string? email = null, string summary = "Added copy 'Dune'", Guid? libraryId = null) =>
        ActivityEntry.Create(libraryId ?? Guid.CreateVersion7(), Now, userId, email, ActivityAction.CopyAdded, ActivityEntityType.Copy, Guid.CreateVersion7(), summary);

    [Fact]
    public void A_user_entry_keeps_who_and_when()
    {
        var user = Guid.CreateVersion7();

        var entry = Entry(user, "ada@example.com");

        Assert.Equal((user, "ada@example.com", Now), (entry.UserId, entry.UserEmail, entry.OccurredAt));
    }

    [Fact]
    public void A_system_entry_has_no_user_and_no_email()
    {
        var entry = Entry();

        Assert.Null(entry.UserId);
        Assert.Null(entry.UserEmail);
    }

    [Fact]
    public void A_user_without_an_email_or_an_email_without_a_user_is_refused()
    {
        Assert.Throws<DomainRuleException>(() => Entry(Guid.CreateVersion7(), null));
        Assert.Throws<DomainRuleException>(() => Entry(null, "ada@example.com"));
    }

    [Fact]
    public void A_library_and_a_summary_are_required_and_a_long_summary_is_cut()
    {
        Assert.Throws<DomainRuleException>(() => Entry(libraryId: Guid.Empty));
        Assert.Throws<DomainRuleException>(() => Entry(summary: "   "));
        var cut = Entry(summary: new string('x', 1000)).Summary;
        Assert.Equal(ActivityEntry.SummaryMaxLength, cut.Length);
        Assert.EndsWith("…", cut);
    }

    [Fact]
    public void Field_changes_keep_short_values_cut_to_the_limit_and_long_fields_keep_only_their_name()
    {
        var clipped = FieldChange.WithValues("Location", "Study", new string('y', 500));
        var nameOnly = FieldChange.NameOnly("Personal notes");

        Assert.Equal("Study", clipped.Old);
        Assert.Equal(FieldChange.MaxValueLength, clipped.New!.Length);
        Assert.Equal(("Personal notes", null, null), (nameOnly.Field, nameOnly.Old, nameOnly.New));
    }

    [Fact]
    public void An_entry_has_no_way_to_change_after_it_is_created()
    {
        // The log is append-only (docs/SPEC.md 12.9): every property has a private setter and there are no mutating methods.
        var type = typeof(ActivityEntry);

        Assert.All(type.GetProperties(), p => Assert.True(p.SetMethod is null || !p.SetMethod.IsPublic, $"{p.Name} has a public setter"));
        var mutators = type.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .ToList();
        Assert.False(mutators.Count > 0, "An entry must have no public methods that change it.");
    }
}
