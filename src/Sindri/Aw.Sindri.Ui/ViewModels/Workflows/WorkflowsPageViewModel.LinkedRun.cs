namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>
/// The Workflows page (<see cref="WorkflowsPageViewModel"/>, continued): the run a link names (#5368), such as a Needs-you row's "Open the run". The page's next read
/// opens it, so a link followed before Sindri answers is not lost.
/// </summary>
internal sealed partial class WorkflowsPageViewModel
{
    // The run a link asked for; null once its page is being opened.
    private string? _linkedRun;

    // why: counts the links followed and the times the page was left, so a link's reads that answer late can tell they are not wanted
    private int _links;

    /// <summary>True while a linked run waits for the page's next read.</summary>
    internal bool HasLinkedRun => _linkedRun is not null;

    /// <summary>Asks for a run: the page's next <see cref="Show"/> opens it.</summary>
    /// <param name="runId">The run's id, '&lt;slug&gt;@&lt;revision&gt;:&lt;n&gt;' (the deep link's rule checked it).</param>
    internal void LinkTo(string runId)
    {
        _links++;
        _linkedRun = runId;
    }

    private void ForgetLink()
    {
        _links++;
        _linkedRun = null;
    }

    // The list is read first (its row has the workflow's name and state), then the run's workflow, so the run page draws its graph and Back goes to its runs,
    // then the run. A workflow or run that is gone still lands on the run page, which says so with Try again.
    private async Task OpenLinkedRun(Uri url, string runId, CancellationToken cancellationToken)
    {
        _linkedRun = null;
        var link = _links;
        await ReadList(url, cancellationToken).ConfigureAwait(true);
        if (link != _links)
        {
            return;   // the page was left, or another link was followed, during the read
        }

        var slug = runId[..runId.IndexOf('@', StringComparison.Ordinal)];
        if (!string.Equals(Runs.Slug, slug, StringComparison.Ordinal))
        {
            Run.ForgetStarting();   // why: OpenWorkflow does this too and empties the run page's id, so the id to compare with is read after it
        }

        var cameFrom = Run.Id;
        await OpenWorkflow(slug, cancellationToken).ConfigureAwait(true);
        if (link == _links && StillOn(slug, cameFrom))
        {
            await OpenRun(runId, cancellationToken).ConfigureAwait(true);
        }
    }
}
