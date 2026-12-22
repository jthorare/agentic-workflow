using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the card detail shows about replies: a page of history and where the next one would go.</summary>
internal sealed class CardReplyReader(BoardReplyHistory history, ICardReplyStore store, CardReplyTargets targets)
{
    internal async ValueTask<Result<(BoardReplyHistory.Page Page, CardReplyState State)>> Read(BoardCardDetail detail, long? before, int limit, CancellationToken cancellationToken)
    {
        var page = await history.Read(detail.Card.Id, human: true, cancellationToken, before, limit).ConfigureAwait(false);
        if (page.IsError)
        {
            return page.Error;
        }

        var state = await State(detail, cancellationToken).ConfigureAwait(false);
        return state.IsError ? state.Error : (page.Value, state.Value);
    }

    private async ValueTask<Result<CardReplyState>> State(BoardCardDetail detail, CancellationToken cancellationToken)
    {
        var pending = await store.Pending(detail.Card.Id, cancellationToken).ConfigureAwait(false);
        if (pending.IsError)
        {
            return pending.Error;
        }

        if (pending.Value is { } outstanding)
        {
            var free = store.Open(outstanding);
            if (free.IsError)
            {
                return new CardReplyState("busy", PendingReplyId: outstanding.ReplyId.Value);
            }

            free.Value.Dispose();
            return new CardReplyState("uncertain", PendingReplyId: outstanding.ReplyId.Value,
                Reason: "Delivery unknown. Check the agent's conversation, then release before sending again.");
        }

        var target = await targets.Resolve(detail, cancellationToken).ConfigureAwait(false);
        return target.IsError
            ? new CardReplyState("unavailable", Reason: target.Error.Message)
            : new CardReplyState("ready", target.Value.Route, target.Value.Token, Question: target.Value.Choices.Count == 0 ? target.Value.Question : $"{target.Value.Question} (answer with one of: {string.Join(" | ", target.Value.Choices)})");
    }
}
