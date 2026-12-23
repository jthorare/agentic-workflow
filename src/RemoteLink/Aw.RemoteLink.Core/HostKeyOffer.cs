namespace Aw.RemoteLink.Core;

/// <summary>The host key a computer showed while the connection opened. The transport reports it; the link decides what it means.</summary>
/// <param name="Type">The key type as ssh names it, such as 'ssh-ed25519'.</param>
/// <param name="Sha256">The SHA-256 fingerprint, base64 without padding.</param>
/// <param name="Bits">The key size in bits, or 0 when the transport doesn't know it.</param>
public sealed record HostKeyOffer(string Type, string Sha256, int Bits);
