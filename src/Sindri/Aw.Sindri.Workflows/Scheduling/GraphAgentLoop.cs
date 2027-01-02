using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Scheduling;

/// <summary>
/// The agent loop of a 'run_agent' node (PR 7), for the run's walk (item 0) and for a 'for_each' batch (one agent per item, #2470): launch the session, wait for it with a heartbeating activity raced against the node's timeout, take the report (or read the output folder of a session that ended without
/// one), close the run and hand on the declared outputs plus status, branch, commit, sessionId and usage. A takeover pauses the timeout and a handback resumes what was left of it.
/// </summary>
/// <param name="run">The run.</param>
/// <param name="launchAttempts">How many times a failing launch is tried before the node fails; 0 or less for <see cref="DefaultAgentLaunchAttempts"/>.</param>
/// <param name="announce">Told when the node starts waiting on a session and when it stops (null): a batch workflow passes it on to the run workflow; the run's own walk passes none.</param>
internal sealed partial class GraphAgentLoop(WorkflowRunId run, int launchAttempts, Func<AgentWait?, Task>? announce = null)
{
    // why: a launch hands back after its slice when the session cap is full, and the workflow asks again. A cancel never goes to the launch (it does not heartbeat, so it could not hear one):
    // the workflow lets the launch return, then stops, so the close that follows sees the session the launch made (TryCancel let the close run first and left an orphan). Sending the cancel
    // anyway raced the launch's completion, and the server refused the whole workflow task ("ACTIVITY_UNKNOWN for scheduledEventId"). The one-shot reads and the close are retried without end like the writes
    private static readonly ActivityOptions _agentLaunch = new() { StartToCloseTimeout = TimeSpan.FromMinutes(10), RetryPolicy = GraphActivityOptions.Unbounded, CancellationToken = CancellationToken.None };
    private static readonly ActivityOptions _agentLaunchAttempt = new() { StartToCloseTimeout = TimeSpan.FromMinutes(10), RetryPolicy = new Temporalio.Common.RetryPolicy { MaximumAttempts = 1 }, CancellationToken = CancellationToken.None };
    private static readonly ActivityOptions _agentRead = new() { StartToCloseTimeout = TimeSpan.FromMinutes(5), RetryPolicy = GraphActivityOptions.Unbounded };
    private static readonly ActivityOptions _detached = GraphActivityOptions.Detached;

    private readonly WorkflowRunId _run = run;
    private readonly int _agentLaunchAttempts = launchAttempts > 0 ? launchAttempts : DefaultAgentLaunchAttempts;

    /// <summary>The node this workflow waits on, or null.</summary>
    public AgentWait? Current { get; private set; }

    /// <summary>Runs the node's agent for one item.</summary>
    /// <param name="node">The 'run_agent' node.</param>
    /// <param name="itemIndex">The item's position counted from 1, or 0 for a node that runs once.</param>
    /// <returns>The node's outcome.</returns>
    public async Task<GraphBlockOutcome> Run(GraphNode node, int itemIndex)
    {
        var resume = PendingTurn;
        PendingTurn = null;
        var reference = resume?.PendingSwitch ?? new AgentNodeRef(_run, node.Id, itemIndex);
        var address = NodeRunAddress.Of(_run, node.Id, itemIndex);
        var first = reference.Pivot ? address.PivotLaunch(reference.PivotNumber) : address.Launch();
        var launch = new LaunchBox(first.Value);   // why: a continuation on another agent replaces it, and a cancel must stop the one that runs
        var events = CreateRecorder(node, itemIndex);
        events.Sequence = resume?.Sequence ?? 0;
        events.Launched(first, address.WorkBranch);
        try
        {
            if (resume is not null)
            {
                return await Supervise(launch, address, events, resume).ConfigureAwait(true);
            }

            return await StartTurn(launch, address, reference, events).ConfigureAwait(true);
        }
        catch (Exception e) when (TemporalException.IsCanceledException(e))
        {
            // why: a cancel stops the session, and the stop is written detached so the cancel does not cancel it; there is nothing to measure
            _ = await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.CloseAsync(new AgentCloseRun(launch.Value, Worktree: null, StartHead: null, Measure: false)), _detached).ConfigureAwait(true);
            await events.RecordCancelled().ConfigureAwait(true);   // why: the series would end on 'working' otherwise; written detached like the close
            throw;
        }
        finally
        {
            await Announce(wait: null).ConfigureAwait(true);
        }
    }

    private async Task<GraphBlockOutcome> StartTurn(LaunchBox launch, NodeRunAddress address, AgentNodeRef reference, NodeAgentRecorder events)
    {
        AgentNodeLaunched started;
        try
        {
            started = await Launch(reference, events).ConfigureAwait(true);
        }
        catch (ActivityFailureException e) when (!TemporalException.IsCanceledException(e))
        {
            await events.Record(NodeAgentStates.EndedFailed).ConfigureAwait(true);
            // Apply the node's on_failure to the last attempt's error (#2578).
            return Failed(input: null, e.InnerException?.Message ?? e.Message);
        }

        if (started.Launched.Failure is { } failure)
        {
            await events.Record(NodeAgentStates.EndedFailed).ConfigureAwait(true);
            return Failed(started.Input, failure.Text);
        }

        if (started.TestOutput is { } stand)
        {
            return new GraphBlockOutcome(NodeRunStatus.Succeeded, started.Input, stand, ["out"], Error: null);
        }

        var turn = new TurnCheckpoint(reference, started, Reason: null, started.Timeout, started.Launched.StartHead, Spent: 0, events.Sequence);
        return await Supervise(launch, address, events, turn).ConfigureAwait(true);
    }

    private NodeAgentRecorder CreateRecorder(GraphNode node, int itemIndex)
    {
        // @removeAfter 2027-03-31: Older agent runs omit node event activities.
        return new NodeAgentRecorder(_run, node.Id, itemIndex, Workflow.Patched("node-agent-events-1"))
        {
            // @removeAfter 2027-03-31: Older agent runs omit ask events.
            Asks = Workflow.Patched("node-agent-ask-1"),
        };
    }

    /// <summary>What the 'agent-node' query answers while this loop waits on a session.</summary>
    /// <returns>The node, its launch and whether a person holds it, or null.</returns>
    public AgentNodeView? View() => Current is { } wait ? new AgentNodeView(wait.Node.Value, wait.ItemIndex, wait.Launch, wait.TakenOver) : null;

    /// <summary>Takes the node over.</summary>
    /// <param name="call">The node.</param>
    /// <returns>True when this call took it over, false when it already was.</returns>
    public bool TakeOver(AgentNodeCall call)
    {
        var wait = Waiting(call.Node, call.ItemIndex);
        var changed = !wait.TakenOver;
        wait.TakenOver = true;
        return changed;
    }

    /// <summary>Hands the node back.</summary>
    /// <param name="call">The node.</param>
    public void HandBack(AgentNodeCall call) => Waiting(call.Node, call.ItemIndex).TakenOver = false;

    /// <summary>Refuses a handback of a node nobody holds.</summary>
    /// <param name="call">The node.</param>
    public void ValidateHandback(AgentNodeCall call)
    {
        if (!Waiting(call.Node, call.ItemIndex).TakenOver)
        {
            throw Refusal($"node '{call.Node}' is not taken over, so there is nothing to hand back");
        }
    }

    /// <summary>Records the node's report.</summary>
    /// <param name="report">The node and the checked values.</param>
    public void Deliver(AgentNodeDelivery report) => Waiting(report.Node, report.ItemIndex).Report = report;

    /// <summary>Refuses a report for a node not waited on, a second report, and the launched session's report of a node a person holds.</summary>
    /// <param name="report">The node and the checked values.</param>
    public void ValidateReport(AgentNodeDelivery report)
    {
        var wait = Waiting(report.Node, report.ItemIndex);
        if (wait.Report is not null)
        {
            throw Refusal($"node '{report.Node}' was already reported");
        }

        if (wait.TakenOver && !report.Human)
        {
            throw Refusal($"node '{report.Node}' is taken over: only the human reports it (fix: report it from a terminal or the Sindri app, or hand it back)");
        }
    }

    /// <summary>Refuses a takeover of a node not waited on.</summary>
    /// <param name="call">The node.</param>
    public void ValidateTakeover(AgentNodeCall call) => _ = Waiting(call.Node, call.ItemIndex);

    private AgentWait Waiting(string node, int itemIndex) =>
        Current is { } wait && string.Equals(wait.Node.Value, node, StringComparison.Ordinal) && wait.ItemIndex == itemIndex
            ? wait
            : throw Refusal($"the run is not waiting on a run_agent node '{node}'");

    private static ApplicationFailureException Refusal(string message) => new(message, nonRetryable: true);

    private async Task Announce(AgentWait? wait)
    {
        Current = wait;
        if (announce is not null)
        {
            await announce(wait).ConfigureAwait(true);
        }
    }

    private async Task<GraphBlockOutcome> Supervise(LaunchBox launch, NodeRunAddress address, NodeAgentRecorder events, TurnCheckpoint turn)
    {
        var spent = turn.Spent;
        var started = turn.Previous;
        while (true)
        {
            var reference = turn.PendingSwitch;
            if (reference.Pivot)
            {
                var (stopped, next) = await Continue(reference, started, turn.Reason, events).ConfigureAwait(true);
                if (stopped is not null)
                {
                    return stopped with { Tokens = spent };
                }

                started = next with { Timeout = turn.Left };
            }

            var wait = new AgentWait(reference.Node, reference.ItemIndex, launch);
            var (ending, closed) = await WatchSession(wait, started, reference, events, turn.StartHead).ConfigureAwait(true);
            spent += closed.Tokens;
            if (!CanPivot(wait, ending, reference))
            {
                await events.Record(NodeAgentRecorder.EndState(ending.Failure)).ConfigureAwait(true);
                return ending.Failure is { } reason
                    ? Failed(started.Input, reason, ending.FailureOutput) with { Tokens = spent, Raw = TerminalText(ending.Terminal) }
                    : Succeeded(started.Input, ending.Outputs, started.Branch ?? address.WorkBranch, closed with { Tokens = spent });
            }

            await Announce(wait: null).ConfigureAwait(true);
            PivotCount++;
            reference = NextTurn(reference, started, wait.Launch, ending.Pick);
            var id = address.PivotLaunch(reference.PivotNumber);
            launch.Value = id.Value;
            events.Launched(id, address.WorkBranch);
            turn = new TurnCheckpoint(reference, started, ending.Failure, ending.Left, turn.StartHead, spent, events.Sequence);
            CheckHistory(turn);
        }
    }

    private static AgentNodeRef NextTurn(AgentNodeRef reference, AgentNodeLaunched started, string after, SwitchPick? pick) =>
        reference with
        {
            Pivot = true,
            From = started.Launched.Agent,
            After = after,
            To = pick?.Agent,
            ToModel = pick?.Model,
            TurnIndex = reference.TurnIndex + 1,
            Brief = reference.Handoff(),
        };

    // Launches the continuation. A node that can't start it fails with 'why' the first agent stopped too, and 'Started' then stays the earlier launch.
    private async Task<(GraphBlockOutcome? Stopped, AgentNodeLaunched Started)> Continue(AgentNodeRef reference, AgentNodeLaunched earlier, string? why, NodeAgentRecorder events)
    {
        var stopped = $"switch: {reference.From} was stopped ({why}) and the continuation did not start";
        AgentNodeLaunched started;
        try
        {
            started = await Launch(reference, events).ConfigureAwait(true);
        }
        catch (ActivityFailureException e) when (!TemporalException.IsCanceledException(e))
        {
            await events.Record(NodeAgentStates.EndedFailed).ConfigureAwait(true);
            return (Failed(input: null, $"{stopped}: {e.InnerException?.Message ?? e.Message}"), earlier);
        }

        if (started.Launched.Failure is { } failure)
        {
            await events.Record(NodeAgentStates.EndedFailed).ConfigureAwait(true);
            return (Failed(started.Input, $"{stopped}: {failure.Text}"), started);
        }

        return (null, started);
    }

    private static bool MayContinue(AgentWait wait, AgentNodeEnding ending, AgentNodeRef reference) => ending.Continuable && !reference.Pivot && !wait.TakenOver && ending.Left > TimeSpan.Zero;

    // The agent's reported outputs plus what closing the run measured, as the node's succeeded outcome.
    private static GraphBlockOutcome Succeeded(string? input, string? reported, string branch, AgentNodeClosed closed)
    {
        var values = ((JsonObject?)JsonNode.Parse(reported ?? "{}") ?? []).ToDictionary(static p => p.Key, static p => p.Value?.DeepClone(), StringComparer.Ordinal);
        var result = RunAgentOutput.Compose(values, new AgentNodeEnd(branch, closed.Commit, closed.AgentSession, closed.Tokens, closed.EmptyDiff));
        var output = new JsonObject();
        foreach (var (name, value) in result.Outputs)
        {
            output[name] = value?.DeepClone();
        }

        // why: Fit keeps an output over 64 KB as parseable JSON; the walk then records the node with 'Truncated' set (#3419)
        var fitted = StoredJson.Fit(output.ToJsonString());
        var fitInput = StoredJson.Fit(input);
        return new GraphBlockOutcome(NodeRunStatus.Succeeded, fitInput.Text, fitted.Text, result.Taken, Error: null, Truncated: fitted.Cut)
        {
            Tokens = closed.Tokens,
        };
    }
}
