using System.Security.Cryptography;
using Aw.Sindri.Ui.Phone.Storage;

namespace Aw.Sindri.Ui.Phone.Tests.Storage;

/// <summary>The chip's two byte forms against .NET's own P-256, which stands in for the chip.</summary>
[Trait("Lane", "unit")]
public sealed class EnclaveWireTests
{
    [Fact]
    public void A_signature_keeps_both_numbers_at_32_bytes_however_short_they_are()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        for (var i = 0; i < 600; i++)
        {
            byte[] data = [(byte)i, (byte)(i >> 8)];
            var raw = EnclaveWire.RawSignature(key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
            Assert.Equal(64, raw.Length);
            Assert.True(key.VerifyData(data, raw, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        }
    }

    [Fact]
    public void A_short_number_is_filled_up_in_front()
    {
        var raw = EnclaveWire.RawSignature([0x30, 0x06, 0x02, 0x01, 0x05, 0x02, 0x01, 0x07]);
        Assert.Equal((5, 7), (raw[31], raw[63]));
        Assert.Equal(12, raw.Sum(static b => b));
    }

    [Fact]
    public void The_public_key_is_three_ssh_strings()
    {
        byte[] point = [4, .. Enumerable.Repeat((byte)1, 64)];
        var blob = EnclaveWire.PublicBlob(point);
        Assert.Equal([0, 0, 0, 19, .. "ecdsa-sha2-nistp256"u8, 0, 0, 0, 8, .. "nistp256"u8, 0, 0, 0, 65, .. point], blob);
        _ = Assert.Throws<ArgumentException>(static () => EnclaveWire.PublicBlob([2, 1]));
    }
}
