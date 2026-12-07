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
}
