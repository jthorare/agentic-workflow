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
internal sealed class CardLiveAgent(CardReplyTargets targets, ICardWakes wakes, CardWakeDelivery delivery, IViewReader views, ILaunchFiles files, ITextScrubber scrubber, CardAgentResume resume, CardFirstAgent? first = null) : ICardLiveAgent
{
    private const string Unseen = "Sent now: this agent does not report the end of its turn, so it may be in the middle of one.";
    private const string Asking = "The card's run waits for the owner's answer. Your message goes in after that.";

    public async ValueTask<Result<CardAgentTold>> Tell(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(message);
        var clean = message with { Payload = scrubber.Scrub(message.Payload) };
        var target = await targets.Resolve(card, automatic: !FromPerson(message.Source), cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return await NoTerminal(card, clean, target.Error, cancellationToken).ConfigureAwait(false);
        }

        if (clean.Payload.Length == 0)
        {
            return await Nothing(card, clean, target, cancellationToken).ConfigureAwait(false);
        }

        // why: only the owner's or the phone's text answers an open question (CardSeat, NoStrayAnswer); every other text waits behind it
        if (target.Value.Terminal is null && FromPerson(message.Source))
        {
            return SindriErrors.WakeNotBuilt.With("The card's run asks a question, and answering it through a wake is not built yet; nothing was sent (fix: answer with 'sindri board card reply')");
        }

        return await Keep(card, clean, target.Value, cancellationToken).ConfigureAwait(false);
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

    public async ValueTask<Result<CardAgentTold>> Told(CardWake wake, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wake);
        var opened = first is null ? Results.Success(value: false) : await first.Opened(wake, cancellationToken).ConfigureAwait(false);
        var told = opened.IsError ? opened.Error : await Answer(wake, (Seat: null, CardWakeSentences.Waiting), cancellationToken).ConfigureAwait(false);
        return told.IsError ? told.Error : told.Value with { Started = opened.Value };
    }

    public async ValueTask<Result<bool>> Never(BoardCardDetail card, CancellationToken cancellationToken) =>
        first is not null && await first.Never(card, cancellationToken).ConfigureAwait(false) is var never
            ? never
            : Results.Success(value: false);

    // why: no text says nothing to an agent that is there, so the answer names it; without one only a first start has something to say
    private async ValueTask<Result<CardAgentTold>> Nothing(BoardCardDetail card, NewCardWake message, Result<CardReplyTarget> target, CancellationToken cancellationToken)
    {
        if (target.IsSuccess && target.Value.Terminal is { } live)
        {
            return CardFirstAgent.Same(message, live.Value);
        }

        var started = await First(card, message, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            return started.Error;
        }

        return started.Value is { } told ? told : SindriErrors.InvalidInput.With("text needs 1 to 4,000 characters; nothing was sent");
    }

    private async ValueTask<Result<CardAgentTold?>> First(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken) =>
        first is null || !message.MayStart
            ? Results.Success<CardAgentTold?>(value: null)
            : await first.Tell(card, message, scrubber.Scrub, cancellationToken).ConfigureAwait(false);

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
    private async ValueTask<Result<CardAgentTold>> NoTerminal(BoardCardDetail card, NewCardWake message, Error why, CancellationToken cancellationToken)
    {
        var runs = await targets.Agent(card, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        // why: a kept message names the agent the person saw; with none to name nothing is kept, so no agent that starts later gets it
        if (runs.Value is not { } seen)
        {
            return await Ended(card, message, cancellationToken).ConfigureAwait(false);
        }

        var kept = await wakes.Add(message with { Launch = seen.Value }, cancellationToken).ConfigureAwait(false);
        return kept.IsError
            ? kept.Error
            : SindriErrors.WakeAgentUnreachable.With($"{why.Message} Your message is kept and goes in when the agent takes a line again. Nothing starts beside it (fix: write in the agent's terminal, or take the message back)");
    }

    private async ValueTask<Result<CardAgentTold>> Ended(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        var found = await resume.Find(card, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { } conversation)
        {
            var started = await First(card, message, cancellationToken).ConfigureAwait(false);
            if (started.IsError)
            {
                return started.Error;
            }

            return started.Value is { } told ? told : SindriErrors.WakeNotBuilt.With("No agent of this card runs, and bringing this one back is not built yet; nothing was sent or started");
        }

        // why: a person's message is for the agent they saw, so it is aimed at it: only a launch that continues that conversation takes it
        var aimed = message with { Launch = conversation.Seen };
        if (conversation.Gone is not { } last)
        {
            var held = await wakes.Add(aimed, cancellationToken).ConfigureAwait(false);
            return held.IsError ? held.Error : SindriErrors.WakeAgentUnreachable.With($"The card's agent is not proven gone, so nothing starts beside it. Your message is kept (fix: look at {conversation.Seen}, or take the message back)");
        }

        return await Resume(last, aimed, cancellationToken).ConfigureAwait(false);
    }

    // why: the message is kept first, so a session never starts for a message the queue refuses; what would fail the start is asked before that
    private async ValueTask<Result<CardAgentTold>> Resume(LaunchRow last, NewCardWake message, CancellationToken cancellationToken)
    {
        var next = await resume.Next(last, cancellationToken).ConfigureAwait(false);
        var kept = next.IsError ? next.Error : await wakes.Add(message, cancellationToken).ConfigureAwait(false);
        if (kept.IsError || (kept.Value.Known && kept.Value.Wake.State != CardWakeState.Waiting))
        {
            return kept.IsError ? kept.Error : await Told(kept.Value.Wake, cancellationToken).ConfigureAwait(false);
        }

        var started = next.Value.Asked ? Unit.Value : await resume.Start(last, next.Value.Launch, cancellationToken).ConfigureAwait(false);
        return started.IsError
            ? started.Error
            : new CardAgentTold(kept.Value.Wake, next.Value.Launch.Value, Run: null, Node: null, CardWakeSentences.Waiting) { Resumed = !next.Value.Asked };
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
