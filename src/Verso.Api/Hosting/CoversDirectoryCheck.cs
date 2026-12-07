using Microsoft.Extensions.Options;
using Verso.Api.Configuration;
using Verso.Infrastructure.Covers;

namespace Verso.Api.Hosting;

/// <summary>
/// Checks at startup that COVERS_PATH can be written, so a wrong setting stops the app with a clear message
/// rather than failing the first lookup or photo upload. Runs before the app takes requests.
/// </summary>
public sealed class CoversDirectoryCheck(IOptions<VersoSettings> settings) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        FileSystemCoverStorage.EnsureWritable(settings.Value.CoversPath);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
