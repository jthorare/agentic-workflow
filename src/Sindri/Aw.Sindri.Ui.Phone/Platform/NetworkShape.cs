using System.Net;
using System.Net.Sockets;

namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>
/// Tells which path updates of the phone are another network: the interfaces in use differ by name or type, or with the same interfaces a known
/// address or gateway has gone, so a switch from one Wi-Fi straight to another is told too. One that is only added is the same network still coming up.
/// An address counts as its place: an IPv4 address, or the first 64 bits of an IPv6 address, so a temporary address that rotates inside them is no
/// change. A link-local address says nothing about the network. Two networks that give the same address and have the same gateway look the same; the
/// link's probe every 15 seconds is left to catch that.
/// </summary>
public sealed class NetworkShape
{
    private static readonly Seen _nothing = new(string.Empty, [], []);

    private Seen? _last;

    /// <summary>Gets a value indicating whether the last update said that something can be reached. True before the first one.</summary>
    public bool HasNetwork { get; private set; } = true;

    /// <summary>Takes one path update.</summary>
    /// <param name="usable">Whether anything can be reached over it.</param>
    /// <param name="interfaces">The interfaces it has, in the phone's order, each as its name and type.</param>
    /// <param name="addresses">The addresses on the interfaces in use, or null when they could not be read.</param>
    /// <param name="gateways">The addresses of its gateways.</param>
    /// <returns>True when it is another network than the last one.</returns>
    public bool Changed(bool usable, IReadOnlyList<string> interfaces, IReadOnlyList<IPAddress>? addresses, IReadOnlyList<string> gateways)
    {
        ArgumentNullException.ThrowIfNull(interfaces);
        ArgumentNullException.ThrowIfNull(gateways);

        if (!usable)
        {
            // No network has nothing to keep, so whatever comes after it is told.
            (_last, HasNetwork) = (_nothing, false);
            return false;
        }

        var names = string.Join(' ', interfaces);
        IReadOnlyList<string> routers = [.. gateways];
        IReadOnlyList<string>? places = addresses is null ? null : Places(addresses);
        var changed = _last is not null && Another(_last, names, places, routers);

        // Addresses that were not read keep the last ones. After a change those are the old network's, so none are kept.
        places ??= changed ? [] : _last?.Places ?? [];
        (_last, HasNetwork) = (new Seen(names, places, routers), true);
        return changed;
    }

    /// <summary>Says which interfaces carry the traffic, so only their addresses are read.</summary>
    /// <param name="interfaces">The interfaces of the path, in the phone's order, each as its name and type.</param>
    /// <returns>The names: the first one, and after a tunnel also what it runs over.</returns>
    public static IReadOnlyList<string> InUse(IReadOnlyList<string> interfaces)
    {
        ArgumentNullException.ThrowIfNull(interfaces);

        // A tunnel's own addresses stay when the Wi-Fi under it changes.
        var tunnels = interfaces.TakeWhile(one => one.EndsWith("/Other", StringComparison.Ordinal)).Count();
        return [.. interfaces.Take(tunnels + 1).Select(one => one.Split('/')[0])];
    }

    // The order the phone lists them in says nothing.
    private static bool Another(Seen last, string names, IReadOnlyList<string>? places, IReadOnlyList<string> gateways) =>
        !string.Equals(names, last.Interfaces, StringComparison.Ordinal)
        || last.Gateways.Except(gateways, StringComparer.Ordinal).Any()
        || (places is not null && last.Places.Except(places, StringComparer.Ordinal).Any());

    private static List<string> Places(IReadOnlyList<IPAddress> addresses) => [.. addresses.Where(one => !IsLinkLocal(one)).Select(Place)];

    private static bool IsLinkLocal(IPAddress address) =>
        address.IsIPv6LinkLocal || (address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes() is [169, 254, ..]);

    private static string Place(IPAddress address) => address.AddressFamily == AddressFamily.InterNetworkV6
        ? Convert.ToHexString(address.GetAddressBytes(), 0, 8)
        : address.ToString();

    private sealed record Seen(string Interfaces, IReadOnlyList<string> Places, IReadOnlyList<string> Gateways);
}
