using Verso.Domain.Common;
using Verso.Domain.Libraries;

namespace Verso.Domain.Tests;

public class LibraryTests
{
    private static Library NewLibrary() => Library.Create("Home", Guid.NewGuid(), DateTimeOffset.UnixEpoch);

    [Fact]
    public void Renaming_trims_the_name_and_reports_a_change()
    {
        var library = NewLibrary();

        Assert.True(library.Rename("  Family "));

        Assert.Equal("Family", library.Name);
    }

    [Fact]
    public void Renaming_to_the_same_name_reports_no_change_but_a_different_case_is_a_change()
    {
        var library = NewLibrary();

        Assert.False(library.Rename(" Home "));
        Assert.True(library.Rename("HOME"));
        Assert.Equal("HOME", library.Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_blank_name_is_refused_and_the_old_name_stays(string name)
    {
        var library = NewLibrary();

        Assert.Throws<DomainRuleException>(() => library.Rename(name));
        Assert.Equal("Home", library.Name);
    }

    [Fact]
    public void A_name_over_the_limit_is_refused()
    {
        Assert.Throws<DomainRuleException>(() => NewLibrary().Rename(new string('x', Library.NameMaxLength + 1)));
    }
}
