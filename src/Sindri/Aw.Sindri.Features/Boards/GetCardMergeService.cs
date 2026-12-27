using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Features.Boards;

/// <summary>Reads what a press on Merge would merge, for the question the app asks first. It changes nothing.</summary>
internal sealed class GetCardMergeService(IBoardCards cards, IPullRequests pulls) : IService<GetCardMergeRequest, GetCardMergeResponse>
{
    public ValueTask<Result<GetCardMergeResponse>> Handle(GetCardMergeRequest request, CancellationToken cancellationToken)
    {
        _ = (cards, pulls);
        return ValueTask.FromResult<Result<GetCardMergeResponse>>(SindriErrors.BoardsNotBuilt.With("Reading a merge is not built yet"));
    }
}
