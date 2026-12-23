using System.Text.Json;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>"Re-run from here" on the run page (<see cref="RunDetailViewModel"/>, continued; #3204): which steps offer it, the call, and the line on a run that is itself a re-run.</summary>
internal sealed partial class RunDetailViewModel
{
    private bool _rerunning;   // a press while a re-run's call is on the way does nothing
    private RunSpecRules? _rules;   // the graph of the revision the open run walked; null until it is known
    private WorkflowRunView? _shownRun;
    private readonly Dictionary<(string Slug, int Revision), RunSpecRules?> _revisions = [];
    private HashSet<string> _rerunnable = new(StringComparer.Ordinal);
    private Dictionary<string, string> _loopOf = new(StringComparer.Ordinal);   // a step of a for_each body (or its collect) -> the for_each step to re-run from instead

    /// <summary>Opens the run a re-run started; the page sets it. Sent the answer that said "started".</summary>
    internal Func<WorkflowRerunStarted, CancellationToken, Task>? Reran { get; set; }

    /// <summary>Starts a fresh run of one revision of the run's workflow and opens it, as Run now does; the page sets it (#4787).</summary>
    internal Func<int, CancellationToken, Task>? RunRevision { get; set; }

    /// <summary>The newest saved revision the page can start a run of now; null when it can't (paused, deleted, or the workflow is not the open one). The page sets it (#4787).</summary>
    internal Func<int?>? RunnableRevision { get; set; }

    /// <summary>The newest saved revision of the run's workflow, paused or not; null when the workflow is gone or not the open one. The page sets it (#4825).</summary>
    internal Func<int?>? SavedRevision { get; set; }

    /// <summary>True when the run's workflow was deleted; the page sets it. Such a run offers no re-run: the engine refuses it (SND-GRAPH-008).</summary>
    internal Func<bool>? WorkflowGone { get; set; }

    /// <summary>The id of the run this one re-ran, or empty when it is no re-run; the line under the header opens it.</summary>
    public string RerunOfId { get; private set { Set(ref field, value); OnChanged(nameof(HasRerunOf)); } } = string.Empty;

    /// <summary>"Re-run of run #3 from Check"; empty when this run is no re-run.</summary>
    public string RerunOfText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the run is a re-run: the line shows.</summary>
    public bool HasRerunOf => RerunOfId.Length > 0;

    // The steps a re-run may start from (the engine's rules: RerunWorkflowRunService, SND-GRAPH-126 and -127): only an ended run of a workflow that still exists has any; a step with item rows is in a for_each body
    // (the engine says to re-run from the for_each step); a step the run skipped is not; and no step has a failed step before it. "Before" is the graph's, so a step parallel to the
    // failed one stays. A step the graph of the run's revision does not know (not read yet, or it failed to read) falls back to the order the steps were served in.
    private HashSet<string> RerunnableSteps(WorkflowRunView run)
    {
        var steps = new HashSet<string>(StringComparer.Ordinal);
        if (RunStatus.IsLive(run.Status) || WorkflowGone?.Invoke() == true)
        {
            return steps;
        }

        var inBody = run.Nodes.Where(static n => n.ItemIndex > 0).Select(static n => n.Node).ToHashSet(StringComparer.Ordinal);
        var failed = run.Nodes.Where(static n => string.Equals(n.Status, "failed", StringComparison.Ordinal)).Select(static n => n.Node).ToHashSet(StringComparer.Ordinal);
        var statuses = Statuses(run);
        var afterFailure = false;   // list order: a step served after the first failed one
        foreach (var node in run.Nodes.Select(static n => n.Node).Distinct(StringComparer.Ordinal))
        {
            var blocked = _rules?.Knows(node) == true ? _rules.Before(node).Overlaps(failed) : afterFailure;
            if (!blocked && !inBody.Contains(node) && !string.Equals(statuses[node], "skipped", StringComparison.Ordinal))
            {
                _ = steps.Add(node);
            }

            afterFailure |= failed.Contains(node);
        }

        return steps;
    }

    /// <summary>Runs the open run again from one step: sent once (a press while a re-run is on the way does nothing). A started run is opened; a queued or skipped one, and a refusal, say so in the run's note, and the action comes back.</summary>
    /// <param name="node">The step's id.</param>
    /// <param name="cancellationToken">Cancels the call and the reads.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    internal async Task RerunFrom(string node, CancellationToken cancellationToken)
    {
        if (_url is not { } url || _rerunning || !_rerunnable.Contains(node))
        {
            return;
        }

        var id = Id;
        SetRerunning(on: true);
        Note(string.Empty);
        try
        {
            var sent = await api.RerunWorkflowRun(url, id, node, carryOn: false, cancellationToken).ConfigureAwait(true);
            if (!string.Equals(Id, id, StringComparison.Ordinal))
            {
                return;   // another run is open now
            }

            if (sent.IsError)
            {
                Note(Labels.WfRerunRefused(sent.Error));
            }
            else if (string.Equals(sent.Value.Status, "started", StringComparison.Ordinal))
            {
                await (Reran?.Invoke(sent.Value, cancellationToken) ?? Task.CompletedTask).ConfigureAwait(true);
            }
            else
            {
                Note(string.Equals(sent.Value.Status, "queued", StringComparison.Ordinal) ? Labels.WfRerunQueued : Labels.WfRerunSkipped);
            }
        }
        finally
        {
            SetRerunning(on: false);
        }
    }

    // The action a step's row offers, or null: the failure card carries the failed step's action, so its row has none.
    private Func<string, CancellationToken, Task>? RerunFor(string node) =>
        _rerunnable.Contains(node) && !string.Equals(Failure?.Node, node, StringComparison.Ordinal) ? RerunFrom : null;

    /// <summary>Completes when the read of the graph of the run's revision, started by the last read of the run, is done (#4786).</summary>
    internal Task RevisionRead { get; private set; } = Task.CompletedTask;

    // A read of the open run builds the card and rows again with the action on: while a re-run's call is on the way they are put back off (#4786).
    // The graph of the revision the run walked: the one the page read when that is the same revision, else that revision read once (#4786).
    // Until it arrives, or when the read fails, the page falls back to the step's id and to the rows' item numbers; arriving shows the run again.
    private RunSpecRules? RulesFor(WorkflowRunView run)
    {
        _shownRun = run;
        if (Shape is { } shape && shape.Revision == run.Revision)
        {
            return RunSpecRules.From(shape.Spec);
        }

        if (_revisions.TryGetValue((run.Slug, run.Revision), out var known))
        {
            return known;
        }

        _revisions[(run.Slug, run.Revision)] = null;   // one read per revision; a failed one is not asked again
        RevisionRead = ReadRevision(run);
        return _revisions[(run.Slug, run.Revision)];   // why: a read that completes at once (no await left) has stored its graph already; returning null here would drop it
    }

    private async Task ReadRevision(WorkflowRunView run)
    {
        if (_url is not { } url)
        {
            return;
        }

        var read = await api.WorkflowAt(url, run.Slug, run.Revision, CancellationToken.None).ConfigureAwait(true);
        if (read.IsError)
        {
            return;
        }

        _revisions[(run.Slug, run.Revision)] = RunSpecRules.From(read.Value.Spec);
        if (_shownRun is { } latest && string.Equals(Id, latest.Id, StringComparison.Ordinal) && latest.Revision == run.Revision)
        {
            Show(latest);
        }
    }

    // The steps the page can name a for_each for: those the graph of the run's revision puts in a loop. Without that graph the rows' item numbers still tell body steps apart.
    private void ReadLoops(WorkflowRunView run)
    {
        _rules = RulesFor(run);
        _loopOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var node in run.Nodes.Select(static n => n.Node).Distinct(StringComparer.Ordinal))
        {
            if (_rules?.ForEachOf(node) is { } each)
            {
                _loopOf[node] = each;
            }
        }
    }

    // The step a re-run from this one starts at: a loop body step re-runs from its for_each (the engine refuses the body step itself).
    private string RerunTarget(string node) => _loopOf.GetValueOrDefault(node, node);

    private void KeepRerunning()
    {
        if (_rerunning)
        {
            SetRerunning(on: true);
        }
    }

    private void SetRerunning(bool on)
    {
        _rerunning = on;
        foreach (var row in Groups.SelectMany(static g => g.Runs))
        {
            row.IsRerunning = on;
        }

        Failure?.IsRerunning = on;
    }

    // A run that is a re-run says which run it re-ran and from which step (trigger {"kind":"rerun","of":run,"fromNode":step}).
    private void ShowRerunOf(WorkflowRunView run)
    {
        if (!string.Equals(TriggerKindOf(run), "rerun", StringComparison.Ordinal) || run.Trigger is not { ValueKind: JsonValueKind.Object } trigger
            || !trigger.TryGetProperty("of", out var of) || of.ValueKind != JsonValueKind.String || of.GetString() is not { Length: > 0 } source)
        {
            ClearRerunOf();
            return;
        }

        var node = trigger.TryGetProperty("fromNode", out var from) && from.ValueKind == JsonValueKind.String ? from.GetString() ?? string.Empty : string.Empty;
        RerunOfId = source;
        RerunOfText = Labels.WfRerunOf(RunNumber(source), TitleOf(node));
    }

    private static string RunNumber(string runId) => runId[(runId.LastIndexOf(':') + 1)..];

    // A step the re-run copied from its source run says so on its chip, and the chip opens that run (#4785).
    private void MarkReused()
    {
        if (!HasRerunOf)
        {
            return;
        }

        foreach (var row in Groups.SelectMany(static g => g.Runs).Where(static r => r.Restored))
        {
            row.ShowReused(RerunOfId, Labels.WfReusedFrom(RunNumber(RerunOfId)));
        }
    }

    private void ClearRerunOf() => (RerunOfId, RerunOfText) = (string.Empty, string.Empty);

    // The step's own title in the revision the run walked, else its id (until that revision is read, or when it can't be).
    private string TitleOf(string node) => _rules?.TitleOf(node) ?? node;
}
