using System.Globalization;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>
/// The ledger side of the waiting line (issue 6245): a 'workflow.notify' event under the key 'workflow.notify:&lt;run&gt;:&lt;node&gt;:waiting:&lt;since&gt;' ('...:item:&lt;n&gt;' after it
/// for a loop item), so one wait gets one line,
/// and the 'workflow.notes.cleared' that takes it back.
/// </summary>
/// <param name="launches">The 'launches' view: the run and node a launch belongs to.</param>
/// <param name="runs">The run store: a run that ended gets no line.</param>
/// <param name="reads">Whether the session waits on a timer of its own.</param>
/// <param name="takeovers">Whether a person holds the session, or it already asked its owner.</param>
/// <param name="ledger">Appends the line and its clearing.</param>
/// <param name="held">The lease this process holds.</param>
/// <param name="events">Builds the entries.</param>
internal sealed class WaitingLines(ILaunchViews launches, IWorkflowRunStore runs, IdleReads reads, StepTakeovers takeovers, ILedgerStore ledger, HeldLease held, EventFactory events)
{
    private const string By = "service:workflow";

    /// <summary>Writes the launch's line.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="since">When its wait began, in the computer's time zone.</param>
    /// <param name="foreground">True when it waits for one tool call that has not returned; false when its turn ended on background work.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The line's ledger sequence, the same one when this wait had its line already; null when nothing is to be written now.</returns>
    public async ValueTask<long?> Post(LaunchId launch, DateTimeOffset since, bool foreground, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant || await NodeOf(launch, cancellationToken).ConfigureAwait(false) is not { } at
            || !await Unattended(launch, at.Run, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var (run, node, item) = at;
        var workflow = NodeRunAddress.Of(run, node).Workflow.Value;
        var step = item > 0 ? string.Create(CultureInfo.InvariantCulture, $"{node.Value} (item {item})") : node.Value;
        var what = foreground ? "one command or tool call to return" : "its own background command";
        var title = string.Create(CultureInfo.InvariantCulture, $"Step {step} of {workflow} has waited since {since:HH:mm} for {what}");
        var payload = new WorkflowNotifyPayload(run, node, title, Body: null, By) { Waiting = true, Item = item };
        var appended = await ledger.Append(events.Entry(EventTypes.WorkflowNotify, payload, Key(at, since)), grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return null;   // the next sweep tries again
        }

        return appended.Value.Sequence;
    }

    /// <summary>Whether the line with this sequence belongs to the wait that began then.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="since">When the launch's wait began.</param>
    /// <param name="sequence">The noted line's ledger sequence.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>False only when it is known to belong to an earlier wait.</returns>
    public async ValueTask<bool> Belongs(LaunchId launch, DateTimeOffset since, long sequence, CancellationToken cancellationToken)
    {
        if (await NodeOf(launch, cancellationToken).ConfigureAwait(false) is not { } at)
        {
            return true;
        }

        var line = await ledger.ByKey(Key(at, since), cancellationToken).ConfigureAwait(false);
        return line.IsError || line.Value?.Sequence == sequence;
    }

    /// <summary>Takes the launch's line off Needs you.</summary>
    /// <param name="launch">The launch.</param>
    /// <param name="sequence">The line's ledger sequence.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>False when it could not be recorded now.</returns>
    public async ValueTask<bool> Clear(LaunchId launch, long sequence, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant || await NodeOf(launch, cancellationToken).ConfigureAwait(false) is not { } at)
        {
            return false;
        }

        var payload = new WorkflowNotesClearedPayload(at.Run, sequence, By) { Sequences = [sequence] };
        var key = string.Create(CultureInfo.InvariantCulture, $"{EventTypes.WorkflowNotesCleared}:{at.Run.Value}:{sequence}:waiting");
        var appended = await ledger.Append(events.Entry(EventTypes.WorkflowNotesCleared, payload, key), grant, cancellationToken).ConfigureAwait(false);
        return appended.IsSuccess;
    }

    // why: the wait's start is in the key, so a restart between the line and the launch's note finds the same line again, and a later wait does not
    private static string Key((WorkflowRunId Run, NodeId Node, int Item) at, DateTimeOffset since)
    {
        var item = at.Item > 0 ? string.Create(CultureInfo.InvariantCulture, $":item:{at.Item}") : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"{EventTypes.WorkflowNotify}:{at.Run.Value}:{at.Node.Value}:waiting:{since.ToUnixTimeMilliseconds()}{item}");
    }

    // The run, node and loop item of a graph launch; null for any other launch and for one the view can't read now.
    private async ValueTask<(WorkflowRunId Run, NodeId Node, int Item)?> NodeOf(LaunchId launch, CancellationToken cancellationToken)
    {
        var row = await launches.Get(launch, cancellationToken).ConfigureAwait(false);
        return row.IsSuccess && row.Value?.Step is { Run: { } run, Node: { } node } step
            && WorkflowRunId.TryParse(run, provider: null, out var runId) && NodeId.TryParse(node, provider: null, out var nodeId)
                ? (runId, nodeId, step.LoopItem > 0 ? step.LoopItem : ItemOf(runId, nodeId, launch))
                : null;
    }

    // why: a launch recorded before it named its item: a node run's launch id is made from run, node and item, so the item is the one whose id this is
    private static int ItemOf(WorkflowRunId run, NodeId node, LaunchId launch) =>
        Enumerable.Range(0, ForEachLimits.MaxItemsCeiling + 1).FirstOrDefault(i =>
        {
            var address = NodeRunAddress.Of(run, node, i);
            return address.Launch() == launch || address.PivotLaunch() == launch;
        });

    // Whether the line still has something to say: its run goes on, and nobody else is already looking or due to wake the session.
    private async ValueTask<bool> Unattended(LaunchId launch, WorkflowRunId run, CancellationToken cancellationToken)
    {
        if (await takeovers.Held(launch, cancellationToken).ConfigureAwait(false) || await reads.TimerArmed(launch, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var found = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        return found is { IsSuccess: true, Value.Status: WorkflowRunStatus.Running or WorkflowRunStatus.Waiting };
    }
}
