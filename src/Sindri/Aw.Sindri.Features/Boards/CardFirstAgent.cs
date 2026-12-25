using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.OpenItem;

namespace Aw.Sindri.Features.Boards;

/// <summary>Starts the first agent of a card (issue 6086).</summary>
internal sealed class CardFirstAgent(
    IViewReader views, ILedgerStore ledger, EventFactory events, HeldLease held, OpenRequests opening, IBoardCards cards, ICardWakes wakes, OpenTarget target, BoardRepos repos, TimeProvider clock)
{
    /// <summary>Null when the card is not one that never had an agent.</summary>
    internal ValueTask<Result<CardAgentTold?>> Tell(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
