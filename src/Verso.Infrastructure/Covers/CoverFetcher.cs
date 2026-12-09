using System.Net;
using Microsoft.Extensions.Logging;
using Polly.CircuitBreaker;
using Polly.Timeout;
using Verso.Application.Covers;
using Verso.Application.Lookup;

namespace Verso.Infrastructure.Covers;

public sealed record DownloadedImage(byte[] Data, string? ContentType);

/// <summary>Names of the HTTP clients the cover chain downloads images with, one per source so one outage cannot trip another's circuit breaker (docs/SPEC.md 8.4).</summary>
public static class CoverClients
{
    public const string OpenLibrary = "OpenLibraryCovers";
    public const string GoogleBooks = "GoogleBooksCovers";
    public const string LibraryThing = "LibraryThingCovers";
}

/// <summary>
/// Downloads one cover image, defensively (docs/SPEC.md 10.5): every hop is checked against
/// <see cref="CoverUrlPolicy"/>, at most <see cref="MaxRedirects"/> redirects are followed (by hand: the
/// handler's own redirect following would not check the host), the content type must be an image type, and
/// the body is read only up to <see cref="CoverLimits.MaxBytes"/>. Whether the bytes really are a picture is
/// decided later, by decoding them. Returns null when the source has no usable cover; throws
/// <see cref="BookProviderUnavailableException"/> when it cannot be reached or is refusing requests.
/// Only host names are logged: a LibraryThing URL contains the developer key.
/// </summary>
public sealed class CoverFetcher(
    HttpClient http, CoverUrlPolicy policy, CoverRequestSpacer spacer, string provider, ILogger logger)
{
    public const int MaxRedirects = 3;

    private static readonly string[] ImageTypes = ["image/jpeg", "image/jpg", "image/png", "image/webp"];

    public async Task<DownloadedImage?> DownloadAsync(Uri url, CancellationToken cancellationToken)
    {
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            if (!policy.IsAllowed(url))
            {
                logger.LogWarning("{Provider}: refused to fetch a cover from {Host}", provider, url.Host);
                return null;
            }

            await spacer.WaitTurnAsync(cancellationToken);
            try
            {
                using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                    or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                {
                    if (response.Headers.Location is not { } location)
                    {
                        return null;
                    }

                    url = location.IsAbsoluteUri ? location : new Uri(url, location);
                    continue;
                }

                if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                {
                    return null; // no cover for this book at this source
                }

                if (response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500)
                {
                    logger.LogWarning("{Provider} answered {StatusCode} for a cover on {Host}", provider, (int)response.StatusCode, url.Host);
                    throw new BookProviderUnavailableException(provider);
                }

                if (!response.IsSuccessStatusCode)
                {
                    logger.LogWarning("{Provider} answered {StatusCode} for a cover on {Host}", provider, (int)response.StatusCode, url.Host);
                    return null;
                }

                var contentType = response.Content.Headers.ContentType?.MediaType;
                if (contentType is not null && !ImageTypes.Contains(contentType, StringComparer.OrdinalIgnoreCase))
                {
                    logger.LogWarning("{Provider}: a cover on {Host} is {ContentType}, not an image", provider, url.Host, contentType);
                    return null;
                }

                if (response.Content.Headers.ContentLength > CoverLimits.MaxBytes)
                {
                    logger.LogWarning("{Provider}: a cover on {Host} is larger than the limit", provider, url.Host);
                    return null;
                }

                return await ReadLimitedAsync(response, url, contentType, cancellationToken);
            }
            catch (Exception exception) when (exception is HttpRequestException or TimeoutRejectedException or BrokenCircuitException
                                              || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                logger.LogWarning(exception, "{Provider}: a cover on {Host} could not be fetched", provider, url.Host);
                throw new BookProviderUnavailableException(provider, exception);
            }
        }

        logger.LogWarning("{Provider}: a cover redirected more than {Max} times", provider, MaxRedirects);
        return null;
    }

    /// <summary>The size limit is enforced while streaming: Content-Length may be missing or wrong.</summary>
    private async Task<DownloadedImage?> ReadLimitedAsync(
        HttpResponseMessage response, Uri url, string? contentType, CancellationToken cancellationToken)
    {
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > CoverLimits.MaxBytes)
            {
                logger.LogWarning("{Provider}: a cover on {Host} is larger than the limit", provider, url.Host);
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.Length == 0 ? null : new DownloadedImage(buffer.ToArray(), contentType);
    }
}

/// <summary>Creates the <see cref="CoverFetcher"/> of each cover source from its named HTTP client.</summary>
public sealed class CoverFetchers(
    IHttpClientFactory clients, CoverUrlPolicy policy, CoverRequestSpacer spacer, ILoggerFactory loggers)
{
    public CoverFetcher Create(string clientName, string provider) =>
        new(clients.CreateClient(clientName), policy, spacer, provider, loggers.CreateLogger($"Verso.Covers.{provider}"));
}
