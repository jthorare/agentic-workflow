using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Aw.RemoteLink.Core;

namespace PhoneHost.Testing;

// A P-256 key that only signs, as the Secure Enclave's does.
internal sealed class SoftKey : IKeySigner
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public string Algorithm => "ecdsa-sha2-nistp256";

    public ReadOnlyMemory<byte> PublicBlob
    {
        get
        {
            var q = _key.ExportParameters(includePrivateParameters: false).Q;
            return (byte[])[.. Field(Encoding.ASCII.GetBytes(Algorithm)), .. Field("nistp256"u8.ToArray()), .. Field([4, .. q.X!, .. q.Y!])];
        }
    }

    public byte[] Sign(ReadOnlySpan<byte> data) => _key.SignData(data.ToArray(), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

    private static byte[] Field(byte[] bytes)
    {
        var all = new byte[4 + bytes.Length];
        BinaryPrimitives.WriteUInt32BigEndian(all, (uint)bytes.Length);
        bytes.CopyTo(all, 4);
        return all;
    }
}
