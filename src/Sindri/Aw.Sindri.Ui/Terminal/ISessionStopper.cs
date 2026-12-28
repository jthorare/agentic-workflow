using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.Terminal;

/// <summary>Stops one agent that Sindri started (issue 7150), with the human token only.</summary>
internal interface ISessionStopper
{
    /// <summary>POST /sindri/sessions/{provider}/{id}/stop, sent once. It answers when the agent has ended, which can take some seconds.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="provider">The session's provider.</param>
    /// <param name="id">The session's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What became of the agent.</returns>
    public Task<SessionStopAnswer> Stop(Uri api, string provider, string id, CancellationToken cancellationToken);

    /// <summary>GET /sindri/sessions/{provider}/{id}/commands: what a stop would end with the agent.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="provider">The session's provider.</param>
    /// <param name="id">The session's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The commands, or null when Sindri didn't say in time.</returns>
    public Task<SessionCommandsView?> Commands(Uri api, string provider, string id, CancellationToken cancellationToken);
}
