namespace Aw.RemoteLink.Core;

/// <summary>The host key this phone trusts for one computer.</summary>
/// <param name="Type">The key type as ssh names it, such as 'ssh-ed25519'.</param>
/// <param name="Sha256">The SHA-256 fingerprint, base64 without padding: the text after 'SHA256:' in 'ssh-keygen -lf'.</param>
public sealed record HostKeyPin(string Type, string Sha256);
