using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Loops;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Graphs;

/// <summary>
/// A batch of a 'for_each' (PR 9): for each of its items, in order, walks the loop's nodes (the body, then the 'collect') the way the run's walk does, one activity per
/// block execution, writing a node row per item (the item's position counted from 1 is the row's item index). The batch has its own history, and its size is fixed by the batch size.
/// The first node that fails and says 'stop' ends the batch; the nodes left for that item are 'skipped'. A body node that fails and says 'skip-item' ends only its item:
/// the nodes left for that item are 'skipped', the batch goes on with its next item and counts the item in its result (#3806).
/// </summary>
[Workflow("GraphIteration")]
internal sealed partial class GraphIterationWorkflow
{
    private static readonly ActivityOptions _write = GraphActivityOptions.Write;
    private static readonly ActivityOptions _detached = GraphActivityOptions.Detached;
    private static readonly ActivityOptions _block = GraphActivityOptions.Block;

    private WorkflowRunId _run;
    private GraphNode? _current;
    private int _item;
    private int _agentLaunchAttempts = GraphAgentLoop.DefaultAgentLaunchAttempts;
    private LoopShape? _shape;
    private int _last;
    private int _skipped;
    private List<GraphNode> _left = [];
    private readonly Dictionary<(string Node, int Item), GraphAnswerInput> _answers = [];
    private (string Node, int Item)? _asking;
    private IReadOnlyList<string> _choices = [];
    private bool _freeText;

    /// <summary>Runs the batch.</summary>
    /// <param name="input">The batch.</param>
    /// <returns>How it ended: the first failure, or none.</returns>
    [WorkflowRun]
    public async Task<GraphIterationResult> RunAsync(GraphIterationInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        _run = input.Run;
        (_budget, _used) = (input.Budget, input.Used);
        _agentLaunchAttempts = input.AgentLaunchAttempts > 0 ? input.AgentLaunchAttempts : GraphAgentLoop.DefaultAgentLaunchAttempts;
        _agents = new GraphAgentLoop(_run, _agentLaunchAttempts, Announce) { PivotCount = input.Pivots, AskQuota = AskQuota };
        if (input.Checkpoint is { } saved)
        {
            Agents.Restore(saved.Agents);
            (_spent, _skipped) = (saved.Tokens, saved.Skipped);
            foreach (var answer in saved.Answers)
            {
                _answers[(answer.Node, answer.Item)] = answer;
            }
        }

        try
        {
            var spec = await Workflow.ExecuteActivityAsync((GraphRunActivities a) => a.LoadAsync(_run, keep: false), _write).ConfigureAwait(true);
            var found = LoopBody.Find(spec, input.ForEach);
            if (found.IsError)
            {
                throw new ApplicationFailureException(found.Error.Message, nonRetryable: true);
            }

            _shape = found.Value;
            _last = input.First + input.Count - 1;
            for (var item = input.Checkpoint?.Agents.Turn.PendingSwitch.ItemIndex ?? input.First; item < input.First + input.Count; item++)
            {
                if (await Walk(spec, found.Value, item, input).ConfigureAwait(true) is { } failure)
                {
                    return new GraphIterationResult(failure, Tokens: _spent) { Pivots = Agents.PivotCount };
                }
            }

            return new GraphIterationResult(Failure: null, _skipped, _spent) { Pivots = Agents.PivotCount };
        }
        catch (Exception e) when (TemporalException.IsCanceledException(e))
        {
            await Cancelled().ConfigureAwait(true);
            throw;
        }
        catch (Exception e) when (e is not TemporalException && GraphFaults.Ends(e))
        {
            // why: an exception in workflow code is a workflow-task failure that Temporal retries without end; failing the batch lets the parent end the run (issue 2999). A write out of retries already fails the batch.
            throw new ApplicationFailureException(GraphFaults.Reason(e), e);
        }
    }

    private async Task Cancelled()
    {
        // why: the workflow's token is already cancelled, so every write here is detached, or it would never run and the rows would stay 'running'
        if (_current is { } running)
        {
            await Workflow.ExecuteActivityAsync((GraphRunActivities a) => a.RecordNodeAsync(Row(running, _item, NodeRunStatus.Cancelled)), _detached).ConfigureAwait(true);
        }

        await SkipUnfinished().ConfigureAwait(true);
    }

    private async Task<string?> Walk(GraphSpec spec, LoopShape shape, int item, GraphIterationInput input)
    {
        var decided = new HashSet<NodeId> { shape.ForEach.Id };
        var taken = new Dictionary<NodeId, IReadOnlyList<string>> { [shape.ForEach.Id] = ["out"] };
        if (input.Checkpoint is { } saved && saved.Agents.Turn.PendingSwitch.ItemIndex == item)
        {
            foreach (var step in saved.Decided)
            {
                var id = NodeId.From(step.Node);
                _ = decided.Add(id);
                taken[id] = step.Taken;
            }
        }

        Agents.Restart = state =>
        {
            var steps = decided.Select(id => new GraphRestoredNode(id.Value, taken.GetValueOrDefault(id) ?? [])).ToArray();
            var next = input with { Checkpoint = new WalkCheckpoint(state, steps, _spent, _budget, [.. _answers.Values], _skipped) };
            throw Workflow.CreateContinueAsNewException((GraphIterationWorkflow workflow) => workflow.RunAsync(next));
        };
        var pending = shape.PerItem.Where(node => !decided.Contains(node.Id)).ToList();
        _left = pending;
        _item = item;
        string? failure = null;
        var dropped = false;
        while (failure is null && !dropped && pending.Find(n => GraphWalkRules.Ready(spec, n, decided)) is { } node)
        {
            _ = pending.Remove(node);
            if (!GraphWalkRules.Live(spec, node, taken))
            {
                await Workflow.ExecuteActivityAsync((GraphRunActivities a) => a.RecordNodeAsync(Row(node, item, NodeRunStatus.Skipped)), _write).ConfigureAwait(true);
                _ = decided.Add(node.Id);
                continue;
            }

            var outcome = await Execute(spec, node, item).ConfigureAwait(true);
            _ = decided.Add(node.Id);
            if (Drops(shape, node, outcome))
            {
                dropped = true;
                _skipped++;
                continue;
            }

            failure = ItemFailure(spec, node, item, outcome);
            taken[node.Id] = outcome.Status == NodeRunStatus.Succeeded ? outcome.Taken : ["out"];
        }

        foreach (var left in pending)
        {
            await Workflow.ExecuteActivityAsync((GraphRunActivities a) => a.RecordNodeAsync(Row(left, item, NodeRunStatus.Skipped)), _detached).ConfigureAwait(true);
        }

        return failure;
    }

    // why: on a cancel the rest of this item's nodes and every node of the batch's later items never run, so they are 'skipped'
    private async Task SkipUnfinished()
    {
        foreach (var node in _left.ToList())
        {
            await Workflow.ExecuteActivityAsync((GraphRunActivities a) => a.RecordNodeAsync(Row(node, _item, NodeRunStatus.Skipped)), _detached).ConfigureAwait(true);
            _ = _left.Remove(node);
        }

        if (_shape is { } shape)
        {
            for (var later = _item + 1; later <= _last; later++)
            {
                foreach (var node in shape.PerItem)
                {
                    await Workflow.ExecuteActivityAsync((GraphRunActivities a) => a.RecordNodeAsync(Row(node, later, NodeRunStatus.Skipped)), _detached).ConfigureAwait(true);
                }
            }
        }
    }

    private async Task<GraphBlockOutcome> Execute(GraphSpec spec, GraphNode node, int item)
    {
        _current = node;
        _item = item;
        if (Agents.PendingTurn is null)
        {
            await Record(Row(node, item, NodeRunStatus.Running)).ConfigureAwait(true);
        }

        var outcome = OverBudget(node) ?? await RunBlock(node, item).ConfigureAwait(true);
        outcome = GraphWalkRules.Routed(spec, node, await ParkWithPr(node, outcome).ConfigureAwait(true));
        _spent += NodeRunUsage.Counted(outcome.Tokens);

        // why: as in the run's walk, once the block has answered the node's result is decided, so the write is not cancelled with the workflow
        _current = null;
        await Workflow.ExecuteActivityAsync((GraphRunActivities a) => a.RecordNodeAsync(new NodeRun(_run, node.Id, item, outcome.Status, outcome.Input, outcome.Output, outcome.Truncated, outcome.Error, NodeRunUsage.Of(outcome.Tokens), outcome.Raw)), _detached).ConfigureAwait(true);
        return outcome;
    }

    // why: a 'wait' or an 'ask_owner' parks after its block answered, while the node is still 'running', so a cancel ends it 'cancelled'; the patches keep the commands of a body without one as before (#2490, #2543)
    private async Task<GraphBlockOutcome> Park(GraphNode node, GraphBlockOutcome outcome)
    {
        if (outcome.Status != NodeRunStatus.Succeeded || outcome.Fenced)
        {
            return outcome;   // why: a test run's block activity already answered the wait or the question (GraphTestWalk)
        }

        // @removeAfter 2027-03-31: Older iterations omit the wait timer.
        if (string.Equals(node.Type, "wait", StringComparison.Ordinal) && Workflow.Patched("graph-iteration-wait"))
        {
            return await GraphWorkflow.Sleep(outcome).ConfigureAwait(true);   // why: the clock comment lives once, on Sleep
        }

        // @removeAfter 2027-03-31: Older iterations omit the schedule_once timer.
        if (string.Equals(node.Type, "schedule_once", StringComparison.Ordinal) && Workflow.Patched("graph-iteration-schedule-once"))
        {
            return await GraphWorkflow.Sleep(outcome).ConfigureAwait(true);
        }

        // @removeAfter 2027-03-31: Older iterations omit the owner wait.
        return string.Equals(node.Type, "ask_owner", StringComparison.Ordinal) && Workflow.Patched("graph-iteration-ask")
            ? await Ask(node, outcome).ConfigureAwait(true)
            : outcome;
    }

    /// <summary>
    /// Takes the answer to the 'ask_owner' node of the item now waiting; the question recorded this workflow's id, so an answer comes here by node and item. An item whose question is posted but whose wait
    /// has not started yet (the block activity is still returning) gets a short bounded wait first, like the run's own 'Answer'.
    /// </summary>
    /// <param name="input">The answer.</param>
    /// <returns>Who answered.</returns>
    [WorkflowUpdate("Answer")]
    public async Task<string> AnswerAsync(GraphAnswerInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (_asking != (input.Node, input.Item))
        {
            var reached = await Workflow.WaitConditionAsync(() => _asking == (input.Node, input.Item), _askingGrace).ConfigureAwait(true);
            if (!reached)
            {
                throw NotReached(input);
            }
        }

        Refuse(input);   // why: the state may have moved while the update waited
        _answers[(input.Node, input.Item)] = input;
        return input.By;
    }

    /// <summary>Refuses an answer when no question waits or can soon wait at that node and item, it was answered already, or (once the node is waiting) the answer is not one it takes.</summary>
    /// <param name="input">The answer.</param>
    [WorkflowUpdateValidator(nameof(AnswerAsync))]
    public void CheckAnswer(GraphAnswerInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var starting = _current is { } current && string.Equals(current.Type, "ask_owner", StringComparison.Ordinal) && string.Equals(current.Id.Value, input.Node, StringComparison.Ordinal) && _item == input.Item;
        if (!starting && _asking != (input.Node, input.Item))
        {
            throw NotWaiting(input);
        }

        Refuse(input, requireAsking: false);
    }

    private static readonly TimeSpan _askingGrace = TimeSpan.FromSeconds(5);

    // why: the grace ran out before the item posted its question, so the answer is early, not late; the text says to retry
    private static ApplicationFailureException NotReached(GraphAnswerInput input) =>
        new($"'{input.Node}' is not waiting for an answer for item {input.Item.ToString(System.Globalization.CultureInfo.InvariantCulture)} yet: the run has not reached that question. Retry in a few seconds", errorType: AnswerRefusal.NotWaiting, nonRetryable: true);

    private static ApplicationFailureException NotWaiting(GraphAnswerInput input) =>
        new($"'{input.Node}' is not waiting for an answer for item {input.Item.ToString(System.Globalization.CultureInfo.InvariantCulture)}", errorType: AnswerRefusal.NotWaiting, nonRetryable: true);

    private void Refuse(GraphAnswerInput input, bool requireAsking = true)
    {
        var waiting = _asking == (input.Node, input.Item);
        if (_answers.ContainsKey((input.Node, input.Item)) || (requireAsking && !waiting))
        {
            throw NotWaiting(input);
        }

        if (waiting && AskOwnerBlock.CheckAnswer(_choices, input.Text, input.Choice, _freeText) is { } problem)
        {
            throw new ApplicationFailureException(problem, errorType: AnswerRefusal.BadAnswer, nonRetryable: true);
        }
    }

    private async Task<GraphBlockOutcome> Ask(GraphNode node, GraphBlockOutcome outcome)
    {
        var config = JsonNode.Parse(outcome.Input ?? "{}") as JsonObject ?? [];
        var key = (node.Id.Value, _item);
        _asking = key;
        _choices = AskOwnerBlock.ChoicesOf(config);
        _freeText = AskOwnerBlock.FreeTextOf(config);
        try
        {
            if (AskOwnerBlock.TimeoutOf(config) is { } limit)
            {
                _ = await Workflow.WaitConditionAsync(() => _answers.ContainsKey(key), limit).ConfigureAwait(true);
            }
            else
            {
                await Workflow.WaitConditionAsync(() => _answers.ContainsKey(key)).ConfigureAwait(true);
            }
        }
        finally
        {
            _asking = null;
        }

        // why: an answer that arrived as the timer fired still wins; the update handler ran, so the map has it
        var resolved = _answers.TryGetValue(key, out var given)
            ? AskOwnerBlock.Resolve(config, given.Text ?? given.Choice, given.By, given.Note)
            : AskOwnerBlock.Resolve(config, answer: null, answeredBy: "timeout");
        return outcome with { Output = resolved.OutputJson(), Taken = [resolved.Branch] };
    }

    private NodeRun Row(GraphNode node, int item, NodeRunStatus status) => new(_run, node.Id, item, status, Input: null, Output: null, Truncated: false, Error: null, Usage: null);

    private static Task Record(NodeRun row) => Workflow.ExecuteActivityAsync((GraphRunActivities a) => a.RecordNodeAsync(row), _write);

    private async Task<bool> AskQuota(Core.Graph.Blocks.QuestionAsk ask)
    {
        var key = (ask.Node.Value, _item);
        if (_answers.ContainsKey(key))
        {
            return false;
        }

        _asking = key;
        _choices = ask.Choices;
        _freeText = false;
        try
        {
            await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.AskQuotaAsync(ask), GraphActivityOptions.Write).ConfigureAwait(true);
            await Workflow.WaitConditionAsync(() => _answers.ContainsKey(key)).ConfigureAwait(true);
            return string.Equals(_answers[key].Choice ?? _answers[key].Text, "Retry", StringComparison.Ordinal);
        }
        finally
        {
            _asking = null;
        }
    }
}
