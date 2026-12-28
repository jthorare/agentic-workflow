using System.Globalization;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The calls of a review (<see cref="ReviewFindingsViewModel"/>, continued): the newest run of this pull request, or a new one, watched to its end.</summary>
internal sealed partial class ReviewFindingsViewModel
{
    private const string Template = "pr-review";

    // why: a run's row doesn't name its pull request, so the newest runs are read one by one (the Reviews route of a later piece answers this in one call)
    private const int RunsLookedAt = 10;

    private static readonly TimeSpan _poll = TimeSpan.FromSeconds(2);
    private string _slug = Template;

    private async Task Run(Func<Uri, CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        if (_url is not { } url)
        {
            return;
        }

        Stop();
        var source = _work = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        CanReview = false;
        try
        {
            await work(url, source.Token).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // another pull request, or the page left
        }
        finally
        {
            if (ReferenceEquals(source, _work))
            {
                CanReview = true;
            }
        }
    }

    private async Task ReadNewest(Uri url, CancellationToken cancellationToken)
    {
        await ReadMarks(cancellationToken).ConfigureAwait(true);
        var workflow = await Find(url, cancellationToken).ConfigureAwait(true);
        Notice = TurnsOn(workflow) ? Labels.ReviewTurnsOn : Labels.ReviewCost;
        // why: a run that isn't over wins, however many ended runs are newer; only without one is the newest ended review looked for.
        // While such a run can't be read it may be this pull request's, so the button stays off and it is asked for again.
        var found = await WatchFirst(url, await api.WorkflowRunsGoing(url, _slug, cancellationToken).ConfigureAwait(true), cancellationToken).ConfigureAwait(true);
        while (found is null)
        {
            Status = Labels.ReviewRunUnread;
            await Task.Delay(_poll, clock, cancellationToken).ConfigureAwait(true);
            found = await WatchFirst(url, await api.WorkflowRunsGoing(url, _slug, cancellationToken).ConfigureAwait(true), cancellationToken).ConfigureAwait(true);
        }

        if (found is true || await WatchFirst(url, await api.WorkflowRuns(url, _slug, cancellationToken).ConfigureAwait(true), cancellationToken).ConfigureAwait(true) is true)
        {
            return;
        }

        if (string.Equals(Status, Labels.ReviewRunRunning, StringComparison.Ordinal) || string.Equals(Status, Labels.ReviewRunUnread, StringComparison.Ordinal))
        {
            Status = string.Empty;   // why: no run that could be read runs, so the page doesn't say that one does
        }
    }

    // Shows, and watches to its end, the first of these runs that is of this pull request (true). False: none is, or the list can't be read.
    // Null: none that could be read is, and one couldn't be read.
    private async Task<bool?> WatchFirst(Uri url, Result<WorkflowRunList> runs, CancellationToken cancellationToken)
    {
        var unread = false;
        foreach (var row in runs.IsError ? [] : runs.Value.Runs.Take(RunsLookedAt))
        {
            var run = await api.WorkflowRun(url, row.Id, cancellationToken).ConfigureAwait(true);
            unread |= run.IsError;
            if (run.IsSuccess && string.Equals(ReviewRunResult.PullOf(run.Value), _pull, StringComparison.OrdinalIgnoreCase))
            {
                await Watch(url, run.Value, cancellationToken).ConfigureAwait(true);
                return true;
            }
        }

        return unread ? null : false;
    }

    private async Task StartOne(Uri url, CancellationToken cancellationToken)
    {
        Status = Labels.ReviewRunRunning;
        var ready = await Ready(url, cancellationToken).ConfigureAwait(true);
        if (ready.IsError || !ready.Value)
        {
            Status = ready.IsError ? Labels.ReviewRunEnded("failed", ready.Error.Message) : string.Empty;
            return;
        }

        Notice = Labels.ReviewCost;
        DropFindings();   // only now: a press that just shows the notice leaves the findings on screen
        var payload = new System.Text.Json.Nodes.JsonObject { ["pull"] = _pull }.ToJsonString();
        var started = await api.StartWorkflowRun(url, _slug, payload, cancellationToken).ConfigureAwait(true);
        if (started.IsError || started.Value.Run.Length == 0)
        {
            Status = Labels.ReviewRunEnded("failed", started.IsError ? started.Error.Message : started.Value.Reason);
            return;
        }

        var run = await api.WorkflowRun(url, started.Value.Run, cancellationToken).ConfigureAwait(true);
        if (run.IsError)
        {
            Status = Labels.ReviewRunEnded("failed", run.Error.Message);
            return;
        }

        await Watch(url, run.Value, cancellationToken).ConfigureAwait(true);
    }

    // True when the workflow runs as it is. It is made or turned on only after the page has said that a press does so; else false, and the page says it now.
    private async Task<Result<bool>> Ready(Uri url, CancellationToken cancellationToken)
    {
        var workflow = await Find(url, cancellationToken).ConfigureAwait(true);
        if (!TurnsOn(workflow))
        {
            return workflow.IsError ? workflow.Error : true;
        }

        if (!string.Equals(Notice, Labels.ReviewTurnsOn, StringComparison.Ordinal))
        {
            Notice = Labels.ReviewTurnsOn;
            return false;
        }

        if (workflow.IsError)
        {
            var made = await api.CreateWorkflow(url, _slug, Template, cancellationToken).ConfigureAwait(true);
            if (made.IsError)
            {
                return made.Error;
            }
        }

        var on = await api.ActivateWorkflow(url, _slug, cancellationToken).ConfigureAwait(true);
        return on.IsError ? on.Error : true;
    }

    private async Task<Result<WorkflowView>> Find(Uri url, CancellationToken cancellationToken)
    {
        for (var n = 1; ; n++)
        {
            var slug = n == 1 ? Template : $"{Template}-{n.ToString(CultureInfo.InvariantCulture)}";
            var workflow = await api.Workflow(url, slug, cancellationToken).ConfigureAwait(true);
            if (workflow.IsError || workflow.Value.ArchivedAt is null || n == 9)
            {
                if (workflow.IsError || workflow.Value.ArchivedAt is null)
                {
                    _slug = slug;
                }

                return workflow;
            }
        }
    }

    // Whether a press has to make the workflow or turn it on first.
    private static bool TurnsOn(Result<WorkflowView> workflow) =>
        workflow.IsError ? string.Equals(workflow.Error.Code, "SND-GRAPH-008", StringComparison.Ordinal) : workflow.Value.ActiveRevision is null;

    private async Task Watch(Uri url, WorkflowRunView run, CancellationToken cancellationToken)
    {
        Apply(run);
        while (IsGoing(run.Status))
        {
            await Task.Delay(_poll, clock, cancellationToken).ConfigureAwait(true);
            var read = await api.WorkflowRun(url, run.Id, cancellationToken).ConfigureAwait(true);
            if (read.IsSuccess)   // else one missed read: the next one asks again
            {
                run = read.Value;
                Apply(run);
            }
        }
    }
}
