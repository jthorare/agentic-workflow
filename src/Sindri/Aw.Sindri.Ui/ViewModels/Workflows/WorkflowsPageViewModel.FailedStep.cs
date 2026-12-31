using Aw.Kernel;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Api;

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
        if (Run.Failure is not { CanOpen: true } failure)
        {
            return;   // no failed step, or the button's reads already said where it goes is gone: the button is off (#4672)
        }

        // why: a run id is "<slug>@<revision>:<n>"; one with no slug before the '@' names no workflow to open, so the button opens the step like any other failure (#4672)
        if (failure.CalledRun is { } called && called.IndexOf('@', StringComparison.Ordinal) is > 0 and var at)
        {
            await OpenCalledRun(called, called[..at], cancellationToken).ConfigureAwait(true);
            return;
        }

        Back();
        if (Runs.Graph is { } graph && graph.SelectNode(failure.Node) && CanOpenSettings)
        {
            await OpenSettings(cancellationToken).ConfigureAwait(true);
        }
    }

    // The called run is another workflow's, so its workflow is opened first: the run page then draws that workflow's graph and Back goes to its runs (#4656).
    // Both are read before the page moves: a workflow or run that is gone keeps the person on this run, with a line under the button saying which (#4672).
    private async Task OpenCalledRun(string called, string slug, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return;
        }

        var (parent, parentTitle) = (Run.Id, Runs.Title);
        var workflowRead = Api.Workflow(url, slug, cancellationToken);
        var runRead = Api.WorkflowRun(url, called, cancellationToken);
        await Task.WhenAll(workflowRead, runRead).ConfigureAwait(true);
        var note = GoneNote(await workflowRead.ConfigureAwait(true), await runRead.ConfigureAwait(true));
        if (!IsRun || !string.Equals(Run.Id, parent, StringComparison.Ordinal))
        {
            return;   // why: the person left this run during the reads: nothing pulls the page back
        }

        if (note is not null)
        {
            Run.Failure?.OpenNote = note;
            return;
        }

        await OpenWorkflow(slug, cancellationToken).ConfigureAwait(true);
        if (StillOn(slug, parent))
        {
            await OpenRun(called, cancellationToken).ConfigureAwait(true);   // why: Back, or another workflow opened during the read, is where the person went: the run does not pull the page back (#4672)
            RememberReturn(parent, parentTitle, called);   // the crumb of this page goes back to the run the press came from
        }
    }

    // True while the page is where an awaited OpenWorkflow left it: on that workflow's runs, and the run page behind it still holds the run the person came from.
    // why: another run opened and left during the read puts the level and the slug back as they were, but the run page then holds that other run (#4672)
    private bool StillOn(string slug, string cameFrom) =>
        IsRuns && string.Equals(Runs.Slug, slug, StringComparison.Ordinal) && string.Equals(Run.Id, cameFrom, StringComparison.Ordinal);

    // A deleted workflow is archived and still answers, and its runs stay readable: only a workflow Sindri does not know, or a deleted one whose run is gone too, reads as deleted.
    // Any other failed read (Sindri down) says nothing here: the run page it opens shows that failure with Try again.
    private static string? GoneNote(Result<WorkflowView> workflow, Result<WorkflowRunView> run)
    {
        var runGone = run.IsError && Missing(run.Error);
        var workflowGone = workflow.IsError ? Missing(workflow.Error) : runGone && workflow.Value.ArchivedAt is not null;
        return workflowGone ? Labels.WfCalledWorkflowDeleted : runGone ? Labels.WfCalledRunGone : null;
    }

    private static bool Missing(Error error) => error.Kind == ErrorKind.NotFound || error.IsNotFound();
}
