namespace Aw.Sindri.Core.Launch;

/// <summary>
/// Starts an item's agent CLI in a host and shows it in the configured viewer (API P10a; composed of <see cref="IAgentCatalog"/>,
/// <see cref="ISessionHost"/> and <see cref="ITerminalViewer"/>). The launcher service and engine P8 call it.
/// </summary>
public interface ILauncher : ILaunchStop
{
    /// <summary>
    /// Launches. Idempotent per launch id: a second call returns the existing <see cref="StartedLaunch"/> with the same
    /// <see cref="HostRef"/> and starts no second session. A failure is a value (<see cref="FailedLaunch"/>), never an exception.
    /// </summary>
    /// <param name="request">The launch.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>The outcome.</returns>
    public ValueTask<LaunchResult> Launch(LaunchRequest request, CancellationToken cancellationToken);

    /// <summary>Checks the viewer, the host, every catalog target and every repo path.</summary>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What 'launch.probed' records.</returns>
    public ValueTask<LaunchProbed> Probe(CancellationToken cancellationToken);
}
