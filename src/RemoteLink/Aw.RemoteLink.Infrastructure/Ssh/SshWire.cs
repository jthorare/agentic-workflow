using System.Buffers.Binary;

namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>The two ssh wire forms a signature needs: a string (length, then bytes) and a positive big number.</summary>
internal static class SshWire
{
    private const string EcdsaPrefix = "ecdsa-sha2-";

    /// <summary>Wraps a raw signature as ssh sends it. An ECDSA signature arrives as r and s of equal length, one after the other.</summary>
    internal static byte[] Signature(string algorithm, ReadOnlySpan<byte> raw)
    {
        var half = raw.Length / 2;
        var body = algorithm.StartsWith(EcdsaPrefix, StringComparison.Ordinal) ? [.. Number(raw[..half]), .. Number(raw[half..])] : raw.ToArray();
        return [.. Text(System.Text.Encoding.ASCII.GetBytes(algorithm)), .. Text(body)];
    }

    internal static byte[] Text(ReadOnlySpan<byte> bytes)
    {
        var all = new byte[sizeof(uint) + bytes.Length];
        BinaryPrimitives.WriteUInt32BigEndian(all, (uint)bytes.Length);
        bytes.CopyTo(all.AsSpan(sizeof(uint)));
        return all;
    }

    // No leading zeros, and one zero in front when the top bit is set: without it the number would read as negative.
    internal static byte[] Number(ReadOnlySpan<byte> bigEndian)
    {
        var digits = bigEndian.TrimStart((byte)0);
        return digits.Length > 0 && (digits[0] & 0x80) != 0 ? Text([0, .. digits]) : Text(digits);
    }
}
