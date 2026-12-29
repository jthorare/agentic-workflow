using System.Net;
using System.Net.Sockets;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Tells a host that only answers on the person's own network: a .local name or a private or link-local address.</summary>
internal static class PrivateHost
{
    private static readonly IPNetwork[] _private =
        [IPNetwork.Parse("10.0.0.0/8"), IPNetwork.Parse("172.16.0.0/12"), IPNetwork.Parse("192.168.0.0/16"), IPNetwork.Parse("169.254.0.0/16")];

    /// <summary>Whether the host is such a one.</summary>
    /// <param name="host">The host name or address.</param>
    /// <returns>True for a .local name, 10/8, 172.16/12, 192.168/16, 169.254/16, fc00::/7 and fe80::/10.</returns>
    internal static bool Is(string host)
    {
        if (!IPAddress.TryParse(host, out var address))
        {
            // why: "studio.local." is the same name written in full. A one-word name stays out: it may answer away from home
            return host.TrimEnd('.').EndsWith(".local", StringComparison.OrdinalIgnoreCase);
        }

        var plain = address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
        return plain.AddressFamily == AddressFamily.InterNetworkV6
            ? plain.IsIPv6LinkLocal || plain.IsIPv6UniqueLocal
            : _private.Any(n => n.Contains(plain));
    }
}
