using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Links a card (issue 5247; desk, the owner's) through <see cref="IBoardCards.Link"/>, serialized under <see cref="ICardAutomationGate"/>.</summary>
/// <param name="cards">The card writer.</param>
/// <param name="gate">The per-card lock, serializing version-bumping writes.</param>
/// <param name="callers">The caller.</param>
internal sealed class LinkBoardCardService(IBoardCards cards, ICardAutomationGate gate, ICallerContextAccessor callers) : IService<LinkBoardCardRequest, BoardCardResponse>
{
    public async ValueTask<Result<BoardCardResponse>> Handle(LinkBoardCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "LinkBoardCard");
        if (caller.IsError)
        {
            return caller.Error;
        }

        var card = BoardCardCalls.Card(request.Card);
        return card.IsError
            ? card.Error
            : BoardCardCalls.Answer(
                caller.Value,
                await gate.Owner(card.Value, ct => cards.Link(new BoardCardLinking(card.Value, request.Kind, request.Reference ?? string.Empty, request.Primary, request.From, request.Version), ct), cancellationToken).ConfigureAwait(false));
    }
}
