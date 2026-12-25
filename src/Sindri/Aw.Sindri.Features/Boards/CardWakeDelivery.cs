using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Types a waiting message into the card's agent when its turn has ended (issue 6030). The message is marked before it is typed: after a stop in
/// between it is uncertain and never typed again. A card with no agent, or whose run asks a question, keeps its messages waiting.
/// </summary>
internal sealed class CardWakeDelivery(CardWakePorts ports, CardReplyTargets targets, CardWakeTurns turns, TimeProvider clock) : ICardWakeDelivery
{
    public async ValueTask<Result<Unit>> Start(CancellationToken cancellationToken)
    {
        var lost = await ports.Wakes.Restarted(cancellationToken).ConfigureAwait(false);
        return lost.IsError ? lost.Error : await RecordDelivered(cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<Unit>> Pass(CancellationToken cancellationToken)
    {
        var recorded = await RecordDelivered(cancellationToken).ConfigureAwait(false);
        if (recorded.IsError)
        {
            return recorded.Error;
        }

        var waiting = await ports.Wakes.WaitingCards(cancellationToken).ConfigureAwait(false);
        if (waiting.IsError)
        {
            return waiting.Error;
        }

        foreach (var card in waiting.Value)
        {
            var sent = await Deliver(card, unseen: false, cancellationToken).ConfigureAwait(false);
            if (sent.IsError)
            {
                return sent.Error;
            }
        }

        return Unit.Value;
    }

    /// <summary>
    /// One card's oldest waiting message, right after a wake kept it. An agent that does not report the end of its turns takes it at once:
    /// no mark will ever come for it, and a message must not wait for ever.
    /// </summary>
    internal ValueTask<Result<Unit>> Card(BoardCardId card, CancellationToken cancellationToken) => Deliver(card, unseen: true, cancellationToken);

    private async ValueTask<Result<Unit>> RecordDelivered(CancellationToken cancellationToken)
    {
        var missing = await ports.Wakes.Unrecorded(cancellationToken).ConfigureAwait(false);
        if (missing.IsError)
        {
            return missing.Error;
        }

        foreach (var wake in missing.Value)
        {
            var written = await ports.History.Record(wake, cancellationToken).ConfigureAwait(false);
            var noted = written.IsError ? written : await ports.Wakes.Recorded(wake.Request, cancellationToken).ConfigureAwait(false);
            if (noted.IsError)
            {
                return noted.Error;
            }
        }

        return Unit.Value;
    }

    private async ValueTask<Result<Unit>> Deliver(BoardCardId card, bool unseen, CancellationToken cancellationToken)
    {
        var ready = await Ready(card, unseen, cancellationToken).ConfigureAwait(false);
        if (ready.IsError || ready.Value is not { } at)
        {
            return ready.IsError ? ready.Error : Unit.Value;
        }

        var taken = await ports.Wakes.Take(card, ownerOnly: false, cancellationToken).ConfigureAwait(false);
        if (taken.IsError || taken.Value is not { } wake)
        {
            return taken.IsError ? taken.Error : Unit.Value;
        }

        var aimed = await ports.Wakes.Aim(wake.Request, at.Launch.Value, cancellationToken).ConfigureAwait(false);
        return aimed.IsError ? aimed.Error : await Type(wake, at).ConfigureAwait(false);
    }

    private async ValueTask<Result<(LaunchId Launch, DateTimeOffset Turn)?>> Ready(BoardCardId card, bool unseen, CancellationToken cancellationToken)
    {
        var none = Results.Success<(LaunchId, DateTimeOffset)?>(value: null);
        var read = await ports.Cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } detail)
        {
            return read.IsError ? read.Error : none;
        }

        // a card with no agent, or one that asks through its run, keeps the message
        var target = await targets.Resolve(detail, cancellationToken).ConfigureAwait(false);
        return target.IsError || target.Value.Terminal is not { } launch || EndedTurn(launch, unseen || target.Value.Resumed) is not { } turn ? none : (launch, turn);
    }

    // the turn that takes a message now, or null: a session a person holds is left alone
    private DateTimeOffset? EndedTurn(LaunchId launch, bool unseen)
    {
        if (ports.Files.TakenOver(launch))
        {
            return null;
        }

        if (!ports.Files.ReportsTurnEnds(launch))
        {
            return unseen ? clock.GetUtcNow() : null;
        }

        return (ports.Files.TurnEndedAt(launch) ?? ports.Files.TurnFailedAt(launch)) is { } turn && turns.Due(launch, turn, clock.GetUtcNow()) ? turn : null;
    }

    // why: no cancellation from here on: a caller that stops must not turn a delivery into an unknown one
    private async ValueTask<Result<Unit>> Type(CardWake wake, (LaunchId Launch, DateTimeOffset Turn) at)
    {
        var typed = await ports.Terminal.Send(at.Launch, wake.Payload, CancellationToken.None).ConfigureAwait(false);
        if (typed is CardReplySend.Refused or CardReplySend.Asking)
        {
            turns.Refused(at.Launch, clock.GetUtcNow());
            return await ports.Wakes.Requeue(wake.Request, CancellationToken.None).ConfigureAwait(false);
        }

        turns.Sent(at.Launch, at.Turn);
        var settled = await ports.Wakes.Settle(wake.Request, proven: typed == CardReplySend.Sent, CancellationToken.None).ConfigureAwait(false);
        return settled.IsError || typed != CardReplySend.Sent ? settled : await RecordDelivered(CancellationToken.None).ConfigureAwait(false);
    }
}
