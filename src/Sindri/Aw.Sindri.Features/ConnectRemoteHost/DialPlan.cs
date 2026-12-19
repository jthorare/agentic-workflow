namespace Aw.Sindri.Features.ConnectRemoteHost;

/// <summary>What one dial starts from.</summary>
/// <param name="LastPort">The host's last local port, reused when free.</param>
/// <param name="DeviceName">The name to pair as.</param>
internal sealed record DialPlan(int? LastPort, string DeviceName)
{
    /// <summary>Gets the install id this computer paired with (the entry's), or null before the first connect. A host that names another one is refused before any traffic.</summary>
    internal string? Known { get; init; }

    /// <summary>Gets a value indicating whether this dial may pair: only the first dial of a connect a person asked for. The reconnect loop never pairs (a revoked device must not pair itself again).</summary>
    internal bool MayPair { get; init; }
}
