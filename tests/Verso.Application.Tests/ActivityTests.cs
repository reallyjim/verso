using Verso.Application.Activity;
using Verso.Application.Common;
using Verso.Domain.Activity;

namespace Verso.Application.Tests;

public class ActivityTests
{
    private sealed class CapturingRepository : IActivityRepository
    {
        public ActivityFilter? Filter { get; private set; }

        public Task<PagedResult<ActivityEntryDto>> ListAsync(ActivityFilter filter, Paging paging, CancellationToken cancellationToken)
        {
            Filter = filter;
            return Task.FromResult(new PagedResult<ActivityEntryDto>([], 0, paging.Page, paging.PageSize));
        }

        public Task<IReadOnlyList<ActivityRemoval>> RemoveOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ActivityRemoval>>([]);
    }

    private readonly CapturingRepository _repository = new();

    private Task ListAsync(ActivityQuery query) => new ListActivity(_repository).HandleAsync(query, new Paging(null, null), CancellationToken.None);

    [Fact]
    public async Task The_user_filter_takes_an_id_or_the_word_system()
    {
        var id = Guid.CreateVersion7();

        await ListAsync(new ActivityQuery { User = id.ToString() });
        Assert.Equal((id, false), (_repository.Filter!.UserId, _repository.Filter.SystemOnly));

        await ListAsync(new ActivityQuery { User = "System" });
        Assert.Equal((null, true), (_repository.Filter!.UserId, _repository.Filter.SystemOnly));

        var error = await Assert.ThrowsAsync<ValidationFailedException>(() => ListAsync(new ActivityQuery { User = "someone" }));
        Assert.True(error.Errors.ContainsKey("user"));
    }

    [Fact]
    public async Task The_date_range_includes_both_days_in_UTC_and_cannot_end_before_it_starts()
    {
        await ListAsync(new ActivityQuery { From = new DateOnly(2026, 12, 1), To = new DateOnly(2026, 12, 3) });

        Assert.Equal(new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), _repository.Filter!.FromInclusive);
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 0, 0, 0, TimeSpan.Zero), _repository.Filter.ToExclusive);
        var error = await Assert.ThrowsAsync<ValidationFailedException>(
            () => ListAsync(new ActivityQuery { From = new DateOnly(2026, 12, 3), To = new DateOnly(2026, 12, 1) }));
        Assert.True(error.Errors.ContainsKey("to"));
    }

    [Fact]
    public void A_diff_names_each_changed_field_and_keeps_values_only_for_short_ones()
    {
        var before = new ActivityText.CopySnapshot("Good", "Study", false, null, false, false, null, null, null, "Unread", null, "old notes", "A");
        var after = before with { Location = "Attic", PersonalNotes = "new notes", Rating = 4, Tags = "A, B" };

        var changes = ActivityText.Diff(before, after);

        Assert.Equal(["Location", "Rating", "Personal notes", "Tags"], changes.Select(c => c.Field));
        Assert.Equal(("Study", "Attic"), (changes[0].Old, changes[0].New));
        Assert.Equal((null, "4"), (changes[1].Old, changes[1].New));
        Assert.Equal((null, null), (changes[2].Old, changes[2].New));
    }

    [Fact]
    public void A_diff_of_equal_snapshots_is_empty_and_blank_equals_missing()
    {
        var before = new ActivityText.CopySnapshot("Good", null, false, null, false, false, null, null, null, "Unread", null, null, "");

        Assert.Empty(ActivityText.Diff(before, before with { Location = "  ", PersonalNotes = "" }));
    }

    [Fact]
    public void Long_titles_are_cut_in_quoted_names_and_counts_are_pluralised()
    {
        Assert.Equal("'Dune'", ActivityText.Quote("Dune"));
        Assert.Equal(82, ActivityText.Quote(new string('t', 200)).Length);
        Assert.Equal("1 copy", ActivityText.Plural(1, "copy", "copies"));
        Assert.Equal("3 copies", ActivityText.Plural(3, "copy", "copies"));
    }
}
