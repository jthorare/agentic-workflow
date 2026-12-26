using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Starts or resumes the card's own agent for a waiting message that has none (issues 6782 and 6752): it was kept while a run had the seat, or the
/// agent it was queued for has ended. A column's line may start a card's first agent; any other message only resumes one. A refused start is tried
/// again after a pause, an asked one is not.
/// </summary>
internal sealed class CardColumnStarts(CardReplyTargets targets, CardAgentStarts starts, CardWakeTurns turns, IViewReader views)
{
    internal async ValueTask<Result<Unit>> Start(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        var own = await targets.Own(card, cancellationToken).ConfigureAwait(false);
        if (own.IsError || own.Value.RunOpen || own.Value.Launch is not null || !turns.MayAsk(wake.Request))
        {
            return own.IsError ? own.Error : Unit.Value;
        }

        var due = await Due(wake, cancellationToken).ConfigureAwait(false);
        if (due.IsError || !due.Value)
        {
            return due.IsError ? due.Error : Unit.Value;
        }

        var message = new NewCardWake(card.Card.Id, wake.Request, wake.Hash, wake.Payload, wake.Source) { Actor = wake.Actor, MayStart = CardColumnLines.Is(wake) };
        var told = await starts.Tell(card, message, cancellationToken).ConfigureAwait(false);

        // why: a start that was refused asked for no launch, so it is tried again after a pause; an asked one is not asked again
        turns.Asked(wake.Request, refused: told.IsError);
        return told.IsError ? told.Error : Unit.Value;
    }

    // a line aimed at an agent is due once that agent ran and ended; one aimed at none, when no start was ever asked for it
    private async ValueTask<Result<bool>> Due(CardWake wake, CancellationToken cancellationToken)
    {
        if (wake.Launch is { } meant)
        {
            var row = await views.Get<LaunchRow>(ViewNames.Launches, meant, cancellationToken).ConfigureAwait(false);
            return row.IsError ? row.Error : row.Value is { StartedProcess: true, Live: false };
        }

        var requested = await starts.Requested(wake, cancellationToken).ConfigureAwait(false);
        return requested.IsError ? requested.Error : !requested.Value;
    }
}
