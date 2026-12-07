using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Verso.Application.Lookup;
using Verso.Domain.Catalog;
using Verso.Domain.Common;
using Verso.Infrastructure.BookProviders;

namespace Verso.Integration.Tests.BookProviders;

/// <summary>The provider clients' mapping and error handling, against recorded responses (no database, no network).</summary>
public sealed class OpenLibraryProviderTests
{
    private static readonly Isbn Hobbit = Isbn.Parse("9780547928227");
    private readonly RecordedBookApis _apis = new();

    private OpenLibraryProvider Provider() =>
        new(new HttpClient(_apis) { BaseAddress = BookProviderOptions.DefaultOpenLibraryBaseUrl }, new BookProviderOptions("tests"),
            NullLogger<OpenLibraryProvider>.Instance);

    [Fact]
    public async Task Maps_the_edition_work_and_author()
    {
        var book = await Provider().FindByIsbnAsync(Hobbit, CancellationToken.None);

        Assert.NotNull(book);
        Assert.Equal(EditionSource.OpenLibrary, book.Source);
        Assert.Equal("OL33891995M", book.SourceKey);
        Assert.Equal("The Hobbit", book.Title);
        Assert.Equal([new ProviderAuthor("J.R.R. Tolkien", "OL26320A")], book.Authors);
        Assert.Equal("Mariner Books", book.Publisher);
        Assert.Equal(2012, book.PublicationYear);
        Assert.Equal(300, book.PageCount);
        Assert.Equal("eng", book.Language);
        Assert.Equal(BookFormat.Paperback, book.Format);
        Assert.StartsWith("75th Anniversary Edition", book.EditionStatement);
        Assert.StartsWith("Bilbo Baggins is a hobbit", book.Description); // the edition's own description wins
        Assert.Contains("Fantasy", book.Subjects!);
        Assert.True(book.IsComplete);
        Assert.Equal(new Uri("https://covers.openlibrary.org/b/isbn/9780547928227-L.jpg?default=false"), book.CoverUrl);
        Assert.Equal(1, _apis.CountTo("/works/OL27482W.json"));
    }

    [Fact]
    public async Task Returns_null_for_an_unknown_isbn()
    {
        Assert.Null(await Provider().FindByIsbnAsync(Isbn.Parse("9798999999993"), CancellationToken.None));
    }

    [Fact]
    public async Task Throws_unavailable_when_the_edition_request_fails()
    {
        _apis.Respond = _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

        await Assert.ThrowsAsync<BookProviderUnavailableException>(() => Provider().FindByIsbnAsync(Hobbit, CancellationToken.None));
    }

    [Fact]
    public async Task Throws_unavailable_when_the_answer_is_not_json()
    {
        _apis.Respond = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>maintenance</html>") };

        await Assert.ThrowsAsync<BookProviderUnavailableException>(() => Provider().FindByIsbnAsync(Hobbit, CancellationToken.None));
    }

    [Fact]
    public async Task Returns_a_partial_result_when_the_work_cannot_be_read()
    {
        _apis.Respond = request => request.RequestUri!.AbsolutePath.StartsWith("/works/", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.InternalServerError)
            : null;

        var book = await Provider().FindByIsbnAsync(Hobbit, CancellationToken.None);

        Assert.NotNull(book);
        Assert.Equal("The Hobbit", book.Title);
        Assert.Empty(book.Authors); // this edition lists its authors only on the work
        Assert.False(book.IsComplete);
    }

    [Fact]
    public async Task Follows_only_well_formed_keys()
    {
        _apis.Respond = request => request.RequestUri!.AbsolutePath == "/isbn/9780547928227.json"
            ? RecordedBookApis.Json("""{ "title": "T", "works": [{ "key": "/../admin" }], "authors": [{ "key": "http://evil.example/a" }] }""")
            : null;

        var book = await Provider().FindByIsbnAsync(Hobbit, CancellationToken.None);

        Assert.Equal("T", book?.Title);
        Assert.Single(_apis.Requests);
    }
}

public sealed class GoogleBooksProviderTests
{
    private static readonly Isbn Dune = Isbn.Parse("9780441013593");
    private readonly RecordedBookApis _apis = new();

    private GoogleBooksProvider Provider(string? key = "test-key") =>
        new(new HttpClient(_apis) { BaseAddress = BookProviderOptions.DefaultGoogleBooksBaseUrl },
            new BookProviderOptions("tests", key), NullLogger<GoogleBooksProvider>.Instance);

    [Fact]
    public async Task Is_skipped_without_an_api_key()
    {
        Assert.Null(await Provider(key: null).FindByIsbnAsync(Dune, CancellationToken.None));
        Assert.Empty(_apis.Requests);
    }

    [Fact]
    public async Task Maps_the_volume_and_strips_html_from_the_description()
    {
        var book = await Provider().FindByIsbnAsync(Dune, CancellationToken.None);

        Assert.NotNull(book);
        Assert.Equal(EditionSource.GoogleBooks, book.Source);
        Assert.Equal("B1hSG45JCX4C", book.SourceKey);
        Assert.Equal("Dune", book.Title);
        Assert.Equal([new ProviderAuthor("Frank Herbert")], book.Authors);
        Assert.Equal("Penguin", book.Publisher);
        Assert.Equal(2005, book.PublicationYear);
        Assert.Equal(896, book.PageCount);
        Assert.Equal("en", book.Language);
        Assert.Equal("Set on the desert planet Arrakis, Dune is the story of Paul Atreides.\nA Herbert & sons classic.", book.Description);
        Assert.Equal(["Fiction"], book.Subjects);
        Assert.Equal(
            new Uri("https://books.google.com/books/content?id=B1hSG45JCX4C&printsec=frontcover&img=1&zoom=1&source=gbs_api"),
            book.CoverUrl);
    }

    [Fact]
    public async Task Returns_null_when_nothing_matches()
    {
        Assert.Null(await Provider().FindByIsbnAsync(Isbn.Parse("9798999999993"), CancellationToken.None));
    }

    [Fact]
    public async Task Throws_unavailable_when_the_quota_is_exceeded()
    {
        _apis.Respond = _ => RecordedBookApis.Json(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "googlebooks", "quota-exceeded.json")),
            HttpStatusCode.TooManyRequests);

        await Assert.ThrowsAsync<BookProviderUnavailableException>(() => Provider().FindByIsbnAsync(Dune, CancellationToken.None));
    }
}
