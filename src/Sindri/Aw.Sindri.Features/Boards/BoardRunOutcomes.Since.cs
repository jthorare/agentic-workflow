using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <content>What changed the card since the run started, and what is true of it now.</content>
internal sealed partial class BoardRunOutcomes
{
    // every write that raised the card's version since the run started is one ledger event under a key made of that version
    private async ValueTask<Result<((BoardCardMoved Move, long Sequence)? Own, string? Touched)>> Since(WorkflowRunId run, BoardRunTrigger trigger, BoardCardRow card, CancellationToken cancellationToken)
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
            if (moved is not null && moved.Run == run && found.Value is { } landed)
            {
                return ((moved, landed.Sequence), null);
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

        var history = await store.Views.Where<BoardCardHistoryRow>(
            ViewNames.BoardCardHistory, ViewColumn.Card, card.Id.Value, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        var limit = await Limit(card.Board, binding.Value?.OutcomeDestination, cancellationToken).ConfigureAwait(false);
        return limit.IsError
            ? limit.Error
            : new BoardRunFacts(card, board.Value is { Archived: false } activeBoard ? activeBoard : null, binding.Value, touched, history.Value, limit.Value);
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
}
