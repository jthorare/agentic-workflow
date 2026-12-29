using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Core.Linear;

/// <summary>
/// One live read of a project or a status update from Linear with the READ key, never the store (issue 4980): the project's id and teams before a write, and the one re-read after a write got no answer.
/// Failures are the read client's (SND-CONTEXT-010 unreachable, 071 key refused, 072 unexpected reply); a missing record is null, not an error.
/// </summary>
public interface ILinearProjectLiveReads
{
    /// <summary>Reads one project.</summary>
    /// <param name="settings">The checked 'context.sources.linear' settings.</param>
    /// <param name="projectId">The project's Linear id (a client id the project was created with is its id).</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The project, or null when Linear has none or none of its teams is one the settings name.</returns>
    public ValueTask<Result<LinearProjectView?>> Project(LinearSettings settings, ExternalId projectId, CancellationToken cancellationToken);

    /// <summary>Lists one team's projects, newest change first.</summary>
    /// <param name="settings">The checked settings.</param>
    /// <param name="team">The team's key, as the settings spell it.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>At most 200 projects, or null, with nothing asked, when the settings name teams and not this one.</returns>
    public ValueTask<Result<LinearTeamProjects?>> TeamProjects(LinearSettings settings, string team, CancellationToken cancellationToken);

    /// <summary>Reads one status update.</summary>
    /// <param name="settings">The checked settings.</param>
    /// <param name="updateId">The update's Linear id (a client id the update was created with is its id).</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The update, or null when Linear has none.</returns>
    public ValueTask<Result<LinearProjectUpdateRow?>> ProjectUpdate(LinearSettings settings, ExternalId updateId, CancellationToken cancellationToken);
}
