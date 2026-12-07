using Verso.Domain.Common;

namespace Verso.Domain.Tests;

public class IsbnTests
{
    [Theory]
    [InlineData("9780261102217")]
    [InlineData("978-0-261-10221-7")]
    [InlineData(" 978 0 261 10221 7 ")]
    public void Parses_isbn13_with_or_without_separators(string input)
    {
        var isbn = Isbn.Parse(input);

        Assert.Equal("9780261102217", isbn.Isbn13);
        Assert.Equal("0261102214", isbn.Isbn10);
    }

    [Theory]
    [InlineData("0261102214", "9780261102217")]
    [InlineData("0-261-10221-4", "9780261102217")]
    [InlineData("080442957X", "9780804429573")] // X check digit
    [InlineData("080442957x", "9780804429573")] // lower-case x is accepted
    public void Converts_isbn10_to_isbn13(string input, string expected)
    {
        Assert.Equal(expected, Isbn.Parse(input).Isbn13);
    }

    [Fact]
    public void Isbn10_form_keeps_an_X_check_digit()
    {
        Assert.Equal("080442957X", Isbn.Parse("9780804429573").Isbn10);
    }

    [Fact]
    public void A_979_isbn_has_no_isbn10_form()
    {
        var isbn = Isbn.Parse("979-10-90636-07-1");

        Assert.Equal("9791090636071", isbn.Isbn13);
        Assert.Null(isbn.Isbn10);
    }

    [Theory]
    [InlineData("9780261102218")] // wrong check digit
    [InlineData("0261102215")] // wrong check digit
    [InlineData("97802611022")] // too short
    [InlineData("97802611022171")] // too long
    [InlineData("9770261102217")] // not a book prefix (977 is for periodicals)
    [InlineData("02611022X4")] // X only allowed as the last character
    [InlineData("abcdefghij")]
    [InlineData("")]
    [InlineData(null)]
    public void Rejects_invalid_input(string? input)
    {
        Assert.False(Isbn.TryParse(input, out _));
        var ex = Assert.Throws<DomainRuleException>(() => Isbn.Parse(input));
        Assert.Equal("isbn", ex.Field);
    }

    [Fact]
    public void Isbns_are_equal_by_their_isbn13_form()
    {
        Assert.Equal(Isbn.Parse("0261102214"), Isbn.Parse("978-0-261-10221-7"));
    }
}
