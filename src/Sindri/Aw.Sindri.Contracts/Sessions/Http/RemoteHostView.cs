using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>One host as 'sindri remote list' shows it. The device token is never part of it.</summary>
/// <param name="Host">The ssh host.</param>
/// <param name="Phase">Where its tunnel stands now.</param>
/// <param name="Target">What ssh resolves it to, or null before the first connect.</param>
/// <param name="LocalPort">The local port while connected, else null.</param>
/// <param name="Paired">True when this machine holds a device token for it.</param>
/// <param name="Code">The error code behind a reconnect or a stop, else null.</param>
/// <param name="Reason">That error's text, else null.</param>
public sealed record RemoteHostView(string Host, TunnelPhase Phase, string? Target, int? LocalPort, bool Paired, string? Code, string? Reason)
{
    /// <inheritdoc />
    public override string ToString() => "RemoteHostView(hidden)";
}
