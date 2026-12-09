using System.Collections.Concurrent;
using System.Net;
using System.Text;

namespace Verso.Integration.Tests.BookProviders;

/// <summary>
/// Stands in for Open Library and Google Books: answers from the recorded files in tests/fixtures, so no test
/// ever calls a live API (docs/SPEC.md 17). Every request is recorded. A test can answer differently with
/// <see cref="Respond"/>, e.g. to simulate an outage.
/// </summary>
public sealed class RecordedBookApis : HttpMessageHandler
{
    private static readonly string FixtureRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures");

    private readonly ConcurrentQueue<HttpRequestMessage> _requests = new();

    /// <summary>Requests received, in order.</summary>
    public IReadOnlyList<HttpRequestMessage> Requests => [.. _requests];

    /// <summary>Return a response to override the recordings for a request, or null to use them.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage?>? Respond { get; set; }

    public int CountTo(string pathAndQuery) =>
        Requests.Count(r => r.RequestUri!.PathAndQuery == pathAndQuery);

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _requests.Enqueue(request);
        return Task.FromResult(Respond?.Invoke(request) ?? FromRecordings(request.RequestUri!));
    }

    private static HttpResponseMessage FromRecordings(Uri uri)
    {
        if (uri.Host == "www.googleapis.com" && uri.AbsolutePath == "/books/v1/volumes")
        {
            var isbn = Uri.UnescapeDataString(uri.Query).Split("isbn:").Last();
            var file = Path.Combine(FixtureRoot, "googlebooks", $"isbn-{isbn}.json");
            // Google answers a search without matches with 200 and no items.
            return Json(File.Exists(file) ? File.ReadAllText(file) : """{ "kind": "books#volumes", "totalItems": 0 }""");
        }

        if (uri.Host == "covers.openlibrary.org")
        {
            // Served from openlibrary/covers/, the same files the end-to-end stub server serves at /covers/.
            var file = Path.Combine([FixtureRoot, "openlibrary", "covers", .. uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries)]);
            return File.Exists(file)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(File.ReadAllBytes(file)) }
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        if (uri.Host is "books.google.com" or "covers.librarything.com")
        {
            // The cover hosts of Google Books and LibraryThing: the same stand-in picture for any URL.
            var file = Path.Combine(FixtureRoot, "openlibrary", "covers", "b", "isbn", "9780547928227-L.jpg");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(File.ReadAllBytes(file)) };
        }

        if (uri.Host == "openlibrary.org")
        {
            var file = Path.Combine([FixtureRoot, "openlibrary", .. uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries)]);
            return File.Exists(file) ? Json(File.ReadAllText(file)) : new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        throw new InvalidOperationException($"Unexpected request to {uri.Host}: tests must not call live APIs.");
    }
}
