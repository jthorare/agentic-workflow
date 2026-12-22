using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Removes a card from its board or restores it.</summary>
internal sealed class ArchiveBoardCardService : IService<ArchiveBoardCardRequest, BoardCardResponse>
{
    public ArchiveBoardCardService(IBoardCards cards, ICardAutomationGate gate, ICardRuns runs, IViewReader views, IClosedIssueIndex issues, ICallerContextAccessor callers)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(views);
        ArgumentNullException.ThrowIfNull(issues);
        ArgumentNullException.ThrowIfNull(callers);
    }

    public ValueTask<Result<BoardCardResponse>> Handle(ArchiveBoardCardRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}
