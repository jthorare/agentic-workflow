using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.Boards;

/// <summary>The contract's stub: refuses with SND-BOARD-012 until W3 builds it.</summary>
[AwQuery]
internal sealed class ListBoardDefinitionsService : IService<ListBoardDefinitionsRequest, ListBoardDefinitionsResponse>
{
    public ValueTask<Result<ListBoardDefinitionsResponse>> Handle(ListBoardDefinitionsRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<ListBoardDefinitionsResponse>>(SindriErrors.BoardsNotBuilt.With("Shared boards are not built yet"));
}
