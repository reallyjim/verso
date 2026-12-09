using System.Net;
using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Verso.Application.Covers;
using Verso.Application.Lookup;
using Verso.Domain.Catalog;
using Verso.Infrastructure.BookProviders;
using Verso.Infrastructure.Covers;
using Verso.Integration.Tests.BookProviders;

namespace Verso.Integration.Tests.Covers;

/// <summary>Hands out HttpClients that talk to a stub handler, with the base addresses the real registration sets.</summary>
internal sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false)
    {
        BaseAddress = name switch
        {
            OpenLibraryProvider.ClientName => BookProviderOptions.DefaultOpenLibraryBaseUrl,
            GoogleBooksProvider.ClientName => BookProviderOptions.DefaultGoogleBooksBaseUrl,
            _ => null,
        },
    };
}

/// <summary>
/// The cover steps of docs/SPEC.md 10.1 one by one, against recorded responses (no database, no network):
/// what each asks for, and that a step without its key or identifier asks for nothing.
/// </summary>
public sealed class CoverSourceTests
{
    private readonly RecordedBookApis _apis = new();

    private static CoverQuery Query(
        string? isbn13 = "9780547928227", string? isbn10 = null, string? olid = "OL33891995M", long[]? ids = null,
        string? work = "OL27482W", string? language = "eng", BookFormat? format = BookFormat.Paperback) =>
        new(isbn13, isbn10, olid, ids ?? [12003329], work, language, format);

    private (CoverFetchers Fetchers, CoverRequestSpacer Spacer, IHttpClientFactory Clients) Plumbing(BookProviderOptions options)
    {
        var clients = new StubHttpClientFactory(_apis);
        var spacer = new CoverRequestSpacer(new CoverSpacingOptions(TimeSpan.Zero));
        return (new CoverFetchers(clients, new CoverUrlPolicy(options), spacer, NullLoggerFactory.Instance), spacer, clients);
    }

    private static BookProviderOptions Options(string? google = null, string? libraryThing = null) =>
        new("tests", GoogleBooksApiKey: google, LibraryThingDevKey: libraryThing);

    [Fact]
    public async Task The_cover_id_step_skips_zero_and_negative_ids_and_asks_for_a_large_cover_that_may_be_missing()
    {
        var options = Options();
        var candidate = await new OpenLibraryCoverIdProvider(Plumbing(options).Fetchers, options)
            .FindAsync(Query(ids: [0, -1, 12003329, 5]), CancellationToken.None);

        Assert.Equal(CoverSource.OpenLibraryCoverId, candidate?.Source);
        Assert.Equal(["/b/id/12003329-L.jpg?default=false"], _apis.Requests.Select(r => r.RequestUri!.PathAndQuery));
        Assert.Null(await new OpenLibraryCoverIdProvider(Plumbing(options).Fetchers, options).FindAsync(Query(ids: [0, -1]), CancellationToken.None));
    }

    [Fact]
    public async Task The_olid_step_needs_an_olid()
    {
        var options = Options();
        var provider = new OpenLibraryOlidProvider(Plumbing(options).Fetchers, options);

        Assert.Null(await provider.FindAsync(Query(olid: null), CancellationToken.None));
        Assert.Empty(_apis.Requests);
        Assert.Equal(CoverSource.OpenLibraryOlid, (await provider.FindAsync(Query(), CancellationToken.None))?.Source);
        Assert.Equal("/b/olid/OL33891995M-L.jpg?default=false", _apis.Requests.Single().RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task The_isbn_step_tries_isbn_13_then_isbn_10_and_no_more()
    {
        var options = Options();
        _apis.Respond = _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        var found = await new OpenLibraryIsbnProvider(Plumbing(options).Fetchers, options)
            .FindAsync(Query(isbn13: "9780547928227", isbn10: "054792822X"), CancellationToken.None);

        Assert.Null(found);
        Assert.Equal(
            ["/b/isbn/9780547928227-L.jpg?default=false", "/b/isbn/054792822X-L.jpg?default=false"],
            _apis.Requests.Select(r => r.RequestUri!.PathAndQuery));
    }

    [Fact]
    public async Task The_google_step_needs_a_key_and_takes_the_largest_picture_over_https_without_the_page_curl()
    {
        var withoutKey = Options();
        var withKey = Options(google: "key");
        _apis.Respond = request => request.RequestUri!.Host == "www.googleapis.com"
            ? RecordedBookApis.Json("""
                { "items": [ { "volumeInfo": { "industryIdentifiers": [ { "identifier": "9780441013593" } ], "imageLinks": {
                    "smallThumbnail": "http://books.google.com/books/content?id=x&zoom=5&edge=curl&source=gbs_api",
                    "large": "http://books.google.com/books/content?id=x&zoom=3&edge=curl&source=gbs_api",
                    "thumbnail": "http://books.google.com/books/content?id=x&zoom=1&edge=curl&source=gbs_api" } } } ] }
                """)
            : null;

        Assert.Null(await new GoogleBooksCoverProvider(Plumbing(withoutKey).Clients, Plumbing(withoutKey).Fetchers, Plumbing(withoutKey).Spacer, withoutKey,
            NullLogger<GoogleBooksCoverProvider>.Instance).FindAsync(Query(isbn13: "9780441013593"), CancellationToken.None));
        Assert.Empty(_apis.Requests);

        var plumbing = Plumbing(withKey);
        var candidate = await new GoogleBooksCoverProvider(plumbing.Clients, plumbing.Fetchers, plumbing.Spacer, withKey,
            NullLogger<GoogleBooksCoverProvider>.Instance).FindAsync(Query(isbn13: "9780441013593"), CancellationToken.None);

        Assert.Equal(CoverSource.GoogleBooks, candidate?.Source);
        Assert.Equal(new Uri("https://books.google.com/books/content?id=x&zoom=3&source=gbs_api"), _apis.Requests.Last().RequestUri);
    }

    [Fact]
    public async Task The_other_edition_step_prefers_the_same_language_and_format_and_skips_unusable_covers()
    {
        var options = Options();
        var plumbing = Plumbing(options);
        var provider = new OpenLibraryOtherEditionProvider(plumbing.Clients, plumbing.Fetchers, plumbing.Spacer, options,
            NullLogger<OpenLibraryOtherEditionProvider>.Instance);

        var english = await provider.FindAsync(Query(language: "eng", format: BookFormat.Paperback), CancellationToken.None);
        Assert.Equal(CoverSource.OtherEdition, english?.Source);
        Assert.Equal("/b/id/888-L.jpg?default=false", _apis.Requests.Last().RequestUri!.PathAndQuery); // not -1, not French 777

        await provider.FindAsync(Query(language: "fre", format: BookFormat.Hardcover), CancellationToken.None);
        Assert.Equal("/b/id/777-L.jpg?default=false", _apis.Requests.Last().RequestUri!.PathAndQuery); // the language wins

        await provider.FindAsync(Query(ids: [888]), CancellationToken.None); // 888 was already tried by step 1
        Assert.Equal("/b/id/777-L.jpg?default=false", _apis.Requests.Last().RequestUri!.PathAndQuery);

        var before = _apis.Requests.Count;
        Assert.Null(await provider.FindAsync(Query(work: null), CancellationToken.None));
        Assert.Equal(before, _apis.Requests.Count);
    }

    [Fact]
    public async Task The_librarything_step_needs_a_key_and_treats_a_missing_cover_as_a_miss()
    {
        Assert.Null(await new LibraryThingCoverProvider(Plumbing(Options()).Fetchers, Options()).FindAsync(Query(), CancellationToken.None));
        Assert.Empty(_apis.Requests);

        var options = Options(libraryThing: "abc123");
        var candidate = await new LibraryThingCoverProvider(Plumbing(options).Fetchers, options).FindAsync(Query(), CancellationToken.None);

        Assert.Equal(CoverSource.LibraryThing, candidate?.Source);
        Assert.Equal(new Uri("https://covers.librarything.com/devkey/abc123/large/isbn/9780547928227"), _apis.Requests.Single().RequestUri);
    }

    [Fact]
    public async Task The_cover_record_gives_the_cover_ids_and_work()
    {
        var plumbing = Plumbing(Options());
        var records = new OpenLibraryCoverRecords(plumbing.Clients, plumbing.Spacer, NullLogger<OpenLibraryCoverRecords>.Instance);

        var record = await records.FindAsync("OL33891995M", CancellationToken.None);

        Assert.Equal([12003329L], record?.CoverIds);
        Assert.Equal("OL27482W", record?.WorkKey);
        Assert.Null(await records.FindAsync("../../etc/passwd", CancellationToken.None)); // only well-formed keys are followed
    }
}

/// <summary>What the downloader refuses (docs/SPEC.md 10.5, 17): third-party cover URLs are not trusted.</summary>
public sealed class CoverFetcherTests
{
    private readonly RecordedBookApis _apis = new();
    private static readonly byte[] Jpeg = TestImages.Make(120, 180);

    private CoverFetcher Fetcher(Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        _apis.Respond = respond;
        return new CoverFetcher(new HttpClient(_apis), new CoverUrlPolicy(new BookProviderOptions("tests")),
            new CoverRequestSpacer(new CoverSpacingOptions(TimeSpan.Zero)), "Test", NullLogger.Instance);
    }

    private static HttpResponseMessage Image(byte[]? data = null, string contentType = "image/jpeg") =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(data ?? Jpeg) { Headers = { ContentType = new(contentType) } } };

    private static HttpResponseMessage Redirect(string to) =>
        new(HttpStatusCode.Found) { Headers = { Location = new Uri(to) } };

    [Fact]
    public async Task An_image_from_an_allowed_host_is_returned()
    {
        var image = await Fetcher(_ => Image()).DownloadAsync(new Uri("https://covers.openlibrary.org/b/id/1-L.jpg"), CancellationToken.None);

        Assert.Equal(Jpeg, image?.Data);
    }

    [Fact]
    public async Task Redirects_to_the_archive_org_storage_hosts_are_followed_and_every_hop_is_checked()
    {
        var fetcher = Fetcher(request => request.RequestUri!.Host == "covers.openlibrary.org"
            ? Redirect("https://ia800000.us.archive.org/1/items/x/cover.jpg")
            : Image());

        Assert.NotNull(await fetcher.DownloadAsync(new Uri("https://covers.openlibrary.org/b/id/1-L.jpg"), CancellationToken.None));
        Assert.Equal(["covers.openlibrary.org", "ia800000.us.archive.org"], _apis.Requests.Select(r => r.RequestUri!.Host));
    }

    [Theory]
    [InlineData("https://evil.example.org/cover.jpg")] // not on the list
    [InlineData("http://covers.openlibrary.org/cover.jpg")] // not https
    [InlineData("https://192.168.1.10/cover.jpg")] // a private address
    [InlineData("https://127.0.0.1/cover.jpg")]
    [InlineData("https://169.254.169.254/latest/meta-data")] // link-local: cloud metadata
    [InlineData("https://[::1]/cover.jpg")]
    [InlineData("https://covers.openlibrary.org.evil.example.org/cover.jpg")] // looks like an allowed host
    [InlineData("https://user:pass@covers.openlibrary.org/cover.jpg")]
    public async Task Disallowed_addresses_are_never_requested(string url)
    {
        var image = await Fetcher(_ => Image()).DownloadAsync(new Uri(url), CancellationToken.None);

        Assert.Null(image);
        Assert.Empty(_apis.Requests);
    }

    [Theory]
    [InlineData("https://evil.example.org/cover.jpg")]
    [InlineData("http://covers.openlibrary.org/cover.jpg")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://192.168.1.10/cover.jpg")]
    public async Task A_redirect_to_a_disallowed_host_or_a_private_address_is_not_followed(string target)
    {
        var fetcher = Fetcher(_ => Redirect(target));

        Assert.Null(await fetcher.DownloadAsync(new Uri("https://covers.openlibrary.org/b/id/1-L.jpg"), CancellationToken.None));
        Assert.Single(_apis.Requests); // only the first hop was made
    }

    [Fact]
    public async Task At_most_three_redirects_are_followed()
    {
        var hops = 0;
        var fetcher = Fetcher(_ => hops++ < 3 ? Redirect("https://covers.openlibrary.org/next") : Image());
        Assert.NotNull(await fetcher.DownloadAsync(new Uri("https://covers.openlibrary.org/b/id/1-L.jpg"), CancellationToken.None));

        hops = -1; // one more than allowed
        _apis.Respond = _ => hops++ < 3 ? Redirect("https://covers.openlibrary.org/next") : Image();
        Assert.Null(await fetcher.DownloadAsync(new Uri("https://covers.openlibrary.org/b/id/1-L.jpg"), CancellationToken.None));
    }

    [Fact]
    public async Task A_body_over_5_MB_is_refused_even_without_a_content_length()
    {
        var body = new byte[CoverLimits.MaxBytes + 1];
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new NoLengthContent(body) };
        var fetcher = Fetcher(_ => response);

        Assert.Null(await fetcher.DownloadAsync(new Uri("https://covers.openlibrary.org/b/id/1-L.jpg"), CancellationToken.None));
    }

    [Theory]
    [InlineData("text/html")]
    [InlineData("application/json")]
    [InlineData("image/svg+xml")] // an image type, but one that can carry script
    public async Task A_response_that_is_not_a_jpeg_png_or_webp_is_refused(string contentType)
    {
        var fetcher = Fetcher(_ => Image("<html></html>"u8.ToArray(), contentType));

        Assert.Null(await fetcher.DownloadAsync(new Uri("https://covers.openlibrary.org/b/id/1-L.jpg"), CancellationToken.None));
    }

    [Fact]
    public async Task A_missing_cover_is_null_but_a_server_error_or_rate_limit_is_unavailable()
    {
        var url = new Uri("https://covers.openlibrary.org/b/id/1-L.jpg");

        Assert.Null(await Fetcher(_ => new HttpResponseMessage(HttpStatusCode.NotFound)).DownloadAsync(url, CancellationToken.None));
        Assert.Null(await Fetcher(_ => new HttpResponseMessage(HttpStatusCode.Forbidden)).DownloadAsync(url, CancellationToken.None));
        await Assert.ThrowsAsync<BookProviderUnavailableException>(() =>
            Fetcher(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests)).DownloadAsync(url, CancellationToken.None));
        await Assert.ThrowsAsync<BookProviderUnavailableException>(() =>
            Fetcher(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)).DownloadAsync(url, CancellationToken.None));
    }

    [Theory]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.0.1", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("169.254.1.1", true)]
    [InlineData("100.64.0.1", true)]
    [InlineData("::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fd00::1", true)]
    [InlineData("::ffff:10.0.0.1", true)]
    [InlineData("93.184.216.34", false)]
    [InlineData("2606:4700::1111", false)]
    public void Private_addresses_are_recognized(string address, bool isPrivate) =>
        Assert.Equal(isPrivate, PrivateAddress.IsPrivate(IPAddress.Parse(address)));

    private sealed class NoLengthContent(byte[] body) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(body).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false; // a server that does not say how large the body is
        }
    }
}

public sealed class CoverRequestSpacerTests
{
    [Fact]
    public async Task Requests_start_at_least_the_minimum_interval_apart()
    {
        // Five requests 100 ms apart take at least 400 ms from the first to the last. The check is on the
        // whole span with some slack, because a busy test machine delays when each await resumes.
        var spacer = new CoverRequestSpacer(new CoverSpacingOptions(TimeSpan.FromMilliseconds(100)));
        var clock = Stopwatch.StartNew();
        await spacer.WaitTurnAsync(CancellationToken.None);
        var first = clock.Elapsed;

        for (var i = 0; i < 4; i++)
        {
            await spacer.WaitTurnAsync(CancellationToken.None);
        }

        Assert.True(clock.Elapsed - first >= TimeSpan.FromMilliseconds(380), $"took {clock.Elapsed - first}");
    }

    [Fact]
    public async Task The_first_request_does_not_wait()
    {
        var spacer = new CoverRequestSpacer(new CoverSpacingOptions(TimeSpan.FromSeconds(30)));
        var clock = Stopwatch.StartNew();

        await spacer.WaitTurnAsync(CancellationToken.None);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5));
    }

    [Fact]
    public void The_default_is_500_milliseconds_between_requests() =>
        Assert.Equal(TimeSpan.FromMilliseconds(500), CoverSpacingOptions.Default.MinInterval);
}
