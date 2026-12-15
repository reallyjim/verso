using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Verso.Application.Activity;

namespace Verso.Infrastructure.Persistence;

/// <summary>
/// Runs <see cref="PurgeOldActivity"/> shortly after start and then once a day (docs/SPEC.md 12.9). A failure is
/// logged and tried again the next day; it never stops the app.
/// </summary>
public sealed class ActivityRetentionWorker(IServiceScopeFactory scopes, TimeProvider time, ILogger<ActivityRetentionWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromDays(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // A short pause first, so the job does not compete with startup (migrations, admin bootstrap).
            await Task.Delay(TimeSpan.FromMinutes(2), time, stoppingToken);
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
            var removed = await scope.ServiceProvider.GetRequiredService<PurgeOldActivity>().HandleAsync(cancellationToken);
            logger.LogInformation("Activity retention removed {Count} entries", removed);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "The activity log retention job failed; it will run again tomorrow");
        }
    }
}
