using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Verso.Application.Covers;

namespace Verso.Infrastructure.Covers;

/// <summary>
/// The in-process queue of docs/SPEC.md 10.3: a <see cref="Channel{T}"/> read by <see cref="CoverWorker"/>.
/// An edition already waiting is not queued twice.
/// </summary>
public sealed class ChannelCoverQueue : ICoverQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });
    private readonly HashSet<Guid> _waiting = [];
    private readonly Lock _lock = new();

    public void Enqueue(Guid editionId)
    {
        lock (_lock)
        {
            if (!_waiting.Add(editionId))
            {
                return;
            }
        }

        _channel.Writer.TryWrite(editionId);
    }

    public async IAsyncEnumerable<Guid> ReadAllAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var id in _channel.Reader.ReadAllAsync(cancellationToken))
        {
            lock (_lock)
            {
                _waiting.Remove(id); // from now on it may be queued again, e.g. by a refresh while it runs
            }

            yield return id;
        }
    }
}

/// <summary>
/// Looks covers up one edition at a time, in the background (docs/SPEC.md 10.3). On startup it first queues
/// every edition still Pending, so a restart never strands one. A failure is logged and the edition stays
/// Pending (the next restart or "Find missing covers" retries it); it never stops the worker or the app.
/// </summary>
public sealed class CoverWorker(ChannelCoverQueue queue, IServiceScopeFactory scopes, ILogger<CoverWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using (var scope = scopes.CreateAsyncScope())
            {
                var queued = await scope.ServiceProvider.GetRequiredService<RequeuePendingCovers>().HandleAsync(stoppingToken);
                logger.LogInformation("Queued {Count} editions with a cover lookup that had not finished", queued);
            }

            await foreach (var editionId in queue.ReadAllAsync(stoppingToken))
            {
                await ProcessAsync(editionId, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is stopping.
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "The cover worker stopped because of an error");
        }
    }

    private async Task ProcessAsync(Guid editionId, CancellationToken cancellationToken)
    {
        // The result is applied to a fresh copy of the edition, so a clash with the user saving the same
        // edition in that instant is rare. Then once more; after that the edition stays Pending.
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ResolveEditionCover>().HandleAsync(editionId, cancellationToken);
                return;
            }
            catch (DbUpdateConcurrencyException) when (attempt == 1)
            {
                // try again
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogError(exception, "The cover lookup for edition {EditionId} failed", editionId);
                return;
            }
        }
    }
}
