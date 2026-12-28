using Aw.Kernel;

namespace Aw.Sindri.Core.Tunnel;

/// <summary>Asks the person's ssh what a host name means.</summary>
public interface ISshResolver
{
    /// <summary>What ssh resolves the host to ('ssh -G'), with no connection.</summary>
    /// <param name="host">The host.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The resolved host; SND-REMOTE-010 when this machine has no ssh, SND-REMOTE-013 when ssh can't make sense of the host.</returns>
    public ValueTask<Result<SshResolved>> Resolve(SshHost host, CancellationToken cancellationToken);
}
