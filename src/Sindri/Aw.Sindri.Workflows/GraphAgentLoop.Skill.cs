using System.Runtime.CompilerServices;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>
/// The 'run_skill' node of the agent loop (#4915): launch the skill's session as a 'run_agent' session is launched, then wait for its result file (read at each settled turn end) raced against the node's
/// timeout, close the run and leave by 'out' and the outcome the block's map names. A takeover pauses the timeout as it does for 'run_agent'; a skill that waits on the owner keeps the clock running,
/// so the bounded timeout (at most 48 h) still ends a session nobody answers.
/// </summary>
internal sealed partial class GraphAgentLoop
{
    /// <summary>
    /// True for a 'run_skill' node on a history that runs it in the agent loop. The marker is asked only when a 'run_skill' node is about to run: a run recorded before this change ran such a node as a
    /// plain block activity (and failed it as an unknown block), so on its replay the marker is false and it takes that path again.
    /// </summary>
    /// <param name="node">The node about to run.</param>
    /// <returns>True when the agent loop runs it.</returns>
    public static bool RunsSkill(GraphNode node) =>
        string.Equals(node.Type, "run_skill", StringComparison.Ordinal) && Workflow.Patched("graph-run-skill-1");

    /// <summary>Runs a 'run_agent' or 'run_skill' node in the agent loop, any other node by <paramref name="block"/>.</summary>
    /// <param name="node">The node about to run.</param>
    /// <param name="itemIndex">The item's position counted from 1, or 0 for a node that runs once.</param>
    /// <param name="block">Runs a node that is not a session: its block activity.</param>
    /// <returns>The node's outcome.</returns>
    public Task<GraphBlockOutcome> RunSession(GraphNode node, int itemIndex, Func<Task<GraphBlockOutcome>> block) =>
        string.Equals(node.Type, "run_agent", StringComparison.Ordinal) ? Run(node, itemIndex)
        : RunsSkill(node) ? RunSkill(node, itemIndex)
        : block();

    /// <summary>Runs the node's skill for one item.</summary>
    /// <param name="node">The 'run_skill' node.</param>
    /// <param name="itemIndex">The item's position counted from 1, or 0 for a node that runs once.</param>
    /// <returns>The node's outcome.</returns>
    public async Task<GraphBlockOutcome> RunSkill(GraphNode node, int itemIndex)
    {
        var reference = new AgentNodeRef(_run, node.Id, itemIndex);
        var address = NodeRunAddress.Of(_run, node.Id, itemIndex);
        var launch = new StrongBox<string>(address.Launch().Value);
        var events = Recorder(address);
        try
        {
            SkillNodeLaunched started;
            try
            {
                started = await LaunchSkill(reference, events).ConfigureAwait(true);
            }
            catch (ActivityFailureException e) when (!TemporalException.IsCanceledException(e))
            {
                return await LaunchFailed(events, e).ConfigureAwait(true);
            }

            if (started.TestOutput is { } stand)
            {
                return new GraphBlockOutcome(NodeRunStatus.Succeeded, started.Started.Input, stand, started.TestTaken ?? ["out"], Error: null);   // why: a test run without agents starts nothing, so no session state is recorded
            }

            if (started.Watch is not { } watch)
            {
                await events.Record(NodeAgentStates.EndedFailed).ConfigureAwait(true);
                return Failed(started.Started.Input, started.Started.Launched.Failure?.Text ?? "the skill session started without a result watch");
            }

            return await SuperviseSkill(launch, started with { Watch = watch }, address, reference, events).ConfigureAwait(true);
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

    private NodeAgentRecorder Recorder(NodeRunAddress address)
    {
        var events = new NodeAgentRecorder(_run, address.Node, address.ItemIndex, enabled: true) { Asks = true };
        events.Launched(address.Launch(), address.WorkBranch);
        return events;
    }

    private static async Task<GraphBlockOutcome> LaunchFailed(NodeAgentRecorder events, ActivityFailureException e)
    {
        await events.Record(NodeAgentStates.EndedFailed).ConfigureAwait(true);
        return Failed(input: null, e.InnerException?.Message ?? e.Message);
    }

    // As Launch: a full session cap makes the activity hand back and the workflow asks again; a launch that throws is tried up to the run's cap.
    private async Task<SkillNodeLaunched> LaunchSkill(AgentNodeRef reference, NodeAgentRecorder events)
    {
        SkillNodeLaunched started;
        do
        {
            started = await LaunchSkillOnce(reference).ConfigureAwait(true);
            Workflow.CancellationToken.ThrowIfCancellationRequested();
            if (started.Started.Launched.Waiting)
            {
                await events.Record(NodeAgentStates.WaitingForSlot, NodeAgentRecorder.SlotWait).ConfigureAwait(true);
            }
        }
        while (started.Started.Launched.Waiting);

        if (started.TestOutput is null)
        {
            await events.Record(NodeAgentStates.Launching).ConfigureAwait(true);
        }

        return started;
    }

    private async Task<SkillNodeLaunched> LaunchSkillOnce(AgentNodeRef reference)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.LaunchSkillAsync(reference), _agentLaunchAttempt).ConfigureAwait(true);
            }
            catch (ActivityFailureException)
            {
                if (attempt + 1 >= _agentLaunchAttempts)
                {
                    throw;
                }

                Workflow.CancellationToken.ThrowIfCancellationRequested();
                var backoff = TimeSpan.FromMilliseconds(Math.Min(30_000, 100 * Math.Pow(2, Math.Min(attempt, 10))));
                await Workflow.DelayAsync(backoff, Workflow.CancellationToken).ConfigureAwait(true);
            }
        }
    }

    private async Task<GraphBlockOutcome> SuperviseSkill(StrongBox<string> launch, SkillNodeLaunched started, NodeRunAddress address, AgentNodeRef reference, NodeAgentRecorder events)
    {
        var wait = new AgentWait(reference.Node, reference.ItemIndex, launch);
        var startHead = started.Started.Launched.StartHead;
        var (ending, outcome, closed) = await WatchSkillSession(wait, started, reference, events).ConfigureAwait(true);
        var spent = 0;
        if (MayContinue(wait, ending, reference) && Workflow.Patched("multi-sub-turn-skill-1"))
        {
            spent = closed.Tokens;
            await Announce(wait: null).ConfigureAwait(true);
            reference = reference with { Pivot = true, From = started.Started.Launched.Agent, After = wait.Launch };
            launch.Value = address.PivotLaunch().Value;
            events.Launched(address.PivotLaunch(), address.WorkBranch);
            var stopped = $"{ending.Failure}; switch: {reference.From} was stopped and the continuation did not start";
            try
            {
                started = await LaunchSkill(reference, events).ConfigureAwait(true);
            }
            catch (ActivityFailureException e) when (!TemporalException.IsCanceledException(e))
            {
                await events.Record(NodeAgentStates.EndedFailed).ConfigureAwait(true);
                return Failed(input: null, $"{stopped}: {e.InnerException?.Message ?? e.Message}") with { Tokens = spent };
            }

            if (started.Watch is null)
            {
                await events.Record(NodeAgentStates.EndedFailed).ConfigureAwait(true);
                return Failed(started.Started.Input, $"{stopped}: {started.Started.Launched.Failure?.Text ?? "no result watch"}") with { Tokens = spent };
            }

            wait = new AgentWait(reference.Node, reference.ItemIndex, launch);
            // why: the node's start commit, so the publication check counts what the first session committed
            started = started with { Started = started.Started with { Timeout = ending.Left, Launched = started.Started.Launched with { StartHead = startHead } } };
            (ending, outcome, closed) = await WatchSkillSession(wait, started, reference, events, startHead).ConfigureAwait(true);
        }

        return await Conclude(started, (ending, outcome), closed with { Tokens = spent + closed.Tokens }, address, events).ConfigureAwait(true);
    }

    // Waits on one skill session and closes it.
    private async Task<(AgentNodeEnding Ending, string? Outcome, AgentNodeClosed Closed)> WatchSkillSession(AgentWait wait, SkillNodeLaunched started, AgentNodeRef reference, NodeAgentRecorder events, string? startHead = null)
    {
        await Announce(wait).ConfigureAwait(true);
        events.DeadlineAt(new DateTimeOffset(Workflow.UtcNow) + started.Started.Timeout);
        await events.Record(NodeAgentStates.Working).ConfigureAwait(true);
        using var stop = new CancellationTokenSource();
        var skill = started.Watch ?? throw new InvalidOperationException("RunSkill hands on only a launch with a result watch");
        var watch = Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.WatchSkillAsync(skill), WatchOptions(stop.Token));
        var poll = new AgentAskPoll(events, started.Started.AskEvery ?? _defaultAskEvery, started.Started.AskCap ?? _defaultAskCap);
        AgentNodeEnding ending;
        string? outcome = null;
        try
        {
            (ending, outcome) = await WaitForSkill(wait, watch, started.Started.Timeout, new Session(reference, started.Started.Launched, events, poll)).ConfigureAwait(true);
        }
        finally
        {
            await poll.Stop().ConfigureAwait(true);
#pragma warning disable MA0042
            stop.Cancel();   // why: as in Supervise, Cancel and not CancelAsync, so the cancel runs on the workflow's scheduler
#pragma warning restore MA0042
        }

        await Observe(watch).ConfigureAwait(true);
        if (wait.TakenOver)
        {
            await Hold(wait, held: false).ConfigureAwait(true);
        }

        var closed = await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.CloseAsync(new AgentCloseRun(wait.Launch, started.Started.Launched.Worktree, startHead ?? started.Started.Launched.StartHead, Measure: true)), _agentRead).ConfigureAwait(true);
        return (ending, outcome, closed);
    }

    // The node's outcome once the session is closed: an address-review node first waits for its fix to reach the PR.
    private async Task<GraphBlockOutcome> Conclude(SkillNodeLaunched started, (AgentNodeEnding Ending, string? Outcome) ended, AgentNodeClosed closed, NodeRunAddress address, NodeAgentRecorder events)
    {
        var (ending, outcome) = ended;
        var work = started.Started.Branch ?? address.WorkBranch;
        var published = started.Publication is { } publication && ending.Failure is null && outcome is not null
            ? await Published(publication, started.Started, closed, work, events).ConfigureAwait(true)
            : new PublicationEnd();
        await events.Record(NodeAgentRecorder.EndState(ending.Failure ?? published.Failure)).ConfigureAwait(true);
        return Leave(started, ended, published, closed, address);
    }

    private static GraphBlockOutcome Leave(SkillNodeLaunched started, (AgentNodeEnding Ending, string? Outcome) ended, PublicationEnd published, AgentNodeClosed closed, NodeRunAddress address)
    {
        var (ending, outcome) = ended;
        var input = started.Started.Input;
        if (published.Failure is { } unpublished)
        {
            return Failed(input, unpublished, Succeeded(input, ending.Outputs, started.Started.Branch ?? address.WorkBranch, closed).Output) with { Tokens = closed.Tokens };
        }

        var done = FinishSkill(new SkillFinish(input, ending, published.Branch ?? outcome, address, closed) { Pushes = started.Watch?.Block.Pushes ?? false, Branch = started.Started.Branch });
        return published.Branch is { } only ? done with { Taken = [only] } : done;
    }

    // Waits for the result, the session's end or the timeout, whichever comes first; a takeover stops the clock and a handback starts it again with what was left, as for a 'run_agent' node.
    private static async Task<(AgentNodeEnding Ending, string? Outcome)> WaitForSkill(AgentWait wait, Task<SkillNodeEnded> watch, TimeSpan timeout, Session session)
    {
        var remaining = timeout;
        while (true)
        {
            var held = wait.TakenOver;
            if (!held && remaining <= TimeSpan.Zero)
            {
                return (TimedOut(timeout), null);
            }

            await Sync(session, wait, held).ConfigureAwait(true);
            var began = Workflow.UtcNow;
            var met = await Round(new RoundWait(wait, watch, held, remaining), session.Poll, static () => false).ConfigureAwait(true);
            if (!held)
            {
                remaining -= Workflow.UtcNow - began;
            }

            if (watch.IsCompleted)
            {
                var (ended, outcome) = await SkillEnded(watch, session.Reference).ConfigureAwait(true);
                return (ended.Continuable ? ended with { Left = remaining } : ended, outcome);
            }

            if (!met)
            {
                return (TimedOut(timeout), null);
            }

            await Settle(wait, held, remaining, session).ConfigureAwait(true);
        }
    }
}
