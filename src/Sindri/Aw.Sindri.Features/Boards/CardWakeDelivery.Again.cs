using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.TerminalDelivery;

namespace Aw.Sindri.Features.Boards;

/// <content>What becomes of a message whose arrival was not proven: it goes out at most once more (issue 7124).</content>
internal sealed partial class CardWakeDelivery
{
    private async ValueTask<Result<Unit>> Uncertain(CardWakeArrival look, CancellationToken cancellationToken)
    {
        var (missing, first) = await look.Pass(cancellationToken).ConfigureAwait(false);
        foreach (var wake in missing)
        {
            var sent = await Repeat(wake, cancellationToken).ConfigureAwait(false);
            first = first.IsError ? first : sent;
        }

        return first;
    }

    // why: it goes to the agent that lost it, right now or not at all; it never waits for a later one
    private async ValueTask<Result<Unit>> Repeat(CardWake wake, CancellationToken cancellationToken)
    {
        var read = await ports.Cards.Get(wake.Card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { Card: { HandsOff: false, Archived: false } } detail)
        {
            return read.IsError ? read.Error : Unit.Value;
        }

        var ready = await Ready(detail, wake, [], cancellationToken).ConfigureAwait(false);
        if (ready.IsError || ready.Value is not { } at || !string.Equals(at.Launch.Value, wake.Launch, StringComparison.Ordinal))
        {
            return ready.IsError ? ready.Error : Unit.Value;
        }

        var brief = await BriefFor(detail, wake, at.Launch, cancellationToken).ConfigureAwait(false);
        var marked = await ports.Wakes.Again(wake.Request, CancellationToken.None).ConfigureAwait(false);
        return marked.IsError ? marked.Error : marked.Value ? await Type(wake, at, brief, again: true).ConfigureAwait(false) : Unit.Value;
    }

    // nothing was typed: a first send waits again, a second one stays uncertain and is not counted
    private ValueTask<Result<Unit>> NotTyped(string request, bool again)
    {
        if (again)
        {
            turns.Note(request, static t => t with { Twice = false });
            return ports.Wakes.Settle(request, proven: false, CancellationToken.None);
        }

        turns.Known(request);
        return ports.Wakes.Requeue(request, CancellationToken.None);
    }

    private async ValueTask Remember(CardWake wake, LaunchId launch, CardReplySend typed)
    {
        if (typed == CardReplySend.Sent)
        {
            turns.Known(wake.Request);
        }
        else if (await ports.Terminal.Holds(launch, wake.Payload, CancellationToken.None).ConfigureAwait(false))
        {
            turns.Note(wake.Request, static t => t with { Stood = true });
        }
    }
}
