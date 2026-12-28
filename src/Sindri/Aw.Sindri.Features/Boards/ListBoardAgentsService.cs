using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.Boards;

/// <summary>Lists the agents a new card of a board can start with (issue 7014).</summary>
internal sealed class ListBoardAgentsService : IService<ListBoardAgentsRequest, ListBoardAgentsResponse>
{
    public ValueTask<Result<ListBoardAgentsResponse>> Handle(ListBoardAgentsRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();
}
