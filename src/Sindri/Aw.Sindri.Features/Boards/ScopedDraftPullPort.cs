using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The engine's singleton <see cref="IDraftPullPort"/>: the graph blocks are singletons and <see cref="DraftPullPublisher"/> is scoped, so the registration lambda opens a scope per call
/// and this port calls through it (ARCH-DI-001: only a registration lambda resolves from the provider).
/// </summary>
/// <param name="inScope">Publishes through a scoped <see cref="DraftPullPublisher"/>.</param>
internal sealed class ScopedDraftPullPort(Func<DraftPullAsk, CancellationToken, ValueTask<Result<DraftPullMade>>> inScope) : IDraftPullPort
{
    public ValueTask<Result<DraftPullMade>> Publish(DraftPullAsk ask, CancellationToken cancellationToken) => inScope(ask, cancellationToken);
}
