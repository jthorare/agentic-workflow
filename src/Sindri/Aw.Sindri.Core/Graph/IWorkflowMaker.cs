using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph;

/// <summary>Port: makes a workflow, off, for a slice that isn't the workflows' own. The draft checks and the event are the same as for 'sindri wf create'.</summary>
public interface IWorkflowMaker
{
    /// <summary>Makes the workflow.</summary>
    /// <param name="slug">Its slug.</param>
    /// <param name="spec">Its steps.</param>
    /// <param name="by">Who asked.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, or the refusal.</returns>
    public ValueTask<Result<Unit>> Make(WorkflowSlug slug, GraphSpec spec, string by, CancellationToken cancellationToken);
}
