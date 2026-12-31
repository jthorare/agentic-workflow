using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Features.Boards;

/// <content>What changed the card since the run started.</content>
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
}
