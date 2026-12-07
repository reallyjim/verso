using Microsoft.Extensions.Time.Testing;
using Verso.Application.Books;
using Verso.Application.Covers;
using Verso.Application.Lookup;
using Verso.Domain.Catalog;
using Verso.Domain.Common;
using Verso.Domain.Libraries;

namespace Verso.Application.Tests;

/// <summary>The lookup flow of docs/SPEC.md 8.1 with fake providers: catalog hit, primary, fallback, failures.</summary>
public sealed class LookupIsbnTests
{
    private const string HobbitIsbn = "9780547928227";

    private readonly FakeEditions _editions = new();
    private readonly FakePeople _people = new();
    private readonly FakeCopies _copies = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly LookupMissCache _misses = new();
    private readonly FakeCoverStorage _covers = new();
    private readonly FakeCoverDownloader _downloads = new();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 7, 12, 0, 0, TimeSpan.Zero));

    private static BookMetadata Complete(EditionSource source = EditionSource.OpenLibrary, string title = "The Hobbit") =>
        new(source, "OL33891995M", title, [new ProviderAuthor("J.R.R. Tolkien", "OL26320A")],
            Publisher: "Mariner Books", PublicationYear: 2012, PageCount: 300, Subjects: ["Fantasy"]);

    private LookupIsbn Lookup(params IBookMetadataProvider[] providers) =>
        new(_editions, _copies, providers, new EditionWriter(_editions, _people),
            new CoverImages(new FakeImageProcessor(), _covers, _downloads), _misses, _unitOfWork, _time);

    private Task<IsbnLookupResult> RunAsync(LookupIsbn lookup, string isbn = HobbitIsbn) =>
        lookup.HandleAsync(new LookupIsbnRequest(isbn), CancellationToken.None);

    [Fact]
    public async Task A_catalog_hit_asks_no_provider_and_counts_owned_copies()
    {
        var edition = Edition.Create(new EditionDetails("The Hobbit"), [new Contribution(Person.Create("J. R. R. Tolkien", _time.GetUtcNow()))],
            _time.GetUtcNow(), Isbn.Parse(HobbitIsbn));
        _editions.Add(edition);
        _copies.Add(Copy.Create(Guid.CreateVersion7(), edition.Id, new CopyDetails(), _time.GetUtcNow()));
        var provider = new FakeProvider(Complete());

        var result = await RunAsync(Lookup(provider), "0-547-92822-X");

        Assert.Equal(LookupOutcome.Found, result.Outcome);
        Assert.True(result.FromCatalog);
        Assert.Equal(edition.Id, result.Edition?.Id);
        Assert.Equal(1, result.OwnedCopies);
        Assert.Equal(0, provider.Calls);
        Assert.Equal(0, _unitOfWork.Saves);
    }

    [Fact]
    public async Task A_complete_primary_result_is_saved_and_the_fallback_is_not_asked()
    {
        var primary = new FakeProvider(Complete());
        var fallback = new FakeProvider(Complete(EditionSource.GoogleBooks));

        var result = await RunAsync(Lookup(primary, fallback));

        Assert.Equal(LookupOutcome.Found, result.Outcome);
        Assert.False(result.FromCatalog);
        Assert.Equal(0, fallback.Calls);
        var saved = Assert.Single(_editions.All);
        Assert.Equal(EditionSource.OpenLibrary, saved.Source);
        Assert.Equal("OL33891995M", saved.SourceKey);
        Assert.Equal(_time.GetUtcNow(), saved.FetchedAt);
        Assert.Equal(["Fantasy"], saved.Subjects);
        Assert.Equal("OL26320A", Assert.Single(_people.All).ProviderKey);
        Assert.Equal(1, _unitOfWork.Saves);
    }

    [Fact]
    public async Task The_fallback_fills_what_the_primary_is_missing()
    {
        var primary = new FakeProvider(new BookMetadata(EditionSource.OpenLibrary, "OL1M", "The Hobbit", [], PageCount: 300));
        var fallback = new FakeProvider(new BookMetadata(EditionSource.GoogleBooks, "g1", "The Hobbit (Google)",
            [new ProviderAuthor("J.R.R. Tolkien")], PageCount: 320, Description: "From Google."));

        var result = await RunAsync(Lookup(primary, fallback));

        var edition = result.Edition!; // Found always carries an edition
        Assert.Equal("The Hobbit", edition.Title);
        Assert.Equal(EditionSource.OpenLibrary, edition.Source);
        Assert.Equal(300, edition.PageCount);
        Assert.Equal("From Google.", edition.Description);
        Assert.Equal("J.R.R. Tolkien", Assert.Single(edition.Authors).Name);
    }

    [Fact]
    public async Task The_fallback_is_used_when_the_primary_is_unavailable()
    {
        var result = await RunAsync(Lookup(new FakeProvider(unavailable: true), new FakeProvider(Complete(EditionSource.GoogleBooks))));

        Assert.Equal(LookupOutcome.Found, result.Outcome);
        Assert.Equal(EditionSource.GoogleBooks, result.Edition?.Source);
    }

    [Fact]
    public async Task Not_found_everywhere_is_remembered_for_24_hours()
    {
        var primary = new FakeProvider();
        var lookup = Lookup(primary);

        Assert.Equal(LookupOutcome.NotFound, (await RunAsync(lookup)).Outcome);
        Assert.Equal(LookupOutcome.NotFound, (await RunAsync(lookup)).Outcome);
        Assert.Equal(1, primary.Calls);

        _time.Advance(TimeSpan.FromHours(24));
        await RunAsync(lookup);
        Assert.Equal(2, primary.Calls);
        Assert.Empty(_editions.All);
    }

    [Fact]
    public async Task Failures_are_reported_as_unavailable_and_not_remembered()
    {
        var primary = new FakeProvider(unavailable: true);
        var lookup = Lookup(primary, new FakeProvider());

        Assert.Equal(LookupOutcome.ProviderUnavailable, (await RunAsync(lookup)).Outcome);
        await RunAsync(lookup);
        Assert.Equal(2, primary.Calls);
    }

    [Fact]
    public async Task Odd_provider_data_is_cleaned_rather_than_rejected()
    {
        var odd = new BookMetadata(EditionSource.OpenLibrary, new string('k', 300), "  " + new string('T', 600) + "  ",
            [new ProviderAuthor("Anon"), new ProviderAuthor("anon"), new ProviderAuthor(" ")],
            PublicationYear: 3000, PageCount: 0);

        var result = await RunAsync(Lookup(new FakeProvider(odd)));

        var edition = result.Edition!; // Found always carries an edition
        Assert.Equal(Edition.TitleMaxLength, edition.Title.Length);
        Assert.Null(edition.PublicationYear);
        Assert.Null(edition.PageCount);
        Assert.Single(edition.Authors);
    }

    [Fact]
    public async Task A_title_without_authors_is_saved_as_author_unknown()
    {
        var result = await RunAsync(Lookup(new FakeProvider(new BookMetadata(EditionSource.OpenLibrary, null, "Beowulf", []))));

        Assert.True(result.Edition?.HasUnknownAuthor);
    }

    [Fact]
    public async Task Provider_authors_reuse_people_by_key_or_by_a_manually_entered_name()
    {
        var now = _time.GetUtcNow();
        var manual = Person.Create("J.R.R. Tolkien", now);
        var otherWithSameName = Person.Create("Christopher Tolkien", now, providerKey: "OL999A");
        _people.All.AddRange([manual, otherWithSameName]);
        var data = Complete() with
        {
            Authors = [new ProviderAuthor("J.R.R. Tolkien", "OL26320A"), new ProviderAuthor("Christopher Tolkien", "OL2A")],
        };

        await RunAsync(Lookup(new FakeProvider(data)));

        var contributors = Assert.Single(_editions.All).Contributors;
        Assert.Same(manual, contributors[0].Person); // a manual person with that name is reused
        Assert.NotSame(otherWithSameName, contributors[1].Person); // a different key is a different person
        Assert.Equal(3, _people.All.Count);
    }

    [Fact]
    public async Task The_cover_is_downloaded_checked_and_stored_under_a_new_id()
    {
        var url = new Uri("https://covers.openlibrary.org/b/isbn/9780547928227-L.jpg?default=false");
        _downloads.Images[url] = "IMG data"u8.ToArray();

        var result = await RunAsync(Lookup(new FakeProvider(Complete() with { CoverUrl = url })));

        var coverId = Assert.IsType<Guid>(result.Edition?.CoverImageId);
        Assert.Equal("JPEG"u8.ToArray(), _covers.Files[coverId]);
        Assert.Equal(coverId, Assert.Single(_editions.All).CoverImageId);
    }

    [Fact]
    public async Task A_missing_or_broken_cover_still_saves_the_book()
    {
        var broken = new Uri("https://covers.openlibrary.org/broken.jpg");
        _downloads.Images[broken] = "<html>"u8.ToArray();

        var missing = await RunAsync(Lookup(new FakeProvider(Complete() with { CoverUrl = new Uri("https://covers.openlibrary.org/none.jpg") })));
        var notAPicture = await RunAsync(Lookup(new FakeProvider(Complete() with { CoverUrl = broken })), "9780441013593");

        Assert.Equal(LookupOutcome.Found, missing.Outcome);
        Assert.Null(missing.Edition?.CoverImageId);
        Assert.Null(notAPicture.Edition?.CoverImageId);
        Assert.Empty(_covers.Files);
    }

    [Fact]
    public async Task A_catalog_hit_downloads_nothing()
    {
        await RunAsync(Lookup(new FakeProvider(Complete() with { CoverUrl = new Uri("https://covers.openlibrary.org/a.jpg") })));
        _downloads.Requested.Clear();

        await RunAsync(Lookup(new FakeProvider(Complete())));

        Assert.Empty(_downloads.Requested);
    }

    [Fact]
    public async Task An_invalid_isbn_is_rejected_before_anything_else()
    {
        var provider = new FakeProvider(Complete());

        var error = await Assert.ThrowsAsync<DomainRuleException>(() => RunAsync(Lookup(provider), "9780547928228"));

        Assert.Equal("isbn", error.Field);
        Assert.Equal(0, provider.Calls);
    }
}
