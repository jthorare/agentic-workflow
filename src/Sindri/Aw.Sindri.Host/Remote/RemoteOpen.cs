namespace Aw.Sindri.Host.Remote;

/// <summary>
/// Endpoint metadata of the remote port's routes that answer without a device credential: the page's files and the readiness answer (<see cref="Instance"/>),
/// and the pairing exchange (<see cref="Pairing"/>), which also needs the marker header. The gate decides on this metadata of the routed endpoint, never on
/// the request's path, so '/app/Pair' and '/app/pair/' are whatever routing says they are.
/// </summary>
internal sealed class RemoteOpen
{
    private RemoteOpen(bool pairing)
    {
        IsPairing = pairing;
    }

    /// <summary>A page file or the readiness answer.</summary>
    internal static RemoteOpen Instance { get; } = new(pairing: false);

    /// <summary>The pairing exchange.</summary>
    internal static RemoteOpen Pairing { get; } = new(pairing: true);

    /// <summary>Gets a value indicating whether this is the pairing exchange.</summary>
    internal bool IsPairing { get; }
}
