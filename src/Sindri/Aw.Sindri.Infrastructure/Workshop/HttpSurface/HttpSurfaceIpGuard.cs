using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace Aw.Sindri.Infrastructure.Workshop.HttpSurface;

/// <summary>SSRF IP-address policy and validated TCP connector for <see cref="LoopbackHttpSurfaceTransport"/>.</summary>
internal static class HttpSurfaceIpGuard
{
    /// <summary>Per-request option marking whether the target is an Owned loopback world.</summary>
    internal static readonly HttpRequestOptionsKey<bool> OwnedOptionKey = new("Aw.Sindri.Workshop.OwnedTarget");

    /// <summary>Resolves <paramref name="context"/> and connects only to an IP permitted for its Owned/non-Owned mode.</summary>
    /// <param name="context">SocketsHttpHandler connection context.</param>
    /// <param name="cancellationToken">Cancels DNS or socket connection.</param>
    /// <returns>Connected network stream.</returns>
    internal static async ValueTask<Stream> ConnectValidatedAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var ownedOnly = context.InitialRequestMessage.Options.TryGetValue(OwnedOptionKey, out var owned) && owned;
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken).ConfigureAwait(false);
        if (addresses.Length == 0)
        {
            throw new HttpRequestException($"host '{context.DnsEndPoint.Host}' resolved to no IP addresses");
        }

        var permitted = PickPermittedAddress(addresses, context.DnsEndPoint.Host, ownedOnly);
#pragma warning disable CA2000 // why: NetworkStream takes ownership via ownsSocket: true; catch disposes on failure
        var socket = new Socket(permitted.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
#pragma warning restore CA2000
        try
        {
            await socket.ConnectAsync(new IPEndPoint(permitted, context.DnsEndPoint.Port), cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Returns true when <paramref name="address"/> is permitted under <paramref name="ownedLoopbackOnly"/>.</summary>
    /// <param name="address">Resolved IP address.</param>
    /// <param name="ownedLoopbackOnly">True for Owned loopback worlds; false for non-Owned targets.</param>
    /// <returns>True if allowed, false if blocked.</returns>
    internal static bool IsPermitted(IPAddress address, bool ownedLoopbackOnly)
    {
        ArgumentNullException.ThrowIfNull(address);
        var normalized = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        if (ownedLoopbackOnly)
        {
            return IPAddress.IsLoopback(normalized);
        }

        if (IPAddress.IsLoopback(normalized))
        {
            return false;
        }

        return normalized.AddressFamily == AddressFamily.InterNetwork
            ? !IsBlockedIpv4(normalized.GetAddressBytes())
            : !IsBlockedIpv6(normalized);
    }

    private static IPAddress PickPermittedAddress(IPAddress[] addresses, string host, bool ownedOnly)
    {
        foreach (var address in addresses)
        {
            if (!IsPermitted(address, ownedOnly))
            {
                var scope = ownedOnly ? "non-loopback" : "private/link-local/loopback";
                throw new HttpRequestException(string.Create(CultureInfo.InvariantCulture, $"blocked {scope} address '{address}' for host '{host}'"));
            }
        }

        return addresses[0];
    }

    private static bool IsBlockedIpv4(byte[] b) =>
        IsIpv4PrivateOrLoopback(b) || IsIpv4LinkLocalOrSpecial(b);

    private static bool IsIpv4PrivateOrLoopback(byte[] b) =>
        b[0] is 0 or 10 or 127
        || (b[0] == 172 && b[1] is >= 16 and <= 31)
        || (b[0] == 192 && b[1] == 168);

    private static bool IsIpv4LinkLocalOrSpecial(byte[] b) =>
        (b[0] == 169 && b[1] == 254)
        || (b[0] == 100 && b[1] is >= 64 and <= 127)
        || b[0] >= 224;

    private static bool IsBlockedIpv6(IPAddress address)
    {
        if (address.Equals(IPAddress.IPv6None) || address.Equals(IPAddress.IPv6Any) || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast)
        {
            return true;
        }

        var b = address.GetAddressBytes();
        return (b[0] & 0xfe) == 0xfc;
    }
}
