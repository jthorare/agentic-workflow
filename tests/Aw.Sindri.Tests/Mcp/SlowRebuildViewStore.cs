using Aw.Kernel;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Infrastructure.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aw.Sindri.Tests.Mcp;

/// <summary>The real view store with a slow end to a rebuild: the cursor has passed the ledger's events and the views still say they are rebuilding, the state a loaded box shows right after start (#5771).</summary>
internal sealed class SlowRebuildViewStore(IViewStore inner) : IViewStore
{
    private static readonly TimeSpan _slow = TimeSpan.FromSeconds(2);

    internal static void Register(IServiceCollection services) =>
        _ = services.Replace(ServiceDescriptor.Singleton<IViewStore>(static sp => new SlowRebuildViewStore(ActivatorUtilities.CreateInstance<SqliteViewStore>(sp))));

    public ValueTask<Result<ProjectorState>> Open(int schemaVersion, CancellationToken cancellationToken) => inner.Open(schemaVersion, cancellationToken);

    public ValueTask<Result<PageApplied>> Apply(IReadOnlyList<LedgerEvent> page, IReadOnlyList<IProjection> projections, DateTimeOffset at, CancellationToken cancellationToken) =>
        inner.Apply(page, projections, at, cancellationToken);

    public ValueTask<Result<ProjectorState>> Reset(IReadOnlyList<string> views, int schemaVersion, DateTimeOffset at, long rebuiltThrough, CancellationToken cancellationToken) =>
        inner.Reset(views, schemaVersion, at, rebuiltThrough, cancellationToken);

    public async ValueTask<Result<Unit>> FinishRebuild(CancellationToken cancellationToken)
    {
        await Task.Delay(_slow, TimeProvider.System, cancellationToken);
        return await inner.FinishRebuild(cancellationToken);
    }
}
