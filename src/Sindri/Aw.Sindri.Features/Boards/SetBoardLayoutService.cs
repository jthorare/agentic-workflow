using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Sindri.Features.Boards;

/// <summary>Updates a board's icon and/or columns (issue 6105).</summary>
internal sealed class SetBoardLayoutService : IService<SetBoardLayoutRequest, BoardSettingsResponse>
{
    public ValueTask<Result<BoardSettingsResponse>> Handle(SetBoardLayoutRequest request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("red stub: SetBoardLayoutService");
}
