using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// What happens to the card when a run that a board binding started succeeds (issue 5567). One run is settled in this order: the decision and the move under the
/// card's lock, then the workflows of the column it left and of the one it entered, then the recorded decision. A process that dies between two of them is caught up by the next call: the
/// move carries the run's id, so it is found and not made again, the next workflow's start is deduplicated by its key, and the record is keyed by the run.
/// </summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed partial class BoardRunOutcomes(BoardBindings store, IWorkflowRunStore runs, IWorkflowStore workflows, IBoardCards cards, ICardAutomationGate gate, BoardBindingDispatcher dispatcher, BoardRunPass pass) : IBoardRunOutcomes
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

        var outcome = await Decide(run, started, cancellationToken).ConfigureAwait(false);
        if (outcome.IsError)
        {
            return outcome.Error;
        }

        if (outcome.Value.Move is { } move && await StartNext(move, cancellationToken).ConfigureAwait(false) is { } unstarted)
        {
            return unstarted;   // why: nothing is recorded yet, so the next pass starts them
        }

        var decision = new BoardBindingSettled(started.Card, outcome.Value.Move is not null, outcome.Value.Reason, outcome.Value.Column, run, started.Binding) { Detail = outcome.Value.Detail };
        var recorded = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardBindingSettled, decision, BoardRunOutcomeRules.Key(run)), grant, cancellationToken).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error : outcome.Value.MovedNow;
    }

    // the same two events in the same order as a move by hand (MoveBoardCardService.DispatchMove)
    private async ValueTask<Error?> StartNext(BoardBindingTransition move, CancellationToken cancellationToken)
    {
        foreach (var happened in (string[])[BoardBindingRules.EventExit, BoardBindingRules.EventEnter])
        {
            var started = await dispatcher.DispatchDetailed(move with { Event = happened }, cancellationToken).ConfigureAwait(false);
            if (started.IsError)
            {
                return started.Error;
            }
        }

        return null;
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

    private async ValueTask<Result<Outcome>> Move(WorkflowRunId run, BoardRunTrigger trigger, bool undone, CancellationToken cancellationToken)
    {
        var moved = await gate.Automated(trigger.Card, (card, ct) => MoveUnderLock(run, trigger, undone, card, ct), cancellationToken).ConfigureAwait(false);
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
        return since.IsError ? since.Error : since.Value.Own is { } own ? await Landed(own, trigger, cancellationToken).ConfigureAwait(false) : new Outcome(BoardAutoMoveReasons.HandsOff);
    }

    // an earlier call moved the card and died before its record
    private async ValueTask<Result<Outcome>> Landed((BoardCardMoved Move, long Sequence) own, BoardRunTrigger trigger, CancellationToken cancellationToken)
    {
        var history = await store.Views.Where<BoardCardHistoryRow>(ViewNames.BoardCardHistory, ViewColumn.Card, own.Move.Card.Value, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        var left = history.Value.Where(l => l.Column is not null && l.Sequence < own.Sequence).MaxBy(static l => l.Sequence)?.Column;
        return new Outcome(BoardAutoMoveReasons.Moved, own.Move.Column, Transition(trigger, (own.Move.Card, own.Move.Version), left, own.Move.Column));
    }

    private static BoardBindingTransition Transition(BoardRunTrigger trigger, (BoardCardId Id, long Version) card, string? from, string to) =>
        new(card.Id, card.Version, BoardBindingRules.EventEnter, from, to, OriginBinding: trigger.Binding);

    private async ValueTask<Result<Outcome>> MoveUnderLock(WorkflowRunId run, BoardRunTrigger trigger, bool undone, BoardCardRow card, CancellationToken cancellationToken)
    {
        var since = await Since(run, trigger, card, cancellationToken).ConfigureAwait(false);
        if (since.IsError)
        {
            return since.Error;
        }

        if (since.Value.Own is { } own)
        {
            return await Landed(own, trigger, cancellationToken).ConfigureAwait(false);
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
            return new Outcome(reason, destination) { Detail = string.Equals(reason, BoardAutoMoveReasons.ChainStopped, StringComparison.Ordinal) ? BoardRunOutcomeRules.Times(facts.Value.MaxEntries) : null };
        }

        if (undone)
        {
            return new Outcome(BoardAutoMoveReasons.NotDone);   // why: said only of a card that would have moved; every other reason it stays comes first
        }

        var moved = await cards.Move(new BoardCardMoving(card.Id, destination, card.Version, Automated: true) { Run = run }, cancellationToken).ConfigureAwait(false);
        return moved.IsError
            ? moved.Error
            : new Outcome(reason, destination, Transition(trigger, (card.Id, moved.Value.Card.Version), card.Column, destination), MovedNow: true);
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
        if (history.IsError)
        {
            return history.Error;
        }

        var limit = await Limit(card.Board, binding.Value?.OutcomeDestination, cancellationToken).ConfigureAwait(false);
        return limit.IsError ? limit.Error : new BoardRunFacts(card, board.Value is { Archived: false } activeBoard ? activeBoard : null, binding.Value, touched, history.Value, limit.Value);
    }

    // the limit belongs to the column the card would enter, so it is read from that column's own rules
    private async ValueTask<Result<int>> Limit(BoardId board, string? destination, CancellationToken cancellationToken)
    {
        if (destination is null)
        {
            return 1;
        }

        var rules = await store.Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, board.Value, cancellationToken).ConfigureAwait(false);
        return rules.IsError ? rules.Error : BoardAutoChain.MaxEntries(rules.Value, destination);
    }

    private sealed record Outcome(string Reason, string? Column = null, BoardBindingTransition? Move = null, bool MovedNow = false)
    {
        internal string? Detail { get; init; }
    }
}
