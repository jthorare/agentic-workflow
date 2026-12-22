using Aw.Kernel;

namespace Aw.RemoteLink.Core;

/// <summary>One signed-in connection. Dispose never blocks the caller beyond a short limit, even after the link died.</summary>
public interface ISshSession : IAsyncDisposable
{
    /// <summary>Waits until the link dies. After the drop it gives a completed task at once, and it never faults.</summary>
    /// <param name="cancellationToken">Ends the wait, not the session.</param>
    /// <returns>A task that completes with a reason text when the link dies.</returns>
    public Task<string> Dropped(CancellationToken cancellationToken);

    /// <summary>Runs one command on the computer.</summary>
    /// <param name="command">The command line.</param>
    /// <param name="limit">How long it may take.</param>
    /// <param name="cancellationToken">Ends the wait.</param>
    /// <returns>What it did.</returns>
    public ValueTask<SshRun> Run(string command, TimeSpan limit, CancellationToken cancellationToken);

    /// <summary>
    /// Forwards a free loopback port on the phone to any loopback port on the computer. A session may hold several forwards at once; each one disposes on its own.
    /// </summary>
    /// <param name="remotePort">The port on the computer.</param>
    /// <param name="cancellationToken">Ends the call.</param>
    /// <returns>
    /// The forward, or the error. A computer that refuses forwards (administratively prohibited, or open failed) gives <see cref="RemoteLinkErrors.ForwardRefused"/>;
    /// any other failure gives <see cref="RemoteLinkErrors.ForwardFailed"/>.
    /// </returns>
    public ValueTask<Result<ISshForward>> Forward(int remotePort, CancellationToken cancellationToken);
}
