using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Infrastructure.Ledger;

namespace Aw.Sindri.Infrastructure.Boards;

/// <summary>The history line of a delivered message is the same 'board.card.replied' event, under the same key, as a reply sent at once.</summary>
internal sealed class CardWakeHistory(SqliteLedger ledger, EventFactory events, ITextScrubber scrubber, HeldLease held) : ICardWakeHistory
{
    private const string Route = "terminal";

    public async ValueTask<Result<Unit>> Record(CardWake wake, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(wake);
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        // why: a row whose id is no reply id has no history line to write; an error here would stop the delivery of every other card
        if (!BoardReplyId.TryFrom(wake.Request, out var reply))
        {
            return Unit.Value;
        }

        var launch = wake.Launch ?? string.Empty;
        var said = new BoardCardReplied(wake.Card, reply, wake.Actor, launch, Route, "launch:" + launch, RequestSequence: 0, scrubber.Scrub(wake.Payload));
        var entry = events.Entry(EventTypes.BoardCardReplied, said, "board.card.replied:" + wake.Card.Value + ":" + reply.Value);
        // why: the public append refuses reply events, which belong to an attempt; this one has none
        var appended = await ledger.Append(entry, grant, mutation: null, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    public async ValueTask<Result<Unit>> RecordStop(BoardCardId card, string launch, string run, CancellationToken cancellationToken)
    {
        if (held.Current is not { } grant)
        {
            return SindriErrors.NotRunning.With("the control plane doesn't hold the lease (fix: sindri)");
        }

        var entry = events.Entry(EventTypes.BoardCardAgentStopped, new BoardCardAgentStopped(card, launch, run), "board.card.agent.stopped:" + card.Value + ":" + launch);
        var appended = await ledger.Append(entry, grant, mutation: null, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }
}
