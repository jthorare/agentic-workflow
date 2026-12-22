using Aw.Kernel;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.PollConnections;

/// <summary>Adds the poll groups that observe the pull requests of the repositories cards link.</summary>
internal sealed class BoardPrObservations
{
    public BoardPrObservations(IViewReader views, IConnectionStore connections, IEnumerable<IEventPoller> pollers)
    {
        _ = (views, connections, pollers);
    }

    internal ValueTask<Result<IReadOnlyList<PollGroup>>> Merge(IReadOnlyList<PollGroup> groups, CancellationToken cancellationToken) => throw new NotSupportedException();
}
