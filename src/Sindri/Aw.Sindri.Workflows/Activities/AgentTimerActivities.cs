using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Graph.Timers;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Temporalio.Activities;
using Temporalio.Client;
using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// The activities of agent timers (issue 5555). 'FireAgentTimer' hands a due timer to its run, or only records it when the run or step ended;
/// 'PromptAgentTimer' types one line into the live session; 'ResumeAgentTimer' starts the ended agent again with its saved context. A timer that can't wake its agent is 'failed' and posted as a notification.
/// </summary>
internal sealed class AgentTimerActivities(IWorkflowTimers timers, IWorkflowRunStore runs, AgentNodeLaunching launching, ISessionNudges nudges, ILaunchViews views, INotifyPort notify, ICardAutomationGate? cards = null)
{
    // about half a minute of the activity's backoff
    private const int ProjectionAttempts = 6;

    [Activity("FireAgentTimer")]
    public async Task FireAsync(string timer)
    {
        var context = ActivityExecutionContext.Current;
        var cancel = context.CancellationToken;
        var found = GraphFailures.Value(await timers.Get(WorkflowTimerId.From(timer), cancel).ConfigureAwait(false));
        if (found is not { State: WorkflowTimer.Armed or WorkflowTimer.Fired })
        {
            return;
        }

        if (await Over(found, cancel).ConfigureAwait(false) is { } over)
        {
            _ = GraphFailures.Value(await timers.SetState(found.Id, WorkflowTimer.Recorded, over, cancel).ConfigureAwait(false));
            return;
        }

        // why: 'fired' is written before the signal, so the delivery's own state is never overwritten; a retry signals again and the run ignores a timer it already delivered
        _ = GraphFailures.Value(await timers.SetState(found.Id, WorkflowTimer.Fired, detail: null, cancel).ConfigureAwait(false));
        var signal = new AgentTimerSignal(found.Node.Value, found.ItemIndex, found.Id.Value, Fired: true);
        try
        {
            await context.TemporalClient.GetWorkflowHandle(found.Run.Value).SignalAsync("agent-timer", [signal], new WorkflowSignalOptions { Rpc = new RpcOptions { CancellationToken = cancel } }).ConfigureAwait(false);
        }
        catch (RpcException e) when (e.Code == RpcException.StatusCode.NotFound)   // boundary: the run ended since the read
        {
            _ = GraphFailures.Value(await timers.SetState(found.Id, WorkflowTimer.Recorded, "the run had ended", cancel).ConfigureAwait(false));
        }
    }

    [Activity("PromptAgentTimer")]
    public async Task<bool> PromptAsync(string timer, string launch)
    {
        var cancel = ActivityExecutionContext.Current.CancellationToken;
        var found = GraphFailures.Value(await timers.Get(WorkflowTimerId.From(timer), cancel).ConfigureAwait(false));
        if (found is null || !await nudges.Send(LaunchId.From(launch), Line(found), cancel).ConfigureAwait(false))
        {
            return false;
        }

        _ = GraphFailures.Value(await timers.SetState(WorkflowTimerId.From(timer), WorkflowTimer.Prompted, detail: null, cancel).ConfigureAwait(false));
        return true;
    }

    [Activity("ResumeAgentTimer")]
    public async Task<TimerResumed> ResumeAsync(AgentNodeRef node, string timer, string previousLaunch)
    {
        ArgumentNullException.ThrowIfNull(node);
        var context = ActivityExecutionContext.Current;
        var cancel = context.CancellationToken;
        var found = GraphFailures.Value(await timers.Get(WorkflowTimerId.From(timer), cancel).ConfigureAwait(false))
            ?? throw new ApplicationFailureException($"the timer '{timer}' is not stored", nonRetryable: true);
        var launch = NodeRunAddress.Of(node.Run, node.Node, node.ItemIndex).FollowUp(WorkflowTimerId.From(timer));
        var previous = GraphFailures.Value(await views.Get(LaunchId.From(previousLaunch), cancel).ConfigureAwait(false));
        if (previous?.ResumableId is null && context.Info.Attempt < ProjectionAttempts)
        {
            // why: the launches view may not have projected the session's id yet; the activity's retry reads it again
            throw new ApplicationFailureException($"the launch '{previousLaunch}' has no saved session id yet");
        }

        // why: the close only logs a failed stop, so nothing is resumed beside a session that may still be running in the worktree
        var launched = await launching.StopFirst(LaunchId.From(previousLaunch), cancel).ConfigureAwait(false) is { } running
            ? NotStarted(running.Code, running.Message)
            : previous?.ResumableId is { } session
                ? await ResumeUnlessHandsOff(node, found.Run, new Wake(launch, (session, previous.Model), Line(found)), cancel).ConfigureAwait(false)
                : NotStarted(SindriErrors.LaunchNoSession.Code, "the ended session left no saved context to resume, and a blank agent is never started");
        if (launched.Failure is { } failure)
        {
            await TimerFailed(node, timer, found.Note, failure.Text, cancel).ConfigureAwait(false);
        }
        else if (!launched.Waiting)
        {
            _ = GraphFailures.Value(await timers.SetState(WorkflowTimerId.From(timer), WorkflowTimer.Resumed, detail: null, cancel).ConfigureAwait(false));
        }

        return new TimerResumed(launch.Value, new AgentNodeLaunched(launched, Input: null, TimeSpan.Zero));
    }

    private async Task TimerFailed(AgentNodeRef node, string timer, string note, string failure, CancellationToken cancellationToken)
    {
        _ = GraphFailures.Value(await timers.SetState(WorkflowTimerId.From(timer), WorkflowTimer.Failed, failure, cancellationToken).ConfigureAwait(false));
        var source = new NotifySource(node.Run, node.Node, node.ItemIndex > 0 ? node.ItemIndex : null);
        _ = await notify.Post(source, "A timer could not wake its agent", $"{note}\n{failure}", cancellationToken).ConfigureAwait(false);
    }

    // The card's lock is held over the check and the launch, as for a run's start. Any other card error retries the activity.
    private async Task<AgentLaunched> ResumeUnlessHandsOff(AgentNodeRef node, WorkflowRunId run, Wake wake, CancellationToken cancellationToken)
    {
        var row = GraphFailures.Value(await runs.Get(run, cancellationToken).ConfigureAwait(false));
        var asked = cards is null || CardBoundRun.CardOf(row.Trigger) is not { } card
            ? Results.Success(await launching.Resume(node, wake.Launch, wake.Ended, wake.Line, cancellationToken).ConfigureAwait(false))
            : await cards.Automated(card, async (_, ct) => Results.Success(await launching.Resume(node, wake.Launch, wake.Ended, wake.Line, ct).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);
        if (asked.IsError && (string.Equals(asked.Error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal) || string.Equals(asked.Error.Code, SindriErrors.CardNotFound.Code, StringComparison.Ordinal)))
        {
            return NotStarted(asked.Error.Code, asked.Error.Message);
        }

        var resumed = GraphFailures.Value(asked);
        // why: after the card's lock is released, since each link takes it again
        await launching.PutOnCard(row, resumed.OnCard, cancellationToken).ConfigureAwait(false);
        return resumed.Launched;
    }

    private sealed record Wake(LaunchId Launch, (SessionId Session, string? Model) Ended, string Line);

    private static AgentLaunched NotStarted(string code, string why) =>
        new(Worktree: null, StartHead: null, new AgentLaunchFailure(AgentLaunchFailureKind.StepFailed, code, why));

    private static string Line(WorkflowTimer timer) => "Sindri timer fired: " + string.Join(' ', timer.Note.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)) + " Continue your step.";

    // Why the timer only records: its run ended, or its step did.
    private async Task<string?> Over(WorkflowTimer timer, CancellationToken cancellationToken)
    {
        var run = GraphFailures.Value(await runs.Get(timer.Run, cancellationToken).ConfigureAwait(false));
        if (run.Status is WorkflowRunStatus.Succeeded or WorkflowRunStatus.Failed or WorkflowRunStatus.Cancelled)
        {
            return "the run had ended";
        }

        var rows = GraphFailures.Value(await runs.NodeRunsForItem(timer.Run, timer.ItemIndex, cancellationToken).ConfigureAwait(false));
        return rows.Any(r => r.NodeId == timer.Node && r.ItemIndex == timer.ItemIndex && r.Status is not (NodeRunStatus.Running or NodeRunStatus.Waiting)) ? "the step had ended" : null;
    }
}
