using Aw.Kernel;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Starts or resumes the card's own agent for a column's line that no launch was ever asked for: it was kept while a run had the seat (issue 6782).
/// A failed start is not asked again here; the column repeats its key.
/// </summary>
internal sealed class CardColumnStarts(CardReplyTargets targets, CardAgentStarts starts, CardWakeTurns turns)
{
    internal async ValueTask<Result<Unit>> Start(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        var own = await targets.Own(card, cancellationToken).ConfigureAwait(false);
        var asked = own.IsError ? own.Error : await starts.Requested(wake, cancellationToken).ConfigureAwait(false);
        if (asked.IsError)
        {
            return asked.Error;
        }

        if (own.Value.RunOpen || own.Value.Launch is not null || asked.Value || !turns.FirstAsk(wake.Request))
        {
            return Unit.Value;
        }

        var message = new NewCardWake(card.Card.Id, wake.Request, wake.Hash, wake.Payload, wake.Source) { Actor = wake.Actor, MayStart = true };
        var told = await starts.Tell(card, message, cancellationToken).ConfigureAwait(false);
        return told.IsError ? told.Error : Unit.Value;
    }
}
