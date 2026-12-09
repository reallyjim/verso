using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;
using Verso.Application.Covers;
using Verso.Application.Lookup;
using Verso.Infrastructure.Covers;

namespace Verso.Infrastructure.BookProviders;

/// <summary>
/// Provider settings, from OPENLIBRARY_USER_AGENT, GOOGLE_BOOKS_API_KEY, LIBRARYTHING_DEV_KEY and the optional base URL overrides
/// (which point the providers at a stub server in end-to-end tests).
/// </summary>
public sealed record BookProviderOptions(
    string UserAgent,
    string? GoogleBooksApiKey = null,
    Uri? OpenLibraryBaseUrl = null,
    Uri? GoogleBooksBaseUrl = null,
    Uri? OpenLibraryCoversBaseUrl = null,
    string? LibraryThingDevKey = null)
{
    public static readonly Uri DefaultOpenLibraryBaseUrl = new("https://openlibrary.org/");
    public static readonly Uri DefaultOpenLibraryCoversBaseUrl = new("https://covers.openlibrary.org/");
    public static readonly Uri DefaultGoogleBooksBaseUrl = new("https://www.googleapis.com/");
}

public static class BookProviderRegistration
{
    /// <summary>
    /// Registers the providers in the order the lookup tries them: Open Library, then Google Books.
    /// Each gets its own HttpClient (from IHttpClientFactory) with the resilience rules of docs/SPEC.md 8.4.
    /// </summary>
    public static IServiceCollection AddVersoBookProviders(
        this IServiceCollection services, Func<IServiceProvider, BookProviderOptions> options)
    {
        services.AddSingleton<BookProviderOptions>(options);

        services.AddHttpClient<OpenLibraryProvider>(OpenLibraryProvider.ClientName, (provider, client) =>
            {
                var o = provider.GetRequiredService<BookProviderOptions>();
                client.BaseAddress = WithTrailingSlash(o.OpenLibraryBaseUrl ?? BookProviderOptions.DefaultOpenLibraryBaseUrl);
                // Open Library asks for a descriptive User-Agent with contact details (docs/SPEC.md 8.2).
                client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", o.UserAgent);
                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddResilienceHandler("provider", ConfigureResilience);

        services.AddHttpClient<GoogleBooksProvider>(GoogleBooksProvider.ClientName, (provider, client) =>
            {
                var o = provider.GetRequiredService<BookProviderOptions>();
                client.BaseAddress = WithTrailingSlash(o.GoogleBooksBaseUrl ?? BookProviderOptions.DefaultGoogleBooksBaseUrl);
                if (o.GoogleBooksApiKey is { } key)
                {
                    client.DefaultRequestHeaders.TryAddWithoutValidation("X-Goog-Api-Key", key);
                }

                client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            })
            .AddResilienceHandler("provider", ConfigureResilience);

        AddCoverClients(services);

        services.AddTransient<IBookMetadataProvider>(provider => provider.GetRequiredService<OpenLibraryProvider>());
        services.AddTransient<IBookMetadataProvider>(provider => provider.GetRequiredService<GoogleBooksProvider>());
        AddCoverChain(services);
        return services;
    }

    /// <summary>
    /// One HttpClient per cover source (docs/SPEC.md 8.4), so one source's outage does not open another's
    /// circuit breaker. Open Library sends covers through redirects to the Internet Archive, and the downloader
    /// follows them itself, checking every hop, so the handler must not (docs/SPEC.md 10.5).
    /// </summary>
    private static void AddCoverClients(IServiceCollection services)
    {
        foreach (var name in new[] { CoverClients.OpenLibrary, CoverClients.GoogleBooks, CoverClients.LibraryThing })
        {
            services.AddHttpClient(name, (provider, client) =>
                    client.DefaultRequestHeaders.TryAddWithoutValidation(
                        "User-Agent", provider.GetRequiredService<BookProviderOptions>().UserAgent))
                .ConfigurePrimaryHttpMessageHandler(provider =>
                {
                    var handler = new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) };
                    if (!provider.GetRequiredService<CoverUrlPolicy>().AllowsPrivateAddresses)
                    {
                        handler.ConnectCallback = PrivateAddress.ConnectAsync; // public addresses only
                    }

                    return handler;
                })
                .AddResilienceHandler("provider", ConfigureResilience);
        }
    }

    /// <summary>
    /// The cover chain (docs/SPEC.md 10.1). THE ORDER OF THE ICoverProvider REGISTRATIONS BELOW IS THE ORDER OF
    /// THE CHAIN, the one place it is defined: adding a source (a paid one, later) is adding a line here. A step
    /// whose key or identifier is missing skips itself.
    /// </summary>
    private static void AddCoverChain(IServiceCollection services)
    {
        services.AddSingleton<CoverUrlPolicy>();
        services.AddSingleton(CoverSpacingOptions.Default);
        services.AddSingleton<CoverRequestSpacer>();
        services.AddSingleton<CoverFetchers>();
        services.AddScoped<ICoverRecordSource, OpenLibraryCoverRecords>();

        services.AddScoped<ICoverProvider, OpenLibraryCoverIdProvider>(); // 1
        services.AddScoped<ICoverProvider, OpenLibraryOlidProvider>(); // 2
        services.AddScoped<ICoverProvider, OpenLibraryIsbnProvider>(); // 3
        services.AddScoped<ICoverProvider, GoogleBooksCoverProvider>(); // 4 (needs GOOGLE_BOOKS_API_KEY)
        services.AddScoped<ICoverProvider, OpenLibraryOtherEditionProvider>(); // 5
        services.AddScoped<ICoverProvider, LibraryThingCoverProvider>(); // 6 (needs LIBRARYTHING_DEV_KEY)

        services.AddSingleton<ChannelCoverQueue>();
        services.AddSingleton<ICoverQueue>(provider => provider.GetRequiredService<ChannelCoverQueue>());
    }

    /// <summary>Cover storage on the COVERS_PATH directory, and SkiaSharp to check and re-encode pictures.</summary>
    public static IServiceCollection AddVersoCovers(this IServiceCollection services, Func<IServiceProvider, string> coversPath) =>
        services
            .AddSingleton<ICoverStorage>(provider => new FileSystemCoverStorage(coversPath(provider)))
            .AddSingleton<IImageProcessor, SkiaImageProcessor>();

    /// <summary>
    /// docs/SPEC.md 8.4, outermost first:
    /// - at most 12 seconds in all, including the retry;
    /// - one retry, after about 300 ms, on transient errors (network errors, timeouts, 5xx, 408, 429);
    /// - a circuit breaker: when at least half of the last 30 seconds' calls (minimum 5) failed, calls fail at
    ///   once for 30 seconds instead of each waiting for a timeout;
    /// - 5 seconds per attempt.
    /// </summary>
    internal static void ConfigureResilience(ResiliencePipelineBuilder<HttpResponseMessage> pipeline)
    {
        // Network timeouts and delays run on the real clock, also in tests that replace the app's TimeProvider.
        pipeline.TimeProvider = TimeProvider.System;
        pipeline
            .AddTimeout(TimeSpan.FromSeconds(12))
            .AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = 1,
                BackoffType = DelayBackoffType.Exponential,
                Delay = TimeSpan.FromMilliseconds(300),
                UseJitter = true,
            })
            .AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                SamplingDuration = TimeSpan.FromSeconds(30),
                MinimumThroughput = 5,
                FailureRatio = 0.5,
                BreakDuration = TimeSpan.FromSeconds(30),
            })
            .AddTimeout(TimeSpan.FromSeconds(5));
    }

    private static Uri WithTrailingSlash(Uri uri) =>
        uri.AbsoluteUri.EndsWith('/') ? uri : new Uri(uri.AbsoluteUri + "/");
}
