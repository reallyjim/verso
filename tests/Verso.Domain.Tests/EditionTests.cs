using Verso.Domain.Catalog;
using Verso.Domain.Common;

namespace Verso.Domain.Tests;

public class EditionTests
{
    private static readonly Person Tolkien = Person.Create("J. R. R. Tolkien", TestData.Now);
    private static readonly Person Lee = Person.Create("Alan Lee", TestData.Now);

    private static Edition Create(EditionDetails details, IReadOnlyList<Contribution>? contributors = null, bool unknownAuthor = false) =>
        Edition.Create(details, contributors ?? [new Contribution(Tolkien)], TestData.Now, hasUnknownAuthor: unknownAuthor);

    [Fact]
    public void Creates_a_manual_edition_with_trimmed_fields()
    {
        var edition = Create(new EditionDetails("  The Hobbit  ", Subtitle: "  ", Publisher: " HarperCollins "));

        Assert.Equal("The Hobbit", edition.Title);
        Assert.Null(edition.Subtitle);
        Assert.Equal("HarperCollins", edition.Publisher);
        Assert.Equal(EditionSource.Manual, edition.Source);
        Assert.Null(edition.FetchedAt);
        Assert.Equal(TestData.Now, edition.CreatedAt);
        Assert.NotEqual(Guid.Empty, edition.Id);
    }

    [Fact]
    public void A_provider_edition_records_when_it_was_fetched()
    {
        var edition = Edition.Create(new EditionDetails("The Hobbit"), [new Contribution(Tolkien)], TestData.Now,
            Isbn.Parse("9780261102217"), source: EditionSource.OpenLibrary, sourceKey: "OL7353617M",
            subjects: ["Fantasy", " fantasy ", "", "Dragons"]);

        Assert.Equal(TestData.Now, edition.FetchedAt);
        Assert.Equal("9780261102217", edition.Isbn13);
        Assert.Equal("0261102214", edition.Isbn10);
        Assert.Equal(["Fantasy", "Dragons"], edition.Subjects);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Title_is_required(string title)
    {
        var ex = Assert.Throws<DomainRuleException>(() => Create(new EditionDetails(title)));
        Assert.Equal("title", ex.Field);
    }

    [Fact]
    public void At_least_one_contributor_is_required_unless_the_author_is_unknown()
    {
        var ex = Assert.Throws<DomainRuleException>(() => Create(new EditionDetails("Beowulf"), []));
        Assert.Equal("authors", ex.Field);

        var anonymous = Create(new EditionDetails("Beowulf"), [], unknownAuthor: true);
        Assert.True(anonymous.HasUnknownAuthor);
        Assert.Empty(anonymous.Contributors);
        Assert.Equal("", anonymous.AuthorNames);
        Assert.Null(anonymous.PrimaryAuthorSortName);
    }

    [Fact]
    public void Unknown_author_and_listed_contributors_are_mutually_exclusive()
    {
        Assert.Throws<DomainRuleException>(() => Create(new EditionDetails("Beowulf"), [new Contribution(Tolkien)], unknownAuthor: true));
    }

    [Fact]
    public void Contributors_keep_their_order_and_feed_the_search_and_sort_columns()
    {
        var edition = Create(new EditionDetails("The Hobbit"),
            [new Contribution(Tolkien), new Contribution(Lee, ContributorRole.Illustrator)]);

        Assert.Equal([0, 1], edition.Contributors.Select(c => c.Position));
        Assert.Equal(ContributorRole.Illustrator, edition.Contributors[1].Role);
        Assert.Equal("J. R. R. Tolkien, Alan Lee", edition.AuthorNames);
        Assert.Equal("Tolkien, J. R. R.", edition.PrimaryAuthorSortName);
    }

    [Fact]
    public void The_same_person_cannot_be_listed_twice_in_the_same_role()
    {
        Assert.Throws<DomainRuleException>(() => Create(new EditionDetails("The Hobbit"),
            [new Contribution(Tolkien), new Contribution(Tolkien)]));
    }

    [Theory]
    [InlineData(999)]
    [InlineData(2029)] // TestData.Now is in 2026, so the latest allowed year is 2028
    public void Publication_year_must_be_between_1000_and_two_years_ahead(int year)
    {
        var ex = Assert.Throws<DomainRuleException>(() => Create(new EditionDetails("X", PublicationYear: year)));
        Assert.Equal("publicationYear", ex.Field);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(2028)]
    public void Publication_year_bounds_are_inclusive(int year)
    {
        Assert.Equal(year, Create(new EditionDetails("X", PublicationYear: year)).PublicationYear);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100_001)]
    public void Page_count_must_be_positive_and_plausible(int pages)
    {
        var ex = Assert.Throws<DomainRuleException>(() => Create(new EditionDetails("X", PageCount: pages)));
        Assert.Equal("pageCount", ex.Field);
    }

    [Fact]
    public void Update_replaces_fields_and_contributors()
    {
        var edition = Create(new EditionDetails("The Hobit"));
        var later = TestData.Now.AddDays(1);

        edition.Update(new EditionDetails("The Hobbit", PageCount: 310), [new Contribution(Lee, ContributorRole.Illustrator)], later);

        Assert.Equal("The Hobbit", edition.Title);
        Assert.Equal(310, edition.PageCount);
        Assert.Single(edition.Contributors);
        Assert.Equal("Alan Lee", edition.AuthorNames);
        Assert.Equal(later, edition.UpdatedAt);
    }

    [Fact]
    public void An_edition_with_an_isbn_or_a_provider_record_starts_with_its_cover_pending()
    {
        var withIsbn = Edition.Create(new EditionDetails("X"), [new Contribution(Tolkien)], TestData.Now, Isbn.Parse("9780547928227"));
        var fromProvider = Edition.Create(new EditionDetails("X"), [new Contribution(Tolkien)], TestData.Now,
            source: EditionSource.OpenLibrary, sourceKey: "OL1M");

        Assert.Equal(CoverStatus.Pending, withIsbn.CoverStatus);
        Assert.Equal(CoverStatus.Pending, fromProvider.CoverStatus);
        Assert.Null(withIsbn.CoverCheckedAt);
    }

    [Fact]
    public void A_manual_edition_without_an_isbn_has_nothing_to_look_up_so_its_cover_is_not_found()
    {
        var edition = Create(new EditionDetails("X"));

        Assert.False(edition.CanLookUpCover);
        Assert.Equal((CoverStatus.NotFound, TestData.Now), (edition.CoverStatus, edition.CoverCheckedAt));
    }

    [Fact]
    public void Finding_a_cover_sets_status_source_and_check_time_and_finishing_without_one_keeps_it()
    {
        var edition = Edition.Create(new EditionDetails("X"), [new Contribution(Tolkien)], TestData.Now, Isbn.Parse("9780547928227"));
        var id = Guid.NewGuid();
        var later = TestData.Now.AddDays(1);

        edition.SetCover(id, CoverSource.OtherEdition, later);
        edition.RequestCoverLookup();
        Assert.Equal((CoverStatus.Pending, id), (edition.CoverStatus, edition.CoverImageId!.Value)); // refreshing keeps the cover shown

        edition.FinishCoverLookup(later.AddDays(1));

        Assert.Equal((CoverStatus.Found, id, CoverSource.OtherEdition), (edition.CoverStatus, edition.CoverImageId!.Value, edition.CoverSource));
        Assert.Equal(later.AddDays(1), edition.CoverCheckedAt);
    }

    [Fact]
    public void The_version_counts_edits_of_the_data_but_not_cover_changes()
    {
        var edition = Edition.Create(new EditionDetails("X"), [new Contribution(Tolkien)], TestData.Now, Isbn.Parse("9780547928227"));
        var created = edition.Version;

        edition.SetCover(Guid.NewGuid(), CoverSource.OpenLibraryIsbn, TestData.Now);
        edition.RequestCoverLookup();
        edition.FinishCoverLookup(TestData.Now);
        Assert.Equal(created, edition.Version); // the cover worker must not make a user's loaded form stale

        edition.Update(new EditionDetails("Y"), [new Contribution(Tolkien)], TestData.Now);
        Assert.Equal(created + 1, edition.Version);
    }
}
