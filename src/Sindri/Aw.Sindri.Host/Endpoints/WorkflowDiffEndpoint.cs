using Aw.Kernel;
using Aw.Sindri.Features.DiffWorkflow;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// GET /sindri/workflows/{slug}/diff?from=N&amp;to=M (#2977): what changes from saved revision N to saved revision M, the route behind 'sindri wf diff' and the workflow_diff tool.
/// A slug or revision of the wrong shape is invalid input, not a 404; a revision the workflow lacks is SND-GRAPH-008.
/// </summary>
internal static class WorkflowDiffEndpoint
{
    /// <summary>Binds a diff read: the slug, and the two revisions the query names.</summary>
    /// <param name="slug">The route value.</param>
    /// <param name="from">The ?from= value: the revision before.</param>
    /// <param name="to">The ?to= value: the revision after.</param>
    /// <returns>The request, or SND-CLI-003 invalid input.</returns>
    internal static Result<DiffWorkflowRequest> Bind(string slug, string? from, string? to) =>
        new DiffWorkflowRequest(Aw.Sindri.Core.Graph.Ids.WorkflowSlug.From("stub"), From: 0, To: 0);   // red: the stub
}
