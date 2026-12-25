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
internal sealed class CardLiveAgent(CardReplyTargets targets, ICardWakes wakes, CardWakeDelivery delivery, IViewReader views, ILaunchFiles files, ITextScrubber scrubber, CardAgentResume resume) : ICardLiveAgent
{
    private const string Unseen = "Sent now: this agent does not report the end of its turn, so it may be in the middle of one.";
    private const string Asking = "The card's run waits for the owner's answer. Your message goes in after that.";

    public async ValueTask<Result<CardAgentTold>> Tell(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(message);
        var target = await targets.Resolve(card, cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return await NoTerminal(card, message, target.Error, cancellationToken).ConfigureAwait(false);
        }

        // why: only the owner's or the phone's text answers an open question (CardSeat, NoStrayAnswer); every other text waits behind it
        if (target.Value.Terminal is null && FromPerson(message.Source))
        {
            return SindriErrors.WakeNotBuilt.With("The card's run asks a question, and answering it through a wake is not built yet; nothing was sent (fix: answer with 'sindri board card reply')");
        }

        var kept = await wakes.Add(message with { Payload = scrubber.Scrub(message.Payload) }, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        var sent = kept.Value.Known ? Unit.Value : await delivery.Card(card.Card.Id, cancellationToken).ConfigureAwait(false);
        var now = sent.IsError ? sent.Error : await wakes.Find(kept.Value.Wake.Request, cancellationToken).ConfigureAwait(false);
        var waits = target.Value.Terminal is null ? Asking : CardWakeSentences.Waiting;
        return now.IsError ? now.Error : await Answer(now.Value ?? kept.Value.Wake, (target.Value.Terminal, waits), cancellationToken).ConfigureAwait(false);
    }

    public ValueTask<Result<CardAgentTold>> Told(CardWake wake, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wake);
        return Answer(wake, (Seat: null, CardWakeSentences.Waiting), cancellationToken);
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

    private async ValueTask<Result<CardAgentTold>> NoTerminal(BoardCardDetail card, NewCardWake message, Error why, CancellationToken cancellationToken)
    {
        var runs = await targets.HasAgent(card, cancellationToken).ConfigureAwait(false);
        if (runs.IsError || runs.Value)
        {
            return runs.IsError ? runs.Error : SindriErrors.WakeAgentUnreachable.With($"{why.Message} Nothing was sent, and nothing starts beside it (fix: write in the agent's terminal)");
        }

        var found = await resume.Find(card, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        return found.Value is { } conversation
            ? await Resume(conversation, message, cancellationToken).ConfigureAwait(false)
            : SindriErrors.WakeNotBuilt.With("No agent of this card runs, and continuing a workflow step's agent or starting a new one is not built yet; nothing was sent or started");
    }

    // why: the message is kept first, so a session never starts for a message the queue refuses
    private async ValueTask<Result<CardAgentTold>> Resume(CardConversation conversation, NewCardWake message, CancellationToken cancellationToken)
    {
        var kept = await wakes.Add(message with { Payload = scrubber.Scrub(message.Payload) }, cancellationToken).ConfigureAwait(false);
        if (kept.IsError || (kept.Value.Known && kept.Value.Wake.State != CardWakeState.Waiting))
        {
            return kept.IsError ? kept.Error : await Told(kept.Value.Wake, cancellationToken).ConfigureAwait(false);
        }

        var started = await resume.Start(conversation, cancellationToken).ConfigureAwait(false);
        if (started.IsError)
        {
            var taken = await wakes.Cancel(kept.Value.Wake.Request, cancellationToken).ConfigureAwait(false);
            return taken.IsError ? taken.Error : started.Error;
        }

        return new CardAgentTold(kept.Value.Wake, started.Value.Launch.Value, Run: null, Node: null, CardWakeSentences.Waiting) { Resumed = started.Value.Started };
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
