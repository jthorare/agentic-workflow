namespace Aw.Sindri.Features.ConnectRemoteHost;

/// <summary>'sindri remote connect &lt;ssh host&gt;': keep a tunnel to the host's Sindri until the caller cancels.</summary>
/// <param name="Host">The ssh host as typed or picked.</param>
/// <param name="DeviceName">What the host lists this machine as when it pairs (this machine's name).</param>
public sealed record ConnectRemoteHostRequest(string Host, string DeviceName);
