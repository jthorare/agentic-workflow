using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Scheduling;

/// <summary>The wait of <see cref="GraphAgentLoop"/> on a 'run_agent' node's session: watch it, race its report against the time limit, and close it.</summary>
internal sealed partial class GraphAgentLoop
{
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
            var parked = await Park(wait, reference, events).ConfigureAwait(true);
            if (parked.Ending is { } done)
            {
                ending = done;
                break;
            }

            var resumed = parked.Resumed ?? throw new InvalidOperationException("a parked node ends or resumes");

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
        wait.Since ??= new DateTimeOffset(Workflow.UtcNow);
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
                remaining = await ForSlotWait(wait, timeout, session).ConfigureAwait(true);
                wait.Left = remaining;
                if (remaining <= TimeSpan.Zero)
                {
                    return TimedOut(timeout, wait.SlotWait);
                }
            }

            await Sync(session, wait, held).ConfigureAwait(true);   // why: a permission prompt shows only in the fleet state file, so while the clock runs one long call watches it (#3151)

            var began = Workflow.UtcNow;
            var met = await Round(wait, watch, held, remaining, () => session.Poll?.Done == true || Fired(wait)).ConfigureAwait(true);
            if (!held)
            {
                remaining -= Workflow.UtcNow - began;
                wait.Left = remaining;
            }

            if (await Concluded(wait, watch, session, remaining).ConfigureAwait(true) is { } concluded)
            {
                return concluded;
            }

            if (!met)
            {
                remaining = TimeSpan.Zero;   // the top of the loop ends the node, or gives a wait for a build slot back
                continue;
            }

            await PromptDue(wait).ConfigureAwait(true);
            await Settle(wait, held, remaining, session).ConfigureAwait(true);
        }
    }

    // The node's ending once a report came or the session ended; null while it goes on.
    private async Task<AgentNodeEnding?> Concluded(AgentWait wait, Task<AgentSessionState> watch, Session session, TimeSpan remaining)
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

        return await RecoverTurn(wait, watch, session, remaining).ConfigureAwait(true);
    }

    private static async Task<AgentNodeEnding> RecoverTurn(AgentWait wait, Task<AgentSessionState> watch, Session session, TimeSpan remaining)
    {
        var ended = await Ended(watch, session.Reference, session.Launched, wait.Launch).ConfigureAwait(true);
        // Give a stalled turn one last chance to report or finish writing its outputs before switching.
        if (ended.Stalled && remaining <= _stallBackoff)
        {
            return ended with { Continuable = false };
        }

        if (ended.Stalled && !wait.TakenOver)
        {
            await Workflow.DelayAsync(_stallBackoff).ConfigureAwait(true);
            remaining -= _stallBackoff;
            if (wait.Report is { } late)
            {
                return new AgentNodeEnding(late.Outputs, Failure: null);
            }

            ended = await Ended(watch, session.Reference, session.Launched, wait.Launch).ConfigureAwait(true);
        }

        return ended.Continuable ? ended with { Left = remaining } : ended;
    }

    private bool Fired(AgentWait wait) => !wait.TakenOver && Due(wait, typing: true) is not null;

    private async Task PromptDue(AgentWait wait)
    {
        if (!wait.TakenOver && Due(wait, typing: true) is { } due)
        {
            await Prompt(wait, due).ConfigureAwait(true);
        }
    }

    private static Task Sync(Session session, AgentWait wait, bool held) => session.Poll?.Sync(wait, held) ?? Task.CompletedTask;

    // One round of the wait: until a report, the session's end a change of the permission prompt or of who holds the node; with the clock running (nobody holds it) also until the time left is up. False when the time ran out.
    private static async Task<bool> Round(AgentWait wait, Task watch, bool held, TimeSpan remaining, Func<bool> other)
    {
        bool Ready() => wait.Report is not null || watch.IsCompleted || wait.TakenOver != held || other();
        if (held)
        {
            await Workflow.WaitConditionAsync(Ready).ConfigureAwait(true);
            return true;
        }

        return await Workflow.WaitConditionAsync(Ready, remaining).ConfigureAwait(true);
    }

    // The session ended with no report: an exit, a lost heartbeat or an idle agent may still have left every declared output in its output folder; a sandbox limit or a refused report may not.
    private static async Task<AgentNodeEnding> Ended(Task<AgentSessionState> watch, AgentNodeRef reference, AgentLaunched launched, string launch)
    {
        AgentSessionState state;
        try
        {
            state = await watch.ConfigureAwait(true);
        }
        catch (ActivityFailureException e) when (!TemporalException.IsCanceledException(e))
        {
            return new AgentNodeEnding(Outputs: null, $"lost: the watch of the session failed: {e.InnerException?.Message ?? e.Message}");
        }

        if (Unrecoverable(state) is { } failure)
        {
            return new AgentNodeEnding(Outputs: null, failure, state.Refused ? FailureOutputOf(state.Detail, files: null) : null) { Terminal = state.Terminal };
        }

        var recovered = await Workflow.ExecuteActivityAsync((AgentNodeActivities a) => a.RecoverAsync(new AgentNodeRecover(reference, launched.Worktree ?? string.Empty, launched.RunDirectory, launch)), _agentRead).ConfigureAwait(true);
        if (recovered.Outputs is not null)
        {
            return new AgentNodeEnding(recovered.Outputs, Failure: null);
        }

        var switchable = state.EndedAs is AgentSessionEnd.UsageLimit or AgentSessionEnd.SwitchRequested or AgentSessionEnd.Stalled;
        return new AgentNodeEnding(Outputs: null, NoReport(state, recovered), FailureOutputOf(refusedReport: null, recovered.Files), Continuable: switchable)
        {
            Terminal = state.Terminal,
            Stalled = state.EndedAs == AgentSessionEnd.Stalled,
            Pick = state.Pick,
        };
    }
}
