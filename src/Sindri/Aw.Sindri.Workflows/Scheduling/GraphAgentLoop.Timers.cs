using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Exceptions;
using Temporalio.Workflows;

namespace Aw.Sindri.Infrastructure.Workflows.Scheduling;

/// <summary>
/// The agent timers of <see cref="GraphAgentLoop"/> (issue 5555). This workflow alone delivers a fired timer, so two agents are never started: a live session gets one typed line;
/// a session that ended with a timer pending parks the node and, when one fires, a follow-up launch resumes its saved context. Nothing here adds a command to a run no timer was armed on.
/// </summary>
internal sealed partial class GraphAgentLoop
{
    private readonly Dictionary<string, AgentTimerSignal> _timers = new(StringComparer.Ordinal);
    private readonly HashSet<string> _delivered = new(StringComparer.Ordinal);
    private readonly HashSet<string> _untyped = new(StringComparer.Ordinal);

    /// <summary>A timer was armed or fired.</summary>
    /// <param name="signal">The timer.</param>
    public void Timer(AgentTimerSignal signal)
    {
        if (!_delivered.Contains(signal.Timer) && (signal.Fired || !_timers.ContainsKey(signal.Timer)))
        {
            _timers[signal.Timer] = signal;
        }
    }

    private bool HasTimers(AgentWait wait) => _timers.Values.Any(t => Of(t, wait));

    private static bool Of(AgentTimerSignal timer, AgentWait wait) => timer.ItemIndex == wait.ItemIndex && string.Equals(timer.Node, wait.Node.Value, StringComparison.Ordinal);

    // The next fired timer of the node; 'typing' leaves out those a live session could not be typed, which wait for it to end.
    private string? Due(AgentWait wait, bool typing) =>
        _timers.Values.Where(t => t.Fired && Of(t, wait) && !(typing && _untyped.Contains(t.Timer))).Select(static t => t.Timer).Order(StringComparer.Ordinal).FirstOrDefault();

    private void Delivered(string timer)
    {
        _ = _timers.Remove(timer);
        _ = _delivered.Add(timer);
    }

    private async Task Prompt(AgentWait wait, string timer)
    {
        if (await Workflow.ExecuteActivityAsync((AgentTimerActivities a) => a.PromptAsync(timer, wait.Launch), _agentRead).ConfigureAwait(true))
        {
            Delivered(timer);
        }
        else
        {
            _ = _untyped.Add(timer);
        }
    }

    // The node's session ended with a timer pending: wait for one to fire (or for a report), then start the agent again.
    private async Task<Parked> Park(AgentWait wait, AgentNodeRef reference, NodeAgentRecorder events)
    {
        while (true)
        {
            // why: a taken-over node gets no agent; a fired timer waits for the handback
            await Workflow.WaitConditionAsync(() => wait.Report is not null || (!wait.TakenOver && Due(wait, typing: false) is not null)).ConfigureAwait(true);
            if (wait.Report is { } report)
            {
                return new Parked(new AgentNodeEnding(report.Outputs, Failure: null), Resumed: null);
            }

            var timer = Due(wait, typing: false) ?? throw new InvalidOperationException("the wait ended with no report and no fired timer");
            Delivered(timer);

            // why: the wait names the follow-up before it is launched, so a cancel closes the session being started and not the ended one
            var ended = wait.Launch;
            wait.Launch = NodeRunAddress.Of(_run, wait.Node, wait.ItemIndex).FollowUp(WorkflowTimerId.From(timer)).Value;
            var resumed = await Resume(wait, reference, (timer, ended), events).ConfigureAwait(true);
            if (resumed.Launched.Launched.Failure is not { } failure)
            {
                await KeepHeld(wait).ConfigureAwait(true);
                return new Parked(Ending: null, resumed);
            }

            wait.Launch = ended;   // nothing started: the next timer resumes the same saved context
            if (!HasTimers(wait))
            {
                return new Parked(new AgentNodeEnding(Outputs: null, $"a timer fired but the agent could not be started again: {failure.Text}"), Resumed: null);
            }
        }
    }

    // why: a wait for the card's seat has no limit, and heartbeats add nothing to the history
    private static readonly ActivityOptions _seatWait = new()
    {
        StartToCloseTimeout = TimeSpan.FromDays(365),
        HeartbeatTimeout = TimeSpan.FromMinutes(1),
        RetryPolicy = GraphActivityOptions.Unbounded,
        CancellationType = ActivityCancellationType.WaitCancellationCompleted,
    };

    private static async Task<TimerResumed> Resume(AgentWait wait, AgentNodeRef reference, (string Timer, string Ended) from, NodeAgentRecorder events)
    {
        TimerResumed resumed;
        do
        {
            await Workflow.WaitConditionAsync(() => !wait.TakenOver).ConfigureAwait(true);   // a takeover while the session cap is full holds the next try
            resumed = await Workflow.ExecuteActivityAsync((AgentTimerActivities a) => a.ResumeAsync(reference, from.Timer, from.Ended), _agentLaunch).ConfigureAwait(true);
            Workflow.CancellationToken.ThrowIfCancellationRequested();   // why: as for a launch, the catch in Run closes the session
            // why: the card's agent is in the way; only this wait is new to a run's history
            if (resumed.Launched.Launched is { Waiting: true, WaitText: { } waits } && waits.StartsWith(CardWaits.Sentence, StringComparison.Ordinal))
            {
                await events.Record(NodeAgentStates.WaitingForSlot, waits).ConfigureAwait(true);
                await AwaitSeat(wait, reference, resumed.Launch).ConfigureAwait(true);
            }
        }
        while (resumed.Launched.Launched.Waiting);

        return resumed;
    }

    // why: a takeover ends the wait, so a node a person took over gets no seat
    private static async Task AwaitSeat(AgentWait wait, AgentNodeRef reference, string launch)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Workflow.CancellationToken);
        var options = (ActivityOptions)_seatWait.Clone();
        options.CancellationToken = stop.Token;
        var seated = Workflow.ExecuteActivityAsync((CardSeatActivities a) => a.AwaitAsync(reference, launch), options);
        await Workflow.WaitConditionAsync(() => seated.IsCompleted || wait.TakenOver).ConfigureAwait(true);
        var takenOver = !seated.IsCompleted;
        if (takenOver)
        {
#pragma warning disable MA0042
            stop.Cancel();   // why: Cancel and not CancelAsync, so the cancel runs on the workflow's scheduler
#pragma warning restore MA0042
        }

        try
        {
            await seated.ConfigureAwait(true);
        }
        catch (ActivityFailureException e) when (takenOver && TemporalException.IsCanceledException(e))
        {
            // the wait this workflow ended itself
        }
    }

    // why: a takeover that landed during the resume must keep the idle sweep off the new launch
    private static async Task KeepHeld(AgentWait wait)
    {
        if (!wait.TakenOver)
        {
            return;
        }

        await Hold(wait, held: true).ConfigureAwait(true);
        if (!wait.TakenOver)
        {
            await Hold(wait, held: false).ConfigureAwait(true);
        }
    }

    private sealed record Parked(AgentNodeEnding? Ending, TimerResumed? Resumed);
}
