using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features;

/// <summary>
/// The engine's singleton <see cref="ILinearStatePort"/>: the graph blocks are singletons and <see cref="LinearStateMover"/> is scoped, so the registration lambda opens a scope per move and this
/// port calls through it (ARCH-DI-001: only a registration lambda resolves from the provider).
/// </summary>
/// <param name="inScope">Makes one move through a scoped <see cref="LinearStateMover"/>.</param>
internal sealed class ScopedLinearStatePort(Func<LinearStateMove, CancellationToken, ValueTask<Result<LinearStateMoved>>> inScope) : ILinearStatePort
{
    public ValueTask<Result<LinearStateMoved>> Move(LinearStateMove move, CancellationToken cancellationToken) => inScope(move, cancellationToken);
}
