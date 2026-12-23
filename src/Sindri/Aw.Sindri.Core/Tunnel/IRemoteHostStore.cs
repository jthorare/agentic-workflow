using Aw.Kernel;
using Aw.Sindri.Core.Control;

namespace Aw.Sindri.Core.Tunnel;

/// <summary>
/// The hosts this machine connects to, one owner-only folder each under the Sindri home ('remote/hosts/&lt;host&gt;/'): 'host.json', the device token and, while
/// the tunnel is up, a 'control.json' the app reads like the local one (tunnel design 4, 5, 9). Errors are SND-REMOTE-021.
/// </summary>
public interface IRemoteHostStore
{
    /// <summary>Every host, by name.</summary>
    /// <returns>The entries.</returns>
    public Result<IReadOnlyList<RemoteHostEntry>> List();

    /// <summary>One host.</summary>
    /// <param name="host">The host.</param>
    /// <returns>Its entry, or null when it was never added.</returns>
    public Result<RemoteHostEntry?> Find(SshHost host);

    /// <summary>Takes the host's keeper lock: one keeper per host, held until disposed or until the process dies.</summary>
    /// <param name="host">The host.</param>
    /// <returns>The hold, or null while another process has it.</returns>
    public Result<IDisposable?> Hold(SshHost host);

    /// <summary>Writes a host's entry.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>Success, or the error.</returns>
    public Result<Unit> Save(RemoteHostEntry entry);

    /// <summary>Reads this machine's device token for a host.</summary>
    /// <param name="host">The host.</param>
    /// <returns>The token, or null before pairing.</returns>
    public Result<DeviceToken?> Token(SshHost host);

    /// <summary>Stores the device token, owner-only, or removes it.</summary>
    /// <param name="host">The host.</param>
    /// <param name="token">The token, or null to remove it.</param>
    /// <returns>Success, or the error.</returns>
    public Result<Unit> SaveToken(SshHost host, DeviceToken? token);

    /// <summary>Writes the host's 'control.json' (the tunnel is up), or removes it (null: it is down).</summary>
    /// <param name="host">The host.</param>
    /// <param name="endpoint">The local URL with the host's pid and epoch, or null.</param>
    /// <returns>Success, or the error.</returns>
    public Result<Unit> Publish(SshHost host, ControlEndpoint? endpoint);

    /// <summary>Removes a host's folder: its entry and its device token.</summary>
    /// <param name="host">The host.</param>
    /// <returns>Success, or the error.</returns>
    public Result<Unit> Forget(SshHost host);
}
