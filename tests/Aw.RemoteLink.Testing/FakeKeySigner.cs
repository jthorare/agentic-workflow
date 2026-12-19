using System.Security.Cryptography;
using System.Text;
using Aw.RemoteLink.Core;

namespace Aw.RemoteLink.Testing;

/// <summary>A deterministic key for tests: its blob comes from a seed, its "signature" is a hash. It stands for a key whose private half never leaves the platform.</summary>
public sealed class FakeKeySigner : IKeySigner
{
    private readonly byte[] _blob;

    /// <summary>Makes a key from a seed.</summary>
    /// <param name="seed">Any text; the same seed gives the same key.</param>
    /// <param name="algorithm">The algorithm name.</param>
    public FakeKeySigner(string seed, string algorithm = "ssh-ed25519")
    {
        Algorithm = algorithm;
        _blob = SHA256.HashData(Encoding.UTF8.GetBytes("blob:" + seed));
    }

    /// <inheritdoc />
    public string Algorithm { get; }

    /// <inheritdoc />
    public ReadOnlyMemory<byte> PublicBlob => _blob;

    /// <summary>Gets how many signatures were asked for.</summary>
    public int Signed { get; private set; }

    /// <summary>Gets the base64 of the public blob, as it appears in an <c>authorized_keys</c> line.</summary>
    public string Base64 => Convert.ToBase64String(_blob);

    /// <inheritdoc />
    public byte[] Sign(ReadOnlySpan<byte> data)
    {
        Signed++;
        return SHA256.HashData(data);
    }
}
