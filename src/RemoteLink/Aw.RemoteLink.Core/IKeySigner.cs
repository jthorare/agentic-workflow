namespace Aw.RemoteLink.Core;

/// <summary>
/// The phone's key, as the transport needs it. The private half stays with the platform (the Secure Enclave on iOS, a file in tests):
/// the library only asks for signatures, so a key that can't leave its chip still signs in.
/// </summary>
public interface IKeySigner
{
    /// <summary>Gets the ssh algorithm name, such as <c>ecdsa-sha2-nistp256</c> or <c>ssh-ed25519</c>.</summary>
    public string Algorithm { get; }

    /// <summary>Gets the public key in ssh wire form (the bytes behind the base64 in an <c>authorized_keys</c> line).</summary>
    public ReadOnlyMemory<byte> PublicBlob { get; }

    /// <summary>Signs data.</summary>
    /// <param name="data">What to sign.</param>
    /// <returns>The raw signature in the form of <see cref="Algorithm"/>.</returns>
    public byte[] Sign(ReadOnlySpan<byte> data);
}
