using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The engine's singleton <see cref="IBoardSettlePort"/>: the graph blocks are singletons and <see cref="BoardSettler"/> is scoped, so the registration lambda opens a scope per card
/// and this port calls through it (ARCH-DI-001: only a registration lambda resolves from the provider).
/// </summary>
/// <param name="inScope">Settles one card through a scoped <see cref="BoardSettler"/>.</param>
/// <param name="byPrInScope">Settles one card by PR reference through a scoped <see cref="BoardSettler"/>.</param>
internal sealed class ScopedBoardSettlePort(
    Func<WorkflowRunId, BoardCardId, CancellationToken, ValueTask<Result<BoardSettled>>> inScope,
    Func<WorkflowRunId, string, CancellationToken, ValueTask<Result<BoardSettled?>>> byPrInScope) : IBoardSettlePort
{
    public ValueTask<Result<BoardSettled>> Settle(WorkflowRunId run, BoardCardId card, CancellationToken cancellationToken) => inScope(run, card, cancellationToken);

    public ValueTask<Result<BoardSettled?>> SettleByPr(WorkflowRunId run, string pr, CancellationToken cancellationToken) => byPrInScope(run, pr, cancellationToken);
}
