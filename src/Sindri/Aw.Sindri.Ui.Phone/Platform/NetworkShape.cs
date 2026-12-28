using System.Net;
using System.Net.Sockets;

namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>
/// Tells which path updates of the phone are another network. Compared are the interfaces in use by name and type, the places on them and the gateways,
/// so a switch from one Wi-Fi straight to another is told too. A place is an IPv4 address, or the first 64 bits of an IPv6 address: a temporary address
/// that rotates inside them is no change. A link-local address says nothing about the network. Two networks that give the same address and have the same
/// gateway look the same; the link's probe every 15 seconds is left to catch that.
/// </summary>
public sealed class NetworkShape
{
    private string? _last;

    /// <summary>Gets a value indicating whether the last update said that something can be reached. True before the first one.</summary>
    public bool HasNetwork { get; private set; } = true;

    /// <summary>Takes one path update.</summary>
    /// <param name="usable">Whether anything can be reached over it.</param>
    /// <param name="interfaces">The interfaces it has, in the phone's order, each as its name and type.</param>
    /// <param name="addresses">The addresses on those interfaces.</param>
    /// <param name="gateways">The addresses of its gateways.</param>
    /// <returns>True when it is another network than the last one.</returns>
    public bool Changed(bool usable, IReadOnlyList<string> interfaces, IReadOnlyList<IPAddress>? addresses, IReadOnlyList<string> gateways)
    {
        ArgumentNullException.ThrowIfNull(interfaces);
        ArgumentNullException.ThrowIfNull(gateways);

        // No network has no interfaces to keep, so whatever comes after it is told.
        var now = usable ? $"{string.Join(' ', interfaces)}|{Set((addresses ?? []).Where(one => !one.IsIPv6LinkLocal).Select(Place))}|{Set(gateways)}" : string.Empty;
        var changed = usable && _last is not null && !string.Equals(now, _last, StringComparison.Ordinal);
        (_last, HasNetwork) = (now, usable);
        return changed;
    }

    /// <summary>Says which interfaces carry the traffic, so only their addresses are read.</summary>
    /// <param name="interfaces">The interfaces of the path, in the phone's order, each as its name and type.</param>
    /// <returns>The names: the first one, and after a tunnel also what it runs over.</returns>
    public static IReadOnlyList<string> InUse(IReadOnlyList<string> interfaces) => throw new NotSupportedException();

    // The order the phone lists them in says nothing.
    private static string Set(IEnumerable<string> all) => string.Join(' ', all.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

    private static string Place(IPAddress address) => address.AddressFamily == AddressFamily.InterNetworkV6
        ? Convert.ToHexString(address.GetAddressBytes(), 0, 8)
        : address.ToString();
}
