using System.Security.Cryptography;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Infrastructure.Ssh;

namespace Aw.RemoteLink.Tests.Ssh;

/// <summary>A P-256 key that only signs, as a key in the Secure Enclave does: nothing can read its private half.</summary>
internal sealed class EnclaveKey : IKeySigner, ILinkKeys, IDisposable
{
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public string Algorithm => "ecdsa-sha2-nistp256";

    public ReadOnlyMemory<byte> PublicBlob
    {
        get
        {
            var q = _key.ExportParameters(includePrivateParameters: false).Q;
            return (byte[])[.. SshWire.Text("ecdsa-sha2-nistp256"u8), .. SshWire.Text("nistp256"u8), .. SshWire.Text([4, .. q.X!, .. q.Y!])];
        }
    }

    public byte[] Sign(ReadOnlySpan<byte> data) => _key.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

    public ValueTask<IKeySigner> KeyFor(ComputerId computer, CancellationToken cancellationToken) => ValueTask.FromResult<IKeySigner>(this);

    public void Dispose() => _key.Dispose();

    internal string Line(string comment) => $"{Algorithm} {Convert.ToBase64String(PublicBlob.Span)} {comment}\n";
}
