using System.Diagnostics;

namespace Verso.Infrastructure.Covers;

/// <summary>How far apart the cover chain's external requests are (docs/SPEC.md 10.3).</summary>
public sealed record CoverSpacingOptions(TimeSpan MinInterval)
{
    public static readonly CoverSpacingOptions Default = new(TimeSpan.FromMilliseconds(500));
}

/// <summary>
/// Makes every external request of the cover chain wait until at least <see cref="CoverSpacingOptions.MinInterval"/>
/// has passed since the previous one started. Scanning a whole shelf must not hammer Open Library, which asks
/// clients not to crawl its cover API. Uses the real clock (like the network timeouts), not the app's TimeProvider.
/// </summary>
public sealed class CoverRequestSpacer(CoverSpacingOptions options)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long _lastStart;
    private bool _any;

    public async Task WaitTurnAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_any)
            {
                var remaining = options.MinInterval - Stopwatch.GetElapsedTime(_lastStart);
                if (remaining > TimeSpan.Zero)
                {
                    await Task.Delay(remaining, cancellationToken);
                }
            }

            _any = true;
            _lastStart = Stopwatch.GetTimestamp();
        }
        finally
        {
            _gate.Release();
        }
    }
}
