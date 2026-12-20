using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// What happens to the card when a run that a board binding started succeeds (issue 5567). One run is settled in this order: the decision and the move under the
/// card's lock, then the workflows of the column it entered, then the recorded decision. A process that dies between two of them is caught up by the next call: the
/// move carries the run's id, so it is found and not made again, the next workflow's start is deduplicated by its key, and the record is keyed by the run.
/// </summary>
internal sealed class BoardRunOutcomes(BoardBindings store, IWorkflowRunStore runs, IBoardCards cards, ICardAutomationGate gate, BoardBindingDispatcher dispatcher, BoardRunPass pass) : IBoardRunOutcomes
{
    private const int PageSize = 500;

    /// <inheritdoc />
    public async ValueTask<Result<bool>> Settle(WorkflowRunId run, CancellationToken cancellationToken)
    {
        // why: the run's finish and the pass may settle the same run; the one that comes second must find the first one's record, not decide on newer facts
        await pass.Settling.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await SettleOne(run, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = pass.Settling.Release();
        }
    }

    private async ValueTask<Result<bool>> SettleOne(WorkflowRunId run, CancellationToken cancellationToken)
    {
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var trigger = await Unsettled(run, cancellationToken).ConfigureAwait(false);
        if (trigger.IsError || trigger.Value is not { } started)
        {
            return trigger.IsError ? trigger.Error : false;
        }

        var outcome = await Move(run, started, cancellationToken).ConfigureAwait(false);
        if (outcome.IsError)
        {
            return outcome.Error;
        }

        if (outcome.Value.Entered is { } entered)
        {
            var chained = await dispatcher.DispatchDetailed(entered, cancellationToken).ConfigureAwait(false);
            if (chained.IsError)
            {
                return chained.Error;   // why: nothing is recorded yet, so the next pass starts it
            }
        }

        var decision = new BoardBindingSettled(started.Card, outcome.Value.Entered is not null, outcome.Value.Reason, outcome.Value.Column, run, started.Binding);
        var recorded = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardBindingSettled, decision, BoardRunOutcomeRules.Key(run)), grant, cancellationToken).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error : outcome.Value.MovedNow;
    }

    /// <inheritdoc />
    public async ValueTask<Result<int>> SettleEnded(CancellationToken cancellationToken)
    {
        await pass.Turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var read = await ReadEnded(cancellationToken).ConfigureAwait(false);
            return read.IsError ? read.Error : await SettlePending(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = pass.Turn.Release();
        }
    }

    private async ValueTask<Result<int>> SettlePending(CancellationToken cancellationToken)
    {
        var moved = 0;
        Error? failed = null;
        foreach (var run in pass.Pending.ToList())
        {
            var settled = await Settle(run, cancellationToken).ConfigureAwait(false);
            if (settled.IsError)
            {
                failed ??= settled.Error;   // why: one run that can't be settled now must not hold up the others; it stays pending
                continue;
            }

            _ = pass.Pending.Remove(run);
            moved += settled.Value ? 1 : 0;
        }

        return failed is { } error ? error : moved;
    }

    // the runs that succeeded after the last pass and have no recorded decision
    private async ValueTask<Result<Unit>> ReadEnded(CancellationToken cancellationToken)
    {
        while (true)
        {
            var page = await store.Ledger.ReadAfter(pass.Cursor, PageSize, cancellationToken).ConfigureAwait(false);
            if (page.IsError)
            {
                return page.Error;
            }

            foreach (var recorded in page.Value)
            {
                Note(recorded);
                pass.Cursor = recorded.Sequence;
            }

            if (page.Value.Count < PageSize)
            {
                return Unit.Value;
            }
        }
    }

    private void Note(LedgerEvent recorded)
    {
        switch (recorded.Envelope.Type)
        {
            case EventTypes.WorkflowRunStarted when store.Events.Payload<WorkflowRunStartedPayload>(recorded) is { IsSuccess: true, Value: { } begun }:
                pass.Started(begun.RunId, begun.Trigger);
                break;
            case EventTypes.WorkflowRunFinished when store.Events.Payload<WorkflowRunFinishedPayload>(recorded) is { IsSuccess: true, Value: { } ended }:
                pass.Ended(ended.RunId, string.Equals(ended.Status, RunWords.Of(WorkflowRunStatus.Succeeded), StringComparison.Ordinal));
                break;
            case EventTypes.BoardBindingSettled when store.Events.Payload<BoardBindingSettled>(recorded) is { IsSuccess: true, Value.Run: { } settled }:
                _ = pass.Pending.Remove(settled);
                break;
            default:
                break;
        }
    }

    // what the binding wrote at the start, when the run succeeded and has no decision yet; null when there is nothing to settle
    private async ValueTask<Result<BoardRunTrigger?>> Unsettled(WorkflowRunId run, CancellationToken cancellationToken)
    {
        var recorded = await store.Ledger.ByKey(BoardRunOutcomeRules.Key(run), cancellationToken).ConfigureAwait(false);
        if (recorded.IsError || recorded.Value is not null)
        {
            return recorded.IsError ? recorded.Error : Results.Success<BoardRunTrigger?>(value: null);
        }

        var found = await runs.Get(run, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return string.Equals(found.Error.Code, SindriErrors.GraphRunNotFound.Code, StringComparison.Ordinal) ? Results.Success<BoardRunTrigger?>(value: null) : found.Error;
        }

        return Results.Success(found.Value is { Status: WorkflowRunStatus.Succeeded } ended && string.Equals(ended.Mode, WorkflowRunMode.Live, StringComparison.Ordinal) ? BoardRunTrigger.Parse(ended.Trigger) : null);
    }

    private async ValueTask<Result<Outcome>> Move(WorkflowRunId run, BoardRunTrigger trigger, CancellationToken cancellationToken)
    {
        var moved = await gate.Automated(trigger.Card, (card, ct) => MoveUnderLock(run, trigger, card, ct), cancellationToken).ConfigureAwait(false);
        if (moved.IsSuccess)
        {
            return moved;
        }

        return string.Equals(moved.Error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal) ? await HandsOff(run, trigger, cancellationToken).ConfigureAwait(false)
            : string.Equals(moved.Error.Code, SindriErrors.CardNotFound.Code, StringComparison.Ordinal) ? new Outcome(BoardAutoMoveReasons.CardGone)
            : moved;
    }

    // why: the gate refuses a hands-off card before the run's own move is looked for; a move that landed before a crash did happen, whatever the person set after it
    private async ValueTask<Result<Outcome>> HandsOff(WorkflowRunId run, BoardRunTrigger trigger, CancellationToken cancellationToken)
    {
        var read = await cards.Get(trigger.Card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { Card: { } card })
        {
            return read.IsError ? read.Error : new Outcome(BoardAutoMoveReasons.CardGone);
        }

        var since = await Since(run, trigger, card, cancellationToken).ConfigureAwait(false);
        return since.IsError ? since.Error : since.Value.Own is { } own ? Landed(own, trigger) : new Outcome(BoardAutoMoveReasons.HandsOff);
    }

    // an earlier call moved the card and died before its record
    private static Outcome Landed(BoardCardMoved own, BoardRunTrigger trigger) =>
        new(BoardAutoMoveReasons.Moved, own.Column, Enter(trigger, (own.Card, own.Version), from: null, own.Column));

    private static BoardBindingTransition Enter(BoardRunTrigger trigger, (Core.Ids.BoardCardId Id, long Version) card, string? from, string to) =>
        new(card.Id, card.Version, BoardBindingRules.EventEnter, from, to, OriginBinding: trigger.Binding);

    private async ValueTask<Result<Outcome>> MoveUnderLock(WorkflowRunId run, BoardRunTrigger trigger, BoardCardRow card, CancellationToken cancellationToken)
    {
        var since = await Since(run, trigger, card, cancellationToken).ConfigureAwait(false);
        if (since.IsError)
        {
            return since.Error;
        }

        if (since.Value.Own is { } own)
        {
            return Landed(own, trigger);
        }

        var facts = await Facts(trigger, card, since.Value.Touched, cancellationToken).ConfigureAwait(false);
        if (facts.IsError)
        {
            return facts.Error;
        }

        var reason = BoardRunOutcomeRules.Decide(trigger, facts.Value);
        var destination = facts.Value.Binding?.OutcomeDestination;
        if (destination is null || !string.Equals(reason, BoardAutoMoveReasons.Moved, StringComparison.Ordinal))
        {
            return new Outcome(reason, destination);
        }

        var moved = await cards.Move(new BoardCardMoving(card.Id, destination, card.Version, Automated: true) { Run = run }, cancellationToken).ConfigureAwait(false);
        return moved.IsError
            ? moved.Error
            : new Outcome(reason, destination, Enter(trigger, (card.Id, moved.Value.Card.Version), card.Column, destination), MovedNow: true);
    }

    private async ValueTask<Result<BoardRunFacts>> Facts(BoardRunTrigger trigger, BoardCardRow card, string? touched, CancellationToken cancellationToken)
    {
        var board = await store.Views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        var binding = await store.Views.Get<BoardBindingRow>(ViewNames.BoardBindings, trigger.Binding.Value, cancellationToken).ConfigureAwait(false);
        if (binding.IsError)
        {
            return binding.Error;
        }

        var history = await store.Views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        return history.IsError ? history.Error : new BoardRunFacts(card, board.Value, binding.Value, touched, history.Value);
    }

    // every write that raised the card's version since the run started is one ledger event under a key made of that version
    private async ValueTask<Result<(BoardCardMoved? Own, string? Touched)>> Since(WorkflowRunId run, BoardRunTrigger trigger, BoardCardRow card, CancellationToken cancellationToken)
    {
        string? touched = null;
        for (var version = trigger.CardVersion + 1; version <= card.Version; version++)
        {
            var found = await store.Ledger.ByKey(BoardCards.Versioned(card.Id, version), cancellationToken).ConfigureAwait(false);
            if (found.IsError)
            {
                return found.Error;
            }

            var moved = found.Value is { } change ? RunMove(change) : null;
            if (moved is not null && moved.Run == run)
            {
                return (moved, null);
            }

            touched = BoardRunOutcomeRules.Stronger(touched, found.Value?.Envelope, byRun: moved is not null);
        }

        return (null, touched);
    }

    // the move a run's success made, or null for every other change
    private BoardCardMoved? RunMove(LedgerEvent change) =>
        string.Equals(change.Envelope.Type, EventTypes.BoardCardMoved, StringComparison.Ordinal)
        && store.Events.Payload<BoardCardMoved>(change) is { IsSuccess: true, Value: { Run: not null } moved }
            ? moved
            : null;

    private sealed record Outcome(string Reason, string? Column = null, BoardBindingTransition? Entered = null, bool MovedNow = false);
}
