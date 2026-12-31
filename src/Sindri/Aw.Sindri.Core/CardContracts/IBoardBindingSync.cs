using Aw.Kernel;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>Port for refreshing active column-to-workflow bindings when a workflow revision is activated.</summary>
public interface IBoardBindingSync
{
    /// <summary>Updates every non-disabled binding targeting <paramref name="slug"/> to pin <paramref name="workflowRevision"/> and <paramref name="specHash"/>.</summary>
    /// <param name="slug">The activated workflow slug.</param>
    /// <param name="workflowRevision">The newly activated workflow revision number.</param>
    /// <param name="specHash">The canonical spec hash (<c language="text">sha256:...</c>) of the activated revision.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The number of bindings refreshed.</returns>
    public ValueTask<Result<int>> RefreshForWorkflow(WorkflowSlug slug, int workflowRevision, string specHash, CancellationToken cancellationToken = default);
}
