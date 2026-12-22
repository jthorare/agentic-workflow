namespace Aw.RemoteLink.Core;

/// <summary>Where the transport connects.</summary>
/// <param name="Host">The host name or address.</param>
/// <param name="Port">The ssh port.</param>
/// <param name="User">The login name.</param>
public sealed record SshEndpoint(string Host, int Port, string User);
