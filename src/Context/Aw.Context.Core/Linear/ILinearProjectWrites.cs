using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Core.Linear;

/// <summary>
/// Linear's project mutations, sent with the write key (boards spec D5, issue 4980): the same adapter as <see cref="ILinearWrites"/>, so nothing else holds that key. Every input is already checked and every id already resolved;
/// the adapter sends one mutation per call and answers with the project, or the status update, as the mutation's reply has it. Failures are the issue writes': SND-LINEAR-002 when the settings name no write key, 004 the key refused,
/// 005 no such project, 010 Linear unreachable before anything was sent, 011 sent and no answer (timeout, reset, 5xx), 012 rate limited, 015 Linear refused it ('success: false', or errors next to data).
/// </summary>
public interface ILinearProjectWrites
{
    /// <summary>projectCreate with <paramref name="clientId"/> as the project's id.</summary>
    /// <param name="settings">The checked settings.</param>
    /// <param name="draft">The project.</param>
    /// <param name="clientId">The id the project is created with.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The project as Linear answered after the write.</returns>
    public ValueTask<Result<LinearProjectView>> CreateProject(LinearSettings settings, LinearProjectDraft draft, LinearClientId clientId, CancellationToken cancellationToken);

    /// <summary>projectUpdate with the fields of <paramref name="change"/> that are set, in one call.</summary>
    /// <param name="settings">The checked settings.</param>
    /// <param name="projectId">The project's Linear id.</param>
    /// <param name="change">The fields to send; never empty.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The project as Linear answered after the write.</returns>
    public ValueTask<Result<LinearProjectView>> UpdateProject(LinearSettings settings, ExternalId projectId, LinearProjectChange change, CancellationToken cancellationToken);

    /// <summary>projectUpdateCreate with the draft's client id as the update's id.</summary>
    /// <param name="settings">The checked settings.</param>
    /// <param name="projectId">The project's Linear id.</param>
    /// <param name="update">The health, the text and the client id.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The status update as Linear answered after the write.</returns>
    public ValueTask<Result<LinearProjectUpdateRow>> CreateProjectUpdate(LinearSettings settings, ExternalId projectId, LinearProjectUpdateDraft update, CancellationToken cancellationToken);
}
