using Aw.Kernel;
using Aw.Sindri.Contracts.Sessions;

namespace Aw.Sindri.Ui.Api;

/// <summary>The session writes (<see cref="ISindriApi"/>, continued).</summary>
internal partial interface ISindriApi
{
    /// <summary>DELETE /sindri/sessions/{actId}/worktree: removes the worktree that New agent made for a session that ended. Never forced (issue 7073).</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="actId">The act id of the start: the part after "sindri-" in the tmux session's name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The removed worktree, the refusal (SND-AGENT-018 when it has changes, still runs or was not made by a start), or SND-UI-002/003.</returns>
    public Task<Result<RemovedSessionWorktree>> RemoveSessionWorktree(Uri api, string actId, CancellationToken cancellationToken);
}
