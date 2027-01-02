using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph;

/// <summary>Port: turns on the newest revision of a workflow for a slice that isn't the workflows' own. The checks are the same as for 'sindri wf activate'.</summary>
public interface IWorkflowSwitch
{
    /// <summary>Turns the workflow on.</summary>
    /// <param name="slug">Its slug.</param>
    /// <param name="by">Who asked.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or the refusal.</returns>
    public ValueTask<Result<Unit>> TurnOn(WorkflowSlug slug, string by, CancellationToken cancellationToken);
}
