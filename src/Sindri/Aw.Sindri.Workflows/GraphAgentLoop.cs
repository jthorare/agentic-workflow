using System.Runtime.CompilerServices;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows;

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
        var reference = new AgentNodeRef(_run, node.Id, itemIndex);
        var address = NodeRunAddress.Of(_run, node.Id, itemIndex);
        var launch = new StrongBox<string>(address.Launch().Value);   // why: a continuation on another agent replaces it, and a cancel must stop the one that runs
        var events = new NodeAgentRecorder(_run, node.Id, itemIndex, Workflow.Patched("node-agent-events-1")) { Asks = Workflow.Patched("node-agent-ask-1") };
        events.Launched(address.Launch(), address.WorkBranch);
        try
        {
            AgentNodeLaunched started;
            try
            {
                started = await Launch(reference, events).ConfigureAwait(true);
            }
            catch (ActivityFailureException e) when (!TemporalException.IsCanceledException(e))
            {
                await events.Record(NodeAgentStates.EndedFailed).ConfigureAwait(true);
                return Failed(input: null, e.InnerException?.Message ?? e.Message);   // why: the last attempt's error, as a node whose block threw ends (RunBlock); the node's on_failure then applies as for any failed node (#2578)
            }

            if (started.Launched.Failure is { } failure)
            {
                await events.Record(NodeAgentStates.EndedFailed).ConfigureAwait(true);
                return Failed(started.Input, failure.Text);
            }

            return started.TestOutput is { } stand
                ? new GraphBlockOutcome(NodeRunStatus.Succeeded, started.Input, stand, ["out"], Error: null)
                : await Supervise(launch, started, address, reference, events).ConfigureAwait(true);
        }
        catch (Exception e) when (TemporalException.IsCanceledException(e))
        {
            await CloseCancelled(launch, events).ConfigureAwait(true);
            throw;
        }
        finally
        {
            await Announce(wait: null).ConfigureAwait(true);
        }
    }

    // why: a cancel stops the session, and the stop is written detached so the cancel does not cancel it; there is nothing to measure
    private static async Task CloseCancelled(StrongBox<string> launch, NodeAgentRecorder events)
    {
        // why: the box is filled with the first launch id before anything can be cancelled
        _ = await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.CloseAsync(new AgentCloseRun(launch.Value!, Worktree: null, StartHead: null, Measure: false)), _detached).ConfigureAwait(true);
        await events.RecordCancelled().ConfigureAwait(true);   // why: the series would end on 'working' otherwise; written detached like the close
    }

    private async Task Announce(AgentWait? wait)
    {
        Current = wait;
        if (announce is not null)
        {
            await announce(wait).ConfigureAwait(true);
        }
    }

    private async Task<GraphBlockOutcome> Supervise(StrongBox<string> launch, AgentNodeLaunched started, NodeRunAddress address, AgentNodeRef reference, NodeAgentRecorder events)
    {
        var wait = new AgentWait(reference.Node, reference.ItemIndex, launch);
        var startHead = started.Launched.StartHead;
        var (ending, closed) = await WatchSession(wait, started, reference, events).ConfigureAwait(true);
        var spent = 0;

        // why: one continuation per node run. Patched is read only for an ending an older history can't hold.
        if (MayContinue(wait, ending, reference) && Workflow.Patched("multi-sub-turn-1"))
        {
            spent = closed.Tokens;
            await Announce(wait: null).ConfigureAwait(true);   // a report has no session to come from until the next one is up
            reference = reference with { Pivot = true, From = started.Launched.Agent, After = wait.Launch };
            launch.Value = address.PivotLaunch().Value;
            events.Launched(address.PivotLaunch(), address.WorkBranch);
            var (next, unstarted) = await Continue(reference, events, ending.Failure).ConfigureAwait(true);
            if (next is null)
            {
                return unstarted! with { Tokens = spent };   // why: Continue answers with one of the two
            }

            started = next;
            wait = new AgentWait(reference.Node, reference.ItemIndex, launch);
            started = started with { Timeout = ending.Left };   // why: the switch does not restart the node's clock
            (ending, closed) = await WatchSession(wait, started, reference, events, startHead).ConfigureAwait(true);
        }

        await events.Record(NodeAgentRecorder.EndState(ending.Failure)).ConfigureAwait(true);
        var tokens = spent + closed.Tokens;
        if (ending.Failure is { } reason)
        {
            return Failed(started.Input, reason, ending.FailureOutput) with { Tokens = tokens };   // why: a failed session spent its tokens too (#3805)
        }

        return Succeeded(started.Input, ending.Outputs, started.Branch ?? address.WorkBranch, closed) with { Tokens = tokens };
    }

    // Starts the continuation on the other agent; when it did not start, the failed node's outcome instead.
    private async Task<(AgentNodeLaunched? Started, GraphBlockOutcome? Failed)> Continue(AgentNodeRef reference, NodeAgentRecorder events, string? why)
    {
        var stopped = $"{why}; switch: {reference.From} was stopped and the continuation did not start";
        AgentNodeLaunched started;
        try
        {
            started = await Launch(reference, events).ConfigureAwait(true);
        }
        catch (ActivityFailureException e) when (!TemporalException.IsCanceledException(e))
        {
            await events.Record(NodeAgentStates.EndedFailed).ConfigureAwait(true);
            return (null, Failed(input: null, $"{stopped}: {e.InnerException?.Message ?? e.Message}"));
        }

        if (started.Launched.Failure is { } failure)
        {
            await events.Record(NodeAgentStates.EndedFailed).ConfigureAwait(true);
            return (null, Failed(started.Input, $"{stopped}: {failure.Text}"));
        }

        return (started, null);
    }

    private static bool MayContinue(AgentWait wait, AgentNodeEnding ending, AgentNodeRef reference) => ending.Continuable && !reference.Pivot && !wait.TakenOver && ending.Left > TimeSpan.Zero;

    // Waits on one session and closes it. startHead is the node's start when an earlier session already worked in the worktree, so the diff signal covers both.
    private async Task<(AgentNodeEnding Ending, AgentNodeClosed Closed)> WatchSession(AgentWait wait, AgentNodeLaunched started, AgentNodeRef reference, NodeAgentRecorder events, string? startHead = null)
    {
        wait.Left = started.Timeout;
        var launched = started.Launched;
        var tokens = 0;
        AgentNodeEnding ending;
        AgentNodeClosed? parkedClose = null;
        var from = startHead ?? started.Launched.StartHead;
        while (true)
        {
            ending = await Attend(wait, started with { Launched = launched }, reference, events).ConfigureAwait(true);
            if (!ending.Park)
            {
                break;
            }

            // why: the ended session is measured and stopped before another is started, so a node never has two
            parkedClose = await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.CloseAsync(new AgentCloseRun(wait.Launch, launched.Worktree, from, Measure: true)), _agentRead).ConfigureAwait(true);
            tokens += parkedClose.Tokens;
            var parked = await Park(wait, reference).ConfigureAwait(true);
            if (parked.Resumed is not { } resumed)
            {
                // why: a Parked with nothing to resume carries the ending
                ending = parked.Ending!;
                break;
            }

            parkedClose = null;
            wait.Launch = resumed.Launch;
            launched = resumed.Launched.Launched;
        }

        if (wait.TakenOver)
        {
            await Hold(wait, held: false).ConfigureAwait(true);   // the human's report ended the node while it was held
        }

        var closed = parkedClose ?? await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.CloseAsync(new AgentCloseRun(wait.Launch, launched.Worktree, from, Measure: true)), _agentRead).ConfigureAwait(true);
        tokens += parkedClose is null ? closed.Tokens : 0;
        return (ending, closed with { Tokens = tokens });
    }

    // Waits on one session of the node: its report, its end, or its time limit.
    private async Task<AgentNodeEnding> Attend(AgentWait wait, AgentNodeLaunched started, AgentNodeRef reference, NodeAgentRecorder events)
    {
        await Announce(wait).ConfigureAwait(true);
        events.DeadlineAt(new DateTimeOffset(Workflow.UtcNow) + wait.Left);
        await events.Record(NodeAgentStates.Working).ConfigureAwait(true);
        using var stop = new CancellationTokenSource();
        var watch = Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.WatchAsync(wait.Launch), WatchOptions(stop.Token));
        AgentNodeEnding ending;
        var poll = events.Asks ? new AgentAskPoll(events, started.AskEvery ?? _defaultAskEvery, started.AskCap ?? _defaultAskCap) : null;
        try
        {
            ending = await WaitForAgent(wait, watch, started.Timeout, new Session(reference, started.Launched, events, poll)).ConfigureAwait(true);
        }
        finally
        {
            await (poll?.Stop() ?? Task.CompletedTask).ConfigureAwait(true);

            // why: the watch has done its job (or the workflow was cancelled); this stops its heartbeats, and TryCancel does not wait for the activity.
            // Cancel, not CancelAsync: CancelAsync runs the callbacks on the thread pool, outside the workflow's scheduler, so a workflow cancel never reached the watch (Temporal .NET docs)
#pragma warning disable MA0042
            stop.Cancel();
#pragma warning restore MA0042
        }

        await Observe(watch).ConfigureAwait(true);
        return ending;
    }

    // Waits for the report, the end of the session or the timeout, whichever comes first. The timeout runs only while nobody holds the node: a takeover stops its clock and a handback
    // starts it again with what was left.
    private async Task<AgentNodeEnding> WaitForAgent(AgentWait wait, Task<AgentSessionState> watch, TimeSpan timeout, Session session)
    {
        var remaining = wait.Left;
        while (true)
        {
            var held = wait.TakenOver;
            if (!held && remaining <= TimeSpan.Zero)
            {
                return TimedOut(timeout);
            }

            await Sync(session, wait, held).ConfigureAwait(true);   // why: a permission prompt shows only in the fleet state file, so while the clock runs one long call watches it (#3151)

            var began = Workflow.UtcNow;
            var met = await Round(new RoundWait(wait, watch, held, remaining), session.Poll, () => !wait.TakenOver && Due(wait, typing: true) is not null).ConfigureAwait(true);
            if (!held)
            {
                remaining -= Workflow.UtcNow - began;
                wait.Left = remaining;
            }

            if (await Answered(wait, watch, session, remaining).ConfigureAwait(true) is { } answer)
            {
                return answer;
            }

            if (!met)
            {
                return TimedOut(timeout);
            }

            if (!wait.TakenOver && Due(wait, typing: true) is { } due)
            {
                await Prompt(wait, due).ConfigureAwait(true);
            }

            await Settle(wait, held, remaining, session).ConfigureAwait(true);
        }
    }

    // The node's ending once it was reported or its session ended, else null.
    private async Task<AgentNodeEnding?> Answered(AgentWait wait, Task<AgentSessionState> watch, Session session, TimeSpan remaining)
    {
        if (wait.Report is { } report)
        {
            return new AgentNodeEnding(report.Outputs, Failure: null);
        }

        if (!watch.IsCompleted)
        {
            return null;
        }

        // why: a timer keeps the step, also after a usage limit: the switch waits until the step has run again. A switch asked by hand happens at once; the timers are the node's, so the next session gets them.
        if (watch.IsCompletedSuccessfully && HasTimers(wait) && await watch.ConfigureAwait(true) is var state && state.EndedAs != AgentSessionEnd.SwitchRequested && Unrecoverable(state) is null)
        {
            return new AgentNodeEnding(Outputs: null, Failure: null) { Park = true };
        }

        var ended = await Ended(watch, session.Reference, session.Launched, wait.Launch).ConfigureAwait(true);
        return ended.Continuable ? ended with { Left = remaining } : ended;
    }
}
