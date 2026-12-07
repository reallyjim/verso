using System.Collections.Concurrent;

namespace Verso.Application.Lookup;

/// <summary>
/// Remembers ISBNs that no provider knew, for 24 hours, so repeated lookups (a scanner, a retry) do not
/// hammer the providers (docs/SPEC.md 8.4). Kept in memory: a restart only costs one extra lookup per ISBN.
/// Only real "not found" answers are cached, never failures. Registered as a singleton.
/// </summary>
public sealed class LookupMissCache
{
    public static readonly TimeSpan Duration = TimeSpan.FromHours(24);

    private readonly ConcurrentDictionary<string, DateTimeOffset> _expiresAt = new();

    public bool IsRecentMiss(string isbn13, DateTimeOffset now) =>
        _expiresAt.TryGetValue(isbn13, out var expiresAt) && expiresAt > now;

    public void Remember(string isbn13, DateTimeOffset now)
    {
        _expiresAt[isbn13] = now + Duration;

        // Drop expired entries now and then, so the dictionary cannot grow without bound.
        if (_expiresAt.Count % 256 == 0)
        {
            foreach (var (key, expiresAt) in _expiresAt)
            {
                if (expiresAt <= now)
                {
                    _expiresAt.TryRemove(key, out _);
                }
            }
        }
    }
}
