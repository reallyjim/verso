using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Verso.Application.Trash;

namespace Verso.Infrastructure.Persistence;

/// <summary>
/// Runs <see cref="PurgeExpiredTrash"/> shortly after start and then once a day (docs/SPEC.md 12.8). A
/// failure is logged and tried again the next day; it never stops the app.
/// </summary>
public sealed class TrashPurgeWorker(IServiceScopeFactory scopes, TimeProvider time, ILogger<TrashPurgeWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // A short pause first, so the purge does not compete with startup (migrations, admin bootstrap).
            await Task.Delay(TimeSpan.FromMinutes(1), time, stoppingToken);
            using var timer = new PeriodicTimer(Every, time);
            do
            {
                await RunOnceAsync(stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The app is stopping.
        }
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var purged = await scope.ServiceProvider.GetRequiredService<PurgeExpiredTrash>().HandleAsync(cancellationToken);
            logger.LogInformation("Trash purge removed {Count} copies", purged);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "The Trash purge failed; it will run again tomorrow");
        }
    }
}
