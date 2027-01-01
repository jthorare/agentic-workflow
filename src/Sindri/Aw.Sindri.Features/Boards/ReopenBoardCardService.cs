using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reopens a card (issue 5247; desk, the owner's) through <see cref="IBoardCards.Reopen"/>, serialized under <see cref="ICardAutomationGate"/>.</summary>
/// <param name="cards">The card writer.</param>
/// <param name="gate">The per-card lock, serializing version-bumping writes.</param>
/// <param name="callers">The caller.</param>
[AwUngatedCommand]
internal sealed class ReopenBoardCardService(IBoardCards cards, ICardAutomationGate gate, ICallerContextAccessor callers) : IService<ReopenBoardCardRequest, BoardCardResponse>
{
    public async ValueTask<Result<BoardCardResponse>> Handle(ReopenBoardCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "ReopenBoardCard");
        if (caller.IsError)
        {
            return caller.Error;
        }

        var card = BoardCardCalls.Card(request.Card);
        return card.IsError
            ? card.Error
            : BoardCardCalls.Answer(
                caller.Value,
                await gate.Owner(card.Value, ct => cards.Reopen(new BoardCardReopening(card.Value, request.Reason ?? string.Empty, request.RevertPr, request.Version), ct), cancellationToken).ConfigureAwait(false));
    }
}
