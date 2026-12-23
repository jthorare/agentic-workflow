using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The engine's singleton <see cref="IBoardWakePort"/>: the graph blocks are singletons and <see cref="BoardCardWaker"/> is scoped, so the registration lambda opens a scope per call
/// and this port calls through it (ARCH-DI-001: only a registration lambda resolves from the provider).
/// </summary>
/// <param name="inScope">Decides through a scoped <see cref="BoardCardWaker"/>.</param>
internal sealed class ScopedBoardWakePort(Func<BoardWakeAsk, CancellationToken, ValueTask<Result<BoardWoken>>> inScope) : IBoardWakePort
{
    public ValueTask<Result<BoardWoken>> Wake(BoardWakeAsk ask, CancellationToken cancellationToken) => inScope(ask, cancellationToken);
}
