using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The seat of a card while the wake service is not built (issue 6030): no route and SND-WAKE-099 for every card, so no screen offers a box that leads nowhere.
/// It reads nothing, and its refusal says so: 'occupant none' is not a claim that no agent works on the card.
/// </summary>
internal sealed class CardSeats : ICardSeats
{
    public ValueTask<Result<CardAgentSeat>> Read(BoardCardDetail card, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        var refusal = new CardSeatRefusal(SindriErrors.WakeNotBuilt.Code, "Who works on this card is not read yet.", "The card's 'reply' field says where a reply goes.");
        return ValueTask.FromResult<Result<CardAgentSeat>>(new CardAgentSeat(Generation: 0, "none", "none", "none", Resumable: false, Queued: 0, [], refusal));
    }
}
