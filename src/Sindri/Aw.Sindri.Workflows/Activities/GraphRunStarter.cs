using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// Turns a trigger into a run (issue 2258, PR 6): records the run under its id (a used id is refused), applies the workflow's
/// concurrency mode, and starts the Temporal workflow through <see cref="IGraphRunLauncher"/>. A launch that fails because Temporal is unreachable leaves nothing behind
/// (a first run's row is removed, a promoted queued run goes back to queued), so a schedule's next pass or a retried finish tries again; any other launch failure ends the
/// run as failed and appends 'workflow.run.started' and 'workflow.run.finished' so the run shows in the view and the ledger.
/// A trigger bound to a board card (its payload's 'cardId', else the calling run's card: <see cref="CardBoundRun"/>) starts through <see cref="ICardAutomationGate.Automated"/>: a hands-off card refuses it with
/// SND-BOARD-003 and an unknown card with SND-CARD-404, and nothing is recorded. A queued run meets the same check again when its turn comes; a refused one ends cancelled.
/// </summary>
/// <param name="runs">Where runs are recorded.</param>
/// <param name="launcher">Starts the Temporal workflow.</param>
/// <param name="mirror">Appends the events of a run whose launch failed.</param>
/// <param name="clock">The clock the run's start time comes from.</param>
/// <param name="logger">Where a skipped trigger is logged.</param>
/// <param name="cards">The per-card automation lock (boards spec REQ-9); null starts card-bound runs unchecked (a rig with no boards).</param>
/// <param name="rules">Says whether a waiting run's column rule still wants it; null asks nobody.</param>
internal sealed partial class GraphRunStarter(IWorkflowRunStore runs, IGraphRunLauncher launcher, GraphMirror mirror, TimeProvider clock, ILogger<GraphRunStarter> logger, ICardAutomationGate? cards = null, IColumnRuleState? rules = null)
    : IGraphRunStarter, IGraphQueueAdvance, IDisposable
{
    private readonly ICardAutomationGate? _cards = cards;
    private readonly IColumnRuleState? _rules = rules;
    private readonly IWorkflowRunStore _runs = runs;
    private readonly IGraphRunLauncher _launcher = launcher;
    private readonly GraphMirror _mirror = mirror;
    private readonly TimeProvider _clock = clock;
    private readonly ILogger<GraphRunStarter> _logger = logger;

    // why: recovery must tell a run this process is launching from one the previous process left behind. A run is recorded here under the same gate as the store write that makes it
    // 'running', and recovery reads 'running' under that gate, so it sees a run as running only when it is already listed here. Ids are never removed: a run this process started is never
    // an orphan of the last one, a launch that is still in flight is covered the same way, and a few strings per run cost nothing against a process's life.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<string> _startedHere = new(StringComparer.Ordinal);

    // why: a promoted queued run keeps the start time it had when it was queued, so the live sweep (issue 2999) must not take a run whose launch call has not returned for an orphan; added under the gate, removed when the launch ends
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> _launching = new(StringComparer.Ordinal);

    /// <summary>Starts, queues or skips one run.</summary>
    /// <param name="request">The trigger.</param>
    /// <param name="cancellationToken">Cancels the start.</param>
    /// <returns>What the trigger became, or SND-GRAPH-100 when the run id is used.</returns>
    public async ValueTask<Result<GraphStart>> Start(GraphStartRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        // why: every trigger comes through here (a hand start, a re-run, a test, a schedule, a poll, a workflow_call), so this is where a run bound to a board card meets the card's
        // lock: the hands-off check, the admit and the launch are one step, and hands-off on (the same lock) lands before it or after it (NoBabysitterLaunchWhenHandsOff)
        var tried = await WithCard(request.Trigger, (_, ct) => TryStart(request, ct), cancellationToken).ConfigureAwait(false);
        if (tried.IsError)
        {
            return tried.Error;
        }

        if (tried.Value.Freed)
        {
            // why: a failed run is Failed now, so a run queued behind it must get its turn. Only after the card's lock is free: the next run may be bound to the same card.
            _ = await StartNextQueued(request.Workflow, cancellationToken).ConfigureAwait(false);
        }

        return tried.Value.Answer;
    }

    private async ValueTask<Result<Attempt>> TryStart(GraphStartRequest request, CancellationToken cancellationToken)
    {
        var id = WorkflowRunId.Of(request.Slug, request.Revision, request.Occurrence);
        var run = new WorkflowRun(id, request.Workflow, request.Revision, request.Trigger, WorkflowRunStatus.Running,
            Outputs: null, Error: null, ItemId: null, _clock.GetUtcNow(), EndedAt: null, request.Mode, request.TestOptions);
        // why: the in-flight check and the insert are one store call, so concurrent triggers cannot both start.
        var admitted = await Admit(run, request.Concurrency, cancellationToken).ConfigureAwait(false);
        if (admitted.IsError)
        {
            return admitted.Error;
        }

        if (admitted.Value == GraphStartKind.Skipped)
        {
            Skipped(_logger, id.Value, request.Slug.Value);
        }

        if (admitted.Value != GraphStartKind.Skipped && request.Restored is { Count: > 0 } restored && await Restore(id, restored, cancellationToken).ConfigureAwait(false) is { } unrestored)
        {
            return unrestored;
        }

        if (admitted.Value != GraphStartKind.Started)
        {
            return new Attempt(new GraphStart(admitted.Value, id), Freed: false);
        }

        var launched = await Launch(run, fromQueue: false, cancellationToken).ConfigureAwait(false);
        // why: when Temporal was unreachable the row is gone and nothing ran, so no turn is free. The caller still sees the launch error.
        return launched.IsError
            ? new Attempt(launched.Error, Freed: !Unreachable(launched.Error))
            : new Attempt(new GraphStart(GraphStartKind.Started, id), Freed: false);
    }

    // A re-run from a step (spec §7.3): the node runs taken from the source run are stored under the new run before its walk starts (or before it leaves the queue), so the walk finds them.
    // If one can't be stored the run is failed, not left half-restored, and the caller sees why.
    private async ValueTask<Error?> Restore(WorkflowRunId id, IReadOnlyList<NodeRun> restored, CancellationToken cancellationToken)
    {
        foreach (var row in restored)
        {
            var stored = await _runs.RecordNodeRun(row, cancellationToken).ConfigureAwait(false);
            if (stored.IsError)
            {
                _ = await _runs.SetStatus(id, WorkflowRunStatus.Failed, outputs: null, $"{stored.Error.Code}: could not restore '{row.NodeId.Value}'", cancellationToken).ConfigureAwait(false);
                return stored.Error;
            }
        }

        return null;
    }

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowRunId?>> StartNextQueued(WorkflowId workflow, CancellationToken cancellationToken)
    {
        while (true)
        {
            // why: one store call checks that nothing of the workflow is in flight and starts the oldest queued run, so two runs ending together cannot both promote one
            var promoted = await Promote(workflow, cancellationToken).ConfigureAwait(false);
            if (promoted.IsError)
            {
                return promoted.Error;
            }

            if (promoted.Value is not { } run)
            {
                return (WorkflowRunId?)null;
            }

            // why: a run whose start fails is marked failed by Launch, one whose card is hands-off ends cancelled, and the next queued run gets the turn; when Temporal is unreachable every
            // other launch would fail the same way, so the loop stops, the run is back in the queue, and the caller (the finishing run's activity) is retried
            var launched = await LaunchPromoted(run, cancellationToken).ConfigureAwait(false);
            if (launched.IsError)
            {
                return launched.Error;
            }

            if (launched.Value)
            {
                return (WorkflowRunId?)run.Id;
            }
        }
    }

    /// <summary>Releases the gate.</summary>
    public void Dispose() => _gate.Dispose();

    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<WorkflowRun>>> RunningBeforeThisProcess(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var running = await _runs.Running(cancellationToken).ConfigureAwait(false);
            return running.Map(list => (IReadOnlyList<WorkflowRun>)[.. list.Where(r => !_startedHere.Contains(r.Id.Value))]);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<WorkflowRun>>> RunningNotLaunching(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var running = await _runs.Running(cancellationToken).ConfigureAwait(false);
            return running.Map(list => (IReadOnlyList<WorkflowRun>)[.. list.Where(r => !_launching.ContainsKey(r.Id.Value))]);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>The store's admit, with the run recorded as started here before the write can be seen and forgotten again when it did not become a running run.</summary>
    private async ValueTask<Result<GraphStartKind>> Admit(WorkflowRun run, GraphConcurrency mode, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var added = _startedHere.Add(run.Id.Value);
            var admitted = await _runs.Admit(run, mode, cancellationToken).ConfigureAwait(false);
            if (added && (admitted.IsError || admitted.Value != GraphStartKind.Started))
            {
                _ = _startedHere.Remove(run.Id.Value);
            }

            if (admitted.IsSuccess && admitted.Value == GraphStartKind.Started)
            {
                _launching[run.Id.Value] = 0;
            }

            return admitted;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    /// <summary>The store's promote, with the promoted run recorded as started here under the same gate as the write.</summary>
    private async ValueTask<Result<WorkflowRun?>> Promote(WorkflowId workflow, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var promoted = await _runs.PromoteOldestQueued(workflow, cancellationToken).ConfigureAwait(false);
            if (promoted.IsSuccess && promoted.Value is { } run)
            {
                _ = _startedHere.Add(run.Id.Value);
                _launching[run.Id.Value] = 0;
            }

            return promoted;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    internal static bool Unreachable(Error error) =>
        string.Equals(error.Code, SindriErrors.EngineUnavailable.Code, StringComparison.Ordinal) || string.Equals(error.Code, SindriErrors.NotRunning.Code, StringComparison.Ordinal);

    private async ValueTask<Result<bool>> Launch(WorkflowRun run, bool fromQueue, CancellationToken cancellationToken)
    {
        try
        {
            return await LaunchCore(run, fromQueue, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _launching.TryRemove(run.Id.Value, out _);
        }
    }

    private async ValueTask<Result<bool>> LaunchCore(WorkflowRun run, bool fromQueue, CancellationToken cancellationToken)
    {
        var launched = await _launcher.Launch(run, cancellationToken).ConfigureAwait(false);
        if (launched.IsSuccess)
        {
            return launched;
        }

        if (Unreachable(launched.Error))
        {
            // why: nothing ran. A queued run goes back to queued; a first run's row is removed so the same run id can be tried again (a Failed row would make the next try SND-GRAPH-100).
            if (fromQueue)
            {
                _ = await _runs.SetStatus(run.Id, WorkflowRunStatus.Queued, outputs: null, error: null, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                _ = await _runs.Discard(run.Id, cancellationToken).ConfigureAwait(false);
            }

            return launched;
        }

        // why: a run that never started must not stay in flight and block 'one-per-workflow' for good, and it must show in the view and the ledger.
        var ended = await _runs.SetStatus(run.Id, WorkflowRunStatus.Failed, outputs: null, launched.Error.Message, cancellationToken).ConfigureAwait(false);
        if (ended.IsSuccess && ended.Value.Status == WorkflowRunStatus.Failed)
        {
            try
            {
                await _mirror.AppendStarted(ended.Value, cancellationToken).ConfigureAwait(false);
                await _mirror.Append(EventTypes.WorkflowRunFinished, new WorkflowRunFinishedPayload(run.Id, GraphMirror.Name(WorkflowRunStatus.Failed), _mirror.Clean(launched.Error.Message), GraphMirror.By, run.Mode),
                    $"{EventTypes.WorkflowRunFinished}:{run.Id.Value}", ended.Value.ItemId?.Value, cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException e)   // boundary: GraphMirror throws when the lease is gone or the append fails; the run is already Failed, so say so in the log
            {
                LedgerMissed(_logger, run.Id.Value, e.Message);
            }
        }

        return launched;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Run {Run} failed to launch and its events could not be appended: {Reason}")]
    private static partial void LedgerMissed(ILogger logger, string run, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Promoted run {Run} could not be returned to queued: {Reason}")]
    private static partial void RequeueFailed(ILogger logger, string run, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Run {Run} of workflow {Slug} skipped: another run is in flight and the workflow runs one at a time")]
    private static partial void Skipped(ILogger logger, string run, string slug);
}
