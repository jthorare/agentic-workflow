using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>The work item a workflow run works for.</summary>
internal static class RunItem
{
    /// <summary>The item of <paramref name="run"/>; null when the run works for none or it can't be read: the question shows all the same, without its item.</summary>
    /// <param name="runs">The runs.</param>
    /// <param name="views">The items.</param>
    /// <param name="run">The run's id.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The item's row, or null.</returns>
    internal static async ValueTask<ItemRow?> Of(IWorkflowRunStore runs, IViewReader views, string run, CancellationToken cancellationToken)
    {
        if (!WorkflowRunId.TryFrom(run, out var runId))
        {
            return null;
        }

        var found = await runs.Get(runId, cancellationToken).ConfigureAwait(false);
        if (found.IsError || found.Value.ItemId is not { } item)
        {
            return null;
        }

        var row = await views.Get<ItemRow>(ViewNames.Items, item.Value, cancellationToken).ConfigureAwait(false);
        return row.IsError ? null : row.Value;
    }
}
