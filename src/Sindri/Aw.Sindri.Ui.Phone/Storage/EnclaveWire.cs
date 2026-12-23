using System.Buffers.Binary;
using System.Formats.Asn1;
using System.Numerics;

namespace Aw.Sindri.Ui.Phone.Storage;

/// <summary>Turns what a phone's security chip gives for a P-256 key into what ssh takes.</summary>
#pragma warning disable MA0182 // why: only the iPhone head uses it, and that project builds on a Mac
internal static class EnclaveWire
#pragma warning restore MA0182
{
    internal const string Algorithm = "ecdsa-sha2-nistp256";
    private const int Coordinate = 32;
    private const int PointLength = 1 + (2 * Coordinate);
    private const byte Uncompressed = 4;

    /// <summary>Makes the ssh form of a public key.</summary>
    /// <param name="point">The point as the chip gives it (X9.63): 4, then x and y.</param>
    /// <returns>The bytes behind the base64 of an 'authorized_keys' line.</returns>
    internal static byte[] PublicBlob(ReadOnlySpan<byte> point) =>
        point.Length == PointLength && point[0] == Uncompressed
            ? [.. Text("ecdsa-sha2-nistp256"u8), .. Text("nistp256"u8), .. Text(point)]
            : throw new ArgumentException("not an uncompressed P-256 point", nameof(point));

    /// <summary>Makes r and s, 32 bytes each, from the DER form the chip signs in.</summary>
    /// <param name="der">The signature.</param>
    /// <returns>64 bytes.</returns>
    internal static byte[] RawSignature(ReadOnlySpan<byte> der)
    {
        var both = new AsnReader(der.ToArray(), AsnEncodingRules.DER).ReadSequence();
        var raw = new byte[2 * Coordinate];
        Put(both.ReadInteger(), raw.AsSpan(0, Coordinate));
        Put(both.ReadInteger(), raw.AsSpan(Coordinate));
        both.ThrowIfNotEmpty();
        return raw;
    }

    // Right-aligned: a number with a small first byte comes shorter than 32 bytes.
    private static void Put(BigInteger number, Span<byte> slot)
    {
        var bytes = number.ToByteArray(isUnsigned: true, isBigEndian: true);
        bytes.CopyTo(slot[(slot.Length - bytes.Length)..]);
    }

    private static byte[] Text(ReadOnlySpan<byte> bytes)
    {
        var all = new byte[sizeof(uint) + bytes.Length];
        BinaryPrimitives.WriteUInt32BigEndian(all, (uint)bytes.Length);
        bytes.CopyTo(all.AsSpan(sizeof(uint)));
        return all;
    }
}
