using Aw.Kernel;
using Aw.Sindri.Core.Control;

namespace Aw.Sindri.Core.Tunnel;

/// <summary>The host's remote listener, reached through a local forward on 127.0.0.1.</summary>
public interface ITunnelLink
{
    /// <summary>Asks who answers on the local port (the host's 'GET /app/ready', which needs no credential).</summary>
    /// <param name="localPort">The forward's local port.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Null while nothing answers; else the install id of the Sindri that answered, empty when what answered is not a Sindri remote port.</returns>
    public ValueTask<string?> Reached(int localPort, CancellationToken cancellationToken);

    /// <summary>Exchanges a pair code for a device token.</summary>
    /// <param name="localPort">The forward's local port.</param>
    /// <param name="code">The code the host minted over ssh.</param>
    /// <param name="deviceName">What the host lists this machine as.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The device and its token; SND-REMOTE-017 when the host didn't answer, 022 when its answer can't be read.</returns>
    public ValueTask<Result<PairedLink>> Pair(int localPort, PairCode code, string deviceName, CancellationToken cancellationToken);

    /// <summary>Asks the host who it is, as this device.</summary>
    /// <param name="localPort">The forward's local port.</param>
    /// <param name="token">This machine's device token.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The host's pid and epoch; SND-REMOTE-018 when the host refuses the token (revoked), 017 when nothing answered.</returns>
    public ValueTask<Result<Ping>> Check(int localPort, DeviceToken token, CancellationToken cancellationToken);
}
