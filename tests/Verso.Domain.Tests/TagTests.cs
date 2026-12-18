using Verso.Domain.Common;
using Verso.Domain.Libraries;

namespace Verso.Domain.Tests;

public class TagTests
{
    [Fact]
    public void Tag_names_are_trimmed_and_normalized_for_uniqueness()
    {
        var tag = Tag.Create(Guid.CreateVersion7(), "  Science   Fiction ", TestData.Now);

        Assert.Equal("Science Fiction", tag.Name);
        Assert.Equal("science fiction", tag.NormalizedName);
        Assert.Equal(Tag.NormalizeName("SCIENCE fiction"), tag.NormalizedName);
    }

    [Fact]
    public void Tag_names_are_required_and_limited_in_length()
    {
        Assert.Throws<DomainRuleException>(() => Tag.Create(Guid.CreateVersion7(), "  ", TestData.Now));
        Assert.Throws<DomainRuleException>(() => Tag.Create(Guid.CreateVersion7(), new string('x', 51), TestData.Now));
    }

    [Fact]
    public void Renaming_changes_the_name_and_the_normalized_name_and_reports_a_change()
    {
        var tag = Tag.Create(Guid.CreateVersion7(), "scifi", TestData.Now);

        Assert.True(tag.Rename("  Science   Fiction "));

        Assert.Equal("Science Fiction", tag.Name);
        Assert.Equal("science fiction", tag.NormalizedName);
    }

    [Fact]
    public void Renaming_to_the_same_name_changes_nothing_but_a_new_case_is_a_change_that_keeps_the_normalized_name()
    {
        var tag = Tag.Create(Guid.CreateVersion7(), "sci-fi", TestData.Now);

        Assert.False(tag.Rename(" sci-fi "));
        Assert.True(tag.Rename("Sci-Fi"));

        Assert.Equal("Sci-Fi", tag.Name);
        Assert.Equal("sci-fi", tag.NormalizedName);
    }

    [Fact]
    public void A_new_name_is_required_and_limited_in_length_and_the_old_name_stays()
    {
        var tag = Tag.Create(Guid.CreateVersion7(), "sci-fi", TestData.Now);

        Assert.Throws<DomainRuleException>(() => tag.Rename("  "));
        Assert.Throws<DomainRuleException>(() => tag.Rename(new string('x', 51)));
        Assert.Equal("sci-fi", tag.Name);
    }
}
