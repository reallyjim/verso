using Verso.Application.Books;
using Verso.Application.Common;

namespace Verso.Application.Tests;

/// <summary>How the search box text and the list query are read before they reach the database (docs/SPEC.md 9).</summary>
public sealed class CopySearchTests
{
    [Theory]
    [InlineData("  The HOBBIT ", new[] { "the", "hobbit" })]
    [InlineData("Ender's Game", new[] { "ender", "s", "game" })]
    [InlineData("hobbit:* & !'%_\\ hobbit", new[] { "hobbit" })] // query syntax and LIKE wildcards are dropped; repeats too
    [InlineData("Šťastný dům", new[] { "šťastný", "dům" })] // letters from any language
    public void Search_text_becomes_lower_case_words_of_letters_and_digits(string input, string[] terms)
    {
        Assert.Equal(terms, SearchText.Parse(input)?.Terms);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  -!?  ")]
    public void Text_without_words_is_no_search(string? input)
    {
        Assert.Null(SearchText.Parse(input));
    }

    [Fact]
    public void At_most_eight_words_are_searched()
    {
        Assert.Equal(SearchText.MaxTerms, SearchText.Parse("a b c d e f g h i j k")?.Terms.Count);
    }

    [Theory]
    [InlineData("978-0-547", "9780547", null)]
    [InlineData("9780547928227", "9780547928227", "9780547928227")]
    [InlineData("0-547-92822-x", "054792822X", "9780547928227")] // ISBN-10 becomes ISBN-13 for the exact match
    [InlineData("978", null, null)] // too short to be worth matching as an ISBN
    [InlineData("1984", "1984", null)] // could be an ISBN start or a title; both are searched
    [InlineData("97805479282271", null, null)] // too long
    [InlineData("X123", null, null)] // X only at the end
    [InlineData("dune 1965", null, null)]
    public void Isbn_like_text_is_recognized(string input, string? prefix, string? isbn13)
    {
        var search = SearchText.Parse(input);

        Assert.Equal(prefix, search?.IsbnPrefix);
        Assert.Equal(isbn13, search?.Isbn13);
    }

    [Fact]
    public void Without_a_search_the_default_is_newest_first_and_relevance_falls_back_to_it()
    {
        Assert.Equal(new CopyOrder(CopySort.DateAdded, SortDirection.Desc), ListCopies.Validate(new CopyListQuery()).Order);
        Assert.Equal(new CopyOrder(CopySort.DateAdded, SortDirection.Desc), ListCopies.Validate(new CopyListQuery(Sort: CopySort.Relevance)).Order);
        Assert.Equal(new CopyOrder(CopySort.DateAdded, SortDirection.Desc), ListCopies.Validate(new CopyListQuery(Q: " ? ")).Order);
    }

    [Fact]
    public void A_search_defaults_to_best_match_first_and_text_sorts_default_to_a_to_z()
    {
        Assert.Equal(CopySort.Relevance, ListCopies.Validate(new CopyListQuery(Q: "dune")).Order.Sort);
        Assert.Equal(new CopyOrder(CopySort.Title, SortDirection.Asc), ListCopies.Validate(new CopyListQuery(Q: "dune", Sort: CopySort.Title)).Order);
        Assert.Equal(new CopyOrder(CopySort.Author, SortDirection.Asc), ListCopies.Validate(new CopyListQuery(Sort: CopySort.Author)).Order);
        Assert.Equal(new CopyOrder(CopySort.PageCount, SortDirection.Desc), ListCopies.Validate(new CopyListQuery(Sort: CopySort.PageCount)).Order);
        Assert.Equal(SortDirection.Asc, ListCopies.Validate(new CopyListQuery(Sort: CopySort.PageCount, Dir: SortDirection.Asc)).Order.Direction);
    }

    [Fact]
    public void Names_are_normalized_and_blank_values_ignored()
    {
        var (filter, _) = ListCopies.Validate(new CopyListQuery(Author: "  J. R. R.   TOLKIEN ", Tag: "Science  Fiction", Location: " Study ", Q: " "));

        Assert.Equal("j. r. r. tolkien", filter.Author);
        Assert.Equal("science fiction", filter.Tag);
        Assert.Equal("Study", filter.Location);
        Assert.Null(filter.Search);
        Assert.Null(ListCopies.Validate(new CopyListQuery(Author: " ", Tag: "", Location: "  ")).Filter.Author);
    }

    [Fact]
    public void Inverted_ranges_and_overlong_searches_are_refused_together()
    {
        var error = Assert.Throws<ValidationFailedException>(() => ListCopies.Validate(new CopyListQuery(
            Q: new string('a', 201), YearFrom: 2000, YearTo: 1999,
            AcquiredFrom: new DateOnly(2024, 1, 2), AcquiredTo: new DateOnly(2024, 1, 1))));

        Assert.Equal(["acquiredTo", "q", "yearTo"], error.Errors.Keys.Order());
    }
}
