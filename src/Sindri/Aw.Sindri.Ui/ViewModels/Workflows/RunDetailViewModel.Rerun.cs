using System.Text.Json;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.ViewModels.Workflows;

/// <summary>"Re-run from here" on the run page (<see cref="RunDetailViewModel"/>, continued; #3204): which steps offer it, the call, and the line on a run that is itself a re-run.</summary>
internal sealed partial class RunDetailViewModel
{
    private bool _rerunning;   // a press while a re-run's call is on the way does nothing
    private HashSet<string> _rerunnable = new(StringComparer.Ordinal);
    private Dictionary<string, string> _loopOf = new(StringComparer.Ordinal);   // a step of a for_each body (or its collect) -> the for_each step to re-run from instead

    /// <summary>Opens the run a re-run started; the page sets it. Sent the answer that said "started".</summary>
    internal Func<WorkflowRerunStarted, CancellationToken, Task>? Reran { get; set; }

    /// <summary>The id of the run this one re-ran, or empty when it is no re-run; the line under the header opens it.</summary>
    public string RerunOfId { get; private set { Set(ref field, value); OnChanged(nameof(HasRerunOf)); } } = string.Empty;

    /// <summary>"Re-run of run #3 from Check"; empty when this run is no re-run.</summary>
    public string RerunOfText { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when the run is a re-run: the line shows.</summary>
    public bool HasRerunOf => RerunOfId.Length > 0;

    // The steps a re-run may start from: only an ended run has any; a step with item rows is in a for_each body (the engine says to re-run from the for_each step);
    // and no step after the first one that failed (SND-GRAPH-126: an earlier step failed).
    private static HashSet<string> RerunnableSteps(WorkflowRunView run)
    {
        var steps = new HashSet<string>(StringComparer.Ordinal);
        if (RunStatus.IsLive(run.Status))
        {
            return steps;
        }

        var inBody = run.Nodes.Where(static n => n.ItemIndex > 0).Select(static n => n.Node).ToHashSet(StringComparer.Ordinal);
        foreach (var step in run.Nodes.GroupBy(static n => n.Node, StringComparer.Ordinal))
        {
            if (!inBody.Contains(step.Key))
            {
                _ = steps.Add(step.Key);
            }

            if (step.Any(static n => string.Equals(n.Status, "failed", StringComparison.Ordinal)))
            {
                break;
            }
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
            var sent = await api.RerunWorkflowRun(url, id, node, cancellationToken).ConfigureAwait(true);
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
#pragma warning disable CA1822, MA0041 // a stub until the read exists
    internal Task RevisionRead => Task.CompletedTask;
#pragma warning restore CA1822, MA0041

    // A read of the open run builds the card and rows again with the action on: while a re-run's call is on the way they are put back off (#4786).
    // The steps the page can name a for_each for: those the graph of the run's revision puts in a loop. Without that graph the rows' item numbers still tell body steps apart.
    private void ReadLoops(WorkflowRunView run)
    {
        _loopOf = new Dictionary<string, string>(StringComparer.Ordinal);
        var rules = Shape is { } shape && shape.Revision == run.Revision ? RunSpecRules.From(shape.Spec) : null;
        foreach (var node in run.Nodes.Select(static n => n.Node).Distinct(StringComparer.Ordinal))
        {
            if (rules?.ForEachOf(node) is { } each)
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
        RerunOfText = Labels.WfRerunOf(source[(source.LastIndexOf(':') + 1)..], TitleOf(node));
    }

    private void ClearRerunOf() => (RerunOfId, RerunOfText) = (string.Empty, string.Empty);

    // The step's own title in the revision the page read, else its id.
    private string TitleOf(string node)
    {
        if (Shape?.Spec is { ValueKind: JsonValueKind.Object } spec && spec.TryGetProperty("nodes", out var nodes) && nodes.ValueKind == JsonValueKind.Array)
        {
            foreach (var each in nodes.EnumerateArray())
            {
                if (each.TryGetProperty("id", out var id) && string.Equals(id.GetString(), node, StringComparison.Ordinal) && each.TryGetProperty("title", out var title) && title.GetString() is { Length: > 0 } text)
                {
                    return text;
                }
            }
        }

        return node;
    }
}
