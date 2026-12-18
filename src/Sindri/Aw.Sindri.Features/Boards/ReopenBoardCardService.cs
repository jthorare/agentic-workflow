using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reopens a card (issue 5247; desk, the owner's) through <see cref="IBoardCards.Reopen"/>.</summary>
/// <param name="cards">The card writer.</param>
/// <param name="callers">The caller.</param>
internal sealed class ReopenBoardCardService(IBoardCards cards, ICallerContextAccessor callers) : IService<ReopenBoardCardRequest, BoardCardResponse>
{
    public async ValueTask<Result<BoardCardResponse>> Handle(ReopenBoardCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = BoardCardCalls.Owner(callers, "ReopenBoardCard");
        if (owner.IsError)
        {
            return owner.Error;
        }

        var card = BoardCardCalls.Card(request.Card);
        return card.IsError
            ? card.Error
            : BoardCardCalls.Answer(owner.Value, await cards.Reopen(new BoardCardReopening(card.Value, request.Reason ?? string.Empty, request.RevertPr, request.Version), cancellationToken).ConfigureAwait(false));
    }
}
