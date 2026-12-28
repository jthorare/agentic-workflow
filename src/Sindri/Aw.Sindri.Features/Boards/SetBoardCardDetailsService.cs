using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.Boards;

/// <summary>Saves a card's notes, priority, due date and labels.</summary>
/// <param name="details">The card writer.</param>
/// <param name="callers">The caller.</param>
/// <param name="cards">The cards.</param>
/// <param name="seats">Reads which agents a card offers.</param>
internal sealed class SetBoardCardDetailsService(IBoardCardDetails details, ICallerContextAccessor callers, IBoardCards cards, ICardSeats seats) : IService<SetBoardCardDetailsRequest, BoardCardResponse>
{
    public async ValueTask<Result<BoardCardResponse>> Handle(SetBoardCardDetailsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = (cards, seats);   // stub: read by the fix
        var caller = BoardCardCalls.Caller(callers, "SetBoardCardDetails");
        if (caller.IsError)
        {
            return caller.Error;
        }

        var card = BoardCardCalls.Card(request.Card);
        return card.IsError
            ? card.Error
            : BoardCardCalls.Answer(caller.Value, await details.SetDetails(new BoardCardDetailing(card.Value, request.Notes, request.Priority, request.Due, request.Labels), cancellationToken).ConfigureAwait(false));
    }
}
