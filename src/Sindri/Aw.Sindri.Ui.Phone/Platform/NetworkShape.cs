using System.Net;

namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>
/// Tells which path updates of the phone are another network: the interfaces in use differ from the last ones, by name or type. An update for a new
/// address or name server keeps them, and the app goes on as it is; the link's probe every 15 seconds catches a tunnel that died with it.
/// A switch from one Wi-Fi straight to another keeps them too, so it is not told: in a simulated run the link was seen as lost after about 50 seconds
/// (issue 6205).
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
    public bool Changed(bool usable, IReadOnlyList<string> interfaces, IReadOnlyList<IPAddress> addresses, IReadOnlyList<string> gateways)
    {
        ArgumentNullException.ThrowIfNull(interfaces);

        // No network has no interfaces to keep, so whatever comes after it is told.
        var now = usable ? string.Join(' ', interfaces) : string.Empty;
        var changed = usable && _last is not null && !string.Equals(now, _last, StringComparison.Ordinal);
        (_last, HasNetwork) = (now, usable);
        return changed;
    }
}
