using IPNetwork = System.Net.IPNetwork;
using Microsoft.AspNetCore.HttpOverrides;

namespace Verso.Api.Hosting;

/// <summary>
/// Running behind a reverse proxy that terminates HTTPS (docs/SPEC.md 15.1). The proxy tells the app the
/// original scheme and client address in X-Forwarded-Proto and X-Forwarded-For; honoring them makes
/// cookies Secure and HSTS apply when the browser used HTTPS, and logs show the real client.
/// </summary>
/// <remarks>
/// Those headers are believed only from a proxy on this machine or on a private network (a Docker network,
/// or the home LAN), never from the internet, where anyone could send them. A proxy on a public address is
/// not supported without changing <see cref="TrustedNetworks"/>.
/// </remarks>
public static class ReverseProxy
{
    public static readonly IReadOnlyList<IPNetwork> TrustedNetworks =
    [
        IPNetwork.Parse("127.0.0.0/8"),
        IPNetwork.Parse("10.0.0.0/8"),
        IPNetwork.Parse("172.16.0.0/12"),
        IPNetwork.Parse("192.168.0.0/16"),
        IPNetwork.Parse("::1/128"),
        IPNetwork.Parse("fc00::/7"),
    ];

    public static IServiceCollection AddVersoReverseProxySupport(this IServiceCollection services) =>
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var network in TrustedNetworks)
            {
                options.KnownIPNetworks.Add(network);
            }
        });
}
