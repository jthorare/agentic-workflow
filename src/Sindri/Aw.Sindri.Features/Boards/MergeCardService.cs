using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.Boards;

/// <summary>Merges a card's pull request at the head the owner saw (issue 6029). Only the owner's own call merges; an agent's never does.</summary>
internal sealed class MergeCardService(ICallerContextAccessor callers, IBoardCards cards, ICardAutomationGate gate, IPullRequests pulls, IApprovedProfile profile, TimeProvider clock)
    : IService<MergeCardRequest, MergeCardResponse>
{
    public ValueTask<Result<MergeCardResponse>> Handle(MergeCardRequest request, CancellationToken cancellationToken)
    {
        _ = (callers, cards, gate, pulls, profile, clock);
        return ValueTask.FromResult<Result<MergeCardResponse>>(SindriErrors.BoardsNotBuilt.With("Merging from Sindri is not built yet; nothing was merged"));
    }
}
