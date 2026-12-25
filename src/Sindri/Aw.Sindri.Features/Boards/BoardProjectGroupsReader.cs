using Aw.Context.Core.Facade;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;

namespace Aw.Sindri.Features.Boards;

/// <summary>Joins Linear project grouping onto a composed board from stored Context data only; makes no call to Linear (issue 5253).</summary>
internal sealed class BoardProjectGroupsReader(
    IApprovedProfile approvals,
    IContextEngine engine,
    IProjectFacts projects,
    ICallerContextAccessor callers,
    TimeProvider clock)
{
    internal ValueTask<ComposedBoard> Join(ComposedBoard board, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(approvals);
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(projects);
        ArgumentNullException.ThrowIfNull(callers);
        ArgumentNullException.ThrowIfNull(clock);
        cancellationToken.ThrowIfCancellationRequested();
        throw new NotSupportedException("red: #5253");
    }
}
