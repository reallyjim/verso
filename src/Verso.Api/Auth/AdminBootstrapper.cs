using Microsoft.Extensions.Options;
using Verso.Api.Configuration;
using Verso.Application.Accounts;

namespace Verso.Api.Auth;

/// <summary>Runs <see cref="BootstrapAdmin"/> once at startup. A failure stops the app with a clear message.</summary>
public sealed class AdminBootstrapper(IServiceScopeFactory scopes, IOptions<VersoSettings> settings, ILogger<AdminBootstrapper> logger)
    : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var bootstrap = scope.ServiceProvider.GetRequiredService<BootstrapAdmin>();
        var outcome = await bootstrap.HandleAsync(settings.Value.AdminEmail, settings.Value.AdminInitialPassword, cancellationToken);
        if (outcome == BootstrapOutcome.AdminCreated)
        {
            logger.LogInformation("Created the first admin account from ADMIN_EMAIL; the password must be changed at first sign-in");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
