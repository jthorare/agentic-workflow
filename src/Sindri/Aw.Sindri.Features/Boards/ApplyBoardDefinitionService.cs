using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.Boards;

/// <summary>The contract's stub: refuses with SND-BOARD-012 until W3 builds it.</summary>
[AwCommand]
internal sealed class ApplyBoardDefinitionService : IService<ApplyBoardDefinitionRequest, ApplyBoardDefinitionResponse>
{
    public ValueTask<Result<ApplyBoardDefinitionResponse>> Handle(ApplyBoardDefinitionRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<ApplyBoardDefinitionResponse>>(SindriErrors.BoardsNotBuilt.With("Setting up a board from a shared one is not built yet; nothing was written"));
}
