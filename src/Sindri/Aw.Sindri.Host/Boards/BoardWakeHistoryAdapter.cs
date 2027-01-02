using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Host.Boards;

internal sealed class BoardWakeHistoryAdapter(IWakeEventWriter writer) : ICardWakeHistory
{
    public ValueTask<Result<Unit>> Record(CardWake wake, CancellationToken cancellationToken) =>
        writer.Record(new DeliveredReply(wake.Card, wake.Request, wake.Actor, wake.Launch, wake.Payload), cancellationToken);

    public ValueTask<Result<Unit>> RecordStop(BoardCardId card, string launch, string run, CancellationToken cancellationToken) =>
        writer.RecordStop(card, launch, run, cancellationToken);
}
