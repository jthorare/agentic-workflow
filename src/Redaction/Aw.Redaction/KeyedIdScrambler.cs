using System.Security.Cryptography;
using System.Text;

namespace Aw.Redaction;

/// <summary>Produces stable tokens for identifiers on one machine.</summary>
public sealed class KeyedIdScrambler
{
    private readonly byte[] _key;

    /// <summary>Creates a scrambler with its own copy of the key.</summary>
    /// <param name="secret">A random per-machine key of at least 16 bytes.</param>
    public KeyedIdScrambler(byte[] secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        if (secret.Length < 16 || !secret.AsSpan().ContainsAnyExcept((byte)0))
        {
            throw new ArgumentException("The machine key must contain at least 16 bytes and cannot be all zeros.", nameof(secret));
        }

        _key = (byte[])secret.Clone();
    }

    /// <summary>Replaces the identifier with a prefixed, truncated HMAC-SHA256 token.</summary>
    /// <param name="id">The original identifier.</param>
    /// <param name="prefix">One of f, s, w, v, e or r. Other values map to f.</param>
    /// <returns>A prefix, a colon and 16 lowercase hex digits.</returns>
    public Cleaned Scramble(string id, string prefix = "f")
    {
        ArgumentNullException.ThrowIfNull(id);
        var kind = prefix is { Length: 1 } && prefix[0] is 's' or 'w' or 'v' or 'e' or 'r' ? prefix : "f";
        var data = Encoding.UTF8.GetBytes(kind + "\n" + id);
        Span<byte> digest = stackalloc byte[HMACSHA256.HashSizeInBytes];
        _ = HMACSHA256.HashData(_key, data, digest);
        return new Cleaned(kind + ":" + Convert.ToHexStringLower(digest[..8]));
    }
}
