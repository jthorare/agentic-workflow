using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;

namespace Aw.Sindri.Features.Boards;

/// <summary>The contract's stub: refuses with SND-BOARD-012 until W9 builds it.</summary>
[AwCommand]
internal sealed class AnswerForOwnerService : IService<AnswerForOwnerRequest, AnswerForOwnerResponse>
{
    public ValueTask<Result<AnswerForOwnerResponse>> Handle(AnswerForOwnerRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<AnswerForOwnerResponse>>(SindriErrors.BoardsNotBuilt.With("Passing on the owner's answer is not built yet; the question stays open"));
}
