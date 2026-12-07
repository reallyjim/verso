using System.Net;
using Microsoft.Extensions.Logging;
using Polly.CircuitBreaker;
using Polly.Timeout;
using Verso.Application.Covers;
using Verso.Infrastructure.BookProviders;

namespace Verso.Infrastructure.Covers;

/// <summary>
/// Downloads provider covers. Only from the providers' own image hosts (a cover URL comes from provider data,
/// and must not make the server fetch arbitrary addresses), and at most <see cref="CoverLimits.MaxBytes"/>.
/// Every failure is logged and becomes "no cover".
/// </summary>
public sealed class HttpCoverDownloader(HttpClient http, BookProviderOptions options, ILogger<HttpCoverDownloader> logger)
    : ICoverDownloader
{
    public const string ClientName = "Covers";

    public async Task<byte[]?> DownloadAsync(Uri url, CancellationToken cancellationToken)
    {
        if (!IsAllowed(url))
        {
            logger.LogWarning("Ignored a cover from an unexpected host {Host}", url.Host);
            return null;
        }

        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null; // the provider has no cover for this book
            }

            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > CoverLimits.MaxBytes)
            {
                logger.LogWarning("Cover download from {Host} failed with {StatusCode}", url.Host, (int)response.StatusCode);
                return null;
            }

            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await body.ReadAsync(chunk, cancellationToken)) > 0)
            {
                if (buffer.Length + read > CoverLimits.MaxBytes)
                {
                    logger.LogWarning("Cover from {Host} is larger than the limit", url.Host);
                    return null;
                }

                buffer.Write(chunk, 0, read);
            }

            return buffer.ToArray();
        }
        catch (Exception exception) when (exception is HttpRequestException or TimeoutRejectedException or BrokenCircuitException
                                          || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(exception, "Cover download from {Host} failed", url.Host);
            return null;
        }
    }

    private bool IsAllowed(Uri url) =>
        url.Scheme is "https" or "http"
        && (url.Host == (options.OpenLibraryCoversBaseUrl ?? BookProviderOptions.DefaultOpenLibraryCoversBaseUrl).Host
            || url.Host == GoogleBooksProvider.CoverHost);
}
