using Aw.Kernel;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>The messages a card's agent got with its first message (issue 6086): they are delivered once its launch has started, and never typed.</summary>
internal sealed class CardOpenedMessages(CardFirstLook look, ICardWakes wakes)
{
    /// <summary>Marks what a started agent got, and answers the waiting messages that may still be typed.</summary>
    /// <param name="waiting">The card's waiting messages.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal async ValueTask<Result<IReadOnlyList<CardWake>>> Rest(IReadOnlyList<CardWake> waiting, CancellationToken cancellationToken)
    {
        var rest = new List<CardWake>();
        foreach (var wake in waiting)
        {
            var tie = await look.Tie(wake, cancellationToken).ConfigureAwait(false);
            if (tie.IsError)
            {
                return tie.Error;
            }

            // why: no later opening takes a column's line along, so the one of a failed start is typed to the card's next agent
            if (tie.Value is not { Carried: true } carried || (carried.Unstarted && wake.Source == CardColumnLines.Source))
            {
                rest.Add(wake);
                continue;
            }

            var marked = carried.Started ? await Delivered(wake, carried, cancellationToken).ConfigureAwait(false) : Unit.Value;
            if (marked.IsError)
            {
                return marked.Error;
            }
        }

        return Results.Success<IReadOnlyList<CardWake>>(rest);
    }

    private async ValueTask<Result<Unit>> Delivered(CardWake wake, FirstTie tie, CancellationToken cancellationToken)
    {
        var taken = await wakes.Next(wake.Card, wake.Request, cancellationToken).ConfigureAwait(false);
        if (taken.IsError || taken.Value is null)
        {
            return taken.IsError ? taken.Error : Unit.Value;
        }

        // why: no cancellation from the mark on, and the history names the launch that got it
        var aimed = await wakes.Aim(wake.Request, tie.Launch.Value, CancellationToken.None).ConfigureAwait(false);
        var settled = aimed.IsError ? aimed : await wakes.Settle(wake.Request, proven: true, CancellationToken.None).ConfigureAwait(false);
        return settled;
    }
}
