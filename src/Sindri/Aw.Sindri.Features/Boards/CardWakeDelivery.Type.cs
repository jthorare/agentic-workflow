using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

/// <content>Types one message, with the brief of the card's column beside it (issue 6858).</content>
internal sealed partial class CardWakeDelivery
{
    // why: read before the message is marked as being sent, so a slow or failed read leaves it waiting
    private async ValueTask<CardBrief?> BriefFor(BoardCardDetail detail, CardWake wake, LaunchId launch, CancellationToken cancellationToken) =>
        ports.Briefing is not { } briefing || wake.Payload.Length == 0 ? null
        : CardColumnLines.Is(wake) ? await briefing.ForLine(detail, wake.Hash, cancellationToken).ConfigureAwait(false)
        : await briefing.ForText(detail.Card.Id, launch, cancellationToken).ConfigureAwait(false);

    private async ValueTask<Result<Unit>> Send(BoardCardId card, string request, (LaunchId Launch, DateTimeOffset Turn) at, CardBrief? brief)
    {
        // why: no cancellation from the mark on: a caller that hangs up must not leave a message marked and never typed
        var taken = await ports.Wakes.Next(card, request, CancellationToken.None).ConfigureAwait(false);
        if (taken.IsError || taken.Value is not { } wake)
        {
            return taken.IsError ? taken.Error : Unit.Value;
        }

        var aimed = await ports.Wakes.Typing(wake.Request, at.Launch.Value, CancellationToken.None).ConfigureAwait(false);
        if (aimed.IsError)
        {
            // why: nothing was typed, so the message goes back to waiting and is not stuck as being sent
            var back = await ports.Wakes.Requeue(wake.Request, CancellationToken.None).ConfigureAwait(false);
            return back.IsError ? back.Error : aimed.Error;
        }

        // why: an empty line would press Enter in the agent's terminal, which can answer a question it shows
        return wake.Payload.Length == 0
            ? await ports.Wakes.Settle(wake.Request, proven: true, CancellationToken.None).ConfigureAwait(false)
            : await Type(wake with { Launch = at.Launch.Value }, at, brief).ConfigureAwait(false);
    }

    // why: no cancellation from here on: a caller that stops must not turn a delivery into an unknown one
    private async ValueTask<Result<Unit>> Type(CardWake wake, (LaunchId Launch, DateTimeOffset Turn) at, CardBrief? brief, bool again = false)
    {
        turns.Typing(wake.Request, at.Turn, again);
        CardReplySend typed;
        try
        {
            if (CardColumnLines.Is(wake))
            {
                ports.Files.SindriTypes(at.Launch, wake.Payload);
            }

            brief = ports.Briefing?.Put(at.Launch, wake.Payload, brief);
            typed = (await ports.Terminal.Send(at.Launch, wake.Payload, CancellationToken.None, columnSkill: CardColumnLines.Is(wake))
                .ConfigureAwait(false)).Sent;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // why: the line may be typed or not, so it is uncertain and a person looks; left as being sent it would block the card until a restart
            var unknown = await ports.Wakes.Settle(wake.Request, proven: false, CancellationToken.None).ConfigureAwait(false);
            return unknown.IsError ? unknown.Error : SindriErrors.WakeUncertainEarlier.With("Typing a card's message failed (fix: look at the terminal, then release it): " + e.Message);
        }

        if (typed is CardReplySend.Refused or CardReplySend.Asking)
        {
            ports.Briefing?.Refused(at.Launch, wake.Payload, brief);
            turns.Refused(at.Launch, clock.GetUtcNow());
            return await NotTyped(wake.Request, again).ConfigureAwait(false);
        }

        turns.Sent(at.Launch, at.Turn, clock.GetUtcNow());
        if (typed == CardReplySend.NotEntered)
        {
            turns.Known(wake.Request);   // why: it stands in the box, so it is never typed again
            return await RecordNotEntered(wake).ConfigureAwait(false);
        }

        await Remember(wake, at.Launch, typed).ConfigureAwait(false);
        if (ports.Briefing is { } briefing && typed is CardReplySend.Sent or CardReplySend.Unchecked)
        {
            await briefing.Went(wake.Card, at.Launch, brief).ConfigureAwait(false);
        }

        var settled = await ports.Wakes.Settle(wake.Request, proven: typed == CardReplySend.Sent, CancellationToken.None).ConfigureAwait(false);
        return settled.IsError || typed != CardReplySend.Sent ? settled : await RecordDelivered(CancellationToken.None).ConfigureAwait(false);
    }
}
