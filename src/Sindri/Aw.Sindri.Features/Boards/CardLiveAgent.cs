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
internal sealed class CardLiveAgent(CardReplyTargets targets, ICardWakes wakes, CardWakeDelivery delivery, IViewReader views, ILaunchFiles files, ITextScrubber scrubber) : ICardLiveAgent
{
    private const string Unseen = "Sent now: this agent does not report the end of its turn, so it may be in the middle of one.";
    private const string Asking = "The card's run waits for the owner's answer. Your message goes in after that.";

    public async ValueTask<Result<CardAgentTold>> Tell(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(message);
        var clean = message with { Payload = scrubber.Scrub(message.Payload) };
        var target = await targets.Resolve(card, automatic: !FromPerson(message.Source), cancellationToken).ConfigureAwait(false);
        var runs = target.IsError ? await targets.Agent(card, cancellationToken).ConfigureAwait(false) : Results.Success<LaunchId?>(value: null);
        // why: counted after the agent is chosen, so a change in between is in the number and the wake is refused
        var seat = await Seen(card, clean.Expect, cancellationToken).ConfigureAwait(false);
        if (seat.IsError)
        {
            return seat.Error;
        }

        var told = target.IsError
            ? await NoTerminal(clean, (target.Error, runs), cancellationToken).ConfigureAwait(false)
            : await Reach(card, clean, target.Value, cancellationToken).ConfigureAwait(false);
        return told.IsError ? told.Error : told.Value with { Generation = seat.Value };
    }

    private async ValueTask<Result<long>> Seen(BoardCardDetail card, long? expected, CancellationToken cancellationToken)
    {
        var number = await CardSeatNumber.Of(views, card, cancellationToken).ConfigureAwait(false);
        if (number.IsError || expected is null || expected == number.Value)
        {
            return number;
        }

        using var holds = JsonDocument.Parse(number.Value.ToString(CultureInfo.InvariantCulture));
        return SindriErrors.WakeSeatChanged
            .With(string.Create(CultureInfo.InvariantCulture, $"The card's agent changed: the seat's number is {number.Value} and not {expected}; nothing was sent (fix: read the card again, then send it again)"))
            .WithExtension("generation", holds.RootElement.Clone());
    }

    private async ValueTask<Result<CardAgentTold>> Reach(BoardCardDetail card, NewCardWake message, CardReplyTarget target, CancellationToken cancellationToken)
    {
        // why: only the owner's or the phone's text answers an open question (CardSeat, NoStrayAnswer); every other text waits behind it
        if (target.Terminal is null && FromPerson(message.Source))
        {
            return SindriErrors.WakeNotBuilt.With("The card's run asks a question, and answering it through a wake is not built yet; nothing was sent (fix: answer with 'sindri board card reply')");
        }

        return await Keep(card, message, target, cancellationToken).ConfigureAwait(false);
    }

    // why: a person's message goes only to the agent that person saw, so the launch is kept with it
    private async ValueTask<Result<CardAgentTold>> Keep(BoardCardDetail card, NewCardWake message, CardReplyTarget target, CancellationToken cancellationToken)
    {
        var kept = await wakes.Add(message with { Launch = target.Terminal?.Value }, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        var sent = kept.Value.Known ? Unit.Value : await delivery.Card(card.Card.Id, cancellationToken).ConfigureAwait(false);
        var now = sent.IsError ? sent.Error : await wakes.Find(kept.Value.Wake.Request, cancellationToken).ConfigureAwait(false);
        var waits = target.Terminal is null ? Asking : CardWakeSentences.Waiting;
        return now.IsError ? now.Error : await Answer(now.Value ?? kept.Value.Wake, (target.Terminal, waits), cancellationToken).ConfigureAwait(false);
    }

    public async ValueTask<Result<CardAgentTold>> Told(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(wake);
        var told = await Answer(wake, (Seat: null, CardWakeSentences.Waiting), cancellationToken).ConfigureAwait(false);
        var seat = told.IsError ? told.Error : await CardSeatNumber.Of(views, card, cancellationToken).ConfigureAwait(false);
        return seat.IsError ? seat.Error : told.Value with { Generation = seat.Value };
    }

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
    private async ValueTask<Result<CardAgentTold>> NoTerminal(NewCardWake message, (Error Why, Result<LaunchId?> Runs) at, CancellationToken cancellationToken)
    {
        var (why, runs) = at;
        if (runs.IsError)
        {
            return runs.Error;
        }

        // why: a kept message names the agent the person saw; with none to name nothing is kept, so no agent that starts later gets it
        if (runs.Value is not { } seen)
        {
            return SindriErrors.WakeNotBuilt.With("No agent of this card runs, and continuing or starting the card's agent is not built yet; nothing was sent or started");
        }

        var kept = await wakes.Add(message with { Launch = seen.Value }, cancellationToken).ConfigureAwait(false);
        return kept.IsError
            ? kept.Error
            : SindriErrors.WakeAgentUnreachable.With($"{why.Message} Your message is kept and goes in when the agent takes a line again. Nothing starts beside it (fix: write in the agent's terminal, or take the message back)");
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

        var note = wake.State switch
        {
            CardWakeState.Waiting or CardWakeState.Dispatched => at.Waits,
            CardWakeState.Delivered when at.Seat is { } typed && !files.ReportsTurnEnds(typed) => Unseen,
            CardWakeState.Delivered or CardWakeState.Uncertain or CardWakeState.Cancelled or CardWakeState.Released => null,
            _ => null,
        };
        return new CardAgentTold(wake, launch, row.Value?.Step.Run, row.Value?.Step.Node, note);
    }
}
