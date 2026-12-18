using Verso.Application.Attention;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Application.Tests;

/// <summary>The possible-duplicates rule (docs/SPEC.md 12.7) without a database.</summary>
public class DuplicateDetectionTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static int counter;

    private static DuplicateCandidate Copy(
        string title = "dune", string author = "herbert", bool hasIsbn = false, BookFormat? format = BookFormat.Paperback, Guid? edition = null) =>
        new(Guid.CreateVersion7(), edition ?? Guid.NewGuid(), hasIsbn, title, author, format, title, author, author, 1965, Start.AddMinutes(counter++));

    private static IReadOnlySet<(Guid A, Guid B)> Dismissed(params DuplicateCandidate[][] pairs) =>
        pairs.Select(p => DuplicateDismissal.Order(p[0].CopyId, p[1].CopyId)).ToHashSet();

    [Fact]
    public void Two_copies_of_one_edition_match_even_with_an_isbn()
    {
        var edition = Guid.NewGuid();
        var groups = DuplicateDetection.Groups([Copy(hasIsbn: true, edition: edition), Copy(hasIsbn: true, edition: edition)]);

        Assert.Single(groups);
    }

    [Fact]
    public void Two_editions_with_isbns_never_match()
    {
        Assert.Empty(DuplicateDetection.Groups([Copy(hasIsbn: true), Copy(hasIsbn: true)]));
    }

    [Fact]
    public void One_edition_without_an_isbn_is_enough_when_title_author_and_format_agree()
    {
        Assert.Single(DuplicateDetection.Groups([Copy(hasIsbn: true), Copy(hasIsbn: false)]));
        Assert.Single(DuplicateDetection.Groups([Copy(), Copy()]));
    }

    [Fact]
    public void A_different_title_author_or_format_does_not_match_and_a_missing_format_matches_only_a_missing_one()
    {
        Assert.Empty(DuplicateDetection.Groups([Copy(), Copy(title: "emma")]));
        Assert.Empty(DuplicateDetection.Groups([Copy(), Copy(author: "austen")]));
        Assert.Empty(DuplicateDetection.Groups([Copy(), Copy(format: BookFormat.Hardcover)]));
        Assert.Empty(DuplicateDetection.Groups([Copy(), Copy(format: null)]));
        Assert.Single(DuplicateDetection.Groups([Copy(format: null), Copy(format: null)]));
    }

    [Fact]
    public void A_group_links_copies_through_each_other()
    {
        // The ISBN edition matches both no-ISBN records, which also match each other: one group of three.
        var groups = DuplicateDetection.Groups([Copy(hasIsbn: true), Copy(), Copy()]);

        Assert.Equal(3, Assert.Single(groups).Count);
    }

    [Fact]
    public void A_group_stays_while_any_pair_is_unreviewed_and_goes_when_every_pair_is_reviewed()
    {
        var a = Copy();
        var b = Copy();
        var c = Copy();

        Assert.Single(DuplicateDetection.Groups([a, b, c], Dismissed([a, b])));
        Assert.Single(DuplicateDetection.Groups([a, b, c], Dismissed([a, b], [a, c])));
        Assert.Empty(DuplicateDetection.Groups([a, b, c], Dismissed([a, b], [a, c], [b, c])));
    }

    [Fact]
    public void A_new_copy_brings_a_reviewed_pair_back_with_every_copy_listed()
    {
        var a = Copy();
        var b = Copy();
        var c = Copy();

        var group = Assert.Single(DuplicateDetection.Groups([a, b, c], Dismissed([a, b])));

        Assert.Equal([a.CopyId, b.CopyId, c.CopyId], group.Select(x => x.CopyId));
    }

    [Fact]
    public void Pairs_lists_every_pair_with_the_smaller_id_first()
    {
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToList();

        var pairs = DuplicateDetection.Pairs(ids);

        Assert.Equal(6, pairs.Count);
        Assert.All(pairs, p => Assert.True(p.A.CompareTo(p.B) < 0));
        Assert.Equal(6, pairs.Distinct().Count());
    }
}
