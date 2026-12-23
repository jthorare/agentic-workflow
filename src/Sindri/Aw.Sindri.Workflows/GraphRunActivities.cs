using System.Text.Json.Nodes;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Rerun;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Timers;
using Temporalio.Activities;
using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>
/// The activities that read and write a run (issue 2258, PR 6): load its spec, mark it running, record each node run and mirror it into the ledger,
/// and end it (which also starts the next queued run of a 'queue' workflow). Every ledger row is keyed by its fact, so a retried activity records it once.
/// </summary>
/// <param name="runs">Where runs and node runs live.</param>
/// <param name="workflows">Where the revisions live.</param>
/// <param name="queue">Starts the next queued run when one ends.</param>
/// <param name="mirror">Appends the events to the ledger.</param>
/// <param name="aftermath">Repairs the item links of a run that ended (issue 2588) and moves the board card of one that succeeded (issue 5567); null does nothing.</param>
/// <param name="budgets">The token budget of a run whose spec sets none (#3805); null sets no cap.</param>
/// <param name="frozen">Where the budget a run started with is kept (#4550), so the run page shows the cap the walk used; null keeps none.</param>
/// <param name="receipts">The command receipts: a failed or cancelled command node whose command started and never finished is recorded as interrupted; null checks none.</param>
internal sealed class GraphRunActivities(IWorkflowRunStore runs, IWorkflowStore workflows, IGraphQueueAdvance queue, GraphMirror mirror, GraphRunAftermath? aftermath = null, IRunBudgetSource? budgets = null, IFrozenRunBudgets? frozen = null, Core.Graph.Timers.ICommandReceipts? receipts = null)
{
    /// <summary>Reads the spec of the revision the run walks, with the profile's token budget filled in when the spec sets none.</summary>
    /// <param name="run">The run.</param>
    /// <param name="keep">True for the run's own load, which keeps the budget it resolved for the run page; false for a batch of a loop, which reads the spec only and never moves the budget the run started with.</param>
    /// <returns>The spec.</returns>
    [Activity("GraphLoad")]
    public async Task<GraphSpec> LoadAsync(WorkflowRunId run, bool keep = true)
    {
        var cancel = ActivityExecutionContext.Current.CancellationToken;
        var row = GraphFailures.Value(await runs.Get(run, cancel).ConfigureAwait(false));
        var spec = GraphFailures.Value(await workflows.GetRevision(row.WorkflowId, row.Revision, cancel).ConfigureAwait(false)).Spec;
        if (!keep)
        {
            return spec;   // why: a batch gets its budget in its input (the parent's); it must not resolve or keep one of its own (#4550)
        }

        // why: the default is read here, in an activity, so its value is recorded in the run's history once and a replay or a later profile edit can't move the budget (#3805); the same value is kept on the run (#4550)
        var tokens = await BudgetOf(run, spec, cancel).ConfigureAwait(false);
        return spec with { Budget = tokens is { } cap ? new GraphBudget(cap) : null };
    }

    // The run's budget: the one already kept for it (a retried load), else the spec's, else the profile's now; kept for the run page when it was not.
    // A store that fails fails the load, which Temporal retries: recomputing from today's profile after a failed read, or going on without a kept budget, would show the page a cap the walk did not use.
    private async Task<long?> BudgetOf(WorkflowRunId run, GraphSpec spec, CancellationToken cancel)
    {
        if (frozen is not null && GraphFailures.Value(await frozen.Frozen(run, cancel).ConfigureAwait(false)) is { } earlier)
        {
            return earlier > 0 ? earlier : null;
        }

        var tokens = spec.Budget?.Tokens ?? (budgets is null ? null : await budgets.DefaultTokens(cancel).ConfigureAwait(false));
        if (frozen is not null)
        {
            _ = GraphFailures.Value(await frozen.Freeze(run, tokens, cancel).ConfigureAwait(false));
        }

        return tokens;
    }

    /// <summary>The steps a re-run from a step (spec §7.3) took from its source run: the nodes that already have a succeeded or skipped row when the walk starts, and for a succeeded one the branch its row says it took (RerunPlan.Branches). Empty for every other run.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The restored steps.</returns>
    [Activity("GraphRestored")]
    public async Task<IReadOnlyList<GraphRestoredNode>> RestoredAsync(WorkflowRunId run)
    {
        var cancel = ActivityExecutionContext.Current.CancellationToken;
        var rows = GraphFailures.Value(await runs.NodeRuns(run, cancel).ConfigureAwait(false));
        if (rows.Count == 0)
        {
            return [];
        }

        var row = GraphFailures.Value(await runs.Get(run, cancel).ConfigureAwait(false));
        var spec = GraphFailures.Value(await workflows.GetRevision(row.WorkflowId, row.Revision, cancel).ConfigureAwait(false)).Spec;
        // why: each restored step's branch is read from its own copied row, the same way the re-run service read it from the source run; a step with no row never counts as a taken branch
        var nodes = spec.Nodes.ToDictionary(static n => n.Id);
        var from = Chosen(row.Trigger);
        return [.. rows.GroupBy(static r => r.NodeId).Select(g => new GraphRestoredNode(g.Key.Value, Taken(spec, nodes, g.Key, [.. g], from), NodeRunUsage.Total(g)))];
    }

    private static IReadOnlyList<string> Taken(GraphSpec spec, Dictionary<NodeId, GraphNode> nodes, NodeId id, List<NodeRun> rows, NodeId? from)
    {
        var branches = nodes.TryGetValue(id, out var node) ? RerunPlan.Branches(node, rows) ?? [] : [];
        return from is { } chosen ? RerunPlan.WithChosen(spec, id, branches, chosen) : branches;
    }

    // The re-run's 'fromNode' (RerunWorkflowRunService's trigger), or null for a trigger that names none.
    private static NodeId? Chosen(string trigger)
    {
        try
        {
            return JsonNode.Parse(trigger)?["fromNode"] is JsonValue value && value.TryGetValue<string>(out var text) && NodeId.TryFrom(text, out var id) ? id : null;
        }
        catch (System.Text.Json.JsonException)   // boundary: a stored trigger that is not JSON names no step
        {
            return null;
        }
    }

    /// <summary>Marks the run running and mirrors it as started.</summary>
    /// <param name="run">The run.</param>
    /// <returns>Completes when both are written.</returns>
    [Activity("GraphBegin")]
    public async Task BeginAsync(WorkflowRunId run)
    {
        var cancel = ActivityExecutionContext.Current.CancellationToken;
        var row = GraphFailures.Value(await runs.SetStatus(run, WorkflowRunStatus.Running, outputs: null, error: null, cancel).ConfigureAwait(false));
        if (row.Status != WorkflowRunStatus.Running)
        {
            return;   // why: the run already ended (the store refuses a move out of a final status), so there is nothing to start and no event to write
        }

        await mirror.AppendStarted(row, cancel).ConfigureAwait(false);
    }

    /// <summary>Writes one node run row and mirrors it as started, finished or failed ('skipped' and 'cancelled' are finished rows with that status).</summary>
    /// <param name="nodeRun">The node run.</param>
    /// <returns>Completes when both are written.</returns>
    [Activity("GraphRecordNode")]
    public async Task RecordNodeAsync(NodeRun nodeRun)
    {
        ArgumentNullException.ThrowIfNull(nodeRun);
        var cancel = ActivityExecutionContext.Current.CancellationToken;
        // why: the node row keeps the block's input and error, which can carry prompt or trigger text; they are scrubbed like the ledger payloads. The output stays as it is: later nodes read it.
        var scrubbed = await Interrupted(Scrubbed(nodeRun), cancel).ConfigureAwait(false);
        var stored = GraphFailures.Value(await runs.RecordNodeRun(scrubbed, cancel).ConfigureAwait(false));
        var item = GraphFailures.Value(await runs.Get(nodeRun.RunId, cancel).ConfigureAwait(false)).ItemId?.Value;
        var prefix = $"{stored.RunId.Value}:{stored.NodeId.Value}:{stored.ItemIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        switch (stored.Status)
        {
            case NodeRunStatus.Running:
                await mirror.Append(EventTypes.WorkflowNodeStarted, new WorkflowNodeStartedPayload(stored.RunId, stored.NodeId, stored.ItemIndex, GraphMirror.By), $"{EventTypes.WorkflowNodeStarted}:{prefix}", item, cancel).ConfigureAwait(false);
                break;
            case NodeRunStatus.Failed:
                await mirror.Append(EventTypes.WorkflowNodeFailed, new WorkflowNodeFailedPayload(stored.RunId, stored.NodeId, stored.ItemIndex, mirror.Clean(stored.Error) ?? string.Empty, GraphMirror.By), $"{EventTypes.WorkflowNodeFailed}:{prefix}", item, cancel).ConfigureAwait(false);
                break;
            case NodeRunStatus.Waiting:
            case NodeRunStatus.Succeeded:
            case NodeRunStatus.Skipped:
            case NodeRunStatus.Cancelled:
            default:
                await mirror.Append(EventTypes.WorkflowNodeFinished, new WorkflowNodeFinishedPayload(stored.RunId, stored.NodeId, stored.ItemIndex, GraphMirror.Name(stored.Status), stored.Truncated, GraphMirror.By), $"{EventTypes.WorkflowNodeFinished}:{prefix}", item, cancel).ConfigureAwait(false);
                break;
        }
    }

    // why: a node that failed with its command still 'started' (a dead worker, a lost heartbeat) says so on its error; the command may or may not have run
    private async Task<NodeRun> Interrupted(NodeRun nodeRun, CancellationToken cancellationToken)
    {
        if (receipts is null || nodeRun.Status is not (NodeRunStatus.Failed or NodeRunStatus.Cancelled))
        {
            return nodeRun;
        }

        var status = GraphFailures.Value(await receipts.Interrupt(new CommandStep(nodeRun.RunId, nodeRun.NodeId, nodeRun.ItemIndex), cancellationToken).ConfigureAwait(false));
        return string.Equals(status, "unknown_interrupted", StringComparison.Ordinal)
            ? nodeRun with { Error = $"{nodeRun.Error} (command receipt: unknown_interrupted, the command may or may not have run)" }
            : nodeRun;
    }

    // why: the scrub can make a text longer, so Fit runs after it (#3486); only the input is fitted here, and a cut input never sets 'Truncated', which says the output was cut (#3896)
    private NodeRun Scrubbed(NodeRun nodeRun)
    {
        var input = StoredJson.Fit(StoredJson.Quote(mirror.Clean(nodeRun.Input)));
        return nodeRun with { Input = input.Text, Error = mirror.Clean(nodeRun.Error) };
    }

    /// <summary>Mirrors one change of a 'run_agent' node's session into the ledger (#3151). Keyed by the node run and the change's place in its series, so a retry or a replay writes it once.</summary>
    /// <param name="record">The event and its place.</param>
    /// <returns>Completes when the event is written.</returns>
    [Activity("GraphRecordNodeAgent")]
    public async Task RecordNodeAgentAsync(GraphNodeAgent record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var cancel = ActivityExecutionContext.Current.CancellationToken;
        var p = record.Payload;
        var item = GraphFailures.Value(await runs.Get(p.RunId, cancel).ConfigureAwait(false)).ItemId?.Value;
        var key = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{EventTypes.WorkflowNodeAgentChanged}:{p.RunId.Value}:{p.NodeId.Value}:{p.ItemIndex}:{record.Sequence}");
        await mirror.Append(EventTypes.WorkflowNodeAgentChanged, p with { WaitingOn = mirror.Clean(p.WaitingOn), LastTool = mirror.Clean(p.LastTool) }, key, item, cancel).ConfigureAwait(false);
    }

    /// <summary>
    /// Writes the 'collect' node's own row once a loop is done: 'items' (each item's value in item order; an item whose branch skipped the collect, or that a 'skip-item' node dropped, adds nothing), 'count' and 'skipped'.
    /// The values are read here and written here, so they never pass through the workflow's history.
    /// </summary>
    /// <param name="request">The loop's collect node.</param>
    /// <returns>Why the values can't be gathered (a value was cut at 64 KB), or null when the row is written.</returns>
    [Activity("GraphCollect")]
    public async Task<string?> CollectAsync(GraphCollect request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var cancel = ActivityExecutionContext.Current.CancellationToken;
        var rows = GraphFailures.Value(await runs.NodeRuns(request.Run, cancel).ConfigureAwait(false))
            .Where(r => r.NodeId == request.Collect && r.ItemIndex > 0 && r.Status == NodeRunStatus.Succeeded)
            .OrderBy(static r => r.ItemIndex)
            .ToList();
        var (output, failure) = Gather(rows, request.Skipped);
        if (failure is not null)
        {
            return failure;
        }

        await RecordNodeAsync(new NodeRun(request.Run, request.Collect, 0, NodeRunStatus.Succeeded, Input: null, output, Truncated: false, Error: null, Usage: null)).ConfigureAwait(false);
        return null;
    }

    /// <summary>Builds the 'collect' node's output from the item rows, or says why it can't be: a value was cut at 64 KB, or all the values together do not fit in the 64 KB the store keeps.</summary>
    /// <param name="rows">The collect rows of items 1 to N that succeeded, in item order.</param>
    /// <param name="skipped">How many items a body node with 'onFailure: skip-item' dropped.</param>
    /// <returns>The output text, or the failure.</returns>
    internal static (string? Output, string? Failure) Gather(IReadOnlyList<NodeRun> rows, int skipped = 0)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var cut = rows.FirstOrDefault(static r => r.Truncated);
        if (cut is not null)
        {
            return (null, $"the value of item {cut.ItemIndex.ToString(System.Globalization.CultureInfo.InvariantCulture)} was cut at 64 KB; collect a smaller field");
        }

        var items = new JsonArray([.. rows.Select(static r => (StoredJson.Parse(r.Output) as JsonObject)?["value"]?.DeepClone())]);
        var text = new JsonObject { ["items"] = items, ["count"] = rows.Count, ["skipped"] = skipped }.ToJsonString();
        var bytes = System.Text.Encoding.UTF8.GetByteCount(text);
        return bytes > NodeRunLimits.PayloadBytes
            ? (null, $"the collected values from {rows.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)} items are {bytes.ToString(System.Globalization.CultureInfo.InvariantCulture)} bytes, over the {NodeRunLimits.PayloadBytes.ToString(System.Globalization.CultureInfo.InvariantCulture)}-byte (64 KB) cap on a node's output; collect a smaller field or fewer items")
            : (text, null);
    }

    /// <summary>Gives the run its final status, mirrors it, then starts the oldest queued run of the same workflow.</summary>
    /// <param name="finish">How the run ended.</param>
    /// <returns>Completes when the status is written, mirrored, and the next queued run is started.</returns>
    [Activity("GraphFinish")]
    public async Task FinishAsync(GraphFinish finish)
    {
        ArgumentNullException.ThrowIfNull(finish);
        var cancel = ActivityExecutionContext.Current.CancellationToken;
        var outputs = finish.Status == WorkflowRunStatus.Succeeded ? await Outputs(finish.Run, cancel).ConfigureAwait(false) : null;
        var ended = GraphFailures.Value(await runs.SetStatus(finish.Run, finish.Status, outputs, finish.Error, cancel).ConfigureAwait(false));
        if (ended.Status == finish.Status)
        {
            // why: the store refuses to move a run that already ended, so a different status here means another writer ended it first and its event stands; the same status is this
            // activity's own retry, and the keyed events are recorded once. The start is appended too (same key as the begin step) for a run cancelled before it began.
            await mirror.AppendStarted(ended, cancel).ConfigureAwait(false);
            if (finish.Status == WorkflowRunStatus.Cancelled)
            {
                await mirror.Append(EventTypes.WorkflowRunCancelled, new WorkflowRunCancelledPayload(finish.Run, mirror.Clean(finish.Error), GraphMirror.By, ended.Mode), $"{EventTypes.WorkflowRunCancelled}:{finish.Run.Value}", ended.ItemId?.Value, cancel).ConfigureAwait(false);
            }
            else
            {
                await mirror.Append(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(finish.Run, GraphMirror.Name(finish.Status), mirror.Clean(finish.Error), GraphMirror.By, ended.Mode), $"{EventTypes.WorkflowRunFinished}:{finish.Run.Value}", ended.ItemId?.Value, cancel).ConfigureAwait(false);
            }
        }

        // why: best effort and never an error here (issue 2588): a step that fails must not retry the finish
        if (aftermath is not null)
        {
            await aftermath.AfterFinish(finish.Run, ended.Status, cancel).ConfigureAwait(false);
        }

        var next = await queue.StartNextQueued(ended.WorkflowId, cancel).ConfigureAwait(false);
        if (next.IsError && GraphRunStarter.Unreachable(next.Error))
        {
            // why: any other error would repeat for ever and keep this run open (issue 2999), so only a Temporal that is not there yet is retried
            throw new ApplicationFailureException(next.Error.Message, errorType: next.Error.Code);   // why: retried while Temporal is unreachable, so a queued run is not left waiting; the starter put the promoted run back to queued, and the retry's status write and events are no-ops (the end is already recorded)
        }
    }

    /// <summary>A succeeded run's outputs as JSON: its result node or last nodes (<see cref="GraphResultOutputs"/>), kept up to 64 KB on their own (#3807).</summary>
    private async Task<string?> Outputs(WorkflowRunId run, CancellationToken cancel)
    {
        var row = GraphFailures.Value(await runs.Get(run, cancel).ConfigureAwait(false));
        var spec = GraphFailures.Value(await workflows.GetRevision(row.WorkflowId, row.Revision, cancel).ConfigureAwait(false)).Spec;
        return GraphResultOutputs.Build(spec, GraphFailures.Value(await runs.NodeRuns(run, cancel).ConfigureAwait(false)));
    }
}
