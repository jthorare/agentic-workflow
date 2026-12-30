using Aw.Sindri.Core.Workshop.Learn;

namespace Aw.Sindri.Infrastructure.Workshop.Learn;

internal sealed class WorkshopRouteProber : IWorkshopRouteProber
{
    public WorkshopRouteProber(WorkshopFactStore store) => ArgumentNullException.ThrowIfNull(store);

    public Task Probe(string worktree, Uri origin, string? directory, CancellationToken cancellationToken) => throw new NotSupportedException();

    public IReadOnlyList<LearnedRouteFact> Read(string worktree) => throw new NotSupportedException();
}
