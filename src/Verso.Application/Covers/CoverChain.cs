using Verso.Application.Lookup;
using Verso.Domain.Catalog;

namespace Verso.Application.Covers;

/// <summary>
/// What the cover chain knows about an edition (docs/SPEC.md 10.2). The Open Library cover IDs and work key are
/// not stored: they are read again from Open Library's record of the edition (<see cref="ICoverRecordSource"/>).
/// </summary>
public sealed record CoverQuery(
    string? Isbn13,
    string? Isbn10,
    string? Olid,
    IReadOnlyList<long> CoverIds,
    string? WorkKey,
    string? Language,
    BookFormat? Format);

/// <summary>A downloaded picture, not yet checked: <see cref="CoverResolver"/> decodes and re-encodes it.</summary>
public sealed record CoverCandidate(byte[] Data, string? ContentType, CoverSource Source);

/// <summary>
/// One step of the cover chain (docs/SPEC.md 10.1), implemented in Infrastructure. A provider whose
/// prerequisite is missing (no key, no identifier) returns null without calling anything. It throws
/// <see cref="BookProviderUnavailableException"/> when its source cannot be reached, so "no cover there" is
/// never confused with "could not ask".
/// </summary>
public interface ICoverProvider
{
    string Name { get; }

    /// <summary>What <see cref="CoverCandidate.Source"/> says for this step. Also tells the resolver which steps rank higher.</summary>
    CoverSource Source { get; }

    Task<CoverCandidate?> FindAsync(CoverQuery query, CancellationToken cancellationToken);
}

/// <summary>What Open Library's record of an edition says about its covers.</summary>
public sealed record CoverRecord(IReadOnlyList<long> CoverIds, string? WorkKey);

public interface ICoverRecordSource
{
    /// <summary>Reads the record behind an Open Library edition key (OLID). Null when there is no such record.</summary>
    Task<CoverRecord?> FindAsync(string olid, CancellationToken cancellationToken);
}

/// <summary>The in-process queue of editions waiting for a cover lookup (docs/SPEC.md 10.3).</summary>
public interface ICoverQueue
{
    /// <summary>Queues an edition. Never blocks and never fails; one already waiting is not queued twice.</summary>
    void Enqueue(Guid editionId);
}

/// <summary>How a run of the chain ended.</summary>
public enum CoverResolutionOutcome
{
    Found,

    /// <summary>Every step that could be asked had no usable cover.</summary>
    NotFound,

    /// <summary>No cover, but some step could not be asked, so "not found" would be a guess.</summary>
    Unavailable,
}

/// <param name="Jpeg">The checked, re-encoded picture. Set only when <paramref name="Outcome"/> is Found.</param>
public sealed record CoverResolution(CoverResolutionOutcome Outcome, byte[]? Jpeg = null, CoverSource? Source = null);

/// <summary>
/// Runs the cover providers in the order they are registered (docs/SPEC.md 10.2) and stops at the first
/// picture that is a real image of at least <see cref="CoverLimits.MinSide"/> pixels. The order is set in one
/// place, the dependency-injection registration; adding a source is adding a provider there.
/// </summary>
public sealed class CoverResolver(IEnumerable<ICoverProvider> providers, IImageProcessor images)
{
    private readonly ICoverProvider[] _chain = [.. providers];

    /// <summary>
    /// <paramref name="replacing"/> is the source of the cover the edition has now, if any: only the steps
    /// ranked before it are tried, so an existing cover is replaced only by a better one (docs/SPEC.md 10.4).
    /// </summary>
    public async Task<CoverResolution> ResolveAsync(CoverQuery query, CoverSource? replacing, CancellationToken cancellationToken)
    {
        var steps = replacing is { } current && Array.FindIndex(_chain, p => p.Source == current) is >= 0 and var rank
            ? _chain[..rank]
            : _chain;

        var anyUnavailable = false;
        foreach (var provider in steps)
        {
            CoverCandidate? candidate;
            try
            {
                candidate = await provider.FindAsync(query, cancellationToken);
            }
            catch (BookProviderUnavailableException)
            {
                anyUnavailable = true; // the provider logged the cause; try the next step
                continue;
            }

            if (candidate is null)
            {
                continue;
            }

            try
            {
                return new CoverResolution(CoverResolutionOutcome.Found, images.ToCoverJpeg(candidate.Data), candidate.Source);
            }
            catch (InvalidImageException)
            {
                // Not an image, or too small (a "no cover" picture): this step has no cover; try the next.
            }
        }

        return new CoverResolution(anyUnavailable ? CoverResolutionOutcome.Unavailable : CoverResolutionOutcome.NotFound);
    }
}
