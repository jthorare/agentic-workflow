using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Types a waiting message into the card's agent when its turn has ended (issue 6030). The message is marked before it is typed: after a stop in
/// between it is uncertain and never typed again. A card with no agent, or whose run asks a question, keeps its messages waiting.
/// </summary>
internal sealed partial class CardWakeDelivery(CardWakePorts ports, CardReplyTargets targets, CardWakeTurns turns, TimeProvider clock, CardOpenedMessages? openings = null, CardColumnLines? columns = null) : ICardWakeDelivery
{
    public async ValueTask<Result<Unit>> Start(CancellationToken cancellationToken)
    {
        var lost = await ports.Wakes.Restarted(cancellationToken).ConfigureAwait(false);
        return lost.IsError ? lost.Error : await RecordDelivered(cancellationToken).ConfigureAwait(false);
    }

    // why: one card's error must not keep the cards after it waiting, so the pass goes on and answers with the first error
    public async ValueTask<Result<Unit>> Pass(CancellationToken cancellationToken)
    {
        var recorded = await RecordDelivered(cancellationToken).ConfigureAwait(false);
        var waiting = await ports.Wakes.WaitingCards(cancellationToken).ConfigureAwait(false);
        if (waiting.IsError)
        {
            return waiting.Error;
        }

        var first = recorded;
        foreach (var card in waiting.Value)
        {
            var sent = await Deliver(card, held: false, cancellationToken).ConfigureAwait(false);
            first = first.IsError ? first : sent;
        }

        return first;
    }

    /// <summary>One card's oldest waiting message, right after a wake kept it, without the wait for the next pass.</summary>
    /// <remarks>The caller holds the card's lock.</remarks>
    internal ValueTask<Result<Unit>> Card(BoardCardId card, CancellationToken cancellationToken) => Deliver(card, held: true, cancellationToken);

    private async ValueTask<Result<Unit>> RecordDelivered(CancellationToken cancellationToken)
    {
        var missing = await ports.Wakes.Unrecorded(cancellationToken).ConfigureAwait(false);
        if (missing.IsError)
        {
            return missing.Error;
        }

        foreach (var wake in missing.Value)
        {
            // why: a wake with no text said nothing, so the card's history gets no empty line
            var written = wake.Payload.Length == 0 ? Results.Success(Unit.Value) : await ports.History.Record(wake, cancellationToken).ConfigureAwait(false);
            var noted = written.IsError ? written : await ports.Wakes.Recorded(wake.Request, cancellationToken).ConfigureAwait(false);
            if (noted.IsError)
            {
                return noted.Error;
            }
        }

        return Unit.Value;
    }

    private async ValueTask<Result<Unit>> Deliver(BoardCardId card, bool held, CancellationToken cancellationToken)
    {
        var open = await ports.Wakes.Open(card, cancellationToken).ConfigureAwait(false);
        if (open.IsError || open.Value.Any(static w => w.State != CardWakeState.Waiting))
        {
            return open.IsError ? open.Error : Unit.Value;
        }

        var read = await ports.Cards.Get(card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } detail)
        {
            return read.IsError ? read.Error : Unit.Value;
        }

        var rest = openings is null ? Results.Success(open.Value) : await openings.Rest(open.Value, cancellationToken).ConfigureAwait(false);
        return rest.IsError ? rest.Error : await Oldest(detail, rest.Value, held, cancellationToken).ConfigureAwait(false);
    }

    // why: one given up for a gone agent is not this agent's, so it holds nothing back
    private async ValueTask<Result<Unit>> Oldest(BoardCardDetail detail, IReadOnlyList<CardWake> waiting, bool held, CancellationToken cancellationToken)
    {
        // why: one that was refused too often has failed; it stays on the card for a person and holds nothing back
        foreach (var wake in waiting.Where(static w => !w.Failed))
        {
            var went = columns is not null && CardColumnLines.Is(wake)
                ? await ColumnLine(columns, detail, wake, held, cancellationToken).ConfigureAwait(false)
                : await TypedOrBroughtBack(detail, wake, held, cancellationToken).ConfigureAwait(false);
            if (went.IsError)
            {
                return went.Error;
            }

            if (went.Value)
            {
                return Unit.Value;
            }
        }

        return Unit.Value;
    }

    // why: a message kept for an agent that has ended brings that agent back, by the same rule as a column's line (issue 6752)
    private async ValueTask<Result<bool>> TypedOrBroughtBack(BoardCardDetail detail, CardWake wake, bool held, CancellationToken cancellationToken)
    {
        var typed = await Typed(detail, wake, cancellationToken).ConfigureAwait(false);
        if (typed.IsError || typed.Value || columns is null || wake.Launch is null || detail.Card.HandsOff || detail.Card.Archived)
        {
            return typed;
        }

        return await BringBack(columns, detail, wake, held, cancellationToken).ConfigureAwait(false);
    }

    // why: what no agent ever got is typed to the card's next one and starts none, or a second agent stands at the question the first one asked
    private async ValueTask<Result<bool>> BringBack(CardColumnLines lines, BoardCardDetail detail, CardWake wake, bool held, CancellationToken cancellationToken)
    {
        var unheard = openings is null ? Results.Success(value: false) : await openings.Unheard(wake, cancellationToken).ConfigureAwait(false);
        if (unheard.IsError || unheard.Value)
        {
            return unheard.IsError ? unheard.Error : false;
        }

        var back = held ? await lines.Start(detail, wake, cancellationToken).ConfigureAwait(false) : await lines.Back(wake, cancellationToken).ConfigureAwait(false);
        return back.IsError ? back.Error : false;
    }

    // why: a column's line is looked at again under the card's lock right before it is typed, so a card that moved on gets no old skill
    private async ValueTask<Result<bool>> ColumnLine(CardColumnLines lines, BoardCardDetail detail, CardWake wake, bool held, CancellationToken cancellationToken)
    {
        async ValueTask<Result<bool>> Look(BoardCardDetail now)
        {
            var current = await lines.Still(now, wake, cancellationToken).ConfigureAwait(false);
            if (current.IsError || current.Value is not { } line)
            {
                return current.IsError ? current.Error : false;
            }

            var typed = await Typed(now, line, cancellationToken).ConfigureAwait(false);
            if (typed.IsError || typed.Value)
            {
                return typed;
            }

            var started = await lines.Start(now, line, cancellationToken).ConfigureAwait(false);
            return started.IsError ? started.Error : false;
        }

        return held ? await Look(detail).ConfigureAwait(false) : await lines.Locked(wake, Look, cancellationToken).ConfigureAwait(false);
    }

    // true when this message ends the pass for its card: its text was sent
    private async ValueTask<Result<bool>> Typed(BoardCardDetail detail, CardWake wake, CancellationToken cancellationToken)
    {
        var ready = await Ready(detail, wake, cancellationToken).ConfigureAwait(false);
        if (ready.IsError || ready.Value is not { } at)
        {
            return ready.IsError ? ready.Error : false;
        }

        // why: such an agent may sit at a question, and the Enter after a message would answer it (issue 6916)
        var silent = await targets.TerminalOnly(at.Launch, cancellationToken).ConfigureAwait(false);
        if (silent.IsError || silent.Value)
        {
            return silent.IsError ? silent.Error : false;
        }

        var sent = await Send(detail.Card.Id, wake.Request, at).ConfigureAwait(false);
        // why: a message with no text typed nothing, so the one behind it goes now
        return sent.IsError ? sent.Error : wake.Payload.Length > 0;
    }

    private async ValueTask<Result<Unit>> Send(BoardCardId card, string request, (LaunchId Launch, DateTimeOffset Turn) at)
    {
        // why: no cancellation from the mark on: a caller that hangs up must not leave a message marked and never typed
        var taken = await ports.Wakes.Next(card, request, CancellationToken.None).ConfigureAwait(false);
        if (taken.IsError || taken.Value is not { } wake)
        {
            return taken.IsError ? taken.Error : Unit.Value;
        }

        var aimed = await ports.Wakes.Aim(wake.Request, at.Launch.Value, CancellationToken.None).ConfigureAwait(false);
        if (aimed.IsError)
        {
            // why: nothing was typed, so the message goes back to waiting and is not stuck as being sent
            var back = await ports.Wakes.Requeue(wake.Request, CancellationToken.None).ConfigureAwait(false);
            return back.IsError ? back.Error : aimed.Error;
        }

        // why: an empty line would press Enter in the agent's terminal, which can answer a question it shows
        return wake.Payload.Length == 0
            ? await ports.Wakes.Settle(wake.Request, proven: true, CancellationToken.None).ConfigureAwait(false)
            : await Type(wake with { Launch = at.Launch.Value }, at).ConfigureAwait(false);
    }

    // the agent that may get this message now, or null: a card with no agent, or one that asks through its run, keeps it
    private async ValueTask<Result<(LaunchId Launch, DateTimeOffset Turn)?>> Ready(BoardCardDetail detail, CardWake wake, CancellationToken cancellationToken)
    {
        var none = Results.Success<(LaunchId, DateTimeOffset)?>(value: null);
        var person = CardWakeSentences.IsPerson(wake.Source);
        if (CardColumnLines.Is(wake))
        {
            return await OwnReady(detail, cancellationToken).ConfigureAwait(false);
        }

        var target = await targets.Resolve(detail, automatic: !person, cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return Unresolved(target.Error);
        }

        if (target.Value.Terminal is not { } launch || await EndedTurn(launch, cancellationToken).ConfigureAwait(false) is not { } turn)
        {
            return none;
        }

        var meant = await Meant(wake, launch, cancellationToken).ConfigureAwait(false);
        return meant.IsError ? meant.Error : meant.Value ? (launch, turn) : none;
    }

    private async ValueTask<Result<(LaunchId Launch, DateTimeOffset Turn)?>> OwnReady(BoardCardDetail detail, CancellationToken cancellationToken)
    {
        var none = Results.Success<(LaunchId, DateTimeOffset)?>(value: null);
        var own = await targets.Own(detail, cancellationToken).ConfigureAwait(false);
        if (own.IsError || own.Value.Launch is not { } launch || !await targets.Takes(launch, cancellationToken).ConfigureAwait(false))
        {
            return own.IsError ? own.Error : none;
        }

        return await EndedTurn(launch, cancellationToken).ConfigureAwait(false) is { } turn ? (launch, turn) : none;
    }

    // the turn that takes a message now, or null: a session a person holds is left alone
    private async ValueTask<DateTimeOffset?> EndedTurn(LaunchId launch, CancellationToken cancellationToken)
    {
        if (ports.Files.TakenOver(launch))
        {
            return null;
        }

        // why: an agent that reports no turn ends gives no mark to wait for, so a wake's message goes in now; a refusal is tried again after the pause
        if (!ports.Files.ReportsTurnEnds(launch))
        {
            if (!ports.Files.Started(launch))
            {
                return null;   // why: Sindri types only to an agent that has reported its start; text typed earlier can get lost
            }

            var now = clock.GetUtcNow();
            return turns.Due(launch, now, now) ? now : null;
        }

        if ((ports.Files.TurnEndedAt(launch) ?? ports.Files.TurnFailedAt(launch)) is not { } turn || !turns.Due(launch, turn, clock.GetUtcNow()))
        {
            return null;
        }

        // the message before began no turn that was reported, so only an empty box says that the agent waits for text
        return !turns.Took(launch, turn) || await ports.Terminal.HasEmptyBox(launch, cancellationToken).ConfigureAwait(false) ? turn : null;
    }

    // why: no cancellation from here on: a caller that stops must not turn a delivery into an unknown one
    private async ValueTask<Result<Unit>> Type(CardWake wake, (LaunchId Launch, DateTimeOffset Turn) at)
    {
        CardReplySend typed;
        try
        {
            if (CardColumnLines.Is(wake))
            {
                ports.Files.SindriTypes(at.Launch, wake.Payload);
            }

            typed = (await ports.Terminal.Send(at.Launch, wake.Payload, CancellationToken.None).ConfigureAwait(false)).Sent;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // why: the line may be typed or not, so it is uncertain and a person looks; left as being sent it would block the card until a restart
            var unknown = await ports.Wakes.Settle(wake.Request, proven: false, CancellationToken.None).ConfigureAwait(false);
            return unknown.IsError ? unknown.Error : SindriErrors.WakeUncertainEarlier.With("Typing a card's message failed (fix: look at the terminal, then release it): " + e.Message);
        }

        if (typed is CardReplySend.Refused or CardReplySend.Asking)
        {
            turns.Refused(at.Launch, clock.GetUtcNow());
            return await ports.Wakes.Requeue(wake.Request, CancellationToken.None).ConfigureAwait(false);
        }

        turns.Sent(at.Launch, at.Turn, clock.GetUtcNow());
        var settled = await ports.Wakes.Settle(wake.Request, proven: typed == CardReplySend.Sent, CancellationToken.None).ConfigureAwait(false);
        return settled.IsError || typed != CardReplySend.Sent ? settled : await RecordDelivered(CancellationToken.None).ConfigureAwait(false);
    }
}
