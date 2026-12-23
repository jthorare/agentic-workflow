namespace Aw.Sindri.Features.DisconnectRemoteHost;

/// <summary>'sindri remote disconnect &lt;ssh host&gt; [--forget]': end the host's tunnel; with forget, also drop its entry and device token.</summary>
/// <param name="Host">The ssh host.</param>
/// <param name="Forget">True to remove the host's folder, so the next connect pairs anew.</param>
public sealed record DisconnectRemoteHostRequest(string Host, bool Forget);
