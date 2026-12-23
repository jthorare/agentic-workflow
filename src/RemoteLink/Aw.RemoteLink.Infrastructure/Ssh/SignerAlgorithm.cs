using Aw.RemoteLink.Core;
using Renci.SshNet.Security;

namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>Shows SSH.NET a key whose private half it never gets: the public blob, and a call that signs.</summary>
internal sealed class SignerAlgorithm(IKeySigner signer) : HostAlgorithm(signer.Algorithm)
{
    public override byte[] Data => signer.PublicBlob.ToArray();

    public override byte[] Sign(byte[] data) => SshWire.Signature(signer.Algorithm, signer.Sign(data));

    public override bool VerifySignature(byte[] data, byte[] signature) => throw new NotSupportedException("a sign-in key only signs");
}
