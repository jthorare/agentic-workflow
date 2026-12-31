using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): "Re-run from here" on a run (#3204).</summary>
internal sealed partial class WorkflowsPageViewModel
{
    // The re-run started: it shows at once as a Starting run on the runs list and its page opens, as Retry does for a run Run now started.
    private async Task OpenRerun(WorkflowRerunStarted started, CancellationToken cancellationToken)
    {
        if (_url is not { } url || Runs.Slug.Length == 0)
        {
            return;
        }

        var slug = Runs.Slug;
        Runs.AddStarting(started.Run);
        Run.ExpectStarting(started.Run);
        await ReadRuns(url, slug, Runs.Title, cancellationToken).ConfigureAwait(true);
        if (string.Equals(Runs.Slug, slug, StringComparison.Ordinal))
        {
            await OpenRun(started.Run, cancellationToken).ConfigureAwait(true);
        }
    }
}
