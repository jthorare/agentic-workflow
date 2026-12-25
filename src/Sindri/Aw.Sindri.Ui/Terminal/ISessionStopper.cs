namespace Aw.Sindri.Ui.Terminal;

/// <summary>POST /sindri/sessions/{provider}/{id}/stop (#3023): ends the process a person saw on a session. Sent once, human token only.</summary>
internal interface ISessionStopper
{
    /// <summary>Stops the session.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="provider">The session's provider.</param>
    /// <param name="id">The session's id.</param>
    /// <param name="process">The process the person saw.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The HTTP status Serve answered; 0 when Sindri could not be reached. 2xx is accepted; 404 means it has ended and 409 that another process has the session.</returns>
    public Task<int> Stop(Uri api, string provider, string id, SessionProcess process, CancellationToken cancellationToken);
}
