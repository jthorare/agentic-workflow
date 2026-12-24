using System.Globalization;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.SweepLostSessions;

/// <summary>
/// The ledger side of the waiting line (issue 6245): a 'workflow.notify' event under the key 'workflow.notify:&lt;run&gt;:&lt;node&gt;:waiting:&lt;since&gt;', so one wait gets one line,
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
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The line's ledger sequence, the same one when this wait had its line already; null when nothing is to be written now.</returns>
    public async ValueTask<long?> Post(LaunchId launch, DateTimeOffset since, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant || await NodeOf(launch, cancellationToken).ConfigureAwait(false) is not { } at
            || !await Unattended(launch, at.Run, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var (run, node) = at;
        var workflow = NodeRunAddress.Of(run, node).Workflow.Value;
        var title = string.Create(CultureInfo.InvariantCulture, $"Step {node.Value} of {workflow} has waited since {since:HH:mm} for its own background command");
        var payload = new WorkflowNotifyPayload(run, node, title, Body: null, By) { Waiting = true };
        // why: the wait's start is in the key, so a restart between this write and the launch's note finds the same line again instead of losing its sequence
        var key = string.Create(CultureInfo.InvariantCulture, $"{EventTypes.WorkflowNotify}:{run.Value}:{node.Value}:waiting:{since.ToUnixTimeMilliseconds()}");
        var appended = await ledger.Append(events.Entry(EventTypes.WorkflowNotify, payload, key), grant, cancellationToken).ConfigureAwait(false);
        if (appended.IsError)
        {
            return null;   // the next sweep tries again
        }

        return appended.Value.Sequence;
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

    // The run and node of a graph launch; null for any other launch and for one the view can't read now.
    private async ValueTask<(WorkflowRunId Run, NodeId Node)?> NodeOf(LaunchId launch, CancellationToken cancellationToken)
    {
        var row = await launches.Get(launch, cancellationToken).ConfigureAwait(false);
        return row.IsSuccess && row.Value?.Step is { Run: { } run, Node: { } node }
            && WorkflowRunId.TryParse(run, provider: null, out var runId) && NodeId.TryParse(node, provider: null, out var nodeId)
                ? (runId, nodeId)
                : null;
    }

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
