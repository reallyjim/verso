using Microsoft.Extensions.DependencyInjection;
using Verso.Application.Accounts;

namespace Verso.Application;

public static class ApplicationRegistration
{
    /// <summary>Registers the use cases. Each is a small class with a HandleAsync method, resolved per request.</summary>
    public static IServiceCollection AddVersoApplication(this IServiceCollection services, Func<IServiceProvider, Uri> appBaseUrl)
    {
        services.AddSingleton(provider => new AppUrls(appBaseUrl(provider)));
        services.AddScoped<BootstrapAdmin>();
        services.AddScoped<CreateInvitation>();
        services.AddScoped<ListInvitations>();
        services.AddScoped<RevokeInvitation>();
        services.AddScoped<CheckInvitation>();
        services.AddScoped<AcceptInvitation>();
        return services;
    }
}
