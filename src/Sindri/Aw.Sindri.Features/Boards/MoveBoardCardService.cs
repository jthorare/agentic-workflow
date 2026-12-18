using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Moves a card by hand (boards spec REQ-9; desk, the owner's) through <see cref="IBoardCards.Move"/>, with the card's lock held (<see cref="ICardAutomationGate.Owner"/>): it
/// waits for an automated move or start in flight on that card, so the owner's move lands after it and is the one that stays.
/// </summary>
/// <param name="gate">The card's lock.</param>
/// <param name="cards">The card writer.</param>
/// <param name="callers">The caller.</param>
internal sealed class MoveBoardCardService(ICardAutomationGate gate, IBoardCards cards, ICallerContextAccessor callers) : IService<MoveBoardCardRequest, BoardCardResponse>
{
    public async ValueTask<Result<BoardCardResponse>> Handle(MoveBoardCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = BoardCardCalls.Owner(callers, "MoveBoardCard");
        if (owner.IsError)
        {
            return owner.Error;
        }

        var card = BoardCardCalls.Card(request.Card);
        if (card.IsError)
        {
            return card.Error;
        }

        var move = new BoardCardMoving(card.Value, request.Column ?? string.Empty, request.Version);
        var written = await gate.Owner(card.Value, ct => cards.Move(move, ct), cancellationToken).ConfigureAwait(false);
        return BoardCardCalls.Answer(owner.Value, written);
    }
}
