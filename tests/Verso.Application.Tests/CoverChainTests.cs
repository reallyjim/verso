using Microsoft.Extensions.Time.Testing;
using Verso.Application.Books;
using Verso.Application.Covers;
using Verso.Domain.Catalog;
using Verso.Domain.Common;

namespace Verso.Application.Tests;

/// <summary>The cover chain of docs/SPEC.md 10 with fake sources: order, validation, outcomes, retrying.</summary>
public sealed class CoverChainTests
{
    private static readonly byte[] Picture = "IMG picture"u8.ToArray();
    private static readonly byte[] NotAPicture = "<html>"u8.ToArray(); // also what a too-small picture looks like to the fake

    private readonly FakeEditions _editions = new();
    private readonly FakeCoverStorage _storage = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeCoverQueue _queue = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));

    private static readonly CoverQuery AnyQuery = new("9780547928227", null, "OL1M", [1], "OL1W", "eng", BookFormat.Paperback);

    private Edition NewEdition(string? isbn = "9780547928227", EditionSource source = EditionSource.OpenLibrary, string? sourceKey = "OL1M")
    {
        var edition = Edition.Create(new EditionDetails("The Hobbit"), [new Contribution(Person.Create("J. R. R. Tolkien", _time.GetUtcNow()))],
            _time.GetUtcNow(), isbn is null ? null : Isbn.Parse(isbn), source: source, sourceKey: sourceKey);
        _editions.Add(edition);
        return edition;
    }

    private static CoverResolver Chain(params ICoverProvider[] providers) => new(providers, new FakeImageProcessor());

    private ResolveEditionCover Resolve(CoverResolver resolver, ICoverRecordSource? records = null) =>
        new(_editions, records ?? new FakeCoverRecords(new CoverRecord([12003329], "OL27482W")), resolver, _storage, _unitOfWork, _time);

    [Fact]
    public async Task Steps_run_in_order_and_the_first_valid_picture_wins()
    {
        var first = new FakeCoverProvider(CoverSource.OpenLibraryCoverId);
        var second = new FakeCoverProvider(CoverSource.OpenLibraryOlid, Picture);
        var third = new FakeCoverProvider(CoverSource.OpenLibraryIsbn, Picture);

        var result = await Chain(first, second, third).ResolveAsync(AnyQuery, null, CancellationToken.None);

        Assert.Equal(CoverResolutionOutcome.Found, result.Outcome);
        Assert.Equal(CoverSource.OpenLibraryOlid, result.Source);
        Assert.Equal("JPEG"u8.ToArray(), result.Jpeg);
        Assert.Equal([1, 1, 0], [first.Calls, second.Calls, third.Calls]);
    }

    [Fact]
    public async Task A_picture_that_is_not_valid_counts_as_a_miss_and_the_next_step_is_tried()
    {
        var tooSmall = new FakeCoverProvider(CoverSource.OpenLibraryCoverId, NotAPicture);
        var good = new FakeCoverProvider(CoverSource.OpenLibraryIsbn, Picture);

        var result = await Chain(tooSmall, good).ResolveAsync(AnyQuery, null, CancellationToken.None);

        Assert.Equal(CoverSource.OpenLibraryIsbn, result.Source);
    }

    [Fact]
    public async Task No_step_having_a_cover_is_not_found_but_an_unreachable_step_makes_it_unavailable()
    {
        var missed = await Chain(new FakeCoverProvider(CoverSource.OpenLibraryCoverId)).ResolveAsync(AnyQuery, null, CancellationToken.None);
        var down = await Chain(new FakeCoverProvider(CoverSource.OpenLibraryCoverId, unavailable: true), new FakeCoverProvider(CoverSource.GoogleBooks))
            .ResolveAsync(AnyQuery, null, CancellationToken.None);
        var downButFound = await Chain(new FakeCoverProvider(CoverSource.OpenLibraryCoverId, unavailable: true), new FakeCoverProvider(CoverSource.GoogleBooks, Picture))
            .ResolveAsync(AnyQuery, null, CancellationToken.None);

        Assert.Equal(CoverResolutionOutcome.NotFound, missed.Outcome);
        Assert.Equal(CoverResolutionOutcome.Unavailable, down.Outcome);
        Assert.Equal(CoverResolutionOutcome.Found, downButFound.Outcome);
    }

    [Fact]
    public async Task An_existing_cover_is_only_replaced_by_a_step_ranked_before_its_own()
    {
        var olid = new FakeCoverProvider(CoverSource.OpenLibraryOlid, Picture);
        var google = new FakeCoverProvider(CoverSource.GoogleBooks, Picture);
        var other = new FakeCoverProvider(CoverSource.OtherEdition, Picture);
        var chain = Chain(olid, google, other);

        var better = await chain.ResolveAsync(AnyQuery, CoverSource.OtherEdition, CancellationToken.None);
        var nothingBetter = await Chain(new FakeCoverProvider(CoverSource.OpenLibraryOlid), other).ResolveAsync(AnyQuery, CoverSource.OtherEdition, CancellationToken.None);

        Assert.Equal(CoverSource.OpenLibraryOlid, better.Source);
        Assert.Equal(CoverResolutionOutcome.NotFound, nothingBetter.Outcome);
        Assert.Equal(0, other.Calls); // ranked at or after the current cover, so never asked
        Assert.Equal(0, google.Calls);
    }

    [Fact]
    public async Task A_found_cover_is_stored_under_a_new_id_and_the_edition_is_found()
    {
        var edition = NewEdition();
        var providers = new FakeCoverProvider(CoverSource.OpenLibraryOlid, Picture);

        await Resolve(Chain(providers)).HandleAsync(edition.Id, CancellationToken.None);

        Assert.Equal(CoverStatus.Found, edition.CoverStatus);
        Assert.Equal(CoverSource.OpenLibraryOlid, edition.CoverSource);
        Assert.Equal(_time.GetUtcNow(), edition.CoverCheckedAt);
        Assert.Equal("JPEG"u8.ToArray(), _storage.Files[edition.CoverImageId!.Value]);
    }

    [Fact]
    public async Task The_query_carries_the_record_s_cover_ids_work_and_the_editions_language_and_format()
    {
        var edition = NewEdition();
        var provider = new FakeCoverProvider(CoverSource.OpenLibraryCoverId);

        await Resolve(Chain(provider)).HandleAsync(edition.Id, CancellationToken.None);

        var query = provider.LastQuery!;
        Assert.Equal(("9780547928227", "OL1M", "OL27482W"), (query.Isbn13, query.Olid, query.WorkKey));
        Assert.Equal([12003329L], query.CoverIds);
    }

    [Fact]
    public async Task Every_step_missing_marks_the_edition_not_found_and_checked()
    {
        var edition = NewEdition();

        await Resolve(Chain(new FakeCoverProvider(CoverSource.OpenLibraryCoverId))).HandleAsync(edition.Id, CancellationToken.None);

        Assert.Equal(CoverStatus.NotFound, edition.CoverStatus);
        Assert.Null(edition.CoverImageId);
        Assert.Equal(_time.GetUtcNow(), edition.CoverCheckedAt);
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task An_outage_leaves_the_edition_pending_so_it_is_tried_again_later()
    {
        var edition = NewEdition();

        await Resolve(Chain(new FakeCoverProvider(CoverSource.OpenLibraryCoverId, unavailable: true))).HandleAsync(edition.Id, CancellationToken.None);
        await Resolve(Chain(new FakeCoverProvider(CoverSource.OpenLibraryCoverId)), new FakeCoverRecords(unavailable: true))
            .HandleAsync(edition.Id, CancellationToken.None);

        Assert.Equal(CoverStatus.Pending, edition.CoverStatus);
        Assert.Null(edition.CoverCheckedAt);
    }

    [Fact]
    public async Task A_cover_from_another_edition_is_flagged_and_a_refresh_replaces_it_with_a_better_one()
    {
        var edition = NewEdition();
        await Resolve(Chain(new FakeCoverProvider(CoverSource.OtherEdition, Picture))).HandleAsync(edition.Id, CancellationToken.None);
        var old = edition.CoverImageId!.Value;
        Assert.Equal(CoverSource.OtherEdition, edition.CoverSource);

        // A refresh finding nothing better keeps the current cover.
        edition.RequestCoverLookup();
        await Resolve(Chain(new FakeCoverProvider(CoverSource.OpenLibraryCoverId), new FakeCoverProvider(CoverSource.OtherEdition, Picture)))
            .HandleAsync(edition.Id, CancellationToken.None);
        Assert.Equal((CoverStatus.Found, old), (edition.CoverStatus, edition.CoverImageId!.Value));

        // A refresh finding a better one replaces it, and the old file is removed.
        edition.RequestCoverLookup();
        await Resolve(Chain(new FakeCoverProvider(CoverSource.OpenLibraryCoverId, Picture), new FakeCoverProvider(CoverSource.OtherEdition)))
            .HandleAsync(edition.Id, CancellationToken.None);
        Assert.Equal(CoverSource.OpenLibraryCoverId, edition.CoverSource);
        Assert.NotEqual(old, edition.CoverImageId);
        Assert.DoesNotContain(old, _storage.Files.Keys);
    }

    [Fact]
    public async Task An_edition_that_is_not_pending_is_left_alone()
    {
        var edition = NewEdition();
        edition.FinishCoverLookup(_time.GetUtcNow());
        var provider = new FakeCoverProvider(CoverSource.OpenLibraryCoverId, Picture);

        await Resolve(Chain(provider)).HandleAsync(edition.Id, CancellationToken.None);

        Assert.Equal(0, provider.Calls);
    }

    [Fact]
    public void A_manual_edition_without_an_isbn_skips_the_chain_and_is_not_found()
    {
        var manual = NewEdition(isbn: null, source: EditionSource.Manual, sourceKey: null);
        var withIsbn = NewEdition(isbn: "9780441013593", source: EditionSource.Manual, sourceKey: null);

        Assert.Equal((CoverStatus.NotFound, _time.GetUtcNow()), (manual.CoverStatus, manual.CoverCheckedAt));
        Assert.Equal(CoverStatus.Pending, withIsbn.CoverStatus);
    }

    [Fact]
    public async Task Pending_editions_are_queued_again_on_startup()
    {
        var pending = NewEdition();
        var done = NewEdition("9780441013593");
        done.FinishCoverLookup(_time.GetUtcNow());

        var count = await new RequeuePendingCovers(_editions, _queue).HandleAsync(CancellationToken.None);

        Assert.Equal(1, count);
        Assert.Equal([pending.Id], _queue.Queued);
    }

    [Fact]
    public async Task Find_missing_queues_what_is_pending_or_was_not_found_over_7_days_ago_but_never_a_cover()
    {
        var pending = NewEdition("9780441013593");
        var oldMiss = NewEdition("9780547928227");
        oldMiss.FinishCoverLookup(_time.GetUtcNow() - TimeSpan.FromDays(8));
        var recentMiss = NewEdition("9780140328721");
        recentMiss.FinishCoverLookup(_time.GetUtcNow() - TimeSpan.FromDays(6));
        var covered = NewEdition("9780345339683");
        covered.SetCover(Guid.NewGuid(), CoverSource.OpenLibraryIsbn, _time.GetUtcNow() - TimeSpan.FromDays(30));
        foreach (var edition in new[] { pending, oldMiss, recentMiss, covered })
        {
            _editions.InLibrary.Add(edition.Id);
        }

        var result = await new FindMissingCovers(_editions, _queue, _unitOfWork, _time).HandleAsync(CancellationToken.None);

        Assert.Equal(2, result.Queued);
        Assert.Equivalent(new[] { pending.Id, oldMiss.Id }, _queue.Queued);
        Assert.Equal(CoverStatus.Pending, oldMiss.CoverStatus);
        Assert.Equal(CoverStatus.NotFound, recentMiss.CoverStatus);
        Assert.Equal(CoverStatus.Found, covered.CoverStatus);
    }
}
