using Verso.Domain.Catalog;

namespace Verso.Domain.Tests;

public class PersonTests
{
    [Theory]
    [InlineData("J. R. R. Tolkien", "Tolkien, J. R. R.")]
    [InlineData("Ursula K. Le Guin", "Guin, Ursula K. Le")] // a best guess; providers or users can supply the real one
    [InlineData("Tolkien, J. R. R.", "Tolkien, J. R. R.")]
    [InlineData("Homer", "Homer")]
    public void Derives_a_sort_name(string name, string expected)
    {
        Assert.Equal(expected, Person.DeriveSortName(name));
    }

    [Fact]
    public void An_explicit_sort_name_wins()
    {
        var person = Person.Create("Ursula K. Le Guin", TestData.Now, sortName: "Le Guin, Ursula K.");

        Assert.Equal("Le Guin, Ursula K.", person.SortName);
    }

    [Fact]
    public void Normalized_name_ignores_case_and_extra_spaces()
    {
        var person = Person.Create("  J. R. R.   Tolkien ", TestData.Now, providerKey: " OL26320A ");

        Assert.Equal("J. R. R.   Tolkien", person.Name);
        Assert.Equal("j. r. r. tolkien", person.NormalizedName);
        Assert.Equal("OL26320A", person.ProviderKey);
    }
}
