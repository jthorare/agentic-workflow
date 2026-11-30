namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): from a failed run to the step that failed.</summary>
internal sealed partial class WorkflowsPageViewModel
{
    /// <summary>
    /// Opens the workflow on the step the failed run stopped at: back to the workflow's graph with that step selected, and its settings open when the workflow can be edited.
    /// A step that failed because the run it called failed opens that run instead.
    /// </summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>A task that completes when the step is selected (and its sheet open), or the called run is shown.</returns>
    internal async Task OpenFailedStep(CancellationToken cancellationToken)
    {
        if (Run.Failure is not { } failure)
        {
            return;
        }

        if (failure.CalledRun is { } called)
        {
            // why: the called run is another workflow's, so its workflow is opened first: the run page then draws that workflow's graph and Back goes to its runs (#4656)
            var slug = called[..called.IndexOf('@', StringComparison.Ordinal)];
            await OpenWorkflow(slug, cancellationToken).ConfigureAwait(true);
            if (IsRuns && string.Equals(Runs.Slug, slug, StringComparison.Ordinal))
            {
                await OpenRun(called, cancellationToken).ConfigureAwait(true);   // why: Back, or another workflow opened during the read, is where the person went: the run does not pull the page back (#4672)
            }

            return;
        }

        Back();
        if (Runs.Graph is { } graph && graph.SelectNode(failure.Node) && CanOpenSettings)
        {
            await OpenSettings(cancellationToken).ConfigureAwait(true);
        }
    }
}
