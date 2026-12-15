using System.Text;
using Verso.Application.Books;
using Verso.Domain.Catalog;
using Verso.Domain.Libraries;

namespace Verso.Application.Tests;

public class ExportCsvTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 7, 9, 30, 0, TimeSpan.FromHours(1));

    private static ExportedCopy Copy(
        string title = "Dune", string? notes = null, IReadOnlyList<string>? tags = null,
        IReadOnlyList<ContributorDto>? authors = null, MoneyDto? price = null) => new(
        Guid.Parse("11111111-1111-1111-1111-111111111111"),
        new ExportedEdition(
            Guid.Parse("22222222-2222-2222-2222-222222222222"), "9780441013593", "0441013597", title, null, null,
            authors ?? [new ContributorDto("Frank Herbert", ContributorRole.Author)], false, "Ace", 1965, 896, "en",
            "Desert planet.", BookFormat.MassMarketPaperback, ["Science fiction", "Ecology"], EditionSource.OpenLibrary,
            "/books/OL1M", At, null, At, At),
        CopyCondition.Good, "Study", false, null, true, false, tags ?? [], new DateOnly(2020, 3, 1), price, null,
        ReadingStatus.Reading, 4, notes, null, null, At, At);

    private static (string Text, List<List<string>> Rows) Write(params ExportedCopy[] copies)
    {
        var bytes = ExportCsv.Write(new ExportDocument(At, 1, copies));
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes[3..]);
        return (text, Parse(text));
    }

    private static string Field(List<List<string>> rows, int row, string header) =>
        rows[row][rows[0].IndexOf(header)];

    [Fact]
    public void The_header_comes_first_and_every_row_has_every_column()
    {
        var (text, rows) = Write(Copy(), Copy("Children of Dune"));

        Assert.Equal(ExportCsv.Headers, rows[0]);
        Assert.Equal(3, rows.Count);
        Assert.All(rows, row => Assert.Equal(ExportCsv.Headers.Count, row.Count));
        Assert.EndsWith("\r\n", text);
    }

    [Fact]
    public void Values_are_written_in_an_invariant_format()
    {
        var (_, rows) = Write(Copy(price: new MoneyDto(1234.5m, "USD")));

        Assert.Equal("Dune", Field(rows, 1, "Title"));
        Assert.Equal("1965", Field(rows, 1, "Publication year"));
        Assert.Equal("MassMarketPaperback", Field(rows, 1, "Format"));
        Assert.Equal("2020-03-01", Field(rows, 1, "Date acquired"));
        Assert.Equal("1234.5", Field(rows, 1, "Purchase price"));
        Assert.Equal("USD", Field(rows, 1, "Currency"));
        Assert.Equal("true", Field(rows, 1, "First edition"));
        Assert.Equal("false", Field(rows, 1, "Signed"));
        Assert.Equal("2026-12-07T08:30:00Z", Field(rows, 1, "Added")); // UTC
        Assert.Equal("", Field(rows, 1, "Signed notes")); // missing values are empty
        Assert.Equal("11111111-1111-1111-1111-111111111111", Field(rows, 1, "Copy ID"));
    }

    [Fact]
    public void Lists_are_joined_with_semicolons_and_roles_other_than_author_are_named()
    {
        var authors = new[]
        {
            new ContributorDto("Neil Gaiman", ContributorRole.Author),
            new ContributorDto("Terry Pratchett", ContributorRole.Author),
            new ContributorDto("Someone Else", ContributorRole.Translator),
        };

        var (_, rows) = Write(Copy(tags: ["Comedy", "Signed by both"], authors: authors));

        Assert.Equal("Neil Gaiman; Terry Pratchett; Someone Else (Translator)", Field(rows, 1, "Authors"));
        Assert.Equal("Comedy; Signed by both", Field(rows, 1, "Tags"));
        Assert.Equal("Science fiction; Ecology", Field(rows, 1, "Subjects"));
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a, b", "\"a, b\"")]
    [InlineData("say \"hi\"", "\"say \"\"hi\"\"\"")]
    [InlineData("two\nlines", "\"two\nlines\"")]
    [InlineData("two\r\nlines", "\"two\r\nlines\"")]
    public void Fields_are_quoted_only_when_needed(string notes, string written)
    {
        var (text, rows) = Write(Copy(notes: notes));

        Assert.Contains("," + written + ",", text);
        Assert.Equal(notes, Field(rows, 1, "Personal notes")); // and read back unchanged
    }

    [Theory]
    [InlineData("=1+1")]
    [InlineData("+44 123")]
    [InlineData("-5 pages missing")]
    [InlineData("@SUM(A1)")]
    [InlineData("\tindented")]
    public void Text_a_spreadsheet_would_run_as_a_formula_is_neutralized(string notes)
    {
        var (_, rows) = Write(Copy(notes: notes));

        Assert.Equal("'" + notes, Field(rows, 1, "Personal notes"));
    }

    [Fact]
    public void Non_ascii_text_survives()
    {
        var (_, rows) = Write(Copy(title: "Ægir’s Café — 東京"));

        Assert.Equal("Ægir’s Café — 東京", Field(rows, 1, "Title"));
    }

    /// <summary>A minimal RFC 4180 reader, so the tests check what a spreadsheet would see.</summary>
    private static List<List<string>> Parse(string csv)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < csv.Length; i++)
        {
            var c = csv[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < csv.Length && csv[i + 1] == '"') { field.Append('"'); i++; }
                else if (c == '"') { quoted = false; }
                else { field.Append(c); }
            }
            else if (c == '"') { quoted = true; }
            else if (c == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n')
            {
                row.Add(field.ToString());
                field.Clear();
                rows.Add(row);
                row = [];
                i++;
            }
            else { field.Append(c); }
        }

        Assert.Empty(row); // the last line ends with CRLF
        return rows;
    }
}
