using System.Net;
using System.Net.Sockets;
using Verso.Infrastructure.BookProviders;

namespace Verso.Infrastructure.Covers;

/// <summary>
/// Which addresses a cover may be fetched from (docs/SPEC.md 10.5). A cover URL comes from third-party data and
/// must not make the server fetch arbitrary addresses: only <c>https</c>, only the cover sources' own hosts
/// (Open Library and the archive.org servers it redirects to, Google Books and Google's image hosts,
/// LibraryThing), and never a private, loopback or link-local address. The downloader asks again for every
/// redirect hop.
/// </summary>
public sealed class CoverUrlPolicy(BookProviderOptions options)
{
    private static readonly string[] Hosts =
        ["covers.openlibrary.org", "openlibrary.org", "archive.org", "books.google.com", "covers.librarything.com"];

    // Open Library redirects to the Internet Archive's storage servers (ia800000.us.archive.org, ...); Google
    // Books serves images from several Google hosts.
    private static readonly string[] HostSuffixes = [".archive.org", ".googleusercontent.com", ".gstatic.com"];

    /// <summary>
    /// Hosts of the base URL overrides (a stub server in end-to-end tests). Allowed over plain http and on
    /// private addresses, which is also why a real deployment never sets the overrides.
    /// </summary>
    private readonly HashSet<string> _overrideHosts = new[] { options.OpenLibraryBaseUrl, options.OpenLibraryCoversBaseUrl, options.GoogleBooksBaseUrl }
        .OfType<Uri>().Select(u => u.Host).ToHashSet(StringComparer.OrdinalIgnoreCase);

    public bool AllowsPrivateAddresses => _overrideHosts.Count > 0;

    public bool IsAllowed(Uri url)
    {
        if (!url.IsAbsoluteUri || !string.IsNullOrEmpty(url.UserInfo))
        {
            return false;
        }

        var host = url.IdnHost.ToLowerInvariant();
        if (_overrideHosts.Contains(host))
        {
            return url.Scheme is "https" or "http";
        }

        return url.Scheme == "https"
            && (Hosts.Contains(host) || HostSuffixes.Any(host.EndsWith))
            && !(IPAddress.TryParse(host, out var address) && PrivateAddress.IsPrivate(address));
    }
}

public static class PrivateAddress
{
    /// <summary>Loopback, private (RFC 1918 and unique local), link-local, shared (CGNAT), multicast and unspecified addresses.</summary>
    public static bool IsPrivate(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)
            || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast)
        {
            return true;
        }

        var bytes = address.GetAddressBytes();
        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork =>
                bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 169 && bytes[1] == 254)
                || (bytes[0] == 100 && bytes[1] is >= 64 and <= 127)
                || bytes[0] >= 224,
            AddressFamily.InterNetworkV6 => (bytes[0] & 0xFE) == 0xFC, // fc00::/7
            _ => true,
        };
    }

    /// <summary>
    /// Connects like the default handler, but to public addresses only. Checking the address the name resolves
    /// to, at the moment of connecting, also stops a host name that points at an internal address.
    /// </summary>
    public static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var addresses = (await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken))
            .Where(a => !IsPrivate(a))
            .ToArray();
        if (addresses.Length == 0)
        {
            throw new HttpRequestException("Refused to connect to a private or local address.");
        }

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
