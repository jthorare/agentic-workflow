namespace Aw.Sindri.Features.DisconnectRemoteHost;

/// <summary>What a disconnect did. The host's own Sindri is never touched.</summary>
/// <param name="Host">The ssh host.</param>
/// <param name="Stopped">True when a keeper or a left-over ssh was running and was ended.</param>
/// <param name="Forgotten">True when the host's entry and device token were removed.</param>
public sealed record DisconnectRemoteHostResponse(string Host, bool Stopped, bool Forgotten);
