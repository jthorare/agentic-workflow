using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Features.Boards;

// What a typed message leaves behind (CardWakeDelivery, continued).
internal sealed partial class CardWakeDelivery
{
    // why: nobody may be waiting for the answer, so the card's history says where the text stands; the card is not held, and the next message waits for an empty box
    private async ValueTask<Result<Unit>> RecordNotEntered(CardWake wake)
    {
        var said = await ports.History.Record(wake with { Payload = $"Not sent: {wake.Payload}. {CardReplyRefusals.NotEntered}" }, CancellationToken.None).ConfigureAwait(false);
        var left = await ports.Wakes.LeaveUnentered(wake.Request, CancellationToken.None).ConfigureAwait(false);
        return said.IsError ? said : left;
    }
}
