using Aw.Kernel;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Core.Mate;

/// <summary>
/// The Mate forwarder (Boards PR 8): a loopback listener of its own that passes POST /sindri/mate/mcp to the control plane and nothing else, putting the Mate launch's id and secret on every call it passes.
/// The Mate session is pointed at this port only, so it never holds the secret and never reaches another route.
/// </summary>
public interface IMateForwarder
{
    /// <summary>The port the forwarder listens on, or null while it is not listening.</summary>
    public int? Port { get; }

    /// <summary>The launch whose credentials the listener adds to calls, or null before a launch.</summary>
    public LaunchId? Launch { get; }

    /// <summary>Starts the listener if it is not running.</summary>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>The port, or SND-MATE-003 when the listener could not start.</returns>
    public ValueTask<Result<int>> EnsureStarted(CancellationToken cancellationToken);
}
