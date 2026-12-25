namespace Aw.Sindri.Ui.Terminal;

/// <summary>
/// What the pane header does to a session Sindri started (#3023, #3334): Stop and Interrupt. Stop is <c language="text">POST /sindri/sessions/{provider}/{id}/stop</c> (SIGTERM to the one process), and Interrupt is one
/// terminal-socket <c language="text">key</c> message, <c language="text">C-c</c> (§15.2 foreign list). The drawing never starts a process; both go through Serve.
/// </summary>
internal interface ISessionControl
{
    /// <summary>Stops the session.</summary>
    /// <param name="sessionRef">The row's ref, provider/id.</param>
    /// <param name="process">The process the person saw; null when the row had none, and then nothing is stopped.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>True when Serve accepted the stop.</returns>
    public Task<bool> Stop(string sessionRef, SessionProcess? process, CancellationToken cancellationToken);

    /// <summary>Sends Ctrl-C to the session's pane.</summary>
    /// <param name="sessionRef">The row's ref, provider/id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>True when the key was sent.</returns>
    public Task<bool> Interrupt(string sessionRef, CancellationToken cancellationToken);
}
