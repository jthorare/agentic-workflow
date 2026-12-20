using Aw.Kernel;

namespace Aw.Sindri.Core.Tunnel;

/// <summary>
/// ssh, as the tunnel uses it (tunnel design 1 to 4). Every failure comes back as the error the person reads: ssh missing (SND-REMOTE-010), an untrusted host key
/// (011), a refused login (012), an unreachable host (013), no Sindri on the host (014), an answer this build can't read (022).
/// </summary>
public interface IRemoteHostShell
{
    /// <summary>What ssh resolves the host to ('ssh -G'), with no connection.</summary>
    /// <param name="host">The host.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The resolved host.</returns>
    public ValueTask<Result<SshResolved>> Resolve(SshHost host, CancellationToken cancellationToken);

    /// <summary>Reads the host's remote-access state over ssh.</summary>
    /// <param name="host">The host.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The state.</returns>
    public ValueTask<Result<HostRemoteState>> Status(SshHost host, CancellationToken cancellationToken);

    /// <summary>Has the host mint a pair code over the same ssh login.</summary>
    /// <param name="host">The host.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The code.</returns>
    public ValueTask<Result<PairCode>> Pair(SshHost host, CancellationToken cancellationToken);

    /// <summary>Starts the port forward.</summary>
    /// <param name="host">The host.</param>
    /// <param name="ports">Both ends.</param>
    /// <returns>The running ssh, or SND-REMOTE-010 when ssh can't be started.</returns>
    public Result<ITunnelProcess> Open(SshHost host, TunnelPorts ports);
}
