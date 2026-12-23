namespace Aw.Sindri.Features.ConnectRemoteHost;

/// <summary>'sindri remote connect &lt;ssh host&gt;': keep a tunnel to the host's Sindri until the caller cancels.</summary>
/// <param name="Host">The ssh host as typed or picked.</param>
/// <param name="Pair">False when nobody asked for this connect (the app starting its saved hosts): it then never pairs, and a lost credential ends in "needs you".</param>
/// <param name="DeviceName">What the host lists this machine as when it pairs (this machine's name).</param>
public sealed record ConnectRemoteHostRequest(string Host, string DeviceName, bool Pair = true);
