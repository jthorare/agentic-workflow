namespace Aw.Redaction;

/// <summary>Produces stable tokens for identifiers on one machine.</summary>
public sealed class KeyedIdScrambler
{
    /// <summary>Creates a scrambler with its own copy of the key.</summary>
    /// <param name="secret">The nonempty per-machine secret.</param>
    public KeyedIdScrambler(byte[] secret)
    {
        throw new NotSupportedException();
    }

    /// <summary>Replaces the identifier with a prefixed, truncated HMAC-SHA256 token.</summary>
    /// <param name="id">The original identifier.</param>
    /// <param name="prefix">One of f, s, w, v, e or r. Other values map to f.</param>
    /// <returns>A prefix, a colon and 16 lowercase hex digits.</returns>
    public Cleaned Scramble(string id, string prefix = "f") => throw new NotSupportedException();
}
