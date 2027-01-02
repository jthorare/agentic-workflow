using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>Saves a card's notes, priority, due date and labels, and the agent for its next Start.</summary>
/// <param name="details">The card writer.</param>
/// <param name="callers">The caller.</param>
/// <param name="cards">The cards.</param>
/// <param name="seats">Reads which agents a card offers.</param>
[AwUngatedCommand]
internal sealed class SetBoardCardDetailsService(IBoardCardDetails details, ICallerContextAccessor callers, IBoardCards cards, ICardSeats seats) : IService<SetBoardCardDetailsRequest, BoardCardResponse>
{
    public async ValueTask<Result<BoardCardResponse>> Handle(SetBoardCardDetailsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "SetBoardCardDetails");
        if (caller.IsError)
        {
            return caller.Error;
        }

        var card = BoardCardCalls.Card(request.Card);
        if (card.IsError)
        {
            return card.Error;
        }

        if (request.Agent is { } agent && await Offers(card.Value, agent, cancellationToken).ConfigureAwait(false) is { IsError: true } refused)
        {
            return refused.Error;
        }

        return BoardCardCalls.Answer(caller.Value, await details.SetDetails(new BoardCardDetailing(card.Value, request.Notes, request.Priority, request.Due, request.Labels, request.Agent), cancellationToken).ConfigureAwait(false));
    }

    // why: an agent of another kind on a card with a conversation would keep that conversation from coming back, so only a line of the card's own list is taken
    private async ValueTask<Result<Unit>> Offers(BoardCardId id, string agent, CancellationToken cancellationToken)
    {
        var read = await cards.Get(id, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (read.Value is not { } card)
        {
            return SindriErrors.CardNotFound.With($"No card {id.Value} (sindri board show <board> --json lists a board's cards)");
        }

        var seat = await seats.Read(card, cancellationToken).ConfigureAwait(false);
        if (seat.IsError)
        {
            return seat.Error;
        }

        if (seat.Value.Choices is not { } offered)
        {
            return SindriErrors.InvalidInput.With("the card already has an agent or a conversation, so its agent can't be chosen now; nothing was written");
        }

        return offered.FirstOrDefault(c => string.Equals(c.Id.Value, agent, StringComparison.Ordinal)) switch
        {
            null => SindriErrors.InvalidInput.With($"the card offers {string.Join(", ", offered.Select(static c => c.Id.Value))}; nothing was written"),
            { Missing: { } missing } choice => SindriErrors.InvalidInput.With($"{choice.Name} is {missing}; nothing was written"),
            _ => Unit.Value,
        };
    }
}
