namespace Aw.Sindri.Core.Tunnel;

/// <summary>This machine's device token for one host. Stored owner-only in the host's folder and sent with each request through the tunnel; never printed.</summary>
/// <param name="Value">The token.</param>
public sealed record DeviceToken(string Value)
{
    /// <inheritdoc />
    public override string ToString() => "DeviceToken(hidden)";
}
