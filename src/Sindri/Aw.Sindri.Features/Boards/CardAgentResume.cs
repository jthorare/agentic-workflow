using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Continues the ended conversation of a card's agent in a new session (issue 6030, docs/teams/linux/seams.md section 1, step 7).</summary>
internal sealed class CardAgentResume(IViewReader views, ILedgerStore ledger, EventFactory events, HeldLease held)
{
    internal ValueTask<Result<LaunchRow?>> Ended(BoardCardDetail card, CancellationToken cancellationToken) =>
        throw new NotSupportedException($"{views} {ledger} {events} {held} {card} {cancellationToken}");
}
