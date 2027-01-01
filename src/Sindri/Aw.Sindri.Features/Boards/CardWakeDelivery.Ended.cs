using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

// What a typed message leaves behind (CardWakeDelivery, continued).
internal sealed partial class CardWakeDelivery
{
    private async ValueTask<Result<Unit>> AfterTyped(CardWake wake, (LaunchId Launch, DateTimeOffset Turn) at, CardBrief? brief, CardReplySend typed, bool again)
    {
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

    // why: nobody may be waiting for the answer, so the card's history says where the text stands; the card is not held, and the next message waits for an empty box
    private async ValueTask<Result<Unit>> RecordNotEntered(CardWake wake)
    {
        var said = await ports.History.Record(wake with { Payload = $"Not sent: {wake.Payload}. {CardReplyRefusals.NotEntered}" }, CancellationToken.None).ConfigureAwait(false);
        var left = await ports.Wakes.LeaveUnentered(wake.Request, CancellationToken.None).ConfigureAwait(false);
        return said.IsError ? said : left;
    }
}
