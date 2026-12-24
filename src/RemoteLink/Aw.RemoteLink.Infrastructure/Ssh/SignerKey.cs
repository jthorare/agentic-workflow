using Aw.RemoteLink.Core;
using Renci.SshNet;
using Renci.SshNet.Security;

namespace Aw.RemoteLink.Infrastructure.Ssh;

/// <summary>The phone's key as SSH.NET's key source.</summary>
internal sealed class SignerKey(IKeySigner signer) : IPrivateKeySource
{
    public IReadOnlyCollection<HostAlgorithm> HostKeyAlgorithms { get; } = [new SignerAlgorithm(signer)];
}
