using Aw.Kernel;

namespace Aw.Sindri.Core.Tunnel;

/// <summary>Keeps the tunnel to the Sindri on one host. The caller holds the host's lock.</summary>
public interface IHostTunnel
{
    /// <summary>
    /// Connects, pairs when it may, and makes a dropped tunnel again, until the caller cancels or a person must do something. It writes each change to the host's
    /// entry and tells the <see cref="ITunnelWatcher"/>. When it returns, its ssh is closed and the published record is gone; the caller writes the last phase.
    /// </summary>
    /// <param name="entry">The host's entry, which names this keeper.</param>
    /// <param name="to">What ssh makes of the host's name.</param>
    /// <param name="deviceName">The name the host lists this computer under.</param>
    /// <param name="pair">Whether this connect may pair. A reconnect never does.</param>
    /// <param name="cancellationToken">The caller's stop.</param>
    /// <returns>What the person must fix, or null after the caller's stop.</returns>
    public ValueTask<Error?> Keep(RemoteHostEntry entry, SshResolved to, string deviceName, bool pair, CancellationToken cancellationToken);
}
