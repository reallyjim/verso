using System.Diagnostics.CodeAnalysis;

namespace Verso.Domain.Common;

/// <summary>
/// A validated ISBN. Accepts ISBN-10 or ISBN-13 with or without hyphens and spaces, checks the check digit,
/// and always exposes the ISBN-13 form. <see cref="Isbn10"/> is null for 979-prefixed ISBNs, which have
/// no ISBN-10 equivalent. Two Isbn values are equal when their ISBN-13 forms are equal.
/// </summary>
public sealed record Isbn
{
    private Isbn(string isbn13) => Isbn13 = isbn13;

    public string Isbn13 { get; }

    public string? Isbn10 => Isbn13.StartsWith("978", StringComparison.Ordinal) ? ToIsbn10(Isbn13) : null;

    public static Isbn Parse(string? input) =>
        TryParse(input, out var isbn)
            ? isbn
            : throw new DomainRuleException("isbn", "This is not a valid ISBN-10 or ISBN-13.");

    public static bool TryParse(string? input, [NotNullWhen(true)] out Isbn? isbn)
    {
        isbn = null;
        if (input is null)
        {
            return false;
        }

        var normalized = string.Concat(input.Where(c => c is not ('-' or ' '))).ToUpperInvariant();

        if (normalized.Length == 13 && normalized.All(char.IsAsciiDigit)
            && normalized[..3] is "978" or "979"
            && Isbn13CheckDigit(normalized) == normalized[12])
        {
            isbn = new Isbn(normalized);
            return true;
        }

        if (normalized.Length == 10 && normalized[..9].All(char.IsAsciiDigit)
            && (char.IsAsciiDigit(normalized[9]) || normalized[9] == 'X')
            && Isbn10CheckDigit(normalized) == normalized[9])
        {
            var withoutCheck = "978" + normalized[..9];
            isbn = new Isbn(withoutCheck + Isbn13CheckDigit(withoutCheck));
            return true;
        }

        return false;
    }

    public override string ToString() => Isbn13;

    // ISBN-13: weights alternate 1, 3 over the first 12 digits.
    private static char Isbn13CheckDigit(string digits)
    {
        var sum = 0;
        for (var i = 0; i < 12; i++)
        {
            sum += (digits[i] - '0') * (i % 2 == 0 ? 1 : 3);
        }

        return (char)('0' + (10 - sum % 10) % 10);
    }

    // ISBN-10: weights 10 down to 2 over the first 9 digits; a check value of 10 is written as X.
    private static char Isbn10CheckDigit(string digits)
    {
        var sum = 0;
        for (var i = 0; i < 9; i++)
        {
            sum += (digits[i] - '0') * (10 - i);
        }

        var check = (11 - sum % 11) % 11;
        return check == 10 ? 'X' : (char)('0' + check);
    }

    private static string ToIsbn10(string isbn13)
    {
        var body = isbn13[3..12];
        return body + Isbn10CheckDigit(body);
    }
}
