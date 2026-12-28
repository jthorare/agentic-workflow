using Aw.Kernel;

namespace Aw.Sindri.Core.Remote;

/// <summary>
/// The remote port's listener (boards PR 13): a second loopback-only listener of the running control plane, opened by 'sindri remote on' and closed by
/// 'sindri remote off'. A phone or laptop reaches it through 'ssh -L &lt;port&gt;:127.0.0.1:&lt;remote port&gt; &lt;host&gt;' (issue 5561: SSH only).
/// </summary>
public interface IRemoteListener
{
    /// <summary>Gets the remote port's number.</summary>
    public int Port { get; }

    /// <summary>Gets a value indicating whether the port is bound right now.</summary>
    public bool Listening { get; }

    /// <summary>Gets 'user@host' for the ssh command the status prints.</summary>
    public string SshTarget { get; }

    /// <summary>Gets why the last <see cref="Open"/> left the port closed (another program holds it, say), or null when it opened or was never tried.</summary>
    public string? ClosedReason { get; }

    /// <summary>
    /// Gets a value indicating whether the port is still on its way: no <see cref="Open"/> or <see cref="Close"/> has ended yet, as right after a start, or an
    /// <see cref="Open"/> runs now.
    /// </summary>
    public bool Opening { get; }

    /// <summary>Binds 127.0.0.1:<see cref="Port"/>. Does nothing when it is bound already.</summary>
    /// <param name="cancellationToken">Cancels the wait for the bind.</param>
    /// <returns>Success, or SND-REMOTE-004 with why the port can't open.</returns>
    public ValueTask<Result<Unit>> Open(CancellationToken cancellationToken);

    /// <summary>Stops listening. Does nothing when it is closed already.</summary>
    /// <param name="cancellationToken">Cancels the wait for the unbind.</param>
    /// <returns>Success, or SND-REMOTE-004 when the listener didn't stop.</returns>
    public ValueTask<Result<Unit>> Close(CancellationToken cancellationToken);
}
