using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Features.WakeCardAgent;

/// <summary>
/// Tells the agent that runs for a card (issue 6030): the message is kept in the card's queue first, and typed when the agent's turn has ended.
/// A card whose agent cannot take a line is refused, and nothing is kept for it.
/// </summary>
internal sealed class WakeLiveAgent(CardReplyTargets targets, ICardWakes wakes, CardWakeDelivery delivery, IViewReader views, ILaunchFiles files, ITextScrubber scrubber)
{
    private const string Queued = "queued";
    private const string Delivered = "delivered";
    private const string Unseen = "Sent now: this agent does not report the end of its turn, so a message can't wait for it.";
    private const string Asking = "The card's run waits for the owner's answer. Your message goes in after that.";

    internal async ValueTask<Result<WakeCardAgentResponse>> Tell(BoardCardDetail detail, WakeAsk ask, string actor, CancellationToken cancellationToken)
    {
        var target = await targets.Resolve(detail, cancellationToken).ConfigureAwait(false);
        if (target.IsError)
        {
            return await NoTerminal(detail, target.Error, cancellationToken).ConfigureAwait(false);
        }

        // why: only the owner's or the phone's text answers an open question (CardSeat, NoStrayAnswer); every other text waits behind it
        if (target.Value.Terminal is null && ask.FromPerson)
        {
            return SindriErrors.WakeNotBuilt.With("The card's run asks a question, and answering it through a wake is not built yet; nothing was sent (fix: answer with 'sindri board card reply')");
        }

        var kept = await wakes.Add(new NewCardWake(detail.Card.Id, ask.Request, ask.Hash, scrubber.Scrub(ask.Line), ask.Source, ask.EventKey) { Actor = actor }, cancellationToken).ConfigureAwait(false);
        if (kept.IsError)
        {
            return kept.Error;
        }

        var sent = kept.Value.Known ? Unit.Value : await delivery.Card(detail.Card.Id, cancellationToken).ConfigureAwait(false);
        var now = sent.IsError ? sent.Error : await wakes.Find(kept.Value.Wake.Request, cancellationToken).ConfigureAwait(false);
        var waits = target.Value.Terminal is null ? Asking : CardWakeSentences.Waiting;
        return now.IsError ? now.Error : await Answer(now.Value ?? kept.Value.Wake, ask.Request, (target.Value.Terminal, waits), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The answer of a request that came before: what became of its message, and nothing is sent.</summary>
    internal ValueTask<Result<WakeCardAgentResponse>> Again(CardWake first, WakeAsk ask, CancellationToken cancellationToken) =>
        first.Card == ask.Card && string.Equals(first.Hash, ask.Hash, StringComparison.Ordinal)
            ? Answer(first, ask.Request, (Seat: null, CardWakeSentences.Waiting), cancellationToken)
            : ValueTask.FromResult<Result<WakeCardAgentResponse>>(SindriErrors.WakeRequestIdReused.With("That request id was used for another request; nothing was sent (fix: send it under a new id)"));

    private async ValueTask<Result<WakeCardAgentResponse>> NoTerminal(BoardCardDetail detail, Error why, CancellationToken cancellationToken)
    {
        var runs = await targets.HasAgent(detail, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        return runs.Value
            ? SindriErrors.WakeAgentUnreachable.With($"{why.Message} Nothing was sent, and nothing starts beside it (fix: write in the agent's terminal)")
            : SindriErrors.WakeNotBuilt.With("No agent of this card runs, and continuing or starting the card's agent is not built yet; nothing was sent or started");
    }

    // 'Seat' is the agent a new message goes to; a message that was sent names its own launch
    private async ValueTask<Result<WakeCardAgentResponse>> Answer(CardWake wake, string request, (LaunchId? Seat, string Waits) at, CancellationToken cancellationToken)
    {
        var launch = wake.Launch ?? at.Seat?.Value;
        var row = launch is null ? Results.Success<LaunchRow?>(value: null) : await views.Get<LaunchRow>(ViewNames.Launches, launch, cancellationToken).ConfigureAwait(false);
        if (row.IsError)
        {
            return row.Error;
        }

        var outcome = Outcome(wake.State);
        var note = outcome switch
        {
            Queued => at.Waits,
            Delivered when at.Seat is { } typed && !files.ReportsTurnEnds(typed) => Unseen,
            _ => null,
        };

        // why: no seat row is written before the card's Mate is built, so the seat's number stays 0
        return new WakeCardAgentResponse(request, wake.Card, outcome, Generation: 0, "step", launch, row.Value?.Step.Run, row.Value?.Step.Node, "same", note);
    }

    private static string Outcome(CardWakeState state) => state switch
    {
        CardWakeState.Delivered => Delivered,
        CardWakeState.Uncertain or CardWakeState.Released => "uncertain",
        CardWakeState.Cancelled => "cancelled",
        _ => Queued,
    };
}
