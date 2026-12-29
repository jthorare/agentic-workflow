using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Tells the agent that runs for a card (issue 6030): the message is kept in the card's queue first, and typed when the agent's turn has ended.
/// A card whose agent cannot take a line is refused, and nothing is kept for it.
/// </summary>
internal sealed class CardLiveAgent(CardReplyTargets targets, ICardWakes wakes, CardWakeDelivery delivery, IViewReader views, ILaunchFiles files, ITextScrubber scrubber, CardAgentStarts starts) : ICardLiveAgent
{
    private const string Unseen = "Sent now: this agent does not report the end of its turn, so it may be in the middle of one.";
    private const string Asking = "The card's run waits for the owner's answer. Your message goes in after that.";

    public async ValueTask<Result<CardAgentTold>> Tell(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(message);
        var clean = message with { Payload = scrubber.Scrub(message.Payload) };
        // why: a column's line is Sindri's own, and Sindri sends no 'expectSeat'
        var column = string.Equals(message.Source, CardColumnLines.Source, StringComparison.Ordinal);
        var target = await targets.Resolve(card, automatic: !FromPerson(message.Source), cancellationToken).ConfigureAwait(false);

        var runs = target.IsError ? await targets.Agent(card, cancellationToken).ConfigureAwait(false) : Results.Success<LaunchId?>(value: null);

        // why: counted after the agent is chosen, so a change in between is in the number and the wake is refused
        var seat = await Seen(card, clean, cancellationToken).ConfigureAwait(false);
        if (seat.IsError)
        {
            return seat.Error;
        }

        var told = column
            ? await Column(card, clean, cancellationToken).ConfigureAwait(false)
            : await Reach(card, clean, (target, runs), cancellationToken).ConfigureAwait(false);
        return told.IsError ? told.Error : told.Value with { Generation = seat.Value };
    }

    private async ValueTask<Result<long>> Seen(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        var number = await CardSeatNumber.Of(views, card, cancellationToken).ConfigureAwait(false);
        var expected = message.Expect;
        if (number.IsError || expected is null || expected == number.Value)
        {
            return number;
        }

        // why: the request id is looked at before the number (seams 1): the same call again asks for the next start, after its own link moved the number
        var kept = await wakes.Find(message.Request, cancellationToken).ConfigureAwait(false);
        if (kept.IsError || string.Equals(kept.Value?.Hash, message.Hash, StringComparison.Ordinal))
        {
            return kept.IsError ? kept.Error : number;
        }

        using var holds = JsonDocument.Parse(number.Value.ToString(CultureInfo.InvariantCulture));
        return SindriErrors.WakeSeatChanged
            .With(string.Create(CultureInfo.InvariantCulture, $"The card's agent changed: the seat's number is {number.Value} and not {expected}; nothing was sent (fix: read the card again, then send it again)"))
            .WithExtension("generation", holds.RootElement.Clone());
    }

    private async ValueTask<Result<CardAgentTold>> Reach(BoardCardDetail card, NewCardWake message, (Result<CardReplyTarget> Target, Result<LaunchId?> Runs) at, CancellationToken cancellationToken)
    {
        var (target, runs) = at;
        var coming = await starts.Coming(card, message, cancellationToken).ConfigureAwait(false);
        if (coming.IsError || coming.Value is not null)
        {
            return coming.IsError ? coming.Error : coming.Value!;   // why: the test above
        }

        if (target.IsError)
        {
            return await NoTerminal(card, message, (target.Error, runs), cancellationToken).ConfigureAwait(false);
        }

        if (message.Payload.Length == 0)
        {
            return await Nothing(card, message, target, cancellationToken).ConfigureAwait(false);
        }

        // why: only the owner's or the phone's text answers an open question (CardSeat, NoStrayAnswer); every other text waits behind it
        if (target.Value.Terminal is null && FromPerson(message.Source))
        {
            return SindriErrors.WakeNotBuilt.With("The card's run asks a question, and answering it through a wake is not built yet; nothing was sent (fix: answer with 'sindri board card reply')");
        }

        return await Keep(card, message, target.Value.Terminal, cancellationToken).ConfigureAwait(false);
    }

    // why: a run's step agent never gets a column's line: it waits for the run to end, then goes to the card's own agent
    private async ValueTask<Result<CardAgentTold>> Column(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        var own = await targets.Own(card, cancellationToken).ConfigureAwait(false);
        if (own.IsError)
        {
            return own.Error;
        }

        return own.Value is { RunOpen: false, Launch: null }
            ? await starts.Tell(card, message, cancellationToken).ConfigureAwait(false)
            : await Keep(card, message, own.Value.Launch, cancellationToken).ConfigureAwait(false);
    }

    // why: a person's message goes only to the agent that person saw, so the launch is kept with it
    private async ValueTask<Result<CardAgentTold>> Keep(BoardCardDetail card, NewCardWake message, LaunchId? terminal, CancellationToken cancellationToken)
    {
        var kept = await wakes.Add(message with { Launch = terminal?.Value }, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        var sent = kept.Value.Known ? Unit.Value : await delivery.Card(card.Card.Id, cancellationToken).ConfigureAwait(false);
        var now = sent.IsError ? sent.Error : await wakes.Find(kept.Value.Wake.Request, cancellationToken).ConfigureAwait(false);
        var waits = terminal is null ? Asking : CardWakeSentences.Waiting;
        return now.IsError ? now.Error : await Answer(now.Value ?? kept.Value.Wake, (terminal, waits), cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<CardAgentTold>> Told(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(wake);
        var began = await starts.Began(wake, cancellationToken).ConfigureAwait(false);
        var told = began.IsError ? began.Error : await Answer(wake, (Seat: null, CardWakeSentences.Waiting), cancellationToken).ConfigureAwait(false);
        var seat = told.IsError ? told.Error : await CardSeatNumber.Of(views, card, cancellationToken).ConfigureAwait(false);
        return seat.IsError
            ? seat.Error
            : told.Value with { Started = began.Value.Started, Resumed = began.Value.Resumed, Launch = began.Value.Launch ?? told.Value.Launch, Generation = seat.Value };
    }

    public ValueTask<Result<bool>> Never(BoardCardDetail card, CancellationToken cancellationToken) => starts.Never(card, cancellationToken);

    public ValueTask<Result<bool>> Unstarted(CardWake wake, CancellationToken cancellationToken) => starts.Unstarted(wake, cancellationToken);

    public ValueTask<Result<bool>> Carried(CardWake wake, CancellationToken cancellationToken) => starts.Carried(wake, cancellationToken);

    // why: no text says nothing to an agent that is there, so the answer names it; without one only a first start has something to say
    private async ValueTask<Result<CardAgentTold>> Nothing(BoardCardDetail card, NewCardWake message, Result<CardReplyTarget> target, CancellationToken cancellationToken) =>
        target.IsSuccess && target.Value.Terminal is { } live
            ? CardFirstAgent.Same(message, live.Value)
            : await starts.Start(card, message, lost: false, SindriErrors.WakeNotBuilt.With("The card's run asks a question, so no agent starts beside it; nothing was started"), cancellationToken).ConfigureAwait(false);

    public async ValueTask<Result<bool>> Has(BoardCardDetail card, LaunchId launch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        var row = await views.Get<LaunchRow>(ViewNames.Launches, launch.Value, cancellationToken).ConfigureAwait(false);
        var runs = await CardRunIndex.Fresh(views, cancellationToken).ConfigureAwait(false);
        if (row.IsError || runs.IsError)
        {
            return row.IsError ? row.Error : runs.Error;
        }

        var sessions = card.Links.Where(static l => string.Equals(l.Kind, nameof(BoardCardLinkKind.Session), StringComparison.OrdinalIgnoreCase))
            .Select(static l => CardSessionLinks.Id(l.Reference)).ToHashSet(StringComparer.Ordinal);
        return row.Value is { } mine
            && (CardSessionLinks.Names(mine, sessions) || runs.Value.Of(card.Card.Id.Value).Any(r => string.Equals(r.Id.Value, mine.Step.Run, StringComparison.Ordinal)));
    }

    private static bool FromPerson(string source) => string.Equals(source, "owner", StringComparison.Ordinal) || string.Equals(source, "phone", StringComparison.Ordinal);

    // why: an agent that runs and takes no line keeps the message (SND-WAKE-001 always says 'kept'), so it goes in when the agent takes a line again
    private async ValueTask<Result<CardAgentTold>> NoTerminal(BoardCardDetail card, NewCardWake message, (Error Why, Result<LaunchId?> Runs) at, CancellationToken cancellationToken)
    {
        var (why, runs) = at;
        if (runs.IsError)
        {
            return runs.Error;
        }

        // why: a kept message names the agent the person saw; with none to name nothing is kept, so no agent that starts later gets it
        if (runs.Value is not { } seen)
        {
            return await starts.Tell(card, message, cancellationToken).ConfigureAwait(false);
        }

        if (message.Payload.Length == 0)
        {
            return SindriErrors.WakeAgentUnreachable.With($"{why.Message} Nothing starts beside it");
        }

        var kept = await wakes.Add(message with { Launch = seen.Value }, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        // why: an agent that has ended comes back with the message once the end is recorded, so there is nothing for the person to wait for or do
        if (!card.Card.HandsOff && !card.Card.Archived && await targets.Ended(seen, cancellationToken).ConfigureAwait(false))
        {
            var promised = await starts.Promised(seen, cancellationToken).ConfigureAwait(false);
            return promised.IsError
                ? promised.Error
                : new CardAgentTold(kept.Value.Wake, seen.Value, Run: null, Node: null, promised.Value ? CardWakeSentences.ComesBack : CardWakeSentences.EndedKept);
        }

        return SindriErrors.WakeAgentUnreachable.With($"{why.Message} Your message is kept and goes in when the agent takes a line again. Nothing starts beside it (fix: wait, or take the message back)");
    }

    // what a waiting message says: an agent that gets nothing typed says so instead
    private async ValueTask<Result<string>> Waits((LaunchId? Seat, string Waits) at, CancellationToken cancellationToken)
    {
        if (at.Seat is not { } seat)
        {
            return at.Waits;
        }

        var silent = await targets.TerminalOnly(seat, cancellationToken).ConfigureAwait(false);
        return silent.IsError ? silent.Error : silent.Value ? CardWakeSentences.TerminalOnly : at.Waits;
    }

    // 'Seat' is the agent a new message goes to; a message that was sent names its own launch
    private async ValueTask<Result<CardAgentTold>> Answer(CardWake wake, (LaunchId? Seat, string Waits) at, CancellationToken cancellationToken)
    {
        var launch = wake.Launch ?? at.Seat?.Value;
        var row = launch is null ? Results.Success<LaunchRow?>(value: null) : await views.Get<LaunchRow>(ViewNames.Launches, launch, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        var waits = await Waits(at, cancellationToken).ConfigureAwait(false);
        if (waits.IsError)
        {
            return waits.Error;
        }

        var note = wake.State switch
        {
            CardWakeState.Waiting or CardWakeState.Dispatched => waits.Value,
            CardWakeState.Delivered when at.Seat is { } typed && !files.ReportsTurnEnds(typed) => Unseen,
            CardWakeState.Delivered or CardWakeState.Uncertain or CardWakeState.Cancelled or CardWakeState.Released => null,
            _ => null,
        };
        return new CardAgentTold(wake, launch, row.Value?.Step.Run, row.Value?.Step.Node, note);
    }
}
