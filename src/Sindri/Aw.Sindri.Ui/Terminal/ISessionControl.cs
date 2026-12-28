using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Terminal;

/// <summary>
/// What the pane header does to a session Sindri started (#3023, #3334): Stop goes through the stop route, and Interrupt is one terminal-socket
/// <c language="text">key</c> message, <c language="text">C-c</c> (§15.2 foreign list). The drawing never ends a process itself; both go through Serve.
/// </summary>
internal interface ISessionControl
{
    /// <summary>Stops the session.</summary>
    /// <param name="sessionRef">The row's ref, provider/id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What became of the agent.</returns>
    public Task<SessionStopAnswer> Stop(string sessionRef, CancellationToken cancellationToken);

    /// <summary>What a stop would end with the agent.</summary>
    /// <param name="sessionRef">The row's ref, provider/id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The commands, or null when Sindri didn't say.</returns>
    public Task<SessionCommandsView?> Commands(string sessionRef, CancellationToken cancellationToken);

    /// <summary>Sends Ctrl-C to the session's pane.</summary>
    /// <param name="sessionRef">The row's ref, provider/id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>True when the key was sent.</returns>
    public Task<bool> Interrupt(string sessionRef, CancellationToken cancellationToken);
}
