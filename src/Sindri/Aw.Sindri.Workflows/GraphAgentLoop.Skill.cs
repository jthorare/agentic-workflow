using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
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
            _ = await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.CloseAsync(new AgentCloseRun(launch.Value, Worktree: null, StartHead: null, Measure: false)), _detached).ConfigureAwait(true);
            await events.RecordCancelled().ConfigureAwait(true);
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
            var stopped = $"switch: {reference.From} was stopped and the continuation did not start";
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
            ? await Published(publication, started.Started.Launched, closed, work, events).ConfigureAwait(true)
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

        var left = published.Branch ?? outcome;
        var kept = started.Watch?.Block.Pushes ?? false ? KeptBranch(ending, left, started.Started.Branch ?? address.WorkBranch) : ending;
        var done = FinishSkill(input, kept, left, address, closed, started.Started.Branch);
        return published.Branch is { } only ? done with { Taken = [only] } : done;
    }

    internal static GraphBlockOutcome FinishSkill(string? input, AgentNodeEnding ending, string? outcome, NodeRunAddress address, AgentNodeClosed closed, string? branch = null)
    {
        if (ending.Failure is not null || outcome is null)
        {
            return Failed(input, ending.Failure ?? NoOutcome, ending.FailureOutput) with { Tokens = closed.Tokens };
        }

        if (closed.Unpublished && string.Equals(outcome, SkillReport.NoCodeOutcome, StringComparison.Ordinal))
        {
            var unpublished = $"waiting: ready to publish, not finished: the step reported done but branch {branch ?? address.WorkBranch} holds uncommitted or unpushed changes";
            return Failed(input, unpublished, ending.Outputs) with { Tokens = closed.Tokens };
        }

        var succeeded = Succeeded(input, ending.Outputs, branch ?? address.WorkBranch, closed);
        return SkillOutcome(succeeded, outcome, ending.Outputs) with { Tokens = closed.Tokens };
    }

    private const string NoOutcome = "the skill ended with no outcome";

    // A block that pushes says where its commits are when it fails.
    private static AgentNodeEnding KeptBranch(AgentNodeEnding ending, string? outcome, string branch) =>
        ending.Failure is null && outcome is not null
            ? ending
            : ending with { Failure = $"{ending.Failure ?? NoOutcome}; any commits stay on local branch {branch}, and if git rejected a push its reason is in the session's output" };

    // The outputs gain the outcome, and the node leaves by 'out' and by the outcome, so an edge on 'pass' runs only when the skill said pass. A block output wins over a standard field of its name.
    private static GraphBlockOutcome SkillOutcome(GraphBlockOutcome succeeded, string outcome, string? declared)
    {
        var output = succeeded.Output is { } text && JsonNode.Parse(text) is JsonObject parsed ? parsed : [];
        foreach (var (name, value) in declared is not null && JsonNode.Parse(declared) is JsonObject outputs ? outputs : [])
        {
            output[name] = value?.DeepClone();
        }

        output["outcome"] = outcome;
        var fitted = StoredJson.Fit(output.ToJsonString());
        return succeeded with { Output = fitted.Text, Truncated = fitted.Cut, Taken = TakenBy(outcome) };
    }

    // why: a done-without-code step leaves by no handle, so nothing after it (review, merge, a tracker move) runs
    private static IReadOnlyList<string> TakenBy(string outcome) => outcome switch
    {
        SkillReport.NoCodeOutcome => [],
        "out" => ["out"],
        _ => ["out", outcome],
    };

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

            await (session.Poll?.Sync(wait, held) ?? Task.CompletedTask).ConfigureAwait(true);
            var began = Workflow.UtcNow;
            var met = await Round(wait, watch, held, remaining, session.Poll, static () => false).ConfigureAwait(true);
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

    internal static async Task<(AgentNodeEnding Ending, string? Outcome)> SkillEnded(Task<SkillNodeEnded> watch, AgentNodeRef reference)
    {
        SkillNodeEnded ended;
        try
        {
            ended = await watch.ConfigureAwait(true);
        }
        catch (ActivityFailureException e) when (!TemporalException.IsCanceledException(e))
        {
            return (new AgentNodeEnding(Outputs: null, $"lost: the watch of the session failed: {e.InnerException?.Message ?? e.Message}"), null);
        }

        if (ended.Failure is { } failure)
        {
            return (new AgentNodeEnding(Outputs: null, "exit: " + failure), null);
        }

        if (ended.Outcome is { } outcome)
        {
            return (new AgentNodeEnding(ended.Outputs ?? "{}", Failure: null), outcome);
        }

        if (ended.Session.EndedAs is AgentSessionEnd.UsageLimit or AgentSessionEnd.SwitchRequested)
        {
            return (new AgentNodeEnding(Outputs: null, NoResult(ended.Session), Continuable: true), null);
        }

        if (ended.LostDetail is { } detail && Unrecoverable(ended.Session) is null)
        {
            var address = NodeRunAddress.Of(reference.Run, reference.Node, reference.ItemIndex);
            var what = ended.Session.EndedAs == AgentSessionEnd.Interrupted
                ? $"interrupted: Sindri stopped while {address.Launch().Value} was working. Nothing was run again. Its work is kept on {address.WorkBranch}; check it there before a rerun, which starts the step over."
                : $"lost: {address.Launch().Value} stopped heartbeating. Inspect {address.WorkBranch} before retrying.";
            return (new AgentNodeEnding(Outputs: null, $"{what} {detail}"), null);
        }

        return (new AgentNodeEnding(Outputs: null, Unrecoverable(ended.Session) ?? (ended.Question is { } question ? "waiting: " + question : NoResult(ended.Session))), null);
    }

    private static string NoResult(AgentSessionState state) => state.EndedAs switch
    {
        AgentSessionEnd.Lost => "lost: the session stopped heartbeating before the skill wrote a finished result",
        AgentSessionEnd.Interrupted => "interrupted: Sindri stopped before the skill wrote a finished result",
        AgentSessionEnd.Idle => "idle: the agent sat idle at its prompt with no finished result",
        AgentSessionEnd.UsageLimit => "usage limit: the agent stopped on its usage limit before the skill wrote a finished result",
        AgentSessionEnd.SwitchRequested => "switch: the session was closed for a switch before the skill wrote a finished result",
        AgentSessionEnd.Exit or AgentSessionEnd.Limit or null or _ => "exit: the agent exited without a finished result in its result file",
    };
}
